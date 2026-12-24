using SDL;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using static SDL.SDL3;

namespace Sapien.Engine;

/// <summary>A window through SDL3, and the pictures it shows. Keyboard and mouse are read here too.</summary>
sealed unsafe class Window : IShow, IDisposable
{
    readonly SDL_Window* _window;
    Gpu? _g;
    KhrSurface _surfaces = null!;
    KhrSwapchain _chains = null!;
    SurfaceKHR _surface;
    SwapchainKHR _chain;
    Image[] _images = [];
    Silk.NET.Vulkan.Semaphore[] _shown = [];
    readonly Silk.NET.Vulkan.Semaphore[] _taken = new Silk.NET.Vulkan.Semaphore[4];
    Extent2D _size;
    bool _wait, _full;
    /// <summary>Pictures wait for the screen.</summary>
    public bool Waits { set { if (_wait == value) return; _wait = value; _stale = true; } }
    public bool Full { get => _full; set { if (_full == value) return; _full = value; SDL_SetWindowFullscreen(_window, value); } }

    /// <summary><see cref="Mouse"/>: held, and turning the view.</summary>
    public bool Closed, Mouse = true;
    /// <summary>Esc means something to whoever reads it, and not to the window.</summary>
    public bool OwnEscape;
    public float LookX, LookY;
    public readonly HashSet<SDL_Scancode> Down = [], Pressed = [];
    public bool Fire, FirePressed, FireReleased, Aim, AimPressed, MiddlePressed, Middle;
    /// <summary>Where the free pointer is: 0,0 top left to 1,1 bottom right.</summary>
    public System.Numerics.Vector2 Point = new(0.5f);
    /// <summary>What was typed since the last <see cref="Read"/>, or null, and whether Backspace went down or repeats.</summary>
    public string? Typed; public bool Back;
    bool _free, _writing;
    /// <summary>The pointer is free and seen, for a screen.</summary>
    public bool Free
    {
        get => _free;
        set
        {
            if (_free == value) return;
            _free = value;
            Hold(!value);
            if (!value) return;
            int w, h;
            SDL_GetWindowSize(_window, &w, &h);
            SDL_WarpMouseInWindow(_window, w / 2f, h / 2f);
            Point = new(0.5f);
        }
    }
    /// <summary>Puts the free pointer somewhere, as a controller does.</summary>
    public void Warp(System.Numerics.Vector2 to)
    {
        Point = to;
        int w, h;
        SDL_GetWindowSize(_window, &w, &h);
        SDL_WarpMouseInWindow(_window, to.X * w, to.Y * h);
    }
    /// <summary>Keys make letters.</summary>
    public bool Writing { set { if (_writing == value) return; _writing = value; if (value) SDL_StartTextInput(_window); else SDL_StopTextInput(_window); } }
    /// <summary>Notches of the wheel since the last <see cref="Read"/>, forwards positive.</summary>
    public float Wheel;

