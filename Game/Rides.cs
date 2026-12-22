using System.Diagnostics;
using Rider.Bike;
using Rider.Rules;
using SDL;
using Sapien.Engine;
using StbImageWriteSharp;

namespace Rider.Game;

/// <summary>The two ways to see the game: in a window, and as pictures of a scripted ride without one.</summary>
static class Rides
{
    /// <summary>`Rider film OUT -moments 20,95 [-minutes N]`: the robot rides, and the named seconds become pictures. "-when fight,work,talk,junction,win" takes the first moment of each kind.</summary>
    public static int Film(string[] args)
    {
        string dir = args.Length > 1 ? args[1] : "out"; Directory.CreateDirectory(dir);
        if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        if (args.Contains("-foot")) return FilmFeet(dir, args);
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0);
        var legs = new KeyLegs(); var play = Start.Game(args, legs, null); var robot = new Robot(play, legs);
        foreach (var w in new[] { ("mine", 10), ("smelt", 5), ("make", 1) }) robot.Wishes.Enqueue(w);
        var view = new View(gpu, play, 0);
        var moments = (Start.Option(args, "-moments") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(double.Parse).ToList();
        var when = (Start.Option(args, "-when") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        double most = 60 * (double.TryParse(Start.Option(args, "-minutes"), out double m) ? m : 30);
        const float dt = 1 / 60f;
        for (int n = 0; play.Time < most && moments.Count + when.Count > 0; n++)
        {
            play.Bike.Pump(play.Time); robot.Step(); play.Step(dt);
            string? name = moments.FirstOrDefault(t => t <= play.Time, -1) is > 0 and var at ? at.ToString("0000") : when.FirstOrDefault(w => Is(w, play));
            if (name == null) continue;
            moments.RemoveAll(t => t <= play.Time); when.Remove(name);
            bool page = name == "page"; play.Sheet = page;
            view.Cut();
            for (int i = 0; i < 40; i++) { play.Bike.Pump(play.Time); robot.Step(); play.Step(dt); if (i > 36 || i % 8 == 0) view.Frame(i > 36 ? dt : 8 * dt, null); }
            Save(Path.Combine(dir, name + ".png"), view.Picture());
            Console.WriteLine($"{(int)play.Time / 60}:{(int)play.Time % 60:00} {name}");
            play.Sheet = false;
        }
        foreach (string w in when) Console.WriteLine($"Never came: {w}");
        return when.Count == 0 ? 0 : 1;
    }

    /// <summary>`Rider film OUT -foot`: the pages of jogging and somebody made up who runs, without any camera.</summary>
    static int FilmFeet(string dir, string[] args)
    {
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0);
        var play = Start.Game(args, null, null); using var foot = new OnFoot(play.Bike, Path.Combine(dir, "jog.json")); foot.Jogger.Who = new(); var view = new View(gpu, play, 0, foot); var body = new Rider.Body.Sim.MadeUp { Middle = new(320, 215), PixelsAMetre = 190 }; using var note = Start.Option(args, "-note") is { } to ? new FootNote(to, foot, play.Bike) : null;
        double t = 0; const float dt = 1 / 30f; var shots = new Queue<(string Name, Func<bool> When)>([("ask", () => t > 1), ("stand", () => foot.Jogger.Setup is { Part: Rider.Body.Part.Stand, Progress: > 0.5f }), ("jog", () => foot.Jogger.Setup is { Part: Rider.Body.Part.Jog, Progress: > 0.6f }), ("aside", () => foot.Jogger.Setup is { Part: Rider.Body.Part.Aside } && body.Aside > 0.1f), ("run", () => foot.Now == OnFoot.Page.None && play.Speed > 5), ("lost", () => !play.Now.Connected && t > 70)]);
        foot.Toggle();
        while (shots.Count > 0 && t < 200)
        {
            t += dt; var u = foot.Jogger.Setup; bool lose = shots.Peek().Name == "lost";
            body.Rate = u == null ? foot.Now == OnFoot.Page.None ? 162 : 0 : u.Part is Rider.Body.Part.Jog or Rider.Body.Part.Aside ? 155 : u.Part == Rider.Body.Part.Sprint ? 220 : 0; body.Aside = u?.Part == Rider.Body.Part.Aside ? MathF.Min(0.5f, body.Aside + dt * 0.3f) : MathF.Max(0, body.Aside - dt);
            if (foot.Now != OnFoot.Page.Ask) foot.Jogger.Pretend(body.Step(t, dt), 640, 480, lose ? Rider.Body.Eyes.Sight.LegsHidden : Rider.Body.Eyes.Sight.Good);
            play.Bike.Pump(t); foot.Step(dt); play.Step(dt); note?.Frame(dt); if (!shots.Peek().When()) continue;
            string name = shots.Dequeue().Name; view.Cut(); for (int i = 0; i < 6; i++) view.Frame(dt, null);
            Save(Path.Combine(dir, "foot-" + name + ".png"), view.Picture()); Console.WriteLine($"{t:0} s {name}"); if (name == "ask") foot.Pretend();
        }
        return shots.Count == 0 ? 0 : 1;
    }

