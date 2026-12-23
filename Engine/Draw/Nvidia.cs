using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Core.Contexts;
using Silk.NET.Vulkan;

namespace Sapien.Engine;

/// <summary>
/// NVIDIA's own helpers, both off unless asked for: DLSS puts the finished picture together in place of steady.comp, and frame generation shows made-up frames between
/// the drawn ones. They come as files from NVIDIA (Streamline, one release's folder bin/x64), which lie in a folder `nvidia` beside the game; without them, or on another
/// card, the game goes on with its own way and <see cref="Why"/> tells what was missing.
/// Streamline stands in front of Vulkan: it is loaded in its place, so that it can ask the card for what it needs and show frames of its own.
/// The shapes below follow Streamline's headers (sl_*.h, version 2.14.16); tools/nvidia checks them against those headers and plays the calls through without such a card.
/// </summary>
static unsafe class Nvidia
{
    /// <summary>What is in use: the picture put together by DLSS; made-up frames between the drawn ones.</summary>
    public static bool Dlss, Frames;
    /// <summary>Whether the files are loaded and stand in front of Vulkan.</summary>
    public static bool Loaded => _lib != 0;
    /// <summary>What kept something that was asked for from being used.</summary>
    public static string? Why;

    const ulong Version = 2ul << 48 | 14ul << 32 | 16ul << 16 | 0xfedc;
    const uint DlssId = 0, ReflexId = 3, MarksId = 4, FramesId = 1000;
    const uint Depth = 0, Motion = 1, NoInterface = 2, ColourIn = 3, ColourOut = 4, Exposure = 13;
    const int Now = 0, UntilShown = 1;

    /// <summary>What every shape begins with.</summary>
    [StructLayout(LayoutKind.Sequential)] struct Head(string id, uint version) { public nint Next; public Guid Kind = new(id); public nuint Version = version; }
    [StructLayout(LayoutKind.Sequential)]
    struct Wishes()
    {
        public Head Head = new("1ca10965-bf8e-432b-8da1-6716d879fb14", 1);
        public byte Console; public uint Log = 1; public nint* Folders; public uint FolderCount; public nint Logs, Allocate, Release, Said; public ulong Flags; public uint* Features; public uint FeatureCount, App, Engine; public nint EngineVersion, Project; public uint Api = 2;
    }
    [StructLayout(LayoutKind.Sequential)] struct Adapter() { public Head Head = new("0677315f-a746-4492-9f42-cb6142c9c3d4", 1); public nint Luid; public uint LuidSize; public nint Card; }
    [StructLayout(LayoutKind.Sequential)] struct Port() { public Head Head = new("171b6435-9b3c-4fc8-9994-fbe52569aaa4", 1); public uint Value; }
    [StructLayout(LayoutKind.Sequential)]
    struct Sheet()
    {
        public Head Head = new("3a9d70cf-2418-4b72-8391-13f8721c7261", 1);
        public byte Kind; public ulong Native, Memory, View; public uint State, Width, Height, Format, Levels = 1, Layers = 1; public ulong Address; public uint Flags, Usage; public ushort Inside, Rest;
    }
    [StructLayout(LayoutKind.Sequential)] struct Tag() { public Head Head = new("4c6a5aad-b445-496c-87ff-1af3845be653", 1); public Sheet* Of; public uint Kind; public int Lives; public uint Top, Left, Width, Height; }
    [StructLayout(LayoutKind.Sequential)]
    struct Constants()
    {
        public Head Head = new("dcd35ad7-4e4a-4bad-a90c-e0c49eb23afe", 2);
        public Matrix4x4 ToClip, FromClip, ToLens = Matrix4x4.Identity, ToBefore, FromBefore;
        public Vector2 Shift, MotionScale, Pinhole; public Vector3 At, Up, Right, Ahead; public float Near, Far, Fov, Aspect, NoMotion = float.MaxValue;
        public byte DepthInverted = 1, CameraMotion = 1, Motion3D, Reset, Flat, Widened, Shifted; public float Apart = 40;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct DlssOptions()
    {
        public Head Head = new("6ac826e4-4c61-4101-a92d-638d421057b8", 3);
        public uint Mode, Width, Height; public float Sharpness, Before = 1, Scale = 1; public byte Bright = 1, TurnX, TurnY; public uint Whole, Quality, Balanced, Performance, Ultra, UltraQuality; public byte OwnExposure, Alpha;
    }
    [StructLayout(LayoutKind.Sequential)] struct DlssSizes() { public Head Head = new("ef1d0957-fd58-4df7-b504-8b69d8aa6b76", 1); public uint Width, Height; public float Sharpness; public uint LeastWidth, LeastHeight, MostWidth, MostHeight; }
    [StructLayout(LayoutKind.Sequential)]
    struct FrameOptions()
    {
        public Head Head = new("fac5f1cb-2dfd-4f36-a1e6-3a9e865256c5", 5);
        public uint Mode, Between = 1, Flags, SmallWidth, SmallHeight, Shown, MotionWidth, MotionHeight, Width, Height, Format, MotionFormat, DepthFormat, PlainFormat, InterfaceFormat; public nint Failed; public byte Rest = 2; public uint Beside; public byte Recompose; public float Target;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct FrameState()
    {
        public Head Head = new("cc8ac8e1-a179-44f5-97fa-e74112f9bc61", 4);
        public ulong Memory; public uint Status, Least, Shown, Most; public byte Rest, Sync; public nint Fence; public ulong FenceAt; public byte Changing;
    }
    [StructLayout(LayoutKind.Sequential)] struct ReflexOptions() { public Head Head = new("f03af81a-6d0b-4902-a651-c4965e215434", 1); public uint Mode, Limit; public byte Marks; public ushort Key; public uint Thread; }

