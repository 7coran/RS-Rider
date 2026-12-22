using Sapien.Combat;

namespace Sapien.Online;

/// <summary>
/// Small letters between the game on the server and a player's game, beside the ticks: chat, invitations, lists. Each arrives once, in order, and
/// whole, however bad the line is. They travel in pieces, told again until they are confirmed, and never in a packet that people's places need.
/// </summary>
static class Letters
{
    /// <summary>Bytes: of a letter; of a piece; waiting to go before the writer is told to stop.</summary>
    public const int Longest = 900, Piece = 180, MostWaiting = 32 << 10;
    /// <summary>Pieces under way at once.</summary>
    public const int Window = 16;
    const int NumberBits = 12, SizeBits = 8;

    public sealed class Out
    {
        readonly Queue<(byte[] letter, int from)> _queue = new();
        readonly (byte[] what, bool last, int sentAt, bool done)[] _open = new (byte[], bool, int, bool)[Window];
        int _first, _next, _waiting;
        /// <summary>The highest number that was sent, and the wait after which a piece is taken for lost.</summary>
        public bool Any => _next != _first || _queue.Count > 0;

        public bool Add(ReadOnlySpan<byte> letter)
        {
            if (letter.Length is 0 or > Longest) throw new ArgumentException($"a letter has 1 to {Longest} bytes");
            if (_waiting + letter.Length > MostWaiting) return false;
            _waiting += letter.Length;
            _queue.Enqueue((letter.ToArray(), 0));
            return true;
        }

        /// <summary>The piece that should go now: its number, or -1.</summary>
        public int Due(int tick, int patience)
        {
            for (int n = _first; n < _next; n++) { ref var p = ref _open[n % Window]; if (!p.done && tick - p.sentAt >= patience) return n; }
            if (_queue.Count == 0 || _next - _first >= Window) return -1;
            var (letter, from) = _queue.Dequeue();
            int size = Math.Min(Piece, letter.Length - from);
            bool last = from + size == letter.Length;
            _open[_next % Window] = (letter[from..(from + size)], last, 0, false);
            _waiting -= size;
            if (!last)
            {
                // the rest of it goes before all others
                int others = _queue.Count;
                _queue.Enqueue((letter, from + size));
                for (int i = 0; i < others; i++) _queue.Enqueue(_queue.Dequeue());
            }
            return _next++;
        }

        public void Write(ref BitWriter w, int number, int tick)
        {
            ref var p = ref _open[number % Window];
            p.sentAt = tick;
            w.U((uint)number & (1 << NumberBits) - 1, NumberBits);
            w.B(p.last);
            w.U((uint)p.what.Length, SizeBits);
            foreach (byte b in p.what) w.U(b, 8);
        }

        public void Confirm(int number)
        {
            if (number < _first || number >= _next) return;
            _open[number % Window].done = true;
            while (_first < _next && _open[_first % Window].done) _open[_first++ % Window] = default;
        }

        /// <summary>What the other side says it has: all below a number, and some above it.</summary>
        public void Confirm(uint below, uint more)
        {
            int all = _first + Ahead(below, _first);
            if (all > _next || all < _first) return;
            while (_first < all) Confirm(_first);
            for (int i = 0; i < Window - 1; i++) if ((more >> i & 1) != 0) Confirm(all + 1 + i);
        }

        public void Write(Bale to)
        {
            to.Put(_first); to.Put(_next);
            for (int n = _first; n < _next; n++) { ref var p = ref _open[n % Window]; to.Put(p.done); to.Put(p.last); to.Put(p.what); }
            to.Put(_queue.Count);
            foreach (var (letter, from) in _queue) to.Put(letter.AsSpan(from));
        }
        public void Read(Bale from)
        {
            (_first, _next, _waiting) = (from.Get<int>(), from.Get<int>(), 0);
            if (_next - _first is < 0 or > Window) throw new InvalidDataException("letters");
            for (int n = _first; n < _next; n++) { bool done = from.Get<bool>(), last = from.Get<bool>(); _open[n % Window] = (from.GetBytes(), last, -1000, done); }
            _queue.Clear();
            for (int i = from.Get<int>(); i > 0; i--) { var l = from.GetBytes(); _queue.Enqueue((l, 0)); _waiting += l.Length; }
        }
    }

    public sealed class In
    {
        readonly (byte[]? what, bool last)[] _have = new (byte[]?, bool)[Window];
        int _next;
        readonly List<byte> _letter = [];
        readonly Queue<byte[]> _whole = new();
        /// <summary>Bytes they may still say now. What goes beyond is left unconfirmed, and so comes again later: whoever floods only slows down their own letters.</summary>
        public int Allowed = int.MaxValue;
        /// <summary>Something came lately: say so with the next packets.</summary>
        public int Say;
        public bool Next(out byte[] letter) => _whole.TryDequeue(out letter!);

