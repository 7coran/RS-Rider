using Rider.Bike.Sim;

namespace Rider.Game;

/// <summary>`Rider film-bike OUT`: the first ride of somebody with a trainer and a heart strap, both made up: the check that comes by itself, its end, and the window for other devices. Fails when one of them doesn't come.</summary>
static class FilmBike
{
    public static int Run(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); var legs = new SimRider("0.6 at 85"); var trainer = new SimTrainer(SimKind.Kickr, "sim:1", legs) { Rolls = 75, Ratio = 2.27f }; var radio = new SimRadio(trainer, new SimTrainer(SimKind.HeartStrap, "sim:2", legs));
        using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var play = Start.Game([.. args, "-ftp", "200"], null, null, null, null, radio); play.Bike.Pair(new("sim:1", "KICKR", [], -50));
        var view = new View(gpu, play, 0); var screen = view.Screen; double t = 0, opened = 0; const float dt = 1 / 30f; bool open = false, added = false;
        var shots = new Queue<(string Name, Func<bool> When)>([("check", () => play.Check is { Part: 1, Left: < 4 }), ("checked", () => play.Check is { Done: true }), ("around", () => open && t > opened + 1 && play.Bike.Around.Length > 0), ("added", () => play.Bike.Devices.Count(d => d.Stage == Bike.DeviceStage.Ready) == 2)]);
        while (shots.Count > 0 && t < 400)
        {
            t += dt; radio.Step(t); play.Bike.Pump(t); play.Step(dt); if (play.Said != null) play.Bike.Press(Bike.Press.Ok);
            if (open) screen.Others(); if (shots.Peek().Name == "added" && !added) { added = true; play.Bike.Pair(play.Bike.Around[0]); }
            if ((int)(t * 30) % 6 == 0) screen.Frame(default, dt * 6, default);
            if (args.Contains("-tell") && (int)(t * 30) % 300 == 0) Console.WriteLine($"{t:0} {play.Now.Watts:0} W {play.Now.Easing} {play.Game.Doing} said {play.Said != null} offer {play.Offer != null} pane {screen.Pane} check {play.Check?.Part} {string.Join(",", play.Bike.Devices)}");
            if (!shots.Peek().When()) continue;
            string name = shots.Dequeue().Name; view.Cut(); for (int i = 0; i < 6; i++) view.Frame(dt, null);
            Rides.Save(Path.Combine(dir, "bike-" + name + ".png"), view.Picture()); Console.WriteLine($"{t:0} s {name}"); if (name == "checked") (open, opened) = (true, t);
        }
        if (shots.Count > 0) Console.WriteLine("did not come: " + shots.Peek().Name);
        return shots.Count == 0 && play.Bike.Settings.Checked ? 0 : 1;
    }
}