    static nint _lib, _name, _version, _project, _folder, _token; static readonly Port* s_port = Made(new Port());
    static readonly List<string> s_said = [];
    static T* Made<T>(T of) where T : unmanaged { var p = (T*)NativeMemory.AlignedAlloc((nuint)sizeof(T), 16); *p = of; return p; }

    static nint Way(string name) => NativeLibrary.GetExport(_lib, name);
    static delegate* unmanaged<nint*, uint*, int> _newToken;
    static delegate* unmanaged<Constants*, nint, Port*, int> _constants;
    static delegate* unmanaged<nint, Port*, Tag*, uint, nint, int> _tag;
    static delegate* unmanaged<uint, nint, nint*, uint, nint, int> _run;
    static delegate* unmanaged<Port*, DlssOptions*, int> _dlssOptions;
    static delegate* unmanaged<Port*, FrameOptions*, int> _frameOptions;
    static delegate* unmanaged<Port*, FrameState*, FrameOptions*, int> _frameState;
    static delegate* unmanaged<nint, int> _sleep;
    static delegate* unmanaged<uint, nint, int> _mark;

    /// <summary>Before anything else of Vulkan or a window is made. "dlss", "frames" or both with a comma.</summary>
    public static void Ask(string? what)
    {
        if (string.IsNullOrEmpty(what) || Loaded) return;
        var words = what.Split(','); (Dlss, Frames) = (words.Contains("dlss"), words.Contains("frames"));
        if (words.FirstOrDefault(w => w is not ("dlss" or "frames")) is { } odd) throw new ArgumentException("-nvidia takes dlss, frames, or dlss,frames, not " + odd);
        string folder = Path.Combine(AppContext.BaseDirectory, "nvidia"), file = Path.Combine(folder, OperatingSystem.IsWindows() ? "sl.interposer.dll" : "libsl.interposer.so");
        if (!File.Exists(file)) { None("NVIDIA's files are not in " + folder); return; }
        if (!NativeLibrary.TryLoad(file, out _lib)) { _lib = 0; None("NVIDIA's files could not be loaded"); return; }
        _folder = OperatingSystem.IsWindows() ? Marshal.StringToHGlobalUni(folder) : 0; (_name, _version, _project) = (Marshal.StringToHGlobalAnsi(file), Marshal.StringToHGlobalAnsi("1.0"), Marshal.StringToHGlobalAnsi("3c1f3c0e-6f0b-4f0e-9d3a-7a52c1b6d2e4"));
        nint at = _folder; uint* features = stackalloc uint[] { ReflexId, MarksId, DlssId, FramesId };
        // Streamline's own state keeping off, frames told apart by their token. Nothing is fetched from the net: what was tried is what runs
        var wishes = new Wishes { Folders = _folder == 0 ? null : &at, FolderCount = _folder == 0 ? 0u : 1, Said = (nint)(delegate* unmanaged<uint, nint, void>)&Said, Flags = 1 | 1 << 7, Features = features, FeatureCount = Frames ? 4u : 3, EngineVersion = _version, Project = _project };
        int got = ((delegate* unmanaged<Wishes*, ulong, int>)Way("slInit"))(&wishes, Version);
        if (got != 0) { None($"NVIDIA's files would not start ({got}): {Last}"); NativeLibrary.Free(_lib); _lib = 0; }
    }

