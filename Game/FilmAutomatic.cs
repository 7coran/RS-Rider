using Rider.Bike;
using Rider.Bike.Pack;
using Sapien.Engine;
using Pace1 = Rider.Bike.Pack.Level;

namespace Rider.Game;

/// <summary>`Rider film-auto OUT [-grey] [-ui 0,1,2] [-group hard] [-only four,front] [-tell]`: pictures of the automatic ride, from the first page to a game beside the ride. Somebody made up pedals; nothing here says how it feels.</summary>
static class FilmAutomatic
{
    [Verb("film-auto")]
    static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var only = Start.Option(args, "-only")?.Split(',').ToHashSet(); var sizes = (Start.Option(args, "-sizes") ?? "0,1,2").Split(',').Select(int.Parse).ToArray(); var (p, legs) = RouteTrial.Game(args, new("film", 200, 75, 0.6f, 1), 40, 3);
        var wants = Old.Asked.Wants(args); wants.Group = Enum.Parse<Pace1>(Start.Option(args, "-group") ?? "Steady", true); p.Group = wants.Group; var begin = new Begin(p.Bike, null, legs, Mode.Bike) { Ready = true, Play = p, Hero = p.Hero, Wants = new() { Met = true, Adventures = false } }; var view = new View(gpu, p, 0, null, begin, wants);
        const float dt = 1 / 60f; double from = 0; int wrong = 0; float effort = .6f; Func<float>? push = null; int usual = wants.Size; bool tell = args.Contains("-tell"); begin.Show(); Still("home");
        begin.Go(false); for (int i = 0; i < 600 && begin.Open; i++) begin.Step(dt); p.Bike.Pretend = legs; for (int i = 0; i < 120; i++) Once(); Take("before"); p.Automatic(wants.Group); var g = p.Side = new(11, n => wants.SideBest.GetValueOrDefault(n), (n, s) => wants.SideBest[n] = s); from = p.Time; SideExtra.Offered(p, g);
        // the legs do what the bar asks, a little late, unless a picture wants something else
        void Once()
        {
            var need = p.Need; float want = push?.Invoke() ?? (p.Company == null ? .6f : (need.Low + MathF.Min(need.High, 2)) / 2); effort += (Math.Clamp(want, 0, 1.6f) - effort) * dt / 1.5f; legs.Effort = want <= 0 ? 0 : effort; p.Bike.Steer(0); p.Bike.Pump(p.Time); p.Step(dt); p.SideStep(dt, view.Screen.Pane == Old.Pane.None);
        }
        bool Until(string what, Func<bool> done, double seconds = 600) { double end = p.Time + seconds; while (!done() && p.Time < end) { Once(); if (tell && (int)(p.Time * 60) % 600 == 0 && p.Company is { } w) Console.WriteLine($"        {(p.Time - from) / 60:0.0} min, {p.Speed * 3.6f:0} km/h, {p.Now.Watts:0} W, slope {p.Routes.Slope:P0}, dropped {w.Pack!.Tail - w.You.Metres:0} m, group at {w.Pack.Pace * 3.6f:0} km/h, waits {w.Waits}; {p.Need.Low * 200:0} to {p.Need.High * 200:0} W, {p.Need.Says}"); } if (done()) return true; Console.WriteLine($"never   {what}"); wrong++; return false; }
        void Still(string name) { if (only != null && !only.Contains(name)) return; foreach (int ui in sizes) { wants.Size = ui; for (int i = 0; i < 40; i++) view.Frame(.05f, null); Shot(name, ui); } wants.Size = usual; }
        void Take(string name)
        {
            if (only != null && !only.Contains(name)) return; view.Cut(); for (int i = 0; i < 12; i++) { Once(); view.Frame(i < 4 ? .4f : dt, null); }
            foreach (int ui in name is "four" or "game" or "options" or "tabs" ? sizes : [usual]) { wants.Size = ui; Shot(name, ui); } wants.Size = usual; if (p.Company is not { } with) return; var me = with.You; var pack = with.Pack!;
            Console.WriteLine($"        {me.Seat}, wind {me.Share:P0}, {p.Speed * 3.6f:0} km/h, {p.Now.Watts:0} W, others {pack.All.Min(m => m.Metres) - me.Metres:0} to {pack.All.Max(m => m.Metres) - me.Metres:0} m; {p.Need.Call}: {p.Need.For}. {p.Need.Says}");
            // nobody inside somebody else: a bike is 1.7 m long and a rider half a metre wide
            foreach (var a in pack.All) foreach (var b in pack.All) if (a.Metres > b.Metres && a.Metres - b.Metres < 1.6 && MathF.Abs(a.Across - b.Across) < .4f) Console.WriteLine($"        {a.Name} is inside {b.Name}: {a.Metres - b.Metres:0.0} m ahead, {MathF.Abs(a.Across - b.Across):0.00} m beside");
        }
        void Shot(string name, int ui) { view.Frame(.05f, null); view.Load(); for (int i = 0; i < Math.Max(3, view.Settles); i++) view.Frame(.021f, null); Rides.Save(Path.Combine(dir, $"auto-{name}{(ui == usual ? "" : ui == 0 ? "-small" : ui == 1 ? "-usual" : "-large")}.png"), view.Picture()); Console.WriteLine($"{name,-8}{(p.Time - from) / 60:0.0} minutes"); }

