using Sapien.Engine;
using Sapien.Interface;
using Sapien.Sound;

namespace Sapien.Game;

/// <summary>Puts the player's settings to work and keeps them in a file. Runs without a window neither read nor write it.</summary>
sealed class OwnChoices : IDisposable
{
    public readonly Choices Now = new() { Frames = Array.IndexOf(Choices.FrameLimits, 240) };
    readonly string? _file;
    readonly Window? _window;
    bool _unsaved;

    public OwnChoices(Window? window)
    {
        _window = window;
        if (window == null) { (Now.Hints, Now.Volume) = (false, 1f); return; }
        _file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sapien", "settings.txt");
        try { if (File.Exists(_file)) Now.Read(File.ReadAllText(_file)); }
        catch (IOException e) { Console.WriteLine("Settings not read: " + e.Message); }
        // started with a size of its own: that goes before what was chosen once
        if (!window.Full) Now.Windowed = true;
    }

    public void Serve(GameView view, SoundEngine? sound)
    {
        view.Controls.Keys.Take(Now.Keys);
        void Apply()
        {
            (view.Controls.MouseFactor, view.Controls.InvertLook, view.Controls.AutoHop) = (Now.MouseFactor, Now.InvertLook, Now.AutoHop);
            if (_window != null) (_window.Waits, _window.Full) = (Choices.FrameLimits[Now.Frames] == 0, !Now.Windowed);
            if (sound == null) return;
            sound.Volume(Now.Volume);
            for (int i = 0; i < Now.Sounds.Length; i++) sound.Volume((SoundGroup)i, Now.Sounds[i]);
        }
        Apply();
        Now.Changed += () => { Apply(); _unsaved = true; };
    }

    /// <summary>A key was learnt.</summary>
    public void Learnt(ulong all) { (Now.Learnt, _unsaved) = (all, true); Save(); }

    readonly Lock _writing = new();
    string _text = "";

    /// <summary>When a window closes, not at every step of a slider. The frame does not wait for the disk.</summary>
    public void Save()
    {
        if (!_unsaved || _file == null) return;
        _unsaved = false;
        lock (_writing) _text = Now.Write();
        _last = Task.Run(Write);
    }
    Task _last = Task.CompletedTask;

    /// <summary>The game ends: what was still being written gets there.</summary>
    public void Dispose() { Save(); _last.Wait(2000); }

    void Write()
    {
        lock (_writing) try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file + ".new", _text);
            File.Move(_file + ".new", _file!, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine("Settings not kept: " + e.Message); }
    }
}