    static void None(string why) { Why = why; (Dlss, Frames) = (false, false); Console.WriteLine("Without NVIDIA's helpers: " + why); }
    static string Last { get { lock (s_said) return s_said.Count > 0 ? s_said[^1] : "nothing said"; } }
    [UnmanagedCallersOnly] static void Said(uint kind, nint text) { if (kind > 0 && Marshal.PtrToStringAnsi(text)?.Trim() is { } said) lock (s_said) if (s_said.Count < 40) { s_said.Add(said); Console.WriteLine("NVIDIA: " + said); } }

    /// <summary>The file SDL should make its window's surface through, or none for the usual one.</summary>
    public static byte* Name => Loaded ? (byte*)_name : null;

    /// <summary>Vulkan: the usual one, or NVIDIA's files in front of it.</summary>
    public static Vk Api()
    {
        if (!Loaded) return Vk.GetApi();
        // as Silk's own GetApi does it, with another file
        var ways = new INativeContext[2]; var api = new Vk(new MultiNativeContext(ways));
        ways[0] = new LamdaNativeContext(name => NativeLibrary.TryGetExport(_lib, name, out nint at) ? at : 0);
        ways[1] = new LamdaNativeContext(name =>
        {
            if (name.EndsWith("ProcAddr")) return 0;
            nint at = api.GetInstanceProcAddr(api.CurrentInstance.GetValueOrDefault(), name);
            if (at == 0) at = api.GetInstanceProcAddr(default, name);       // the few that belong to no instance
            return at != 0 ? at : api.GetDeviceProcAddr(api.CurrentDevice.GetValueOrDefault(), name);
        });
        return api;
    }

    /// <summary>Once the card is chosen and opened: looks whether it can do what was asked for.</summary>
    public static void Open(PhysicalDevice card)
    {
        if (!Loaded) return;
        bool Can(uint feature) { var a = new Adapter { Card = card.Handle }; int got = ((delegate* unmanaged<uint, Adapter*, int>)Way("slIsFeatureSupported"))(feature, &a); if (got != 0) { Why = $"this card, its driver or Windows does not take it ({got})"; Console.WriteLine($"NVIDIA {(feature == DlssId ? "DLSS" : "frame generation")}: {Why}"); } return got == 0; }
        Dlss = Dlss && Can(DlssId); Frames = Frames && Can(ReflexId) && Can(FramesId);
        if (!Dlss && !Frames) return;
        _newToken = (delegate* unmanaged<nint*, uint*, int>)Way("slGetNewFrameToken"); _constants = (delegate* unmanaged<Constants*, nint, Port*, int>)Way("slSetConstants");
        _tag = (delegate* unmanaged<nint, Port*, Tag*, uint, nint, int>)Way("slSetTagForFrame"); _run = (delegate* unmanaged<uint, nint, nint*, uint, nint, int>)Way("slEvaluateFeature");
        if (Dlss) { _dlssOptions = (delegate* unmanaged<Port*, DlssOptions*, int>)Of(DlssId, "slDLSSSetOptions"); Sizes(); }
        if (Frames)
        {
            _frameOptions = (delegate* unmanaged<Port*, FrameOptions*, int>)Of(FramesId, "slDLSSGSetOptions"); _frameState = (delegate* unmanaged<Port*, FrameState*, FrameOptions*, int>)Of(FramesId, "slDLSSGGetState");
            _sleep = (delegate* unmanaged<nint, int>)Of(ReflexId, "slReflexSleep"); _mark = (delegate* unmanaged<uint, nint, int>)Of(MarksId, "slPCLSetMarker");
            // made-up frames need Reflex, which keeps the way from the input to the screen short
            var low = new ReflexOptions { Mode = 1 }; Check("Reflex", ((delegate* unmanaged<ReflexOptions*, int>)Of(ReflexId, "slReflexSetOptions"))(&low));
        }
        Console.WriteLine($"NVIDIA: {(Dlss ? $"DLSS from {Renderer.DrawnWidth} by {Renderer.DrawnHeight}" : "")}{(Dlss && Frames ? ", " : "")}{(Frames ? "one made-up frame after each drawn one" : "")}");
    }

