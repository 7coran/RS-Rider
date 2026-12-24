using Rider.Bike;
using Sapien.Engine;
using Pace1 = Rider.Bike.Pack.Level;

namespace Rider.Game;

/// <summary>`Rider film-jump OUT [-grey] [-size 1920x1080]`: the quick menu on each kind of ride, in all three sizes of the interface, and the sign that takes somebody back.</summary>
static class FilmJump
{
    [Verb("film-jump")]
    static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var (p, legs) = RouteTrial.Game(args, new("film", 200, 75, 0.6f, 1), 40, 3); p.Guided = false; int wrong = 0;
        var wants = Old.Asked.Wants(args); var begin = new Begin(p.Bike, null, legs, Mode.Bike) { Ready = true, Play = p, Hero = p.Hero, Wants = new() { Met = true, Adventures = false } }; var view = new View(gpu, p, 0, null, begin, wants);
        const float dt = 1 / 60f; begin.Show(); begin.Go(false); for (int i = 0; i < 600 && begin.Open; i++) begin.Step(dt); p.Bike.Pretend = legs; p.Side = new(11) { Offers = false }; SideExtra.Offered(p, p.Side); var j = p.Jump; j.Clear = () => view.Screen.Pane == Old.Pane.None;
        void Ride(double seconds) { for (double t = 0; t < seconds; t += dt) { var (e, from, to) = p.Unmoved(); (legs.Effort, legs.From, legs.To) = (e, from, to); p.Bike.Steer(0); p.Bike.Pump(p.Time); p.Step(dt); p.SideStep(dt, true); j.Step(dt); } }
        void Must(bool ok, string what) { if (ok) return; Console.WriteLine("WRONG  " + what); wrong++; }
        void Shot(string name, params int[] sizes)
        {
            view.Cut(); int usual = wants.Size; foreach (int ui in sizes.Length == 0 ? [usual] : sizes) { wants.Size = ui; for (int i = 0; i < 6; i++) view.Frame(i < 3 ? .3f : dt, null); view.Load(); for (int i = 0; i < Math.Max(3, view.Settles); i++) view.Frame(.021f, null); Rides.Save(Path.Combine(dir, $"jump-{name}{(ui == usual ? "" : ui == 0 ? "-small" : "-large")}.png"), view.Picture()); } wants.Size = usual;
        }
        p.Automatic(Pace1.Steady); Ride(40); j.Hears(Control.Keys); Shot("sign"); j.Open(); Shot("group", 0, 1, 2);
        p.Bike.Press(Press.Left); Ride(0.4); p.Bike.Press(Press.Left); Ride(0.1); Shot("bar"); j.Take(Array.FindIndex(j.Rows, r => r.Away)); Ride(12); j.Hears(Control.Keys); Must(j.Away, "nothing began"); Shot("away", 0, 1, 2); j.Open(); Shot("away-menu"); j.Close(); j.Back(); Ride(3); Must(p.Company != null, "no group afterwards");
        p.JustRide(); p.Routes.Leave(); p.Adventure(); p.Travel(true); Ride(30); for (int i = 0; i < 60 && !j.Free; i++) Ride(1); j.Hears(Control.Keys); Shot("travel-sign"); Must(j.Open(), "it doesn't open with auto-travel"); Shot("travel", 0, 1, 2); j.Take(0); Ride(5); Must(p.Side.Stage == PastimeStage.Playing, "no game with auto-travel"); Shot("travel-game");
        Console.WriteLine(wrong == 0 ? "ok" : "WRONG"); return wrong == 0 ? 0 : 1;
    }
}
