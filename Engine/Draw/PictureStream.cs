using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Sapien.Core;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>
/// The pictures of baked models at the size the screen needs. Every picture is there up to 64 pixels from the start and stays. The shader that colours the
/// screen notes for each material how fine a picture it could use (<see cref="Note"/>); a thread reads the finer sizes, the card's copy queue brings them over,
/// and the frame points the materials at the new picture once it has arrived. What was not looked at for longest makes room; when even what is looked at
/// does not fit, all of it is taken one size coarser. A level whose pictures all fit gets them ahead of need, before anybody rides up to them, and what
/// comes while frames are drawn comes in pieces, one a frame: a large picture in one go holds up the frame beside it.
/// </summary>
sealed unsafe class PictureStream : IDisposable
{
    const uint Page = 64 << 10, Block = 64 << 20;
    /// <summary>Frames after which a picture that is not looked at may go, and after which it may get coarser.</summary>
    const ulong Forget = 120, Settle = 60;
    /// <summary>Bytes that may cross to the card beside one frame, and the largest a picture may be to come ahead of need: finer sizes wait until somebody is close.</summary>
    const long Piece = 1 << 20, Ahead = 6 << 20;

    /// <summary>One picture on the card, with its sizes from some size down.</summary>
    sealed class Copy { public Image Image; public ImageView View; public int Pool = -1; public uint At, Pages, Slot; public int Top; }

    sealed class Entry
    {
        public string File = ""; public PictureNote Note = null!; public bool Colour; public Copy Small = null!, Now = null!;
        /// <summary>Which numbers in the materials point at it.</summary>
        public readonly List<ulong> Places = [];
        public uint Slot;
        public volatile int Want; public ulong WantAt, SeenAt;        // a power of two: how many pixels wide the whole picture should be; 0: never seen
        public int Next; public readonly uint[] Votes = new uint[8]; public bool Busy;
        public long Bytes(int top) { long n = 0; for (int l = top; l < Note.Levels; l++) n += Size(Note, l); return n; }
        /// <summary>The finest size worth having.</summary>
        public int Early { get { int top = 0; while (top < Note.TailFrom && Bytes(top) > Ahead) top++; return top; } }
        public int Best(int coarser) => Want == 0 ? Note.TailFrom : Math.Clamp(Note.Levels - 1 - Want + coarser, 0, Note.TailFrom);
    }

    sealed class Change { public Entry Of = null!; public Copy To = null!; public ulong Time; }

    readonly Gpu _g; readonly Vk _vk; readonly Entry[] _all; readonly long _budget;
    readonly List<int>[] _ofMaterial;
    readonly ConcurrentQueue<Change> _changes = []; readonly ConcurrentQueue<(ulong frame, Copy old)> _gone = [];
    readonly ConcurrentQueue<uint> _slots = [];
    readonly List<(DeviceMemory memory, uint kind, Room room)> _blocks = [];
    readonly Thread _thread; readonly AutoResetEvent _look = new(false);
    Action<uint, ImageView> _write = null!; Memory _materials, _staging;
    CommandPool _pool; CommandBuffer _commands; Silk.NET.Vulkan.Semaphore _clock;
    ulong _time, _done, _frame, _waited; int _idle, _under; volatile bool _stop; Exception? _failed;
    long _held;

    /// <summary>What the shader writes to: eight numbers for every material, how many pixels could use a picture 64, 128, ... 8192 wide.</summary>
    public readonly Memory Seen;
    public int Materials { get; }
    /// <summary>While somebody waits for the picture to be finished, every pixel says what it needs, not one in sixteen.</summary>
    public bool Hurry { get => Volatile.Read(ref _hurry); set => Volatile.Write(ref _hurry, value); }
    bool _hurry;
    public int Switched { get; private set; }
    public int Coarser { get; private set; }
    public long Read { get; private set; }
    public string State => $"{_all.Count(e => e.Now != e.Small)} of {_all.Length} pictures finer than 64, {Interlocked.Read(ref _held) >> 20} of {_budget >> 20} MB, {Read >> 20} MB read, {_all.Count(e => e.Now.Top > e.Early)} still to come ahead of need" + (Coarser > 0 ? $", {Coarser} sizes coarser than wanted" : "");