    static nint Of(uint feature, string name) { nint at; byte* n = (byte*)Marshal.StringToHGlobalAnsi(name); int got = ((delegate* unmanaged<uint, byte*, nint*, int>)Way("slGetFeatureFunction"))(feature, n, &at); Marshal.FreeHGlobal((nint)n); return got == 0 && at != 0 ? at : throw new InvalidOperationException($"NVIDIA's files have no {name} ({got})"); }
    static void Check(string what, int got) { if (got != 0) throw new InvalidOperationException($"NVIDIA {what}: {got}, {Last}"); }

    // the settings that go with how much is drawn: all of it (only its smoothing, "DLAA"), two thirds of the width, 58 %, half
    static uint Mode => Renderer.Drawn switch { > 0.95f => 6, > 0.62f => 3, > 0.54f => 2, _ => 1 };
    static DlssOptions Options => new() { Mode = Mode, Width = Renderer.Width, Height = Renderer.Height };
    static void Sizes()
    {
        var o = Options; var s = new DlssSizes(); Check("DLSS sizes", ((delegate* unmanaged<DlssOptions*, DlssSizes*, int>)Of(DlssId, "slDLSSGetOptimalSettings"))(&o, &s));
        uint w = Renderer.DrawnWidth, h = Renderer.DrawnHeight;
        if (w != s.Width && (w < s.LeastWidth || w > s.MostWidth) || h != s.Height && (h < s.LeastHeight || h > s.MostHeight)) { Dlss = false; Why = $"DLSS wants {s.Width} by {s.Height} drawn, not {w} by {h}"; Console.WriteLine("NVIDIA: " + Why); }
    }

    /// <summary>A new frame begins. With made-up frames it waits here until the card is nearly free, so read the keys after it.</summary>
    public static void Begin()
    {
        if (!Dlss && !Frames) return;
        nint token; Check("frame", _newToken(&token, null)); _token = token;
        if (Frames) { _sleep(_token); Mark(0); }
    }
    /// <summary>The game has reckoned its frame, and the picture begins; in runs without a window it is also where the frame begins.</summary>
    public static void Sending() { if (_token == 0) Begin(); Mark(1); Mark(2); }
    /// <summary>Moments of a frame: 0 and 1 the game's own reckoning, 2 and 3 sending the work, 4 and 5 showing it.</summary>
    public static void Mark(uint what) { if (Frames && _token != 0) _mark(what, _token); }

    static Sheet Take(in Picture p, Format format, ImageUsageFlags use) => new() { Native = p.Image.Handle, View = p.View.Handle, State = (uint)ImageLayout.General, Width = p.Width, Height = p.Height, Format = (uint)format, Usage = (uint)use };
    static Tag As(Sheet* s, uint kind, int lives) => new() { Of = s, Kind = kind, Lives = lives, Width = s->Width, Height = s->Height };

    /// <summary>Says how the camera stands, and where depth and motion of this frame are. Once a frame, before anything below.</summary>
    /// <param name="shift">How far the camera was moved aside for smooth edges, in the clip's units (Fine.Shift).</param>
    /// <param name="motion">In xy how far each place moved since the frame before, as a part of the picture.</param>
    public static void Tell(CommandBuffer c, in Eye now, in Eye before, Vector2 shift, bool fresh, in Picture depth, in Picture motion)
    {
        // rows are read as v * M, the clip's y points up as NVIDIA has it, and depth is 1 at the near plane and 0 infinitely far away
        static Matrix4x4 Clip(in Eye e) => new(e.Fx, 0, 0, 0, 0, e.Fy, 0, 0, 0, 0, 0, 1, 0, 0, e.Near, 0);
        static Matrix4x4 Back(in Eye e) => new(1 / e.Fx, 0, 0, 0, 0, 1 / e.Fy, 0, 0, 0, 0, 0, 1 / e.Near, 0, 0, 1, 0);
        // places are reckoned from the eye now, so that nothing is lost far from the middle of the world
        static Matrix4x4 Seen(in Eye e, Vector3 from) => new(e.Right.X, e.Right.Y, e.Right.Z, 0, e.Up.X, e.Up.Y, e.Up.Z, 0, e.Ahead.X, e.Ahead.Y, e.Ahead.Z, 0, e.At.X - from.X, e.At.Y - from.Y, e.At.Z - from.Z, 1);
        Matrix4x4.Invert(Seen(before, now.At), out var into); Matrix4x4.Invert(Seen(now, now.At), out var here);
        var k = new Constants
        {
            ToClip = Clip(now), FromClip = Back(now), ToBefore = Back(now) * Seen(now, now.At) * into * Clip(before), FromBefore = Back(before) * Seen(before, now.At) * here * Clip(now),
            // ours says where a pixel came from by taking the motion away; theirs adds it
            Shift = shift * 0.5f * new Vector2(Renderer.DrawnWidth, Renderer.DrawnHeight), MotionScale = new(-1, -1),
            At = now.At, Up = now.Up, Right = now.Right, Ahead = now.Ahead, Near = now.Near, Far = 100000, Fov = 2 * MathF.Atan(1 / now.Fy), Aspect = (float)Renderer.Width / Renderer.Height, Reset = fresh ? (byte)1 : (byte)0,
        };
        Check("camera", _constants(&k, _token, s_port));
        _told = true;
        var (d, m) = (Take(depth, Format.D32Sfloat, ImageUsageFlags.DepthStencilAttachmentBit | ImageUsageFlags.SampledBit), Take(motion, Format.R32G32B32A32Sfloat, Sheets));
        var tags = stackalloc Tag[] { As(&d, Depth, UntilShown), As(&m, Motion, UntilShown) };
        Check("depth and motion", _tag(_token, s_port, tags, 2, c.Handle));
    }
    const ImageUsageFlags Sheets = ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit | ImageUsageFlags.TransferSrcBit | ImageUsageFlags.TransferDstBit;

