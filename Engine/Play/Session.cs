using System.Diagnostics;
using System.Numerics;
using NetLab;

namespace Sapien.Engine;

/// <summary>Starts our own server and its scripted players beside the game, plays, and stops them again.</summary>
static class Session
{
    const int Port = 7995;

    /// <summary>The server's process: "serve server|players PARENT SECONDS".</summary>
    public static int Serve(string what, int parent, int seconds)
    {
        NaveMap.Use();
        // never outlives the game
        new Thread(() => { try { Process.GetProcessById(parent).WaitForExit(); } catch (ArgumentException) { } Environment.Exit(0); }) { IsBackground = true }.Start();
        if (what == "server") Console.WriteLine(new Server(NaveMap.Rules, Port, 1, null).Run(seconds, 5));
        else Console.WriteLine(Clients.Run(NaveMap.Rules, 1, NaveMap.Players - 1, Port, seconds, 5, 0, 0, 0, null));
        return 0;
    }

    static Process Start(string what, int seconds)
    {
        var self = Environment.ProcessPath!;
        var info = new ProcessStartInfo(self) { UseShellExecute = false, CreateNoWindow = true };
        if (Path.GetFileNameWithoutExtension(self) == "dotnet") info.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        foreach (string a in new[] { "serve", what, Environment.ProcessId.ToString(), seconds.ToString() }) info.ArgumentList.Add(a);
        return Process.Start(info)!;
    }

    public static readonly Way Everything = new() { Sun = true, Lamps = true, Corners = true, Effects = true };

    /// <param name="window">None for a run without one, played by a script, whose pictures go to <paramref name="save"/>.</param>
    public static int Play(Gpu gpu, string data, Window? window, Action<string, byte[]> save, int seconds, double[]? moments, string? shaders, bool mesh)
    {
        NaveMap.Use();
        bool pictures = moments != null;
        var server = Start("server", 4 * 3600);
        var players = Start("players", 4 * 3600);
        try
        {
            var hud = new Hud(Path.Combine(data, "letters.bin"));
            var scene = new Scene(Path.Combine(data, "kit"), Path.Combine(data, "maps"));
            var people = new Characters(scene, Path.Combine(data, "kit", "char_bone_new_one"), NaveMap.Players);
            var hands = new HandsView(scene, Path.Combine(data, "firstperson"));
            var renderer = new Renderer(gpu, scene, 1, hud.Sheet);
            var game = new Game(people, hands, hud, data, Port);
            var way = Everything with { Mesh = mesh };
            using var watch = shaders == null ? null : new ShaderWatch(shaders);
            var script = window == null ? new Script(game, moments ?? []) : null;
            Console.WriteLine($"Ready {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds:0.0} s after the start");

            double before = game.Now, second = before, last = before, joined = 0;
            int frames = 0, saved = 0;
            string corner = "";
            var all = new List<double>();
            while (true)
            {
                if (window != null)
                {
                    renderer.Ready();
                    window.Read();
                    if (window.Closed) break;
                    game.Read(window);
                }
                game.Serve();
                double now = game.Now;
                if (watch?.Changed() is { } change) { renderer.Reload(change.name, change.code); Console.WriteLine($"{change.name} is on screen {(DateTime.Now - change.saved).TotalSeconds:0.00} s after it was saved"); }
                if (game.Joined && joined == 0) joined = now;
                if (joined == 0 && now > 60) { Console.WriteLine("The server did not answer"); return 3; }
                // without a card in the cloud a picture takes a second or two: play on, and only draw the ones asked for
                bool draw = window != null || !pictures || script!.Wants(now - joined) && joined > 0;
                if (draw || now - before > 1 / 60.0)
                {
                    float dt = (float)Math.Min(now - before, 0.05);
                    renderer.Quads.Clear();
                    var eye = game.Frame(dt, renderer, corner);
                    before = now;
                    if (!draw) continue;
                    renderer.Draw(eye, way, window);
                    if (window == null && pictures) { save($"play{++saved}.png", renderer.Read()); Console.WriteLine($"play{saved}: health {game.Health}, rounds {game.Rounds}, {game.Speed:0.0} m/s at {game.Feet.X:0.0} {game.Feet.Y:0.0} {game.Feet.Z:0.0}"); }
                    if (joined > 0) all.Add(now - last);
                    last = now;
                    frames++;
                    if (now - second > 0.5) { corner = $"{frames / (now - second):0} FPS"; second = now; frames = 0; }
                }
                else Thread.Sleep(1);
                if (window == null && joined > 0 && now - joined > seconds) break;
                if (server.HasExited || players.HasExited) { Console.WriteLine("The server stopped"); return 3; }
            }
            renderer.Finish();
            all.Sort();
            if (all.Count > 100) Console.WriteLine($"Playing: {all.Count / all.Sum():0} FPS, slowest 1% {1 / all[(int)(all.Count * 0.99)]:0}");
            Console.WriteLine($"{game.Fired} shots, {game.Landed} hits the server agreed with, {game.Corrections} corrections of our own movement");
            return 0;
        }
        finally { foreach (var p in new[] { players, server }) if (!p.HasExited) p.Kill(); }
    }
}

