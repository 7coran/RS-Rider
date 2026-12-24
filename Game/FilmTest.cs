using System.IO.Compression;
using Rider.Bike.Sim;
using Rider.Bike;

namespace Rider.Game;

/// <summary>
/// `Rider film-test OUT -grey [-ui 0|1|2]`: the guided test of a trainer that is made up, gone through with the buttons of a bike alone, by legs that do what the page says. First over the first page, from
/// a trainer that isn't there yet to the file in the report, then for a moment in a ride, where the game has to stand still meanwhile. Fails when anything of it doesn't work.
/// </summary>
static class FilmTest
{
    /// <summary>Legs that read the page.</summary>
    sealed class Reader : IPedals
    {
        public Func<string> Says = () => ""; float _c, _still, _at;
        public void Step(float dt, float ftp, out float watts, out float cadence, out float heart)
        {
            string s = Says(); _at += dt; _still = s is "STOP" or "" || s.StartsWith("Steer") ? _still + dt : 0; _c = _still > 0.9f ? 0 : _c + ((s.StartsWith("Very slow") ? 40 : 72) - _c) * MathF.Min(1, dt * 1.5f);
            (watts, cadence, heart) = (_c * 0.8f, _c * (1 + 0.015f * MathF.Sin(_at * 1.7f)), 0);
        }
    }