        /// <param name="number">The piece that was read, for <see cref="Said"/>.</param>
        public void Read(ref BitReader r)
        {
            uint number = r.U(NumberBits);
            bool last = r.B();
            var what = new byte[Math.Min(Piece, (int)r.U(SizeBits))];
            for (int i = 0; i < what.Length; i++) what[i] = (byte)r.U(8);
            if (r.Bad) return;
            int n = _next + Ahead(number, _next);
            Say = 30;
            if (n < _next || n >= _next + Window || _have[n % Window].what != null) return;     // here already
            if (Allowed < what.Length) return;
            Allowed -= what.Length;
            _have[n % Window] = (what, last);
            while (_have[_next % Window] is ({ } p, var ends))
            {
                _have[_next++ % Window] = default;
                _letter.AddRange(p);
                if (ends) _whole.Enqueue([.. _letter]);
                if (ends || _letter.Count > Longest) _letter.Clear();
            }
        }

        public const int SaidBits = NumberBits + Window - 1;
        public void Said(ref BitWriter w)
        {
            w.U((uint)_next & (1 << NumberBits) - 1, NumberBits);
            for (int i = 1; i < Window; i++) w.B(_have[(_next + i) % Window].what != null);
        }
        public static (uint below, uint more) ReadSaid(ref BitReader r)
        {
            uint below = r.U(NumberBits), more = 0;
            for (int i = 0; i < Window - 1; i++) if (r.B()) more |= 1u << i;
            return (below, more);
        }

        public void Write(Bale to)
        {
            to.Put(_next);
            for (int i = 0; i < Window; i++) { var (what, last) = _have[(_next + i) % Window]; to.Put(what != null); if (what != null) { to.Put(last); to.Put(what); } }
            to.Put(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_letter));
            to.Put(_whole.Count);
            foreach (var l in _whole) to.Put(l);
        }
        public void Read(Bale from)
        {
            _next = from.Get<int>();
            for (int i = 0; i < Window; i++) if (from.Get<bool>()) { bool last = from.Get<bool>(); _have[(_next + i) % Window] = (from.GetBytes(), last); }
            _letter.Clear(); _letter.AddRange(from.GetBytes());
            for (int i = from.Get<int>(); i > 0; i--) _whole.Enqueue(from.GetBytes());
        }
    }

    /// <summary>A number of which only the last bits were said: how far it is from one we know.</summary>
    static int Ahead(uint said, int known) => (int)(said - (uint)known << 32 - NumberBits) >> 32 - NumberBits;
}

public sealed partial class Host
{
    /// <summary>A letter from a player, after everybody has moved and before the game's own part of the tick.</summary>
    public Action<Body, byte[]>? Heard;
    /// <summary>Bytes a second that a player may say, and at once after a silence.</summary>
    public int LettersASecond = 3000, LettersAtOnce = 12000;

    /// <summary>A letter of 1 to 900 bytes for this player's game. False when nobody plays them, or so much waits already that it must be a mistake, or a line that is all but dead.</summary>
    public bool Write(Body player, ReadOnlySpan<byte> letter) => GuestOf(player) is { } g && g.ToThem.Add(letter);

    void HearLetters()
    {
        foreach (var g in _guests)
        {
            g.FromThem.Allowed = (int)Math.Min(LettersAtOnce, g.FromThem.Allowed + (long)LettersASecond * (Tick + 1) / Protocol.TicksPerSecond - (long)LettersASecond * Tick / Protocol.TicksPerSecond);
            while (g.FromThem.Next(out var letter)) Heard?.Invoke(g.Body, letter);
        }
    }
}

public sealed partial class Link
{
    readonly Letters.Out _toServer = new();
    readonly Letters.In _fromServer = new();

    /// <summary>A letter of 1 to 900 bytes for the game on the server. False when too much waits already: try again later.</summary>
    public bool Write(ReadOnlySpan<byte> letter) => _toServer.Add(letter);
    /// <summary>The next letter from the server, in order.</summary>
    public bool Read(out byte[] letter) => _fromServer.Next(out letter);

    void SayLetter(ref BitWriter w)
    {
        // it is lost when no word of it came in the time a word takes
        int n = _toServer.Any ? _toServer.Due(Tick, Math.Clamp(Tick - _latest + 8, 12, 60)) : -1;
        w.B(n >= 0);
        if (n >= 0) _toServer.Write(ref w, n, Tick);
    }
}
