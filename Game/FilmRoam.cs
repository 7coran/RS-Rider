namespace Rider.Game;

/// <summary>`Rider film-roam OUT -grey [-ui 0..2] [-only home,free]`: the two kinds of adventure on the first page, free-roam on the road, what drops a goal, and a preset adventure from its beginning to its end.</summary>
static class FilmRoam
{
    [Verb("film-roam")]
    static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); string[]? only = Start.Option(args, "-only")?.Split(',');
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs(); var play = Start.Game([.. args, "-ftp", "200"], legs, null); play.Guided = false;
        var wants = new Old.Wants { Size = int.Parse(Start.Option(args, "-ui") ?? "1"), Letters = Old.Asked.Wants(args).Letters, Met = true }; var begin = new Begin(play.Bike, null, legs, Mode.Bike) { Play = play, Wants = wants, Hero = play.Hero, Grey = play.Level == null }; begin.Show(); begin.Ready = true; play.Hero.Name = "Steve";
        var view = new View(gpu, play, 0, null, begin, wants); void Ride(double seconds) { for (double end = play.Time + seconds; play.Time < end;) { (legs.Effort, legs.From, legs.To) = play.Unmoved(); if (legs.Effort == 0) legs.Effort = 0.7f; play.Bike.Pump(play.Time); play.Step(1 / 30f); view.Screen.Frame(default, 1 / 30f, default); } }
        void Take(string name) { if (only != null && !only.Contains(name)) return; for (int i = 0; i < 5; i++) view.Frame(1 / 30f, null); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        void Into() { for (int i = 0; i < 200 && begin.Open; i++) { begin.Step(1 / 30f); view.Screen.Frame(default, 1 / 30f, default); } }

        Take("home"); wants.Roams = true; Take("home-free"); begin.Go(true); Into(); if (!play.Roaming) { Console.WriteLine("WRONG  no free-roam"); return 1; } Ride(20); Take("free"); view.Screen.Next(); Take("free-next"); view.Screen.Next();
        play.Roam(false); Ride(2); Take("goal"); view.Screen.Next(); Take("goal-next"); view.Screen.Next();
        play.Presets()[1].Go(); Ride(20); Take("preset"); bool feet = false; for (int i = 0; i < 9000 && play.Ended == null; i++) { feet = play.Tour.Held; if (feet) play.Tour.GoOn(); Guide(); Ride(1); } Ride(1); Take("ended"); return play.Ended == null ? 1 : 0;
        void Guide() => play.Guided = true;
    }
}
