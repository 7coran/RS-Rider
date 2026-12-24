using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Rider.Rules;
using SDL;

namespace Rider.Game.Old;

/// <summary>
/// The page with the rider's backups, and with the way to another computer and back. Files are read beside the picture, when the page opens or something was done, never
/// in every frame: a slow disk or a folder in the cloud must not hold up the ride. Whoever takes the present rider's place is asked for twice.
/// </summary>
sealed partial class OldScreen
{
    string? _safeSays;
    /// <summary>What happened to the rider before the game began. It stands on the first page until something is pressed there.</summary>
    public void Say(string word) { _safeSays = word; P.Put(word); }

    /// <summary>Where a rider's file is put, the first one that lets us, and looked for. Tests have their own.</summary>
    public Func<(string Folder, string Words)[]> Folders = () =>
    {
        string downloads = SDL3.SDL_GetUserFolder(SDL_Folder.SDL_FOLDER_DOWNLOADS) is { Length: > 0 } d ? d : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return [(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "on your desktop"), (Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "in your Documents"), (downloads, "in your Downloads")];
    };
    /// <summary>Opens the computer's own window for choosing a file, which ends in <see cref="Hand1"/>. Tests have their own.</summary>
    public Action ChoosesFile = AskFile;

    static readonly (string Name, string About)[] s_safes = [("Take along", "Take your rider to another computer, as one file."), ("Bring here", "Bring in a rider from another computer."), ("Earlier days", "Your rider is kept by itself, again and again. Here you can go back.")];
    const int SafeRows = 9;
    int _safeTab, _from; Kept[]? _near, _old; Kept? _chosen; Task<(Kept[] Near, Kept[] Old)>? _finds; Task<Kept>? _opens, _stages; Task<(string File, string Words)>? _saves; (string File, string Words)? _saved;
    string? _sure, _says; double _sureAt, _saysAt; int _saysX, _saysY; bool _asking, _leaving;
    /// <summary>A file is being read or written just now.</summary>
    public bool Busy => _finds != null || _opens != null || _stages != null || _saves != null || s_handed != null;
    /// <summary>What the page has to say about the last press, and which file waits for the second one.</summary>
    public string? Told => _says; public string? Sure => _sure;

    /// <summary>Opens the page, over the first page or from the options.</summary>
    public void YourRider(int tab = 0)
    {
        if (!SheetOpen("rider")) OpenSheet("rider"); (_chosen, _saved, _asking, _painted) = (null, null, false, -1); SafeTab(tab); SeekRiders();
    }
    void SafeTab(int tab) { (_safeTab, _from, _sure, _says) = (tab, 0, null, null); D.Forget(); }
    void SeekRiders()
    {
        if (Safe is not { } safe) return; string[] folders = [.. Folders().Select(f => f.Folder)];
        // one day lies in both folders for backups: the one without the rides is enough, since those are here
        _finds = Task.Run(() => (Keepsafe.Around(folders).OrderByDescending(k => k.When).DistinctBy(k => k.Mark).Take(3).ToArray(),
            safe.List().GroupBy(k => (k.Name, k.Total, k.Why == "before", (long)(k.When - DateTime.UnixEpoch).TotalMinutes)).Select(g => g.OrderBy(k => k.Whole).First()).OrderByDescending(k => k.When).ToArray()));
    }
    void Tells(string word) => (_says, _saysAt, _saysX) = (word, _clock, -1);

    /// <summary>While the page is open: what was read or written beside the picture is done.</summary>
    void SafeStep()
    {
        if (s_handed is { } got) { (s_handed, _asking) = (null, false); if (got == Failed) Tells("That window didn't open. Put the file on your desktop, and it shows up here."); else if (got != "") { _says = null; _opens = Task.Run(() => Keepsafe.Look(got)); } }
        if (_finds is { IsCompleted: true } f) { _finds = null; if (Done(f)) (_near, _old) = f.Result; }
        if (_opens is { IsCompleted: true } o) { _opens = null; if (Done(o)) { _chosen = o.Result; _sure = null; Tells($"This is {o.Result.Name}. Press Bring in, and then once more, to play on with this rider."); } }
        if (_saves is { IsCompleted: true } s) { _saves = null; if (Done(s, "Your rider couldn't be written to a file. Is the disk full?")) { _saved = s.Result; SeekRiders(); } }
        if (_stages is { IsCompleted: true } t) { _stages = null; if (Done(t)) { Tells($"One moment, {t.Result.Name} is on the way."); _leaving = Restarts != null; if (_leaving) Restarts!(); else Tells($"Start the game again, and {t.Result.Name} is here."); } else SeekRiders(); }
    }
    /// <summary>Whether it went well. When it didn't, the page says why, in one sentence.</summary>
    bool Done(Task task, string? disk = null)
    {
        if (task.IsCompletedSuccessfully) return true; var e = task.Exception?.InnerException; Sapien.Core.Log.Warn("The rider's file: " + e?.Message);
        Tells(e switch
        {
            NewerSave => "That rider comes from a newer version of the game, so please update this one first.",
            InvalidDataException or JsonException or NotSupportedException when disk == null => "That file is damaged or holds no rider, so nothing was changed.",
            InvalidDataException when disk != null => "There is no rider here yet that could be saved.",
            _ => disk ?? "That file can't be read, or the disk is full, so nothing was changed.",
        });
        return false;
    }