    static long Size(PictureNote n, int level) => (Math.Max(n.Width >> level, 1) + 3L) / 4 * ((Math.Max(n.Height >> level, 1) + 3L) / 4) * 16;

    /// <param name="which">Numbers of the scene's maps that are baked pictures.</param>
    public PictureStream(Gpu gpu, Scene scene, IReadOnlyList<int> which, long budget)
    {
        (_g, _vk, _budget) = (gpu, gpu.Vk, budget);
        Materials = scene.Materials.Count;
        Seen = gpu.Room((ulong)Math.Max(Materials, 1) * 32);
        var type = new SemaphoreTypeCreateInfo { SType = StructureType.SemaphoreTypeCreateInfo, SemaphoreType = SemaphoreType.Timeline };
        var make = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo, PNext = &type };
        Gpu.Check(_vk.CreateSemaphore(_g.Device, &make, null, out _clock));
        var pool = new CommandPoolCreateInfo { SType = StructureType.CommandPoolCreateInfo, QueueFamilyIndex = _g.CopyFamily, Flags = CommandPoolCreateFlags.ResetCommandBufferBit };
        Gpu.Check(_vk.CreateCommandPool(_g.Device, &pool, null, out _pool));
        var info = new CommandBufferAllocateInfo { SType = StructureType.CommandBufferAllocateInfo, CommandPool = _pool, Level = CommandBufferLevel.Primary, CommandBufferCount = 1 };
        fixed (CommandBuffer* c = &_commands) Gpu.Check(_vk.AllocateCommandBuffers(_g.Device, &info, c));