    public Window(string title, int width, int height, bool full, bool wait)
    {
        (_wait, _full) = (wait, full);
        if (Nvidia.Frames) _wait = false;       // made-up frames cannot wait for the screen here
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO)) throw new InvalidOperationException("SDL: " + SDL_GetError());
        // the window's surface has to go the same way as the pictures shown in it
        if (Nvidia.Loaded && !SDL_Vulkan_LoadLibrary(Nvidia.Name)) throw new InvalidOperationException("SDL: " + SDL_GetError());
        _window = SDL_CreateWindow(title, width, height, SDL_WindowFlags.SDL_WINDOW_VULKAN | SDL_WindowFlags.SDL_WINDOW_RESIZABLE | (full ? SDL_WindowFlags.SDL_WINDOW_FULLSCREEN : 0));
        // a computer without Vulkan fails here already, before anybody asks for a card
        if (_window == null) throw SDL_GetError() is { } why && (why.Contains("vulkan", StringComparison.OrdinalIgnoreCase) || why.Contains("VK_")) ? Gpu.NoVulkan(why) : new InvalidOperationException("SDL: " + SDL_GetError());
        SDL_SetWindowRelativeMouseMode(_window, true);
    }

    public static (nint names, uint count) Needs() { uint n; byte** names = SDL_Vulkan_GetInstanceExtensions(&n); return ((nint)names, n); }

    public void Attach(Gpu gpu)
    {
        _g = gpu;
        VkSurfaceKHR_T* s;
        if (!SDL_Vulkan_CreateSurface(_window, (VkInstance_T*)gpu.Instance.Handle, null, &s)) throw new InvalidOperationException("SDL: " + SDL_GetError());
        _surface = new((ulong)s);
        if (!gpu.Vk.TryGetInstanceExtension(gpu.Instance, out _surfaces) || !gpu.Vk.TryGetDeviceExtension(gpu.Instance, gpu.Device, out _chains)) throw new InvalidOperationException("This card cannot show pictures in a window");
        _surfaces.GetPhysicalDeviceSurfaceSupport(gpu.Card, gpu.Family, _surface, out var can);
        if (!can) throw new InvalidOperationException("This card cannot show pictures in this window");
        for (int i = 0; i < _taken.Length; i++) _taken[i] = Signal();
        Build();
    }

    Silk.NET.Vulkan.Semaphore Signal()
    {
        var info = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo };
        Gpu.Check(_g!.Vk.CreateSemaphore(_g.Device, &info, null, out var s));
        return s;
    }

    void Build()
    {
        Nvidia.Window(0, 0, default, 0);
        _g!.Idle();
        _surfaces.GetPhysicalDeviceSurfaceCapabilities(_g.Card, _surface, out var can);
        int w, h;
        SDL_GetWindowSizeInPixels(_window, &w, &h);
        _size = can.CurrentExtent.Width != uint.MaxValue ? can.CurrentExtent : new((uint)w, (uint)h);
        if (_size.Width == 0 || _size.Height == 0) return;     // minimised
        uint n = 0;
        _surfaces.GetPhysicalDeviceSurfaceFormats(_g.Card, _surface, &n, null);
        var formats = new SurfaceFormatKHR[n];
        fixed (SurfaceFormatKHR* p = formats) _surfaces.GetPhysicalDeviceSurfaceFormats(_g.Card, _surface, &n, p);
        var format = formats.OrderByDescending(f => f.Format is Format.B8G8R8A8Unorm or Format.R8G8B8A8Unorm).First();
        _surfaces.GetPhysicalDeviceSurfacePresentModes(_g.Card, _surface, &n, null);
        var modes = new PresentModeKHR[n];
        fixed (PresentModeKHR* p = modes) _surfaces.GetPhysicalDeviceSurfacePresentModes(_g.Card, _surface, &n, p);
        var mode = _wait ? PresentModeKHR.FifoKhr : modes.Contains(PresentModeKHR.ImmediateKhr) ? PresentModeKHR.ImmediateKhr : modes.Contains(PresentModeKHR.MailboxKhr) ? PresentModeKHR.MailboxKhr : PresentModeKHR.FifoKhr;
        var old = _chain;
        var info = new SwapchainCreateInfoKHR
        {
            SType = StructureType.SwapchainCreateInfoKhr, Surface = _surface, MinImageCount = Math.Min(can.MinImageCount + 1, can.MaxImageCount == 0 ? 99 : can.MaxImageCount), ImageFormat = format.Format, ImageColorSpace = format.ColorSpace, ImageExtent = _size,
            ImageArrayLayers = 1, ImageUsage = ImageUsageFlags.TransferDstBit, ImageSharingMode = SharingMode.Exclusive, PreTransform = can.CurrentTransform, CompositeAlpha = CompositeAlphaFlagsKHR.OpaqueBitKhr, PresentMode = mode, Clipped = true, OldSwapchain = old,
        };
        Gpu.Check(_chains.CreateSwapchain(_g.Device, &info, null, out _chain));
        if (old.Handle != 0) _chains.DestroySwapchain(_g.Device, old, null);
        _chains.GetSwapchainImages(_g.Device, _chain, &n, null);
        _images = new Image[n];
        fixed (Image* p = _images) _chains.GetSwapchainImages(_g.Device, _chain, &n, p);
        foreach (var s in _shown) _g.Vk.DestroySemaphore(_g.Device, s, null);
        _shown = _images.Select(_ => Signal()).ToArray();
        Nvidia.Window(_size.Width, _size.Height, format.Format, n);
        Core.Log.Say($"Window {_size.Width} by {_size.Height}, {mode}");
    }

    public void Send(CommandBuffer c, Image picture, Fence fence, int slot)
    {
        var vk = _g!.Vk;
        uint at = 0;
        var taken = _taken[slot];
        bool show = _size.Width > 0 && _chain.Handle != 0;
        if (show)
        {
            var got = _chains.AcquireNextImage(_g.Device, _chain, ulong.MaxValue, taken, default, &at);
            if (got == Result.ErrorOutOfDateKhr) { show = false; _stale = true; }
            else if (got != Result.SuboptimalKhr) Gpu.Check(got);
        }
        if (show)
        {
            _g.Ready(c, _images[at], ImageAspectFlags.ColorBit, ImageLayout.Undefined, ImageLayout.TransferDstOptimal);
            var b = new ImageBlit { SrcSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), DstSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1) };
            b.SrcOffsets[1] = new((int)Renderer.Width, (int)Renderer.Height, 1);
            b.DstOffsets[1] = new((int)_size.Width, (int)_size.Height, 1);
            vk.CmdBlitImage(c, picture, ImageLayout.General, _images[at], ImageLayout.TransferDstOptimal, 1, &b, Filter.Linear);
            _g.Ready(c, _images[at], ImageAspectFlags.ColorBit, ImageLayout.TransferDstOptimal, ImageLayout.PresentSrcKhr);
        }
        Gpu.Check(vk.EndCommandBuffer(c));
        var done = show ? _shown[at] : default;
        var stage = PipelineStageFlags.AllCommandsBit;
        var submit = new SubmitInfo { SType = StructureType.SubmitInfo, CommandBufferCount = 1, PCommandBuffers = &c, WaitSemaphoreCount = show ? 1u : 0, PWaitSemaphores = &taken, PWaitDstStageMask = &stage, SignalSemaphoreCount = show ? 1u : 0, PSignalSemaphores = &done };
        _g.Submit(submit, fence); Nvidia.Mark(3);
        if (show)
        {
            var chain = _chain;
            var info = new PresentInfoKHR { SType = StructureType.PresentInfoKhr, WaitSemaphoreCount = 1, PWaitSemaphores = &done, SwapchainCount = 1, PSwapchains = &chain, PImageIndices = &at };
            Result said;
            Nvidia.Showing(); lock (_g.QueueLock) said = _chains.QueuePresent(_g.Queue, &info); Nvidia.Mark(5);
            if (said is Result.ErrorOutOfDateKhr or Result.SuboptimalKhr) _stale = true; else Gpu.Check(said);
        }
        Nvidia.End();
    }

    bool _stale;

    /// <summary>Reads what the keyboard and mouse did since the last call.</summary>
    public void Read()
    {
        Pressed.Clear();
        LookX = LookY = 0;
        FirePressed = FireReleased = AimPressed = MiddlePressed = Back = false;
        Typed = null;
        Wheel = 0;
        SDL_Event e;
        while (SDL_PollEvent(&e))
            switch (e.Type)
            {
                case SDL_EventType.SDL_EVENT_QUIT: Closed = true; break;
                case SDL_EventType.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED: _stale = true; break;
                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST: Down.Clear(); Fire = Aim = Middle = false; break;
                case SDL_EventType.SDL_EVENT_TEXT_INPUT: Typed += e.text.GetText(); break;
                case SDL_EventType.SDL_EVENT_KEY_DOWN: Back |= e.key.scancode == SDL_Scancode.SDL_SCANCODE_BACKSPACE; if (Down.Add(e.key.scancode)) Pressed.Add(e.key.scancode); break;
                case SDL_EventType.SDL_EVENT_KEY_UP: Down.Remove(e.key.scancode); break;
                case SDL_EventType.SDL_EVENT_MOUSE_MOTION: 
                    if (Mouse) { LookX += e.motion.xrel; LookY += e.motion.yrel; }
                    else { int w, h; SDL_GetWindowSize(_window, &w, &h); Point = new(e.motion.x / Math.Max(1, w), e.motion.y / Math.Max(1, h)); }
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                    if (!Mouse && !_free) { Hold(true); break; }
                    if (e.button.button == 1) Fire = FirePressed = true;
                    if (e.button.button == 2) Middle = MiddlePressed = true;
                    if (e.button.button == 3) Aim = AimPressed = true;
                    if (Side(e.button.button) is { } side && Down.Add(side)) Pressed.Add(side);
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_WHEEL: Wheel += e.wheel.y; break;
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP: if (e.button.button == 1) { Fire = false; FireReleased = true; } if (e.button.button == 2) Middle = false; if (e.button.button == 3) Aim = false; if (Side(e.button.button) is { } let) Down.Remove(let); break;
            }
        if (!OwnEscape && Pressed.Contains(SDL_Scancode.SDL_SCANCODE_ESCAPE)) { if (Mouse) Hold(false); else Closed = true; }
        if (_stale && _g != null) { _stale = false; Build(); }
    }

    /// <summary>Waits so many seconds, to a small part of a millisecond.</summary>
    public void Rest(double seconds) => Pause(seconds);
    /// <summary>The same without a window.</summary>
    public static void Pause(double seconds) { if (seconds > 0) SDL_DelayPrecise((ulong)(Math.Min(seconds, 0.1) * 1e9)); }

    /// <summary>The side buttons count among the keys, under numbers no key has.</summary>
    static SDL_Scancode? Side(int button) => button is 4 or 5 ? (SDL_Scancode)(596 + button) : null;

    void Hold(bool on) { Mouse = on; SDL_SetWindowRelativeMouseMode(_window, on); }

    public void Dispose() { _g?.Vk.DeviceWaitIdle(_g.Device); SDL_DestroyWindow(_window); SDL_Quit(); }
}

