using Rider.Bike.Sim;

namespace Rider.Game;

/// <summary>`Rider film-options OUT [-try|-parts|-walk]`: the options over the first page, gone through with the buttons of a bike alone: every page is filmed, a hill is made weaker, the trainer's window opened and shut again. With -try only the options and the page where they are tried, with -parts only every part of every page, which is the quick look for whoever wrote one. Fails when one of it doesn't work.</summary>
static class FilmOptions
{
    public static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); var legs = new SimRider("0.6 at 0"); var radio = new SimRadio(new SimTrainer(SimKind.Kickr, "sim:1", legs) { Rolls = 75, Ratio = 2.27f });
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var play = Start.Game([.. args, "-ftp", "200"], null, null, null, null, radio);
        var begin = new Begin(play.Bike, null, new KeyLegs(), Mode.Bike); begin.Show(); using var foot = new OnFoot(play.Bike, Path.Combine(dir, "jog.json"), _ => throw new IOException("no camera is opened here")); var wants = new Old.Wants { Size = int.Parse(Start.Option(args, "-ui") ?? "1") }; var view = new View(gpu, play, 0, foot, begin, wants); var screen = view.Screen; screen.Cameras = () => ["HD Pro Webcam C920", "Integrated Camera"]; screen.Reports = () => "RS Rider report.zip"; double t = 0; var wrong = new List<string>();
        void Wait(int frames) { for (int i = 0; i < frames; i++) { t += 0.05; radio.Step(t); play.Bike.Pump(t); begin.Step(0.05f); view.Frame(0.05f, null); } }
        void Long(double seconds) { for (double to = t + seconds; t < to;) { t += 0.4; radio.Step(t); play.Bike.Pump(t); begin.Step(0.4f); view.Frame(0.4f, null); } }
        void Picture(string name) { Wait(3); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        void Press(params Bike.Press[] all) { foreach (var p in all) { if (!screen.PressFirst(p)) wrong.Add($"{p} went to the first page"); Wait(2); } }
        void Must(bool so, string what) { if (!so) wrong.Add(what); }

        // every part of every page, whoever wrote it: none longer than its page
        void EveryPart()
        {
            foreach (var (page, _, name) in Old.OldScreen.Sections) { screen.ShowSection(page, name); Picture($"part-{page}-{name}".Replace(' ', '-').ToLowerInvariant()); Must(!screen.TooLong, $"\"{name}\" under {page} has more lines than there is room for"); }
            Must(screen.ShutFirst(), "The options didn't shut");
        }

        if (args.Contains("-parts")) { EveryPart(); return Told(); }
        if (!args.Contains("-try") && !args.Contains("-walk"))
        {
            // the only trainer around connects by itself, and one press says that it is somebody else's
            Wait(20); Picture("first-looking"); Wait(80); Must(begin.HasBike && begin.Guessed == "sim:1", "The only trainer didn't connect by itself"); Picture("first-connected");
            begin.Mine(false); Wait(80); Must(!begin.HasBike && begin.Offered != null, "Somebody else's trainer stayed, or isn't asked about"); Picture("first-asks"); begin.Mine(true); Wait(60); Must(begin.HasBike && begin.Guessed == null, "Yes didn't connect it");
            radio.Trouble = "Bluetooth is off or missing on this computer. Switch it on in the Windows settings and start the game again, or play with the keyboard."; play.Bike.Forget("sim:1"); radio.Things(false); Wait(500); Picture("first-trouble"); radio.Trouble = null; Wait(5); Must(begin.Lost, "Nobody helps whoever finds nothing"); Picture("first-lost"); radio.Things(true); play.Bike.Settings.Asks = true; Wait(80); begin.Mine(true);
        }
        Wait(40); Must(!screen.PressFirst(Bike.Press.Map), "The first page didn't get its button"); screen.AllOptions(0); Wait(2);
        foreach (string page in new[] { "bike", "feet", "game", "picture", "sound", "help" }) { Picture("options-" + page); Press(Bike.Press.Map); }
        // six pages, the try-out, devices, then how it feels, and in there the hills
        int others = Old.OldScreen.Sections.Count(p => p.Page == "Bike") - 2; // parts of the bike's page that came after these two, each one press more on the way
        float felt = play.Bike.Settings.HillFeel; Press([.. Enumerable.Repeat(Bike.Press.Right, 8)]); Press(Bike.Press.Ok); Picture("options-feel"); Press([.. Enumerable.Repeat(Bike.Press.Right, 1 + others)]); Picture("options-walked"); Press(Bike.Press.Ok); Must(play.Bike.Settings.HillFeel < felt, $"Hills are still felt at {play.Bike.Settings.HillFeel}");
        screen.AllOptions(0); Wait(2); Press([.. Enumerable.Repeat(Bike.Press.Right, 7)]); Press(Bike.Press.Ok); Press([.. Enumerable.Repeat(Bike.Press.Right, 2 + others), Bike.Press.Ok]); Must(screen.Pane == Old.Pane.Trainer, "The trainer's window didn't open"); Picture("options-trainer");
        Press(Bike.Press.Back); Must(screen.Pane == Old.Pane.Options, "The trainer's window didn't go back"); Must(screen.ShutFirst() && !screen.OverFirst && !screen.ShutFirst(), "Esc didn't shut it"); Picture("options-shut");
        if (args.Contains("-walk")) return Told(); // half a minute: only the way through the bike's windows by button
        // the page where it is all tried: bike, feet and keys, each with somebody made up or the trainer that is there
        screen.TryOut(Bench.With.Bike); Long(6); Picture("try-bike"); Must(screen.OverFirst, "The try-out didn't open over the first page"); Press(Bike.Press.Map); Long(28); Picture("try-feet"); Long(6); Picture("try-feet-aside"); Press(Bike.Press.Map); Long(6); Picture("try-keys"); Must(screen.ShutFirst() && !screen.OverFirst, "The try-out didn't shut");
        screen.AllOptions(1); Wait(2); Press([.. Enumerable.Repeat(Bike.Press.Right, 8)]); Press(Bike.Press.Ok); Picture("options-feet-feel"); Press(Bike.Press.Back);
        EveryPart();
        // the statistics lie over the first page in the same way
        screen.AllStatistics(1); Wait(2); Press(Bike.Press.Map); Picture("options-statistics"); Must(screen.OverFirst && screen.ShutFirst() && !screen.OverFirst, "The statistics didn't open over the first page and shut again");
        return Told();
        int Told() { foreach (string w in wrong) Console.WriteLine("WRONG: " + w); return wrong.Count == 0 ? 0 : 1; }
    }
}