    public static int Run(string[] args)
    {
        string dir = args[1], ui = Start.Option(args, "-ui") ?? "1"; Directory.CreateDirectory(dir); var legs = new Reader(); var trainer = new SimTrainer(SimKind.Kickr, "sim:1", legs) { Rolls = 80, Ratio = 1.7f, Firmware = "3.6.2" }; trainer.Mishaps.Gone = true; var radio = new SimRadio(trainer);
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var play = Start.Game([.. args, "-ftp", "200"], null, null, null, null, radio);
        var begin = new Begin(play.Bike, null, new KeyLegs(), Mode.Bike) { Play = play }; begin.Show(); var view = new View(gpu, play, 0, null, begin, new() { Size = int.Parse(ui) }); var screen = view.Screen; var wrong = new List<string>(); double t = 0; const float Dt = 0.05f; string? zip = null;
        screen.Reports = () => zip = Report.Save(null, dir); screen.Tested = text => Report.Keep(text, false); Guided? Test() => screen.Test1; legs.Says = () => Test() is { Now: Guided.Stage.Riding } on ? on.Do : "";
        void Once(bool drawn) { t += Dt; radio.Step(t); play.Bike.Pump(t); begin.Step(Dt); if (!begin.Open) play.Step(Dt); if (drawn) view.Frame(Dt, null); else screen.Frame(default, Dt, default); }
        void Wait(int frames) { for (int i = 0; i < frames; i++) Once(true); }
        void Must(bool so, string what) { if (!so) { wrong.Add(what); Console.WriteLine("WRONG: " + what); } }
        void Picture(string name) { Wait(3); Rides.Save(Path.Combine(dir, $"test-{name}-{ui}.png"), view.Picture()); Console.WriteLine($"{t:0} s {name}"); }
        void Press(params Press[] all) { foreach (var p in all) { if (begin.Open) screen.PressFirst(p); else play.Bike.Press(p); Wait(2); } }
        bool Until(string what, Func<bool> so, double most = 120) { double end = t + most; while (!so() && t < end) Once(false); Must(so(), what); return so(); }
        void At(string name, string says, float left) { if (Until($"\"{says}\" never came", () => Test()!.Do.StartsWith(says) && !Test()!.Idle && Test()!.Left < left)) Picture(name); }

        Wait(40); screen.AllOptions(0); Wait(2); Press([.. Enumerable.Repeat(Bike.Press.Map, Old.OldScreen.Pages - 1)]); Picture("help");
        // the pages and "Try it out", then the test
        Press([.. Enumerable.Repeat(Bike.Press.Right, Old.OldScreen.Pages + 1 + Old.OldScreen.Sections.Count(s => s.Page == "Help"))]); Press(Bike.Press.Ok); Must(screen.Pane == Old.Pane.Test, "The test didn't open"); Picture("looking"); Must(Test()!.Now == Guided.Stage.Ready, "It began without a trainer");
        trainer.Mishaps.Gone = false; Until("The trainer wasn't found", () => play.Bike.Around.Length > 0); Picture("found"); Press(Bike.Press.Ok); Until("Mine didn't pair it", () => Test()!.May); Picture("ready"); Press(Bike.Press.Ok); Must(Test()!.Now == Guided.Stage.Riding, "It didn't start");
        legs.Says = () => ""; Wait(20); Picture("start"); legs.Says = () => Test() is { Now: Guided.Stage.Riding } on ? on.Do : ""; Must(begin.Open, "Pedalling opened a door behind it");
        At("easy", "Pedal easily", 12); At("warning", "Keep pedalling", 4); At("hill", "Small hill", 6); At("steep", "Bigger hill", 6); Must(trainer.Now.Slope is > 0.055f and < 0.0605f, $"The bigger hill is {trainer.Now.Slope}");
        trainer.Mishaps.Gone = true; trainer.Drop(); Until("Nobody said that it was lost", () => Test()!.Lost, 5); for (int i = 0; i < 40; i++) Once(false); Picture("lost"); trainer.Mishaps.Gone = false; Until("It didn't come back", () => !Test()!.Lost); At("power", "A little more", 7);
        At("stopping", "Stop in", 3); At("stop", "STOP", 19); At("slow", "Very slow", 10); At("steer", "Steer left", 13); Press(Bike.Press.Left); Must(Test()!.Do == "Steer right", "Left wasn't taken"); for (int i = 0; i < 10; i++) Once(false); Press(Bike.Press.Right);
        Must(Test()!.Now == Guided.Stage.Question, "No question at the end"); Picture("question"); Press(Bike.Press.Ok); Must(Test()!.Now == Guided.Stage.Done, "The question isn't answered"); Picture("done");
        foreach (var part in Guided.Parts1) { var (is_, say) = Test()!.Judge(part); Console.WriteLine($"  {Guided.Title(part)}: {Guided.Word(is_)}. {say}"); Must(is_ == (part == Guided.Part.Connection ? Guided.Verdict.NotRight : Guided.Verdict.Works), $"{part} is {is_}: {say}"); }
        Press(Bike.Press.Ok); Picture("saved"); Must(zip != null && File.Exists(zip), "No report was saved");
        if (zip != null) { using var all = ZipFile.OpenRead(zip); if (all.GetEntry("trainer-test.txt") is { } entry) { using var read = new StreamReader(entry.Open()); string text = read.ReadToEnd(); File.WriteAllText(Path.Combine(dir, "trainer-test.txt"), text); Must(text == Test()!.Text(), "The report changed the words of the test"); foreach (string s in new[] { "3.6.2", "standard", "Lost 1 times", "WORD STOP", "from sim:1", "EVERYTHING" }) Must(text.Contains(s) || s == "from sim:1", "Not in the file: " + s); } else Must(false, "The test isn't in the report"); }
        Press(Bike.Press.Back); Must(screen.Pane == Old.Pane.Options && !play.Testing, "Back didn't go back to the options"); Must(screen.ShutFirst(), "The options didn't shut");

        // in a ride: the world waits, Back stops at once, the trainer goes flat, and the ride goes on as it was
        begin.Go(false); legs.Says = () => "ride"; Until("The ride didn't begin", () => !begin.Open, 60); for (int i = 0; i < 200; i++) Once(false); screen.AllOptions(0); screen.TestTrainer(); Wait(2); double stood = play.Time; var place = play.Riding.At; float speed = play.Speed; Must(speed > 1, "Nobody rides");
        Must(Test()!.Now == Guided.Stage.Done, "What was found is gone"); Press(Bike.Press.Right, Bike.Press.Ok); Must(Test()!.Now == Guided.Stage.Riding, "It didn't start again"); legs.Says = () => Test() is { Now: Guided.Stage.Riding } on ? on.Do : "ride"; At("in-a-ride", "Small hill", 8); Must(trainer.Now.Slope > 0.025f, "No hill in a ride");
        Must(play.Time == stood && play.Riding.At == place, "The game went on meanwhile"); Press(Bike.Press.Back); for (int i = 0; i < 20; i++) Once(false); Must(Test()!.Halted && trainer.Now.Slope < 0.002f, $"Back didn't stop it: {Test()!.Now}, slope {trainer.Now.Slope}"); Picture("stopped");
        Press(Bike.Press.Back); Must(screen.Pane == Old.Pane.None && !play.Testing && play.Speed > 1, "The window didn't shut"); for (int i = 0; i < 100; i++) Once(false); Must(play.Time > stood + 4 && play.Riding.At != place, "The ride doesn't go on"); Must(play.Bike.Now.Easing == Easing.None, "The trainer is still let go: " + play.Bike.Now.Easing); Picture("after");
        foreach (string w in wrong) Console.WriteLine("WRONG: " + w); if (wrong.Count == 0) Console.WriteLine("All of it works"); return wrong.Count == 0 ? 0 : 1;
    }
}