/// <summary>Short sounds. Nothing is opened, so nothing can be heard, until it is switched on (M).</summary>
sealed unsafe class Sounds(string folder)
{
    const float Volume = 0.35f;
    readonly Dictionary<string, (SDL_AudioSpec spec, byte[] data)> _files = [];
    readonly nint[] _voices = new nint[16];
    int _next;
    uint _device;

    public bool On => _device != 0;

    public void Switch()
    {
        if (_device != 0) { SDL_CloseAudioDevice((SDL_AudioDeviceID)_device); _device = 0; Array.Clear(_voices); return; }
        if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO)) return;
        _device = (uint)SDL_OpenAudioDevice(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, null);
    }

    public void Play(string name, float loud = 1)
    {
        if (_device == 0) return;
        if (!_files.TryGetValue(name, out var f))
        {
            SDL_AudioSpec spec; byte* data; uint size;
            string file = Path.Combine(folder, name + ".wav");
            if (!File.Exists(file) || !SDL_LoadWAV(file, &spec, &data, &size)) { _files[name] = default; return; }
            _files[name] = f = (spec, new Span<byte>(data, (int)size).ToArray());
            SDL_free(data);
        }
        if (f.data == null) return;
        ref nint voice = ref _voices[_next++ % _voices.Length];
        var from = f.spec;
        if (voice == 0) { voice = (nint)SDL_CreateAudioStream(&from, null); SDL_BindAudioStream((SDL_AudioDeviceID)_device, (SDL_AudioStream*)voice); }
        var s = (SDL_AudioStream*)voice;
        SDL_ClearAudioStream(s);
        SDL_SetAudioStreamFormat(s, &from, null);
        SDL_SetAudioStreamGain(s, Volume * loud);
        fixed (byte* p = f.data) SDL_PutAudioStreamData(s, (nint)p, f.data.Length);
        SDL_FlushAudioStream(s);
    }
}
