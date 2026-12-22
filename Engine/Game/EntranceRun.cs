using System.Diagnostics;
using System.Numerics;
using Sapien.Engine;
using Sapien.Interface;
using Sapien.Player;

namespace Sapien.Game;

/// <summary>
/// The loop before the game's own: the same picture, renderer and world, but only one body and the screens to choose and make it.
/// </summary>
static class EntranceRun
{
    /// <summary>Until a character is chosen. Null: the player left.</summary>
    public static byte? Loop(Window window, Renderer renderer, Entrance entrance, EntranceScreens screens, Stage stage, Way way)
    {
        var watch = Stopwatch.StartNew();
        double before = 0;
        Hands hands;
        window.OwnEscape = true;
        using var plugged = new Pad();
        var pad = new OwnPad(plugged);
        while (entrance.Play == null && !entrance.Left)
        {
            renderer.Ready();
            window.Read();
            if (window.Closed) return null;
            (window.Free, window.Writing) = (true, screens.Typing);
            double now = watch.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(now - before, 0.1);
            pad.Read(window, null, dt);
            hands = EntranceScreens.Read(window, stage);
            before = now;
            // the picture is drawn at 120 a second at most here: nothing is to be aimed at, and the machine may rest
            window.Rest(now + 1 / 120.0 - watch.Elapsed.TotalSeconds);
            Draw(renderer, entrance, screens, stage, way, in hands, dt, window);
        }
        renderer.Finish();
        window.Writing = false;
        return entrance.Play;
    }

    static void Draw(Renderer renderer, Entrance entrance, EntranceScreens screens, Stage stage, Way way, in Hands hands, float dt, Window? window)
    {
        renderer.Quads.Clear();
        var eye = entrance.Frame(dt, screens.Figure, stage.Size);
        screens.Frame(in hands, dt);
        stage.Frame(dt, (int)Renderer.Width, (int)Renderer.Height);
        renderer.Draw(eye, way, window);
    }

    /// <summary>
    /// Without a window, by a script of words apart by semicolons. <c>press=NAME</c> presses what the open screen calls that (create, back, race3, slider0, person0, play),
    /// <c>type=TEXT</c> types, <c>pic=NAME</c> takes a picture, and a body with wishes apart by colons shows it and takes a picture:
    /// <c>redorc_f:armour:turn40;stormelf_f:face:hair_topknot;redorc_m:most;type=Mira;pic=named;press=create</c>. Each goes the way a player's hand would.
    /// </summary>
    public static byte? Script(Renderer renderer, Entrance entrance, EntranceScreens screens, Stage stage, Way way, string script, Action<string, byte[]> save)
    {
        const float Dt = 1 / 60f;
        void Step(in Hands hands = default)
        {
            entrance.Frame(Dt, screens.Figure, stage.Size);
            screens.Frame(in hands, Dt);
            stage.Frame(Dt, (int)Renderer.Width, (int)Renderer.Height);
        }
        // a server far away does not hurry for a script
        void Wait(int steps) { for (int i = 0; i < steps; i++) Step(); var end = Stopwatch.StartNew(); while ((entrance.Busy || !entrance.Ready) && entrance.Play == null && end.Elapsed.TotalSeconds < 30) { Step(); Thread.Sleep(1); } Step(); }
        void Take(string name)
        {
            Wait(90);
            renderer.Cut();
            for (int i = 0; i < 3; i++) Draw(renderer, entrance, screens, stage, way, default, 0f, null);
            renderer.Finish();
            save("entrance_" + name + ".png", renderer.Read());
        }

        Wait(2);
        foreach (string word in script.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Split('=', 2) is [var what, var on])
            {
                if (what == "pic") Take(on);
                else if (what == "type") { Step(new() { Typed = on }); Wait(30); }
                else if (what == "press" && screens.TryFind(on, out var at)) { Step(new() { At = at }); Step(new() { At = at, Down = true }); Step(new() { At = at, Up = true }); Wait(30); }
                else throw new ArgumentException("Nothing on the screen for " + word);
                Console.WriteLine($"{word}: {(entrance.New != null ? "making, name " + (entrance.NameFree ? "free" : entrance.NameTrouble) : $"choosing {entrance.Chosen} of {entrance.Here.Count}, {entrance.Gone.Count} deleted")} {entrance.Trouble}");
                if (entrance.Play != null || entrance.Left) break;
                continue;
            }
            var parts = word.Split(':');
            if (entrance.New == null) entrance.Begin();
            var draft = entrance.New!;
            draft.Even();
            foreach (var f in Figure.All) if (f.BodyName == parts[0]) draft.Choose(f.Race, f.Female);
            Step();
            entrance.Armoured = parts.Contains("armour");
            entrance.Zoomed(-10f);
            entrance.Straight();
            foreach (string wish in parts.Skip(1))
                if (wish == "face") entrance.Zoomed(10f);
                else if (wish is "least" or "most") for (int i = 0; i < Draft.Sliders; i++) draft.Slide(i, wish == "most" ? 1f : 0f);
                else if (wish.StartsWith("turn")) entrance.Turned(float.Parse(wish[4..]));
                else if (wish == "random") entrance.Randomize();
                else if (wish != "armour" && !Pieces.Pick(ref draft.Figure, wish)) throw new ArgumentException("-entrance does not know " + wish);
            screens.ShowDraft();
            Take(word.Replace(':', '_'));
        }
        return entrance.Play;
    }
}
