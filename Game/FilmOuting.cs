namespace Rider.Game;

/// <summary>`Rider film-outing OUT -grey [-ui 0..2] [-only home,ride]`: two hours ready on the first page, the window of an outing, riding one alone and in company, leaving it, and its end.</summary>
static class FilmOuting
{
    [Verb("film-outing")]
    static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); string[]? only = Start.Option(args, "-only")?.Split(',');
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var legs = new KeyLegs(); var who = new Somebody("film", 200, 75, 0.7f, 1); var play = Start.Game([.. args, "-ftp", "200"], legs, null); var robot = new RouteRobot(play, legs, who, 2);
        var wants = new Old.Wants { Size = int.Parse(Start.Option(args, "-ui") ?? "1"), Met = true }; var begin = new Begin(play.Bike, null, legs, Mode.Bike) { Play = play, Wants = wants, Hero = play.Hero, Grey = play.Level == null }; begin.Show(); begin.Ready = true; play.Hero.Name = "Steve";
        var view = new View(gpu, play, 0, null, begin, wants); var r = play.Routes; bool Until(Func<bool> done, double most = 9000) { for (double end = play.Time + most; play.Time < end;) { if (done()) return true; robot.Step(); play.Bike.Pump(play.Time); play.Step(1 / 60f); } return done(); }
        void Take(string name) { if (only != null && !only.Contains(name)) return; for (int i = 0; i < 40; i++) { robot.Step(); play.Bike.Pump(play.Time); play.Step(1 / 60f); view.Screen.Frame(default, 1 / 60f, default); } for (int i = 0; i < 5; i++) view.Frame(1 / 30f, null); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }

        Take("home"); begin.Other(begin.Deeds[0]); Take("home-another"); begin.Go(true, begin.Deeds[0]); for (int i = 0; i < 200 && begin.Open; i++) { begin.Step(1 / 30f); view.Screen.Frame(default, 1 / 30f, default); }
        if (!Until(() => r.Outing != null && r.Now == RouteRide.Stage.On, 200)) { Console.WriteLine("WRONG  it never began"); return 1; } Until(() => r.Clock > 6); Take("begun"); play.Hero.Quests.Clear(); play.Fresh(); if (Until(() => play.Beside is { Fight: true }, 900)) Take("meanwhile"); if (Until(() => play.Choices.Length > 0, 1200)) Take("asked"); Until(() => r.Clock > 1500 && r.Track!.On(Lies.Hill, r.Metres) != null); Take("hill"); int at = r.Track!.LapAt(r.Metres); Until(() => r.Track!.LapAt(r.Metres) > at); Until(() => false, 1); Take("stretch");
        r.Leave(); play.Menu.Open(); Take("window"); play.Menu.Close(); play.JustRide(); play.SetOut(r.Outings.First(o => o.Company)); Until(() => play.Company != null && r.Clock > 90); Take("company"); if (Until(() => play.Said != null && play.Beside != null, 900)) Take("company-talk"); r.Leave(); play.Adventure(); play.Card = null;
        r.Book.Chosen = r.Outings[1].Id; play.SetOut(r.Outings[1]); Until(() => r.Last != null); bool home = r.Last != null; Until(() => false, 1); Take("end"); r.LastUntil = 0; if (play.Game.Journal.All.Values.FirstOrDefault(q => play.Game.Journal.Finished(q.Id) && q.Steps.Any(s => Play.Said1(play.Hero, s) != null)) is { } q) { view.Screen.Show(Old.Pane.Journal, q.Id); Take("journal"); } view.Finish(); return home ? 0 : 1;
    }
}