/// <summary>Plays for a while without a person: runs down the nave, jumps, turns on the nearest fighter and shoots.</summary>
sealed class Script
{
    readonly double[] _pictures;
    readonly Game _game;
    int _next;
    public Script(Game game, double[] pictures) { (_game, _pictures) = (game, pictures); game.Script = Think; }
    public bool Wants(double t) { if (_next >= _pictures.Length || t < _pictures[_next]) return false; _next++; return true; }

    int _first;
    void Think(int tick, Vector3 feet)
    {
        if (_first == 0) _first = tick;
        int t = tick - _first;
        ref var w = ref _game.Wish;
        w = default;
        if (t < 200) { _game.Yaw = 0; _game.Pitch = -4; w.Move = new(0, 1); w.Sprint = true; if (t % 70 == 40) w.Jump = true; return; }
        // round and round the middle of the nave, with a burst every second, at whoever is nearest
        w.Move = new(MathF.Sin(t * 0.05f), 0.5f);
        var target = _game.Nearest(feet);
        if (target is { } to)
        {
            var d = to - feet - Vector3.UnitY * Game.EyeHeight;
            _game.Yaw += Math.Clamp(MathF.IEEERemainder(MathF.Atan2(d.X, d.Z) * 180 / MathF.PI - _game.Yaw, 360) * 0.3f, -10, 10);
            _game.Pitch += (-MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()) * 180 / MathF.PI - _game.Pitch) * 0.3f;
            w.Fire = t % 60 < 40; w.FirePressed = t % 60 == 0;
            w.Aim = t > 700;
        }
        if (t % 90 == 0) w.Dash = true;
    }
}

/// <summary>Compiles a compute shader again as soon as its file is saved.</summary>
sealed class ShaderWatch : IDisposable
{
    readonly string _folder;
    readonly Dictionary<string, DateTime> _seen = [];
    long _next;
    public ShaderWatch(string folder) { _folder = folder; foreach (var f in Directory.GetFiles(folder, "*.comp")) _seen[f] = File.GetLastWriteTime(f); }

    public (string name, byte[] code, DateTime saved)? Changed()
    {
        if (Stopwatch.GetTimestamp() < _next) return null;
        _next = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 10;
        foreach (var (file, was) in _seen)
        {
            var now = File.GetLastWriteTime(file);
            if (now == was) continue;
            _seen[file] = now;
            string to = Path.GetTempFileName();
            using var p = Process.Start(new ProcessStartInfo("glslangValidator", ["--quiet", "--target-env", "vulkan1.3", "-o", to, file]) { UseShellExecute = false })!;
            p.WaitForExit();
            if (p.ExitCode != 0) return null;       // the message is on the console; the old one stays
            byte[] code = File.ReadAllBytes(to);
            File.Delete(to);
            return (Path.GetFileName(file), code, now);
        }
        return null;
    }

    public void Dispose() { }
}
