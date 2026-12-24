using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>`Rider swap [OUT -ui 0,1,2]`: bike and feet, and the keys that act whenever the legs rest, are changed in the middle of riding, working and fighting, with a trainer and a jogger that are made up. With OUT, a picture of each.</summary>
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
        var wants = new Old.Wants { Size = ui }; var begin = new Begin(play.Bike, foot, legs, Mode.Bike) { Wants = wants, Hero = play.Hero, Grey = play.Level == null, Ready = true }; begin.Show(); begin.Swapped = play.Swap; Spot? wish = null;
        using var gpu = dir == null ? null : new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var view = gpu == null ? null : new View(gpu, play, 0, foot, begin, wants); view?.Frame(0.1f, null); view?.Load();
        var body = new Rider.Body.Sim.MadeUp { Middle = new(320, 215), PixelsAMetre = 190 }; bool jogs = false; double t = 0, seen = 0; const float dt = 1 / 60f;
        void Step()
        {
            t += dt; radio.Step(t); play.Bike.Pump(t); if (jogs && t - seen >= 1 / 30.0) { seen = t; foot.Jogger.Pretend(body.Step(t, 1 / 30f), 640, 480); }
            play.ByKeys = !begin.Open && play.Bike.Pretend == legs && play.Bike.Body == null; (legs.Alone, legs.From, legs.To) = play.ByKeys ? play.Unmoved() : (0, 0, 0);
            foot.Step(dt); begin.Step(); begin.Ride(legs.More || play.Wish != null && play.Wish != wish); wish = play.Wish; if (!begin.Open) play.Step(dt);
        }
        float slowest = 0; void Go(double seconds) { slowest = 99; for (double end = t + seconds; t < end;) { Step(); slowest = MathF.Min(slowest, play.Speed); } }
        bool Until(Func<bool> done, double most) { for (double end = t + most; !done() && t < end;) Step(); return done(); }
        void Shot(string name) { if (view == null) return; view.Cut(); for (int i = 0; i < 6; i++) view.Frame(1 / 30f, null); Rides.Save(Path.Combine(dir!, $"swap-{name}-{ui}.png"), view.Picture()); }

        (begin.Play, begin.Wants.Met) = (play, true); begin.Go(true, null, true); Go(1); Good("without a trainer or a camera the game begins all the same", begin is { Open: false, At: Mode.Bike, Keys: true } && play.ByKeys);
        legs.More = true; Go(6); legs.More = false; Good($"W rides ({play.Speed:0.0} m/s)", play.Speed > 3); Shot("keys");

        // the trainer wakes, and somebody sits down on it
        play.Bike.Pair(new("sim:1", "KICKR 1234", [], -50)); Good("the trainer is there", Until(() => begin.HasBike, 20)); Go(2); Good("the keys go on until the pedals turn", begin.Keys);
        pedals.Effort = 0.7f; double from = t; Good($"pedals win at once, after {(Until(() => !begin.Keys, 8) ? t - from : 99):0.0} s", t - from < 2.5); Go(4); Good($"without a stop ({slowest:0.0} m/s at the least)", slowest > 2 && !play.ByKeys && play.Game.Share == 1); Shot("bike");
        float mine = play.Now.Watts; legs.More = legs.Sprint = true; Go(5); Good($"W and Space add nothing to pedals that turn ({mine:0} and {play.Now.Watts:0} W)", !begin.Keys && MathF.Abs(play.Now.Watts - mine) < 25); legs.More = legs.Sprint = false;
        play.Bike.Steer(1); Go(0.2); Good("steering by keys works beside them", play.Now.Steer > 0.9f); play.Bike.Steer(0);
        pedals.Effort = 0; Go(12); Good($"a rest is a rest ({play.Speed:0.0} m/s)", !begin.Keys); legs.More = true; Go(0.1); Good("but W then acts at once", begin.Keys); Go(3); legs.More = false; Good($"and rides ({play.Speed:0.0} m/s)", play.Speed > 2);
        pedals.Effort = 0.7f; Until(() => !begin.Keys, 8); Go(3); Good("the pedals win again", !begin.Keys && begin.At == Mode.Bike); pedals.Effort = 0; Go(8);
        var spots = play.Roads.Spots; play.Do(spots.First(s => s.What == "mine")); Go(0.2); Good("a click while the legs rest rides there too", begin.Keys);
        // then the long way to the farthest mine: whoever arrives stands and works, and what follows is about moving
        play.Do(spots.Where(s => s.What == "mine").MaxBy(s => System.Numerics.Vector3.Distance(s.At, play.Riding.At))!);

        // on foot: the question first, and no is no
        begin.To(Mode.Foot); Go(0.2); Good("the camera asks", foot.Now == OnFoot.Page.Ask && !foot.Jogger.Watching); foot.Leave(); Go(0.2); Good("no leaves the bike, and the keys", begin.At == Mode.Bike && play.ByKeys);
        foot.Jogger.Who = new() { Chat = 1, Sprint = 2.4f, Ready = true }; legs.More = true; Go(3); legs.More = false;
        begin.To(Mode.Foot); Go(1); Good("a player measured another day is asked before the camera goes on", foot is { Now: OnFoot.Page.Light, Asks: true } && !foot.Jogger.Watching && !foot.On); Shot("light"); foot.Leave(); Go(0.2); Good("no leaves it off", begin.At == Mode.Bike && !foot.Jogger.Watching); begin.To(Mode.Foot); foot.Yes(false); Go(3); Good($"until the first steps the ride goes on as it was ({slowest:0.0} m/s)", begin.At == Mode.Foot && play.ByKeys && slowest > 2);
        body.Rate = 160; jogs = true; Go(8); Good($"then the feet move it ({slowest:0.0} m/s at the least)", play.Now.OnFoot && !begin.Keys && play.Now.Effort > 0.2f && slowest > 1); Shot("foot");
        { float ran = play.Speed; foot.Swap(); float easy = foot.Jogger.Who.ChatInUse; body.Rate = 100; body.Bounce = 0.03f; body.Lift = 0.22f; play.Game.Leave(); play.Lead(play.Roads.At.MaxBy(a => System.Numerics.Vector3.Distance(a, play.Riding.At))); Go(45); Good($"one press and a walk is as good ({play.Now.Effort:0.00}), only slower ({play.Speed:0.0} m/s after {ran:0.0})", play.Now is { Walks: true, Effort: > 0.5f and < 0.8f } && play.Speed > 1); Shot("walk"); body.Bounce = 0.25f; body.Lift = 0.35f; body.Rate = 160; Go(9); body.Bounce = 0.08f; Good("whoever jogs again needs no press", !play.Now.Walks); }
        body.Rate = 0; Go(6); Good("standing still is a rest", !begin.Keys && play.Now is { OnFoot: true, Pedalling: false }); legs.More = true; Go(3); legs.More = false; Good($"W acts beside the feet, the camera stays on ({play.Speed:0.0} m/s)", begin is { Keys: true, At: Mode.Foot } && play.Now.OnFoot && foot.Jogger.Watching && (play.Speed > 1 || play.Game.Doing == Doing.Working)); Go(5); Good("and goes on while they stand", begin.Keys); Shot("footkeys");
        body.Rate = 160; Good("steps win again", Until(() => !begin.Keys && play.Now.OnFoot, 4)); jogs = false; foot.Toggle(); Go(1); Good("J ends it, back to the bike", begin.At == Mode.Bike && !foot.Jogger.Watching);
        foot.Toggle(); Go(0.5); Good("asked once is enough until the game is started again", foot is { On: true, Now: OnFoot.Page.None }); pedals.Effort = 0.7f; Good("pedals switch the camera off", Until(() => begin.At == Mode.Bike, 12) && !foot.On && !foot.Jogger.Watching); Go(3); Good($"and the bike plays on ({play.Now.Watts:0} W)", !begin.Keys && play.Now is { OnFoot: false, Watts: > 50 }); pedals.Effort = 0; Go(8);

        // in the middle of work and of a fight
        play.Lead((Spot?)null); Go(0.1); play.Do(spots.First(s => s.What == "mine")); Good("at work", Until(() => play.Game.Work is { Time: > 3 }, 2400)); var work = play.Game.Work; Shot("work");
        pedals.Effort = 0.75f; Good("the bike takes over", Until(() => !begin.Keys, 8)); Go(2); Good("and the work goes on", play.Game.Work == work); pedals.Effort = 0; Until(() => !play.Now.Pedalling, 8); legs.More = true; Go(1); legs.More = false; Good("and with the keys again", begin.Keys && play.Game.Work == work);
        play.Do(spots.First(s => s.What == "rat")); Good("in a fight", Until(() => play.Game.Fight != null, 2400)); var fight = play.Game.Fight; pedals.Effort = 0.8f; Good("the bike takes over there too", Until(() => !begin.Keys, 8)); Good($"and it is the same fight ({play.Game.Doing})", play.Game.Fight == fight || play.Hero.Killed.GetValueOrDefault("rat") > 0); Go(0.1); Shot("fight");
        Good("what the keys pushed taught nothing about the legs", play.Bike.Learner.Proven < 200);
        begin.Show(); Good("the first page opens on the last way", begin is { Open: true, At: Mode.Bike }); Go(1); Shot("home"); play.Bike.DisposeAsync().AsTask().Wait(1000); return good;
    }
}