    void SaveRider()
    {
        if (Safe is not { } safe || Busy || _leaving) return; (_says, _saved) = (null, null);
        // nobody has a rider before the first ride, and none is made up for the file
        if (First is { New: true }) { Tells("There is no rider here yet. Go for a ride first."); return; }
        P.Keep(); Changed?.Invoke(); var folders = Folders();
        _saves = Task.Run(() =>
        {
            Exception? last = null;
            foreach (var (folder, words) in folders) if (Directory.Exists(folder)) try { return (safe.Export(folder), words); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { last = e; }      // Windows may guard one of them
            throw last ?? new IOException("no folder to put it in");
        });
    }
    /// <summary>The first press asks, the second one does it. Two at once are one.</summary>
    void Bring(Kept k)
    {
        if (Safe is not { } safe || Busy || _leaving) return; _says = null; if (_sure != k.File) { (_sure, _sureAt) = (k.File, _clock); return; }
        if (_clock - _sureAt < 0.4) return; _sure = null;
        _stages = Task.Run(() => { try { return safe.Stage(k.File); } catch { try { safe.Unstage(); } catch (IOException) { } throw; } });
    }

    // ---- the page

    [Section("Game", 30, "Your rider")]
    void RiderOptions(int x)
    {
        if (Safe == null) { Go(x, "Your rider", "Nobody's rider is kept here.", "", Tint.Grey, "Open", () => { }, false); return; }
        for (int i = 0; i < s_safes.Length; i++) { int n = i; Go(x, s_safes[i].Name, s_safes[i].About, "", Tint.Grey, "Open", () => YourRider(n)); }
    }
    [Sheet("rider")]
    void SafePage(int x, int y)
    {
        SafeStep(); Sheet2(x, y, "Your rider"); int left = x + 194, wide = AllW - 208;
        for (int i = 0; i < s_safes.Length; i++) { int n = i, by = y + 56 + i * 56; Knob(x + 14, by, 168, 50, i == _safeTab); D.Middle(D.Plain, s_safes[i].Name, x + 14, by + 11, 168, i == _safeTab ? Tint.White : Tint.Orange, true, 2); D.Place(x + 14, by, 168, 50, new Option("Open", s_safes[i].Name, () => SafeTab(n))); }
        // who plays here now, to compare with
        bool nobody = First is { New: true }; int py = y + AllH - 158; D.Sunk(x + 14, py, 168, 144); D.Middle(D.Plain, nobody ? "Nobody has" : "Playing now", x + 14, py + 10, 168, 0xB8AE96, true, 2); D.Middle(D.Plain, nobody ? "played yet" : H.Name, x + 14, py + 42, 168, nobody ? 0xB8AE96 : Tint.Yellow, true, D.Plain.Wide(H.Name) * 2 > 160 ? 1 : 2);
        if (!nobody) { D.Middle(D.Plain, $"level {H.Total:N0}", x + 14, py + 74, 168, Tint.White, true, 2); D.Middle(D.Plain, Ridden(H.Seconds / 3600), x + 14, py + 106, 168, Tint.White, true, 2); }
        (_why, _ay) = (null, y + 56);
        switch (_safeTab) { case 0: TakePage(left, wide); break; case 1: BringPage(left, wide); break; default: EarlierPage(left, wide); break; }
        // what was just done is said for as long as nobody goes on, and long enough to be read
        if (_says != null) { if (_saysX < 0) (_saysX, _saysY) = (D.X, D.Y); else if (_clock - _saysAt > 5 && Math.Abs(D.X - _saysX) + Math.Abs(D.Y - _saysY) > 30) _says = null; }
        string say = _stages != null || _opens != null ? "Reading the file" + Dots : _sure != null ? _why ?? "" : _says ?? _why ?? s_safes[_safeTab].About; int hy = y + AllH - 72; D.Sunk(left, hy, wide, 58); var lines = D.Plain.Break(say, (wide - 20) / 2);
        for (int i = 0; i < Math.Min(2, lines.Count); i++) D.Text(D.Plain, lines[i], left + 10, hy + (lines.Count == 1 ? 14 : 1) + i * 26, _sure != null || _says != null ? 0xFFC060 : _why == null ? 0xD8D0B0 : Tint.Yellow, true, 2);
        Cross(x, y);
    }

    void TakePage(int x, int wide)
    {
        // the button stays while it saves: whoever walks by buttons would find themselves on the cross that shuts the page
        Go(x, "Take it to another computer", "Puts your rider into one file. Your rider stays here as well.", _saves != null ? "Saving" + Dots : "", Tint.Yellow, "Save", SaveRider);
        int y = _ay + 6; D.Sunk(x, y, wide, 316); y += 10;
        void Tell(string text, int ink) { foreach (string line in D.Plain.Break(text, (wide - 28) / 2)) { D.Text(D.Plain, line, x + 14, y, ink, true, 2); y += 27; } y += 10; }
        if (_saved is { } s) { Tell($"Saved {s.Words}:", Tint.Green); y -= 8; Tell(Path.GetFileName(s.File), Tint.White); }
        else Tell("Everything goes into one file: your levels, your things, your weight, your settings and all your rides.", 0xD8D0B0);
        Tell("Take that file to the other computer, on a stick or by mail. Open it there, and your rider is there.", 0xD8D0B0);
        Tell(_saved != null ? "Your weight, your settings and all your rides are in it, so give it only to people you trust." : "Your weight and your rides are nobody else's business, so give it only to people you trust.", 0xB8AE96);
    }

    void BringPage(int x, int wide)
    {
        if (_chosen is { } c) Row(c); foreach (var k in _near ?? []) if (k.Mark != _chosen?.Mark) Row(k);
        if (_near is not { Length: > 0 } && _chosen == null) { int y = _ay; _ay += AllLine * 2; D.Sunk(x, y, wide, AllLine * 2 - 3); int ly = y + 8; foreach (string line in D.Plain.Break(_near == null ? "Looking" + Dots : "No rider's file lies on your desktop, in your Documents or in your Downloads.", (wide - 28) / 2)) { D.Text(D.Plain, line, x + 14, ly, 0xD8D0B0, true, 2); ly += 27; } }
        Go(x, "Choose a file", "Shows your folders, to look for a file that ends in .rider.", "", Tint.Grey, "Choose", () => { if (Busy || _asking || _leaving) return; (_asking, _says, _sure) = (true, null, null); ChoosesFile(); });
        int ty = _ay + 6; D.Sunk(x, ty, wide, 120); ty += 10; foreach (string line in D.Plain.Break("On the other computer, press Save on the page Take along. Bring that file here, and it shows up in this list.", (wide - 28) / 2)) { D.Text(D.Plain, line, x + 14, ty, 0xD8D0B0, true, 2); ty += 27; }
        void Row(Kept k) => Who(x, $"{k.Name}, level {k.Total:N0}", OnDay(k.When), $"From {Folder(k.File)}. {Ridden(k.Hours)} in the saddle.", "Bring in", k);
    }
    static string Folder(string file) => Path.GetFileName(Path.GetDirectoryName(file)) is { Length: > 0 } f ? "the folder " + f : "a stick";

    void EarlierPage(int x, int wide)
    {
        var all = _old ?? []; if (all.Length == 0) { D.Sunk(x, _ay, wide, 54); D.Text(D.Plain, _old == null ? "Looking" + Dots : "There are no earlier days yet. They come by themselves.", x + 14, _ay + 12, 0xD8D0B0, true, 2); return; }
        // the last line is for turning the pages, and only there when they are needed
        int fit = all.Length <= SafeRows + 1 ? SafeRows + 1 : SafeRows; _from = Math.Clamp(_from, 0, Math.Max(0, (all.Length - 1) / fit * fit));
        foreach (var k in all.Skip(_from).Take(fit)) Who(x, OnDay(k.When), (k.Name != H.Name ? k.Name + ", " : "") + $"level {k.Total:N0}" + (k.Name != H.Name ? "" : ", " + Ridden(k.Hours)), k.Why == "before" ? "Kept just before another rider took over here." : $"{k.Name} as on that day, after {Ridden(k.Hours)} in the saddle.", "Go back", k);
        if (all.Length <= fit) return; int y = _ay = _ay + (fit - Math.Min(fit, all.Length - _from)) * AllLine; D.Text(D.Plain, $"{_from + 1} to {Math.Min(all.Length, _from + fit)} of {all.Length}", x + 12, y + 3, 0xD8D0B0, true, 2);
        Turn(x + wide - 230, "Newer", _from > 0, -fit); Turn(x + wide - 110, "Older", _from + fit < all.Length, fit);
        void Turn(int bx, string name, bool may, int by) { D.Raised(bx, y + 3, 104, AllLine - 9, may && D.Over(bx, y + 3, 104, AllLine - 9)); D.Middle(D.Plain, name, bx, y + 3, 104, may ? Tint.White : Tint.Grey, true, 2); if (may) D.Place(bx, y + 3, 104, AllLine - 9, new Option(name, "days", () => (_from, _sure, _says) = (_from + by, null, null))); }
    }

    /// <summary>One rider that could take the place of the present one. The button asks once more, for as long as nobody goes elsewhere.</summary>
    void Who(int x, string name, string state, string about, string verb, Kept k)
    {
        int w = AllW - 208, r = x + w; bool on = D.Over(x, _ay, w, AllLine - 3), sure = _sure == k.File; if (sure && !on) (_sure, sure) = (null, false);
        int y = Line(x, name, sure ? First is { New: true } ? $"The game starts again with {k.Name}. Press once more if you are sure." : $"{H.Name} is kept too and can come back from Earlier days in the same way. Once more, and the game starts again." : about);
        D.Right(D.Plain, state, r - 122, y + 3, Tint.White, true, 2); D.Raised(r - 110, y + 3, 104, AllLine - 9, on); if (sure) C.Fill(r - 108, y + 5, 100, AllLine - 13, 0x8A1E10, 150); D.Middle(D.Plain, sure ? "Sure?" : verb, r - 110, y + 3, 104, Tint.White, true, 2);
        D.Place(r - 110, y + 3, 104, AllLine - 9, new Option(sure ? "Yes," : verb, sure ? "I am sure" : name, () => Bring(k)));
    }
    static string Ridden(double h) => h < 1 ? $"{h * 60:0} min" : h < 9.95 ? $"{h:0.0} hours" : $"{h:N0} hours";
    /// <summary>A day and an hour as this computer's clock had them.</summary>
    static string OnDay(DateTime when)
    {
        var at = when.ToLocalTime(); int ago = (DateTime.Today - at.Date).Days; return ago == 0 ? $"Today, {at:HH:mm}" : ago == 1 ? $"Yesterday, {at:HH:mm}" : at.Year == DateTime.Today.Year ? $"{at:d MMMM, HH:mm}" : $"{at:d MMMM yyyy, HH:mm}";
    }

    /// <summary>What is said on the first page, in letters for the saddle: below the page where there is room, over the name of the game where there is none.</summary>
    void Banner(int bottom)
    {
        if (First!.Began) _safeSays = null; if (_safeSays == null) return; int w = Math.Min(W - 16, 1000); var lines = D.Plain.Break(_safeSays, (w - 32) / 2); int h = lines.Count * 25 + 12, x = (W - w) / 2, y = Tight ? 3 : Math.Min(bottom + 10, Tall - 44 - h);
        D.Raised(x, y, w, h); C.Edge(x + 2, y + 2, w - 4, h - 4, 0xC8A030); for (int i = 0; i < lines.Count; i++) D.Middle(D.Plain, lines[i], x, y + 3 + i * 25, w, Tint.Yellow, true, 2);
    }

    // ---- the computer's own window for choosing a file

    const string Failed = "?"; static volatile string? s_handed; static nint s_filter;
    /// <summary>What was chosen, from whichever thread; empty for nothing.</summary>
    public static void Hand1(string file) => s_handed = file;
    static unsafe void AskFile()
    {
        // without a window there is nobody to choose
        if ((SDL3.SDL_WasInit(SDL_InitFlags.SDL_INIT_VIDEO) & SDL_InitFlags.SDL_INIT_VIDEO) == 0) { Hand1(Failed); return; }
        // it is read for as long as the window is open, so it stays
        if (s_filter == 0) { var f = (SDL_DialogFileFilter*)NativeMemory.Alloc((nuint)sizeof(SDL_DialogFileFilter)); f->name = (byte*)Marshal.StringToCoTaskMemUTF8("Riders"); f->pattern = (byte*)Marshal.StringToCoTaskMemUTF8(Keepsafe.Ending[1..]); s_filter = (nint)f; }
        SDL3.SDL_ShowOpenFileDialog(&Chosen, 0, SDL3.SDL_GetKeyboardFocus(), (SDL_DialogFileFilter*)s_filter, 1, (byte*)null, false);
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static unsafe void Chosen(nint _, byte** files, int filter) => Hand1(files == null ? Failed : files[0] == null ? "" : Marshal.PtrToStringUTF8((nint)files[0]) ?? "");
}