        Until("a minute", () => p.Time - from > 60); g.Leave(); Take("one"); Until("four minutes", () => p.Time - from > 240); g.Leave(); Take("four"); bool Quiet() => p.Company is { Waits: false } && !g.Shown;
        // sheltered, then in the front, then dropped, then on one foot
        if (Until("a sheltered place", () => Quiet() && p.Company!.You is { Share: < .72f, Behind: not null })) Take("behind");
        push = () => 1.05f; if (Until("the front", () => Quiet() && p.Company!.You.Seat == Seat.Front, 900)) { push = null; for (int i = 0; i < 90; i++) Once(); Take("front"); }
        push = () => .22f; if (Until("dropped back", () => Quiet() && p.Company!.Pack!.Tail - p.Company.You.Metres > 9)) Take("back"); push = null; Until("together again", () => p.Company!.Pack!.Tail - p.Company.You.Metres < 1, 240); Until("eight minutes", () => p.Time - from > 480 && Quiet()); Take("eight");
        push = () => 0; if (Until("they wait", () => p.Company is { Waits: true })) { for (int i = 0; i < 240; i++) Once(); Take("waits"); } push = null; Until("on again", () => p.Speed > 5); for (int i = 0; i < 900; i++) Once();
        if (Until("a game", () => g.Stage == PastimeStage.Offer && g.Left < 8, 1500)) Take("game"); g.Leave(); if (only?.Contains("chess") == true) { if (Until("a puzzle", () => { if (g.Stage == PastimeStage.Offer && g.Guest == null) g.Leave(); return g.Guest != null && g.Left < 8; }, 6000)) { Take("offers"); g.Press(Press.Right); for (int i = 0; i < 60; i++) view.Frame(.05f, null); Take("chess"); Console.WriteLine($"        the board is open: {p.Chess.Wanted}"); p.Chess.Shut(); view.Frame(.05f, null); Console.WriteLine($"        and after shutting it: {p.Chess.Wanted}"); } } view.Screen.Open(Old.Tab.Inventory); g.Begin(Pastime.Worth); Until("a question", () => g.Stage == PastimeStage.Playing); Take("tabs"); g.Leave(); view.Screen.Toggle(Old.Tab.Inventory); view.Screen.ShowSection("Game", "Automatic ride"); Take("options"); if (view.Screen.TooLong) { wrong++; Console.WriteLine("WRONG  the options are too long"); } return wrong == 0 ? 0 : 1;
    }
}
