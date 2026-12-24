using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Rider.Setup;

/// <summary>Windows' own dialogs: they look right everywhere, speak to screen readers and cost no megabytes.</summary>
static unsafe class Dialog
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Config
    {
        public uint Size; public nint Parent, Instance; public uint Flags, Common; public char* Title; public nint Icon; public char* Main, Content; public uint Many; public Button* Buttons; public int First;
        public uint Radios; public nint Radio; public int FirstRadio; public char* Check, More, MoreShown, MoreHidden; public nint FootIcon; public char* Foot; public delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint, int> Callback; public nint Data; public uint Wide;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Button { public int Id; public char* Text; }
    [DllImport("comctl32", ExactSpelling = true)] static extern int TaskDialogIndirect(Config* config, int* button, int* radio, int* check);
    [DllImport("user32", ExactSpelling = true)] static extern nint SendMessageW(nint window, uint message, nint w, nint l);
    [DllImport("kernel32", ExactSpelling = true)] static extern nint GetModuleHandleW(char* name);
    [DllImport("user32", ExactSpelling = true)] static extern int SetForegroundWindow(nint window);

    const uint Cancel = 8, Shut = 0x20, CanCancel = 0x8, Progress = 0x200, Marquee = 0x400, Timer = 0x800, CanMinimise = 0x8000;
    const uint Click = 0x466, SetMarquee = 0x46B, StartMarquee = 0x467, Position = 0x46A, Text = 0x46C; const int Content = 0, MainText = 3;

    /// <summary>For tests: answers every question with its first button, and shows nothing.</summary>
    public static bool Quiet;
    public enum Sign { Own = 32512, Warning = 0xFFFF, Error = 0xFFFE, Info = 0xFFFD }

    /// <summary>A question with buttons of its own, and Cancel or, when all is done anyway, Close. Returns which button, or -1.</summary>
    public static int Ask(string main, string content, Sign sign, params string[] buttons)
    {
        Log.Say($"{main} {content.ReplaceLineEndings(" ")}"); if (Quiet) return buttons.Length > 0 && sign != Sign.Error ? 0 : -1;
        s_step = null; return Show(main, content, sign, buttons, sign == Sign.Info ? Shut : 0);
    }

    static Func<(string Main, string Content, double Share, bool End)>? s_step; static bool s_moves; static string? s_main; static nint s_window;
    /// <summary>Shows how far something is until <paramref name="step"/> says that it has ended. False when the person had enough of it.</summary>
    public static bool Watch(Func<(string Main, string Content, double Share, bool End)> step)
    {
        if (Quiet) { while (!step().End) Thread.Sleep(100); return true; }
        var now = step(); if (now.End) return true; (s_step, s_moves, s_main) = (step, true, now.Main); return Show(now.Main, now.Content, Sign.Own, [], Progress | Marquee | Timer | CanMinimise) == -2;
    }

    static int Show(string main, string content, Sign sign, string[] buttons, uint flags)
    {
        uint last = flags == Shut ? Shut : Cancel; if (flags == Shut) flags = 0;
        var texts = buttons.Select(Marshal.StringToHGlobalUni).ToArray(); int pressed = 0; var all = stackalloc Button[Math.Max(buttons.Length, 1)]; for (int i = 0; i < buttons.Length; i++) all[i] = new() { Id = 100 + i, Text = (char*)texts[i] };
        try
        {
            fixed (char* title = "RS Rider", m = main, c = content)
            {
                var config = new Config { Size = (uint)sizeof(Config), Instance = sign == Sign.Own ? GetModuleHandleW(null) : 0, Flags = CanCancel | flags, Common = buttons.Length == 0 && flags == 0 ? 1u : last, Title = title, Main = m, Content = c, Icon = (nint)sign, Many = (uint)buttons.Length, Buttons = buttons.Length > 0 ? all : null, First = buttons.Length > 0 ? 100 : 0, Callback = &Called, Wide = 260 };
                int hr = TaskDialogIndirect(&config, &pressed, null, null); if (hr != 0) throw new InvalidOperationException($"No dialog: {hr:x8}");
            }
        }
        finally { foreach (nint t in texts) Marshal.FreeHGlobal(t); }
        return pressed >= 100 ? pressed - 100 : pressed == 6 ? -2 : -1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int Called(nint window, uint what, nint w, nint l, nint data)
    {
        if (what == 0) { s_window = window; SetForegroundWindow(window); if (s_step != null) SendMessageW(window, SetMarquee, 1, 0); }
        if (what != 4 || s_step == null) return 0;
        var (main, content, share, end) = s_step(); if (end) { s_step = null; SendMessageW(window, Click, 6, 0); return 0; }
        fixed (char* m = main, c = content) { if (main != s_main) { s_main = main; SendMessageW(window, Text, MainText, (nint)m); } SendMessageW(window, Text, Content, (nint)c); }
        // a bar that only moves while nobody knows how long it takes
        if (share < 0 != s_moves) { s_moves = share < 0; SendMessageW(window, StartMarquee, s_moves ? 1 : 0, 0); if (s_moves) SendMessageW(window, SetMarquee, 1, 0); }
        if (share >= 0) SendMessageW(window, Position, (nint)Math.Clamp(share * 100, 0, 100), 0); return 0;
    }
}
