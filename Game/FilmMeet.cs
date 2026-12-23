using Rider.Bike.Sim;

namespace Rider.Game;

/// <summary>`Rider film-meet OUT [-only who,how,how-keys]`: the pages of a first start, one picture each, with a trainer that is made up, and the page of somebody who comes back.</summary>
static class FilmMeet
{
    public static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Sapien.Engine.Renderer.Width, Sapien.Engine.Renderer.Height) = (size[0], size[1]);
        var trainer = new SimTrainer(SimKind.Kickr, "sim:1", new SimRider("0.6 at 85")); var radio = new SimRadio(trainer); string[]? only = Start.Option(args, "-only")?.Split(',');
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var play = Start.Game([.. args, "-ftp", "200"], null, null, null, null, radio);
        var wants = new Old.Wants(); var begin = new Begin(play.Bike, null, new KeyLegs(), Mode.Bike) { Wants = wants, Hero = play.Hero, Grey = play.Level == null }; begin.Show(); begin.Meet(); var view = new View(gpu, play, 0, null, begin, wants); view.Screen.Reports = () => null; double t = 0;
        void Run(int frames, bool draws) { for (int i = 0; i < frames; i++) { t += 1 / 30d; radio.Step(t); play.Bike.Pump(t); if (draws) view.Frame(1 / 30f, null); else view.Screen.Frame(default, 1 / 30f, default); } }
        void Shot(string name) { if (only != null && !only.Contains(name)) return; view.Cut(); view.Frame(1, null); Thread.Sleep(60); Run(play.Level == null ? 5 : 2, true); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        // the interface as it is at this moment, without letting time pass
        void Still(string name) { if (only != null && !only.Contains(name)) return; view.Frame(1 / 30f, null); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        bool grey = play.Level == null, good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }

        Good("the first question is how somebody rides", begin is { Page: Page.How, New: true, Writing: false });
        view.Frame(0.1f, null); view.Load(); begin.Ready = true; Run(120, false); Shot("how");
        // no bike: the sign falls, is whole for a moment, breaks, and hangs there until a bike is chosen after all
        begin.Press(Bike.Press.Right); int bangs = 0; view.Screen.Slams = () => bangs++; Run(9, draws: grey); Still("how-falls"); Run(3, grey); Still("how-slam"); Run(90, false); Shot("how-foot"); begin.Press(Bike.Press.Right); Run(30, false); Shot("how-keys"); Good("the sign hits once", bangs == 1);
        begin.Next(); Good("then who they are", begin is { Page: Page.Who, Writing: true }); begin.Type("Ste!ve", false); begin.Type(null, true); begin.Type("e the Great One", false); Good($"a name of at most twelve letters: {play.Hero.Name}", play.Hero.Name == "Steve the Gr"); Run(60, false); Shot("who-pedestrian");
        Good("Esc goes back", begin.Back() && begin.Page == Page.How); begin.Choose(Mode.Bike); Run(60, false); play.Bike.Look(true); Run(90, false); Good("the trainer is found", begin.Offered != null); Shot("how-found"); begin.Next(); Run(200, false); Good("one press pairs it", begin.HasBike); Shot("how-ready");
        begin.Next(); Shot("who"); begin.Press(Bike.Press.UTurn); begin.Press(Bike.Press.Right); Good("the keys change the body", wants.Who == Guise.All[1 % Guise.All.Length]); begin.Surprise(); wants.Body = Guise.All[^1].Id; Shot("who-other"); foreach (var guise in Guise.All) { (wants.Body, wants.Chosen) = (guise.Id, null); Shot("who-" + guise.Id); } begin.Row = 2; Shot("who-face");
        begin.Next(); Good("on to the legs", begin.Page == Page.Legs); Shot("legs"); begin.Next(); Shot("plays"); Good("nothing began yet", begin is { Page: Page.Plays, New: true, Open: true });
        begin.Step(); Good("whoever pedals on the last page rides", begin is { Open: false, New: false, Began: true }); begin.Show(); Good("and comes back to the one page", begin.Page == Page.Home); Shot("home"); begin.Choose(Mode.Keys); Run(90, false); Shot("home-keys");
        return good ? 0 : 1;
    }
}
