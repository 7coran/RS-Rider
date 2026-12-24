namespace Rider.Game;

/// <summary>`Rider film-next OUT -grey [-keys]`: a new rider's first ten minutes from "Adventure" on, a picture for every new sign or line, and the window "What next?" gone through with the buttons of a bike. Fails when one of it doesn't work.</summary>
static class FilmNext
{
    public static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); bool keys = args.Contains("-keys"); double minutes = double.Parse(Start.Option(args, "-minutes") ?? "10"); int most = int.Parse(Start.Option(args, "-pictures") ?? "30");
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs(); var play = Start.Game([.. args, "-ftp", "200"], legs, null); play.ByKeys = keys; var view = new View(gpu, play, 0, null, null, Old.Asked.Wants(args)); var screen = view.Screen; const float dt = 1 / 30f; var wrong = new List<string>(); int n = 0;
        void Ride(int frames, bool drawn = false) { for (int i = 0; i < frames; i++) { (legs.Effort, legs.From, legs.To) = play.Unmoved(); if (!keys && legs.Effort == 0 && play.Game.Doing == Rules.Doing.Riding && !play.Sheet) legs.Effort = 0.7f; play.Bike.Steer(0); play.Bike.Pump(play.Time); play.Step(dt); if (drawn) view.Frame(dt, null); } }
        void Picture(string name) { Ride(5, true); Rides.Save(Path.Combine(dir, $"{n++:00}-{name}.png"), view.Picture()); Console.WriteLine($"{(int)play.Time / 60}:{(int)play.Time % 60:00} {name}"); }
        void Press(params Bike.Press[] all) { foreach (var p in all) { play.Bike.Press(p); Ride(4, true); } }
        void Must(bool so, string what) { if (!so) wrong.Add(what); }

        play.Adventure(); Ride(30, true); Picture("start");
        Press(Bike.Press.Back); Must(screen.Pane == Old.Pane.Next, "Back didn't open the window"); Picture("window"); Press(Bike.Press.Right, Bike.Press.Right); Picture("window-third"); Press(Bike.Press.Back); Must(screen.Pane == Old.Pane.None && !play.Sheet, "Back didn't shut it"); Must(!play.Tour.Goes, "Something began by itself");
        Press(Bike.Press.Back, Bike.Press.Ok); Must(play.Tour is { Goes: true, Quick: true } && screen.Pane == Old.Pane.None, "OK didn't begin the first"); Picture("begun");
        // from now on nothing is pressed: whatever stands on the screen is what a new player has to understand
        string seen = ""; while (play.Time < minutes * 60 && n < most) { Ride(6); string now = $"{play.GoalName}|{play.Said?.Says}|{play.Offer}|{play.Big}|{play.Game.Doing}|{play.Grown?.Skill}"; if (now == seen) continue; bool news = play.Said?.Says != null || play.Game.Doing != Rules.Doing.Riding || play.Big != ""; seen = now; Console.WriteLine($"   {(int)play.Time / 60}:{(int)play.Time % 60:00} [{play.GoalName}: {play.GoalText}] {(play.Said is { } l ? l.Who + ": " + l.Says : "")} {(play.Offer != null ? "Enter: " + play.Offer : "")} {(play.Time < play.BigUntil ? play.Big : "")} {(play.Need.Must ? play.Need.Call : "")}"); if (news) Picture(play.Game.Doing.ToString().ToLowerInvariant()); }
        Must(play.Hero.Quests.Count > 0, "No quest was begun"); foreach (var c in play.Chat) Console.WriteLine($"   chat {(int)c.At / 60}:{(int)c.At % 60:00} {c.Who} {c.Text}");
        view.Finish(); foreach (string w in wrong) Console.WriteLine("WRONG: " + w); return wrong.Count == 0 ? 0 : 1;
    }
}