        var byMap = new Dictionary<uint, int>();
        _all = [.. which.Select((m, i) =>
        {
            byMap[(uint)m] = i;
            using var pack = Pack.Open(scene.Maps[m].file, out string? why) ?? throw new InvalidDataException($"{scene.Maps[m].file}: {why}");
            return new Entry { File = scene.Maps[m].file, Colour = scene.Maps[m].colour, Slot = (uint)m, Note = pack.Note<PictureNote>() };
        })];
        _ofMaterial = new List<int>[Materials];
        int map = (int)Marshal.OffsetOf<Material>(nameof(Material.Map)), facing = (int)Marshal.OffsetOf<Material>(nameof(Material.Facing)), extra = (int)Marshal.OffsetOf<Material>(nameof(Material.Extra)), glow = (int)Marshal.OffsetOf<Material>(nameof(Material.GlowMap));
        for (int i = 0; i < Materials; i++)
        {
            var m = scene.Materials[i];
            _ofMaterial[i] = [];
            foreach (var (number, offset) in new[] { (m.Map, map), (m.Facing, facing), (m.Extra, extra), (m.GlowMap, glow) })
                if (byMap.TryGetValue(number, out int e)) { _all[e].Places.Add((ulong)(i * sizeof(Material) + offset)); if (!_ofMaterial[i].Contains(e)) _ofMaterial[i].Add(e); }
        }
        _staging = _g.Room((ulong)Math.Max(_all.Length == 0 ? 0 : _all.Max(e => e.Bytes(0)), 4 << 20), true);
        foreach (var e in _all) e.Now = e.Small = Bring(e, e.Note.TailFrom) ?? throw new InvalidOperationException("No room for the smallest pictures");
        Await(_time);
        _thread = new(Work) { IsBackground = true, Name = "Pictures", Priority = ThreadPriority.BelowNormal };
        gpu.Closing += Dispose;
    }

    /// <summary>Called by the renderer once its table of pictures stands.</summary>
    /// <param name="write">Puts a picture into a place of the table that nothing reads yet.</param>
    /// <param name="free">Places nothing uses.</param>
    public void Start(Memory materials, Action<uint, ImageView> write, IEnumerable<uint> free)
    {
        (_materials, _write) = (materials, write);
        foreach (var e in _all) { e.Small.Slot = e.Slot; write(e.Slot, e.Small.View); }
        foreach (uint s in free) _slots.Enqueue(s);
        _thread.Start();
    }

    // ---- the frame's side

    /// <summary>What a finished frame would have liked.</summary>
    public void Note(ReadOnlySpan<uint> seen, ulong frame)
    {
        foreach (var e in _all) Array.Clear(e.Votes);
        for (int i = 0; i < Materials; i++)
        {
            var votes = seen.Slice(i * 8, 8);
            if (votes.IndexOfAnyExcept(0u) < 0) continue;
            foreach (int e in _ofMaterial[i]) for (int k = 0; k < 8; k++) _all[e].Votes[k] += votes[k];
        }
        foreach (var e in _all)
        {
            uint all = 0, finer = 0;
            foreach (uint v in e.Votes) all += v;
            if (all == 0) continue;
            // a few pixels on edges seen from the side always ask for the finest there is
            int want = 7;
            while (want > 0 && (finer + e.Votes[want]) * 50 <= all) finer += e.Votes[want--];
            want += 6;
            e.SeenAt = frame;
            // finer at once, coarser only when it stays that way: one pixel in sixteen looks each frame
            if (want >= e.Want) (e.Want, e.WantAt, e.Next) = (want, frame, 0);
            else
            {
                e.Next = Math.Max(e.Next, want);
                if (frame - e.WantAt > Settle) (e.Want, e.WantAt, e.Next) = (e.Next, frame, 0);
            }
        }
        Volatile.Write(ref _frame, frame);
        _look.Set();
    }

    /// <summary>Points the materials at what has arrived. True when something changed.</summary>
    public bool Frame(CommandBuffer c, ulong frame, ulong finished)
    {
        if (_failed != null) throw new InvalidOperationException("Loading pictures stopped: " + _failed.Message, _failed);
        Volatile.Write(ref _done, finished);
        ulong time = 0; bool any = false;
        while (_changes.TryDequeue(out var n))
        {
            var e = n.Of;
            if (n.To != e.Small) _write(n.To.Slot, n.To.View);
            uint slot = n.To.Slot;
            foreach (ulong at in e.Places) _vk.CmdUpdateBuffer(c, _materials.Buffer, at, 4, &slot);
            if (e.Now != e.Small) _gone.Enqueue((frame, e.Now));
            e.Now = n.To;
            Volatile.Write(ref e.Busy, false);
            time = Math.Max(time, n.Time);
            any = true;
            Switched++;
        }
        if (time > _waited)
        {
            // signalled already; waiting for it is what makes the copies visible to this queue
            _waited = time;
            var clock = _clock; var stage = PipelineStageFlags.AllCommandsBit;
            var value = new TimelineSemaphoreSubmitInfo { SType = StructureType.TimelineSemaphoreSubmitInfo, WaitSemaphoreValueCount = 1, PWaitSemaphoreValues = &time };
            _g.Submit(new SubmitInfo { SType = StructureType.SubmitInfo, PNext = &value, WaitSemaphoreCount = 1, PWaitSemaphores = &clock, PWaitDstStageMask = &stage }, default);
        }
        return any;
    }

    /// <summary>Whether all pictures have the size the last frames asked for. Asked between frames, after <see cref="Unsettle"/>.</summary>
    public bool Settled => _failed != null || Volatile.Read(ref _idle) > 3 && _changes.IsEmpty && Volatile.Read(ref _frame) >= _from;
    ulong _from;
    /// <param name="from">The first frame that counts.</param>
    public void Unsettle(ulong from) { _from = from; Volatile.Write(ref _idle, 0); }

    // ---- the thread's side

    void Work()
    {
        try
        {
            while (!_stop)
            {
                while (_gone.TryPeek(out var g) && g.frame < Volatile.Read(ref _done)) { _gone.TryDequeue(out g); Drop(g.old); _under--; }
                if (Round()) { Volatile.Write(ref _idle, 0); continue; }
                bool more = !Hurry && Early();        // nobody waits for these, and they would keep a loading screen waiting
                if (Volatile.Read(ref _frame) >= _from) Volatile.Write(ref _idle, _idle + 1);
                if (!more) _look.WaitOne(20);
            }
        }
        catch (Exception e) { _failed = e; Log.Fail("Loading pictures: " + e); }
    }

    /// <summary>The one picture that needs it most. False when there was nothing to do.</summary>
    bool Round()
    {
        ulong now = Volatile.Read(ref _frame);
        bool Looked(Entry e) => e.Want > 0 && now - Math.Min(e.SeenAt, now) <= Forget;
        // all that is looked at has to fit, with a tenth left for changing one picture for another
        int coarser = 0;
        for (; coarser < 8; coarser++)
        {
            long sum = 0;
            foreach (var e in _all) if (Looked(e)) { int top = e.Best(coarser); if (top < e.Note.TailFrom) sum += Round64(e.Bytes(top)); }
            if (sum <= _budget * 9 / 10) break;
        }
        Coarser = coarser;
        Entry? next = null; int most = 0;
        foreach (var e in _all)
        {
            if (Volatile.Read(ref e.Busy) || !Looked(e)) continue;
            int gap = e.Now.Top - e.Best(coarser);
            if (gap > most) (next, most) = (e, gap);
        }
        if (next != null)
        {
            if (!_slots.IsEmpty)
            {
                long need = Round64(next.Bytes(next.Best(coarser)));
                if (_held + need <= _budget && Bring(next, next.Best(coarser)) is { } made) { _slots.TryDequeue(out made.Slot); Hand(next, made); return true; }
            }
            return Clear(now, coarser);
        }
        return _held > _budget * 9 / 10 && Clear(now, coarser);
    }

    /// <summary>With nothing else to do: a picture nobody has asked for yet. False when all are there, or when they would take more than half the room.</summary>
    bool Early()
    {
        if (_early >= _all.Length) return false;
        var e = _all[_early]; int top = e.Early;
        if (Volatile.Read(ref e.Busy)) return false;
        if (e.Now.Top <= top) { _early++; return true; }
        if (_slots.Count < 64 || _held + Round64(e.Bytes(top)) > _budget / 2) { _early = _all.Length; return false; }
        if (Bring(e, top) is not { } made) return false;
        _slots.TryDequeue(out made.Slot); Hand(e, made); _early++;
        return true;
    }
    int _early; long _beside; ulong _besideOf;       // how far the pictures ahead of need have come; the bytes sent beside which frame

    static long Round64(long n) => (n + Page - 1) / Page * Page;

    /// <summary>Makes room: first what nobody looks at, then what is finer than it has to be. True when something is on its way out.</summary>
    bool Clear(ulong now, int coarser)
    {
        Entry? worst = null;
        foreach (var e in _all)
            if (!Volatile.Read(ref e.Busy) && e.Now != e.Small && now - Math.Min(e.SeenAt, now) > Forget && (worst == null || e.SeenAt < worst.SeenAt)) worst = e;
        if (worst != null) { Hand(worst, worst.Small); return true; }
        foreach (var e in _all)
            if (!Volatile.Read(ref e.Busy) && e.Now.Top < e.Best(coarser) && (worst == null || e.Bytes(e.Now.Top) > worst.Bytes(worst.Now.Top))) worst = e;
        if (worst == null) return false;
        int top = worst.Best(coarser);
        if (top == worst.Note.TailFrom) { Hand(worst, worst.Small); return true; }
        if (_slots.IsEmpty || Bring(worst, top) is not { } less) { Hand(worst, worst.Small); return true; }
        _slots.TryDequeue(out less.Slot);
        Hand(worst, less);
        return true;
    }

    void Hand(Entry e, Copy to)
    {
        Await(_time);       // this thread has nothing better to do, and the frame never has to ask
        Volatile.Write(ref e.Busy, true);
        _changes.Enqueue(new() { Of = e, To = to, Time = _time });
        if (e.Now != e.Small) _under++;
    }

    /// <summary>Makes a picture with all sizes from <paramref name="top"/> down and starts filling it.</summary>
    Copy? Bring(Entry e, int top)
    {
        var n = e.Note;
        uint w = (uint)Math.Max(n.Width >> top, 1), h = (uint)Math.Max(n.Height >> top, 1), levels = (uint)(n.Levels - top);
        var format = n.Format == "bc5" ? Format.BC5UnormBlock : e.Colour ? Format.BC7SrgbBlock : Format.BC7UnormBlock;
        var info = new ImageCreateInfo
        {
            SType = StructureType.ImageCreateInfo, ImageType = ImageType.Type2D, Format = format, Extent = new(w, h, 1), MipLevels = levels, ArrayLayers = 1,
            Samples = SampleCountFlags.Count1Bit, Tiling = ImageTiling.Optimal, Usage = ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit, InitialLayout = ImageLayout.Undefined,
        };
        var both = stackalloc uint[] { _g.Family, _g.CopyFamily };
        if (_g.Family != _g.CopyFamily) { info.SharingMode = SharingMode.Concurrent; info.QueueFamilyIndexCount = 2; info.PQueueFamilyIndices = both; }
        Gpu.Check(_vk.CreateImage(_g.Device, &info, null, out var image));
        _vk.GetImageMemoryRequirements(_g.Device, image, out var need);
        var made = new Copy { Image = image, Top = top };
        // the small ones stay for good and lie closer together
        Place(made, need, top == n.TailFrom);
        var look = new ImageViewCreateInfo { SType = StructureType.ImageViewCreateInfo, Image = image, ViewType = ImageViewType.Type2D, Format = format, SubresourceRange = new(ImageAspectFlags.ColorBit, 0, levels, 0, 1) };
        Gpu.Check(_vk.CreateImageView(_g.Device, &look, null, out made.View));

        Await(_time);       // the last copy out of the staging room
        ulong at = 0;
        using (var pack = Pack.Open(e.File, out string? why) ?? throw new InvalidDataException($"{e.File}: {why}"))
        {
            for (int l = top; l < n.TailFrom; l++) { int size = (int)Size(n, l); pack.Read($"m{l}", new Span<byte>((byte*)_staging.Mapped + at, size)); at += (ulong)size; }
            int tail = pack.Sections["tail"].Length;
            pack.Read("tail", new Span<byte>((byte*)_staging.Mapped + at, tail)); at += (ulong)tail;
        }
        Read += (long)at;
        var parts = new List<BufferImageCopy>(); long filled = 0;
        void Send(bool first)
        {
            var begin = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo, Flags = CommandBufferUsageFlags.OneTimeSubmitBit };
            Gpu.Check(_vk.BeginCommandBuffer(_commands, &begin));
            if (first)
            {
                var ready = new ImageMemoryBarrier2
                {
                    SType = StructureType.ImageMemoryBarrier2, SrcStageMask = PipelineStageFlags2.None, DstStageMask = PipelineStageFlags2.AllCommandsBit, DstAccessMask = AccessFlags2.TransferWriteBit,
                    OldLayout = ImageLayout.Undefined, NewLayout = ImageLayout.General, Image = image, SubresourceRange = new(ImageAspectFlags.ColorBit, 0, levels, 0, 1),
                };
                var turn = new DependencyInfo { SType = StructureType.DependencyInfo, ImageMemoryBarrierCount = 1, PImageMemoryBarriers = &ready };
                _vk.CmdPipelineBarrier2(_commands, &turn);
            }
            fixed (BufferImageCopy* all = CollectionsMarshal.AsSpan(parts)) _vk.CmdCopyBufferToImage(_commands, _staging.Buffer, image, ImageLayout.General, (uint)parts.Count, all);
            Gpu.Check(_vk.EndCommandBuffer(_commands));
            var clock = _clock; ulong time = ++_time; var commands = _commands;
            var value = new TimelineSemaphoreSubmitInfo { SType = StructureType.TimelineSemaphoreSubmitInfo, SignalSemaphoreValueCount = 1, PSignalSemaphoreValues = &time };
            _g.SubmitCopy(new SubmitInfo { SType = StructureType.SubmitInfo, PNext = &value, CommandBufferCount = 1, PCommandBuffers = &commands, SignalSemaphoreCount = 1, PSignalSemaphores = &clock });
            if (Volatile.Read(ref _frame) is var now && now != _besideOf) (_beside, _besideOf) = (0, now);
            parts.Clear(); _beside += filled; filled = 0;
        }
        bool sent = false; at = 0;
        // whole rows of blocks, small enough to go beside a frame
        for (int l = top; l < n.Levels; l++)
        {
            uint wide = (uint)Math.Max(n.Width >> l, 1), high = (uint)Math.Max(n.Height >> l, 1), rows = (high + 3) / 4; long row = (wide + 3) / 4 * 16;
            for (uint from = 0; from < rows;)
            {
                uint some = (uint)Math.Clamp((Piece - filled) / row, 1, rows - from);
                parts.Add(new() { BufferOffset = at + (ulong)(from * row), ImageSubresource = new(ImageAspectFlags.ColorBit, (uint)(l - top), 0, 1), ImageOffset = new(0, (int)from * 4, 0), ImageExtent = new(wide, Math.Min(some * 4, high - from * 4), 1) });
                from += some; filled += some * row;
                if (filled < Piece || l == n.Levels - 1 && from == rows) continue;
                Send(!sent); sent = true; Await(_time); NextFrame();
            }
            at += (ulong)Size(n, l);
        }
        Send(!sent);
        NextFrame();
        return made;
    }

    /// <summary>Memory comes in a few large blocks: a card allows only some thousand pieces, and asking for one takes long.</summary>
    void Place(Copy p, MemoryRequirements need, bool stays)
    {
        uint page = stays ? 4096u : Page;
        if (need.Alignment > page) throw new InvalidOperationException($"Pictures need places at multiples of {need.Alignment}");
        p.Pages = (uint)((need.Size + page - 1) / page);
        for (int i = 0; i < _blocks.Count; i++)
        {
            var b = _blocks[i];
            if (b.kind != (need.MemoryTypeBits << 1 | (stays ? 1u : 0)) || (p.At = b.room.Take(p.Pages)) == Room.Full) continue;
            p.Pool = i;
            break;
        }
        if (p.Pool < 0)
        {
            var room = new Room(Math.Max(Block / page, p.Pages));
            var memory = _g.Allocate(new MemoryRequirements { Size = (ulong)room.Size * page, Alignment = page, MemoryTypeBits = need.MemoryTypeBits }, MemoryPropertyFlags.DeviceLocalBit, false, Gpu.Pictured);
            _blocks.Add((memory, need.MemoryTypeBits << 1 | (stays ? 1u : 0), room));
            (p.Pool, p.At) = (_blocks.Count - 1, room.Take(p.Pages));
        }
        Gpu.Check(_vk.BindImageMemory(_g.Device, p.Image, _blocks[p.Pool].memory, (ulong)p.At * page));
        if (!stays) Interlocked.Add(ref _held, (long)p.Pages * Page);
    }

    void Drop(Copy p)
    {
        _vk.DestroyImageView(_g.Device, p.View, null);
        _vk.DestroyImage(_g.Device, p.Image, null);
        _blocks[p.Pool].room.Give(p.At, p.Pages);
        Interlocked.Add(ref _held, -(long)p.Pages * Page);
        _slots.Enqueue(p.Slot);
    }

    /// <summary>Lets a frame go by once enough has gone beside this one, unless somebody waits behind a loading screen or no frames are drawn.</summary>
    void NextFrame()
    {
        if (_thread == null || Hurry) return;
        ulong now = _besideOf;
        if (_beside < Piece) return;
        for (long since = System.Diagnostics.Stopwatch.GetTimestamp(); !_stop && !Hurry && Volatile.Read(ref _frame) == now && System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds < 50;) _look.WaitOne(5);
    }

    void Await(ulong time)
    {
        if (time == 0) return;
        var clock = _clock;
        var wait = new SemaphoreWaitInfo { SType = StructureType.SemaphoreWaitInfo, SemaphoreCount = 1, PSemaphores = &clock, PValues = &time };
        Gpu.Check(_vk.WaitSemaphores(_g.Device, &wait, 240_000_000_000));        // as long as a frame may take, as in Stream
    }

    public void Dispose()
    {
        _stop = true;
        _look.Set();
        if (_thread.IsAlive) _thread.Join();
    }
}