    /// <summary>The finished picture from the drawn one. What was bound before is not any more.</summary>
    public static void Smooth(CommandBuffer c, in Picture from, ImageUsageFlags fromUse, in Picture to, in Picture exposure)
    {
        var o = Options; Check("DLSS settings", _dlssOptions(s_port, &o));
        var (a, b, e) = (Take(from, Format.R16G16B16A16Sfloat, fromUse), Take(to, Format.R16G16B16A16Sfloat, Sheets), Take(exposure, Format.R32Sfloat, Sheets));
        var tags = stackalloc Tag[] { As(&a, ColourIn, Now), As(&b, ColourOut, Now), As(&e, Exposure, Now) };
        Check("DLSS pictures", _tag(_token, s_port, tags, 3, c.Handle));
        nint port = (nint)s_port; Check("DLSS", _run(DlssId, _token, &port, 1, c.Handle));
    }

    /// <summary>The picture as it was before the interface went over it, for the made-up frames.</summary>
    public static void Plain(CommandBuffer c, in Picture picture, ImageUsageFlags use)
    {
        var p = Take(picture, Format.R8G8B8A8Unorm, use); var tag = As(&p, NoInterface, UntilShown); Check("picture without the interface", _tag(_token, s_port, &tag, 1, c.Handle));
    }

    static (uint Width, uint Height, Format Format, uint Pictures) _window; static bool _told, _between;
    /// <summary>The window's pictures were made, or (none) are about to be made anew.</summary>
    public static void Window(uint width, uint height, Format format, uint pictures) { _window = (width, height, format, pictures); if (_between) Between(false); }

    /// <summary>Just before a frame goes to the window: a made-up one may follow it only when this one told of its depth and motion, and picture and window are of one size.</summary>
    public static void Showing()
    {
        if (Frames && _between != (_told && (_window.Width, _window.Height) == (Renderer.Width, Renderer.Height))) Between(!_between);
        Mark(4);
    }

    static void Between(bool on)
    {
        _between = on;
        var o = new FrameOptions { Mode = on ? 1u : 0, Shown = _window.Pictures, MotionWidth = Renderer.DrawnWidth, MotionHeight = Renderer.DrawnHeight, Width = _window.Width, Height = _window.Height, Format = (uint)_window.Format, MotionFormat = (uint)Format.R32G32B32A32Sfloat, DepthFormat = (uint)Format.D32Sfloat, PlainFormat = (uint)Format.R8G8B8A8Unorm };
        Check("made-up frames", _frameOptions(s_port, &o));
    }

    /// <summary>How many frames went to the screen since the last call, made-up ones among them; and what stands in the way, 0 for nothing.</summary>
    public static (uint Shown, uint Wrong) Count() { if (!Frames) return default; var s = new FrameState(); Check("made-up frames' count", _frameState(s_port, &s, null)); return (s.Shown, s.Status); }

    /// <summary>The frame has been shown.</summary>
    public static void End() { _token = 0; _told = false; }

    /// <summary>Before the card is let go.</summary>
    public static void Close() { if (!Loaded) return; ((delegate* unmanaged<int>)Way("slShutdown"))(); (Dlss, Frames, _token) = (false, false, 0); }
}