    static bool Is(string what, Play p) => what switch
    {
        "ride" => p.Time > 6, "talk" => p.Said != null, "choice" => p.Choices.Length > 0, "junction" => p.Riding.ToNext < 20 && p.Game.Doing == Doing.Riding && p.Speed > 5, "offer" => p.Offer != null && p.Said == null,
        "fight" => p.Game.Fight is { Until: > 0.9f and < 1.7f }, "work" => p.Game.Work is { Time: > 25 }, "smith" => p.Game.Work is { Job.Skill: Skill.Smithing, Time: > 10 }, "page" => p.Time > 240,
        "wild" => p.Game.Depth > 5, "gear" => p.Hero.Worn[0, (int)Slot.Helm] != null && p.Speed > 5 || p.Hero.Worn[0, (int)Slot.Body] != null && p.Speed > 5, _ => throw new ArgumentException("No such moment: " + what),
    };

    static void Save(string file, byte[] pixels)
    {
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        using var f = File.Create(file); new ImageWriter().WritePng(pixels, (int)Renderer.Width, (int)Renderer.Height, ColorComponents.RedGreenBlueAlpha, f);
    }

    /// <summary>`Rider`: the game itself. Keys: W and S more and less, Space sprint, C coast, A and D steer, Enter, Backspace, Down turns round, Up, Tab. J jogs in front of the camera, Shift and J measures anew. `-note FILE` keeps a diary of a jogging try-out, `-free` doesn't wait for the screen.</summary>
    public static int Window(string[] args)
    {
        string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RS Rider"), save = Start.Option(args, "-save") ?? Path.Combine(home, "rider.save");
        using var window = new Window("RS Rider", 1600, 900, args.Contains("-full"), !args.Contains("-free")) { OwnEscape = true, Free = true };
        var needs = Sapien.Engine.Window.Needs();
        using var gpu = new Gpu(false, Start.Option(args, "-card"), needs.names, needs.count);
        window.Attach(gpu);
        var legs = new KeyLegs(); var play = Start.Game(args, legs, save);
        using var foot = new OnFoot(play.Bike, Path.Combine(home, "jog.json"));
        using var note = Start.Option(args, "-note") is { } to ? new FootNote(to, foot, play.Bike) : null;
        var view = new View(gpu, play, 1, foot);
        var clock = Stopwatch.StartNew(); double was = 0;
        while (!window.Closed)
        {
            window.Read();
            bool Down(SDL_Scancode k) => window.Down.Contains(k);
            bool Hit(SDL_Scancode k) => window.Pressed.Contains(k);
            if (Hit(SDL_Scancode.SDL_SCANCODE_J)) { if (Down(SDL_Scancode.SDL_SCANCODE_LSHIFT)) foot.Again(); else foot.Toggle(); }
            bool asks = foot.Now == OnFoot.Page.Ask;
            if (asks && Hit(SDL_Scancode.SDL_SCANCODE_RETURN)) foot.Yes(false); else if (asks && Hit(SDL_Scancode.SDL_SCANCODE_M)) foot.Yes(true);
            if (Hit(SDL_Scancode.SDL_SCANCODE_ESCAPE)) { if (foot.Now != OnFoot.Page.None) foot.Leave(); else if (play.Sheet) play.Sheet = false; else break; }
            (legs.More, legs.Less, legs.Sprint, legs.Coast) = (Down(SDL_Scancode.SDL_SCANCODE_W), Down(SDL_Scancode.SDL_SCANCODE_S), Down(SDL_Scancode.SDL_SCANCODE_SPACE), Down(SDL_Scancode.SDL_SCANCODE_C));
            var s = play.Game.Work is { } w ? w.Way.At(w.Time) : default; (legs.From, legs.To) = (s.From, s.To);
            float left = Down(SDL_Scancode.SDL_SCANCODE_A) || Down(SDL_Scancode.SDL_SCANCODE_LEFT) || Down(SDL_Scancode.SDL_SCANCODE_PAGEUP) ? 1 : 0, right = Down(SDL_Scancode.SDL_SCANCODE_D) || Down(SDL_Scancode.SDL_SCANCODE_RIGHT) || Down(SDL_Scancode.SDL_SCANCODE_PAGEDOWN) ? 1 : 0;
            play.Bike.Steer(right - left, Down(SDL_Scancode.SDL_SCANCODE_B) ? 1 : 0);
            if (!asks) foreach (var (key, press) in Keys) if (Hit(key)) play.Bike.Press(press);
            double now = clock.Elapsed.TotalSeconds, before = was; float dt = (float)Math.Min(now - was, 0.1); was = now;
            play.Bike.Pump(now); foot.Step(dt); play.Step(dt); view.Frame(dt, window); note?.Frame((float)(now - before));
        }
        view.Finish();
        play.Keep();
        return 0;
    }
    static readonly (SDL_Scancode, Press)[] Keys =
    [
        (SDL_Scancode.SDL_SCANCODE_RETURN, Press.Ok), (SDL_Scancode.SDL_SCANCODE_E, Press.Ok), (SDL_Scancode.SDL_SCANCODE_BACKSPACE, Press.Back), (SDL_Scancode.SDL_SCANCODE_DOWN, Press.UTurn), (SDL_Scancode.SDL_SCANCODE_UP, Press.Up),
        (SDL_Scancode.SDL_SCANCODE_Q, Press.Action1), (SDL_Scancode.SDL_SCANCODE_F, Press.Action2), (SDL_Scancode.SDL_SCANCODE_TAB, Press.Map),
    ];
}
