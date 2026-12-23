using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>`Rider swap [OUT -ui 0,1,2]`: bike, feet and keyboard are changed in the middle of riding, working and fighting, with a trainer and a jogger that are made up. With OUT, a picture of each.</summary>
static class SwapTrial
{
    public static int Run(string[] args)
    {
        string? dir = args.Length > 1 && !args[1].StartsWith('-') ? args[1] : null; string home = dir ?? Path.Combine(Path.GetTempPath(), $"rider-swap-{Environment.ProcessId}"); Directory.CreateDirectory(home); bool good = true;
        foreach (string ui in (dir == null ? "1" : Start.Option(args, "-ui") ?? "0,1,2").Split(',')) good &= One(args, dir, home, int.Parse(ui));
        if (dir == null) Directory.Delete(home, true); return good ? 0 : 1;
    }

    static bool One(string[] args, string? dir, string home, int ui)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        var pedals = new KeyRider(); var trainer = new SimTrainer(SimKind.Kickr, "sim:1", pedals); var radio = new SimRadio(trainer); var legs = new KeyLegs(); var play = Start.Game([.. args, "-ftp", "200"], null, null, null, null, radio); play.BanksAlone = true;
        // no camera is opened: whoever jogs is made up, and nobody is seen until they come
        using var foot = new OnFoot(play.Bike, Path.Combine(home, "jog.json"), _ => throw new IOException("a trial has no camera")); foot.Jogger.Who = new();
        var wants = new Old.Wants { Size = ui }; var begin = new Begin(play.Bike, foot, legs, Mode.Keys) { Wants = wants, Hero = play.Hero, Grey = play.Level == null, Ready = true }; begin.Show(); var told = new List<(Mode, bool)>(); begin.Swapped = (m, alone) => { told.Add((m, alone)); play.Swap(m, alone); };
        using var gpu = dir == null ? null : new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var view = gpu == null ? null : new View(gpu, play, 0, foot, begin, wants); view?.Frame(0.1f, null); view?.Load();
        var body = new Rider.Body.Sim.MadeUp { Middle = new(320, 215), PixelsAMetre = 190 }; bool jogs = false; double t = 0, seen = 0; const float dt = 1 / 60f;
        void Step()
        {
            t += dt; radio.Step(t); play.Bike.Pump(t); if (jogs && t - seen >= 1 / 30.0) { seen = t; foot.Jogger.Pretend(body.Step(t, 1 / 30f), 640, 480); }
            play.ByKeys = !begin.Open && play.Bike.Pretend == legs && play.Bike.Body == null; (legs.Alone, legs.From, legs.To) = play.ByKeys ? play.Unmoved() : (0, 0, 0);
            foot.Step(dt); begin.Step(); begin.Ride(dt, legs.More); if (!begin.Open) play.Step(dt);
        }
        float slowest = 0; void Go(double seconds) { slowest = 99; for (double end = t + seconds; t < end;) { Step(); slowest = MathF.Min(slowest, play.Speed); } }
        bool Until(Func<bool> done, double most) { for (double end = t + most; !done() && t < end;) Step(); return done(); }
        void Shot(string name) { if (view == null) return; view.Cut(); for (int i = 0; i < 6; i++) view.Frame(1 / 30f, null); Rides.Save(Path.Combine(dir!, $"swap-{name}-{ui}.png"), view.Picture()); }

        begin.Next(); Go(1); Good("the keyboard starts without a trainer", begin is { Open: false, At: Mode.Keys } && play.ByKeys);
        begin.Round(); Go(0.5); Good("without a trainer the key skips the bike and comes to the feet", begin.Lit == Mode.Foot && begin.At == Mode.Keys && !foot.Busy); begin.Round(); Go(3); Good("passing by turns no camera on", begin.At == Mode.Keys && !foot.Busy);
        legs.More = true; Go(6); legs.More = false; float keyed = play.Speed; Good($"W rides ({keyed:0.0} m/s)", keyed > 3); Shot("keys");
        view?.Screen.Toggle(Old.Tab.Skills); view?.Screen.Toggle(Old.Tab.Inventory);

