using Rider.Bike.Sim;

namespace Rider.Game;

/// <summary>`Rider film-meet OUT [-only home,who,legs]`: the first page and the two that an adventure asks, one picture each, with a trainer that is made up, and the page of somebody who comes back.</summary>
static class FilmMeet
{
    public static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Sapien.Engine.Renderer.Width, Sapien.Engine.Renderer.Height) = (size[0], size[1]);
        var trainer = new SimTrainer(SimKind.Kickr, "sim:1", new SimRider("0.6 at 85")); var radio = new SimRadio(trainer); string[]? only = Start.Option(args, "-only")?.Split(',');
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var play = Start.Game([.. args, "-ftp", "200"], null, null, null, null, radio);
        var wants = new Old.Wants { Size = int.Parse(Start.Option(args, "-ui") ?? "1") }; var begin = new Begin(play.Bike, null, new KeyLegs(), Mode.Bike) { Play = play, Wants = wants, Hero = play.Hero, Grey = play.Level == null }; begin.Show(); begin.Meet(); var view = new View(gpu, play, 0, null, begin, wants); view.Screen.Reports = () => null; double t = 0;
        void Run(int frames, bool draws) { for (int i = 0; i < frames; i++) { t += 1 / 30d; radio.Step(t); play.Bike.Pump(t); if (draws) view.Frame(1 / 30f, null); else view.Screen.Frame(default, 1 / 30f, default); } }
        void Shot(string name) { if (only != null && !only.Contains(name)) return; view.Cut(); view.Frame(1, null); Thread.Sleep(60); Run(play.Level == null ? 5 : 2, true); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        // the interface as it is at this moment, without letting time pass
        void Still(string name) { if (only != null && !only.Contains(name)) return; view.Frame(1 / 30f, null); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        bool grey = play.Level == null, good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }

        // only where a picture takes no minute: the screen is painted when the picture is
        void Key(Bike.Press press, int times = 1) { if (!grey) return; Run(1, true); for (int i = 0; i < times; i++) { if (!view.Screen.PressFirst(press)) begin.Press(press); for (int k = 0; k < 100 && (k < 2 || view.Screen.Behind); k++) { Thread.Sleep(10); Run(1, true); } } }
        void Over() { begin.Step(); Good("nothing keeps the rider any more", begin is { Open: false, Began: true, New: false }); }

        Good("everything starts on one page", begin is { Page: Page.Home, New: true, Writing: false }); view.Frame(0.1f, null); view.Load(); Shot("home-loads"); begin.Ready = true; Run(120, false); Shot("home");
        // no bike: the sign falls, is whole for a moment, breaks, and hangs there until a bike is chosen after all
        begin.Choose(Mode.Foot); int bangs = 0; view.Screen.Slams = () => bangs++; Run(9, grey); Still("foot-falls"); Run(3, grey); Still("foot-slam"); Run(90, false); Shot("foot"); Good("the sign hits once", bangs == 1);
        begin.Choose(Mode.Bike); Run(60, false); play.Bike.Look(true); Run(90, false); Good("the trainer is found", begin.Offered != null); Shot("home-found"); begin.Mine(true); Run(200, false); Good("one press pairs it", begin.HasBike); Shot("home-ready");
        // from the handlebar alone: along the doors, down into what they offer, and through
        Key(Bike.Press.Right); Key(Bike.Press.Down, 2); Shot("home-keys"); Key(Bike.Press.Up, 2); Key(Bike.Press.Ok); if (!grey) begin.Go(true); Good("the second door asks who goes on an adventure", begin is { Page: Page.Who, Writing: true, Asks: true, Adventures: true });
        begin.Type("Ste!ve", false); begin.Type(null, true); begin.Type("e the Great One", false); Good($"a name of at most twelve letters: {play.Hero.Name}", play.Hero.Name == "Steve the Gr"); Shot("who");
        begin.Press(Bike.Press.UTurn); begin.Press(Bike.Press.Right); Good("the keys change the body", wants.Who == Guise.All[1 % Guise.All.Length]); begin.Surprise(); wants.Body = Guise.All[^1].Id; Shot("who-other"); foreach (var guise in Guise.All) { (wants.Body, wants.Chosen) = (guise.Id, null); Shot("who-" + guise.Id); } begin.Row = 2; Shot("who-face");
        begin.Press(Bike.Press.Ok); Good("then how hard", begin is { Page: Page.Legs, Waiting: false, Open: true }); Run(5, false); Shot("legs"); Good("Esc goes back a page at a time", begin.Back() && begin.Page == Page.Who && begin.Back() && begin.Page == Page.Home && !begin.Back());
        Key(Bike.Press.Ok); if (!grey) begin.Go(true); Good("a name is asked only once", begin.Waiting); Over(); Good("an adventure it is", !play.JustRiding);
        begin.Show(); Run(30, false); Good("whoever comes back finds both doors", begin is { Page: Page.Home, Open: true, New: false }); Shot("back"); for (int i = 0; i < 100 && begin.Open; i++) { Run(1, false); begin.Step(1 / 30f); if (i == 45) Shot("back-pedals"); } Good("three seconds of pedalling open the last one", !begin.Open);
        begin.Show(); begin.Go(false); Over(); Good("and the other one only rides", play.JustRiding && (play.Wish != null || play.Routes.Now != RouteRide.Stage.None));
        begin.Show(); Good("something to ride and something to do is offered", begin.Rides.Length > 0 && begin.Deeds.Length > 0); foreach (var it in begin.Rides.Concat(begin.Deeds)) Good($"\"{it.Name}\" fits its line: {it.Line}", it.Name.Length <= 38 && it.Line.Length <= 48 && view.Screen.Knows(it.Icon));
        begin.Go(false, begin.Rides[0]); Over(); Good("a ride starts from the page itself", play.Routes.Now != RouteRide.Stage.None || play.Wish != null);
        return good ? 0 : 1;
    }
}