        // the trainer wakes, and somebody sits down on it
        play.Bike.Pair(new("sim:1", "KICKR 1234", [], -50)); Good("the trainer is there", Until(() => begin.HasBike, 20)); told.Clear();
        pedals.Effort = 0.7f; double from = t; Good("pedalling is noticed", Until(() => begin.At == Mode.Bike, 8)); Good($"after {t - from:0.0} s, by itself", told is [(Mode.Bike, true)] && t - from < 5); Go(4); Good($"without a stop ({slowest:0.0} m/s at the least)", slowest > 2 && !play.ByKeys && play.Quick == 1); Shot("bike");
        begin.To(Mode.Keys); Go(5); Good($"by hand to the keys while the pedals turn: it stays, and rides on ({slowest:0.0} m/s)", begin.At == Mode.Keys && slowest > 2 && play.ByKeys);
        pedals.Effort = 0; Go(6); pedals.Effort = 0.7f; Good("once they have rested, pedals count again", Until(() => begin.At == Mode.Bike, 8));
        Go(5); legs.More = true; Go(4); Good("W does nothing to somebody who pedals", begin.At == Mode.Bike); legs.More = false; pedals.Effort = 0; Go(8); Good("a rest changes nothing", begin.At == Mode.Bike); told.Clear(); legs.More = true; from = t; Until(() => begin.At == Mode.Keys, 3); legs.More = false; Good($"but W then takes over, after {t - from:0.0} s", told is [(Mode.Keys, true)] && t - from is > 0.4 and < 1);

        // on foot: the question first, and no is no
        begin.To(Mode.Foot); Go(0.2); Good("the camera asks", foot.Now == OnFoot.Page.Ask && !foot.Jogger.Watching); foot.Leave(); Go(0.2); Good("no leaves the keyboard", begin.At == Mode.Keys && play.ByKeys);
        begin.To(Mode.Foot); begin.Round(); Go(0.2); Good("the key leaves the question too", begin.At == Mode.Keys && foot.Now == OnFoot.Page.None);
        foot.Jogger.Who = new() { Chat = 1, Sprint = 2.4f, Ready = true }; legs.Take(0.8f, 80); Go(3); begin.To(Mode.Foot); Go(3); Good($"until the camera sees somebody the ride goes on as it was ({slowest:0.0} m/s)", begin.At == Mode.Foot && play.ByKeys && slowest > 2);
        body.Rate = 160; jogs = true; Go(8); Good($"then the feet move it ({slowest:0.0} m/s at the least)", play.Now.OnFoot && !play.ByKeys && play.Now.Effort > 0.2f && slowest > 1); Shot("foot");
        jogs = false; foot.Toggle(); Go(1); Good("J ends it, back to the keys", begin.At == Mode.Keys && play.ByKeys && !foot.Jogger.Watching);

        // in the middle of work and of a fight
        var spots = play.Roads.Spots; legs.Effort = 0; play.Do(spots.First(s => s.What == "mine")); Good("at work", Until(() => play.Game.Work is { Time: > 3 }, 2400)); var work = play.Game.Work;
        pedals.Effort = 0.75f; Good("the bike takes over", Until(() => begin.At == Mode.Bike, 8)); Go(2); Good("and the work goes on", play.Game.Work == work); begin.To(Mode.Keys); Go(2); Good("and with the keys again", play.Game.Work == work); Shot("work");
        pedals.Effort = 0; Go(5); play.Do(spots.First(s => s.What == "rat")); Good("in a fight", Until(() => play.Game.Fight != null, 2400)); var fight = play.Game.Fight; pedals.Effort = 0.8f; bool over = Until(() => begin.At == Mode.Bike, 8); Good($"the bike takes over there too ({play.Bike.Turning:0} rpm, {trainer.Cadence:0}, {string.Join(", ", play.Bike.Devices.Select(d => d.Stage))}, {begin.At})", over); Good($"and it is the same fight ({play.Game.Doing})", (play.Game.Fight == fight || play.Hero.Killed.GetValueOrDefault("rat") > 0)); Shot("fight");
        Good("what the keys pushed taught nothing about the legs", play.Bike.Learner.Proven < 200);
        begin.To(Mode.Keys); begin.Show(); Good("the first page opens on the last way", begin is { Open: true, At: Mode.Keys }); Go(1); Shot("home"); play.Bike.DisposeAsync().AsTask().Wait(1000); return good;
    }
}
