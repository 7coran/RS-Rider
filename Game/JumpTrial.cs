using Rider.Bike;
using Rider.Rules;
using SDL;
using Pace1 = Rider.Bike.Pack.Level;

namespace Rider.Game;

/// <summary>`Rider jump [-tell]`: the quick menu opened, used and left again on every kind of ride that steers itself and by every kind of button, with legs that do what is asked and never choose anything.</summary>
static class JumpTrial
{
    [Verb("jump")]
    static int Run(string[] args)
    {
        Func<string[], List<string>>[] all = [Company, Just, Travel, Keys, Feet, Race, Voice]; var told = new List<string>[all.Length];
        Parallel.For(0, all.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, i => { try { told[i] = all[i](args); } catch (Exception e) { told[i] = [$"WRONG  {all[i].Method.Name}: {e}"]; } });
        foreach (string l in told.SelectMany(t => t)) Console.WriteLine(l); bool good = !told.SelectMany(t => t).Any(l => l.StartsWith("WRONG")); Console.WriteLine(good ? "ok" : "WRONG"); return good ? 0 : 1;
    }

    sealed class Ride
    {
        public readonly Play P; public Play.JumpIn J => P.Jump; public readonly List<string> Lines = []; readonly KeyLegs _legs; public float Steer; public readonly HashSet<SDL_Scancode> Hit = []; public RobotFeet? Feet; readonly bool _tell; Note? _seen; Doing _was;
        public Ride(string[] args)
        {
            (P, _legs) = RouteTrial.Game(args, new("jump", 200, 75, 0.7f, 1), 40, 3); P.Side = new(4) { Offers = false }; SideExtra.Offered(P, P.Side); P.Guided = false; _tell = args.Contains("-tell");
            P.Chess.Shows = () => P.Chess.Wanted = true; P.Chess.Shuts = () => P.Chess.Wanted = false;
        }
        public void Good(string what, bool ok) => Lines.Add((ok ? "ok     " : "WRONG  ") + what + (ok ? "" : $" [{P.Game.Doing}, {P.Routes.Now}, just {P.JustRiding}, away {J.Away}, shown {J.Shown}, said {P.Said}, choices {P.Choices.Length}, sheet {P.Sheet}, menu {P.Menu.Shown}, reading {P.Reading}, moves {P.Speed:0.0}, {(P.Tour.Stops.Count > 0 ? P.Tour.Sign().ToString() : "no trip")}]"));
        public bool Until(Func<bool> done, double seconds)
        {
            double end = P.Time + seconds;
            do
            {
                var need = P.Need; var (e, from, to) = P.Unmoved(); (_legs.Effort, _legs.From, _legs.To) = (e, from, to); float l = 0, r = 0; P.SideKeys(Hit.Contains, Hit.Contains, ref l, ref r); Hit.Clear();
                if (Feet == null) P.Bike.Steer(Steer); else Feet.Step(P.Time, _legs, Steer);
                P.Bike.Pump(P.Time); P.Step(1 / 60f); P.SideStep(1 / 60f, true); J.Step(1 / 60f);
                if (_tell && P.Notes.LastOrDefault() is { } n && n != _seen) { _seen = n; Lines.Add($"   {P.Time,6:0} {n.Text}"); } if (_tell && _was != P.Game.Doing) { _was = P.Game.Doing; Lines.Add($"   {P.Time,6:0} {_was}"); }
            } while (!done() && P.Time < end);
            return done();
        }
        public void Go(double seconds) => Until(() => false, seconds);
        public void Press(Press press) { P.Bike.Press(press); Go(0.5); }
        public void Key(SDL_Scancode key, Press press = Rider.Bike.Press.None) { Hit.Add(key); if (press != Rider.Bike.Press.None) P.Bike.Press(press); Go(0.5); }
        public void Opens(string how) { J.Open(); Lines.Add($"       {how}: " + string.Join(", ", J.Rows.Select(r => r.Name + (r.Away ? "*" : "")))); }
        public int Row(Func<Play.JumpIn.Row, bool> which) => Array.FindIndex(J.Rows, r => which(r));
    }

    /// <summary>With the group and only two buttons, from a game to a deed and back.</summary>
    static List<string> Company(string[] args)
    {
        var r = new Ride(args); var (p, j) = (r.P, r.J); p.Automatic(Pace1.Hard); r.Go(20); r.Good("nobody pressed anything, so nothing is open", !j.Shown && !p.Side!.Shown);
        double had = p.Sum().Metres; r.Press(Press.Right); r.Good("the right button opens it, with the group riding on", j.Shown && p.Company != null); r.Opens("with the group"); int n = j.At; r.Press(Press.Left); r.Good("left goes on by one", j.At == (n + 1) % j.Rows.Length);
        r.Press(Press.Right); r.Good($"right begins {p.Side!.Name}", !j.Shown && p.Side.Stage == PastimeStage.Ready && p.Company != null); r.Go(5); r.Press(Press.Back); r.Good("Back leaves the game, and the group is still there", !p.Side.Shown && p.Company != null && p.Sum().Metres > had + 20);
        r.Press(Press.Back); r.Good("Back opens it as well", j.Shown); r.Go(20); r.Good("whoever does nothing is left alone", !j.Shown && p.Company != null);
        r.Press(Press.Right); r.Good("the last game stands ready", j.Rows[j.At].Name == SideGames.About[1].Name); var way = p.Routes.Outing; float far = p.Routes.Metres; int at = r.Row(x => x.Away); j.Take(at); r.Go(1); r.Good("a thing on the way is ridden to, by itself", j.Away && !p.JustRiding && p.Tour is { On: true, Quick: true } && p.Follows);
        r.Go(30); r.Press(Press.Back); r.Until(() => p.Company != null, 200); r.Good($"{way?.Name} goes on where it was: {p.Routes.Metres:0} m after {far:0} m", way != null && way.Is(p.Routes.Outing) && MathF.Abs(p.Routes.Metres - far) < 300); r.Good("one press, and the group is there again, at the same pace", !j.Away && p.Company?.Pack!.Level == Pace1.Hard && p.JustRiding && p.Tour is not { Quick: true });
        // to the end of it, whatever it is
        for (int which = 0; which < 3; which++) { r.Opens("again"); var all = j.Rows.Select((x, i) => (x, i)).Where(x => x.x.Away).ToArray(); if (which >= all.Length) { j.Close(); break; } string name = all[which].x.Name; double t0 = p.Time; j.Take(all[which].i); bool back = r.Until(() => !j.Away && p.Company != null, 60 * 60); r.Good($"{name}: done in {(p.Time - t0) / 60:0} minutes, and the ride goes on by itself", back && p.JustRiding && p.Company?.Pack!.Level == Pace1.Hard); r.Go(10); }
        return r.Lines;
    }
    /// <summary>A route while just riding: it waits, and goes on where it was.</summary>
    static List<string> Just(string[] args)
    {
        var r = new Ride(args); var (p, j) = (r.P, r.J); p.JustRide(); r.Go(5); r.Press(Press.Back); r.Good("just riding: Back opens it", j.Shown); r.Press(Press.Back); r.Good("and shuts it", !j.Shown);
        r.Steer = 0.8f; p.Bike.Press(Press.Right); r.Go(0.5); r.Good("a button that steers just now doesn't open it", !j.Shown); r.Steer = 0; r.Go(1);
        var route = p.Routes.All.First(x => x.Riders == 0 && x.Of == null && p.Routes.Open(x)); p.Routes.Begin(route); p.JustRide(); r.Until(() => p.Routes.Now == RouteRide.Stage.On && p.Routes.Metres > 400, 900); float far = p.Routes.Metres;
        r.Opens("on a route"); j.Take(r.Row(x => x.Away)); r.Go(20); r.Good("on the way elsewhere, and the route waits", j.Away && p.Routes.Now == RouteRide.Stage.None && p.Routes.Book.Waits?.Route == route.Id); r.Press(Press.Back);
        r.Until(() => p.Routes.Now == RouteRide.Stage.On, 600); r.Good($"back on {route.Name}, {p.Routes.Metres:0} m after {far:0} m", p.JustRiding && p.Routes.Track?.Route.Id == route.Id && p.Routes.Metres > far - 100);
        j.Open(); j.Take(r.Row(x => x.Name.Contains("chess"))); r.Go(1); r.Good("the board opens and the ride goes on", p.Chess.Wanted && p.Routes.Now == RouteRide.Stage.On && !p.Side!.Shown); r.Good("and one press puts it away", j.Button() && !p.Chess.Wanted);
        return r.Lines;
    }
    /// <summary>Auto-travel in the adventure: a game there, and a deed that comes before the trip.</summary>
    static List<string> Travel(string[] args)
    {
        var r = new Ride(args); var (p, j) = (r.P, r.J); r.Until(() => p.Said == null && p.Choices.Length == 0, 60); r.Good("steering oneself, there is no menu", !j.Automatic && !j.Open()); p.Travel(true); r.Until(() => j.Free && p.Said == null, 60); r.Opens("auto-travel");
        r.Good("with auto-travel it opens", j.Shown); j.Take(0); r.Go(4); r.Good("a game plays in the adventure too", p.Side!.Shown && !p.JustRiding && p.Side.Stage == PastimeStage.Playing && !p.Side.Waits); r.Press(Press.Back); r.Good("Back leaves it", !p.Side.Shown && !j.Plays);
        r.Until(() => j.Free, 60); j.Open(); j.Take(r.Row(x => x.Away)); r.Go(10); r.Good("a thing on the way in the adventure", j.Away && !p.JustRiding); r.Good("costs what auto-travel costs", p.Costs); j.Back(); r.Go(1); r.Good("and back to travelling", !j.Away && !p.JustRiding && p.Travels && p.Tour is not { Quick: true });
        return r.Lines;
    }
    /// <summary>The keyboard, a clicker and the mouse.</summary>
    static List<string> Keys(string[] args)
    {
        var r = new Ride(args); var (p, j) = (r.P, r.J); void Z() { j.Key(); r.Go(0.5); } p.Automatic(Pace1.Steady); r.Go(10);
        Z(); r.Good($"Z opens it and is called \"{j.Opener}\", then \"{j.NextBy}\" and \"{j.TakeBy}\"", j.Shown && j.By == Control.Keys && j.Opener == "Z" && p.JustRiding); Z(); r.Good("Z shuts it", !j.Shown && p.JustRiding && p.Company != null);
        Z(); r.Key(SDL_Scancode.SDL_SCANCODE_3); r.Good("3 begins the third", p.Side!.Shown && p.Side.Game == Pastime.Truth); Z(); r.Good("Z leaves it", !p.Side.Shown && p.Company != null);
        Z(); n(1); r.Key(SDL_Scancode.SDL_SCANCODE_DOWN, Press.UTurn); n(1); r.Key(SDL_Scancode.SDL_SCANCODE_UP, Press.Up); int at = j.At; r.Key(SDL_Scancode.SDL_SCANCODE_RETURN, Press.Ok); r.Good("arrows and Enter as well", at == 2 && p.Side.Shown); p.Side.Leave(); void n(int _) { }
        r.Key(SDL_Scancode.SDL_SCANCODE_PAGEDOWN); r.Good($"a clicker's button opens it: \"{j.NextBy}\", \"{j.TakeBy}\"", j.Shown && j.By == Control.Clicker); at = j.At; r.Key(SDL_Scancode.SDL_SCANCODE_PAGEUP); r.Good("its other one goes on", j.At == (at + 1) % j.Rows.Length); r.Key(SDL_Scancode.SDL_SCANCODE_PAGEDOWN); r.Good("and the first begins", !j.Shown && p.Side.Shown); p.Side.Leave();
        Z(); j.Take(r.Row(x => x.Away), Control.Mouse); r.Go(20); Z(); r.Good("Z comes back from far away", !j.Away && p.Company != null);
        return r.Lines;
    }
    /// <summary>In front of the camera: both hands up, then an arm to a side.</summary>
    static List<string> Feet(string[] args)
    {
        var r = new Ride(args); var (p, j) = (r.P, r.J); r.Feet = new(p.Bike); r.Go(3); p.JustRide(); r.Go(10); if (!p.Now.OnFoot) { r.Good("on foot", false); return r.Lines; }
        r.Press(Press.Back); r.Good($"on foot both hands up open it: \"{j.NextBy}\", \"{j.TakeBy}\"", j.Shown && j.By == Control.Camera); int at = j.At; r.Steer = -0.9f; r.Go(0.6); r.Good("an arm to the left goes on by one, and steers nothing", j.At == (at + 1) % j.Rows.Length && MathF.Abs(p.Now.Steer) < 0.05f); r.Go(1); r.Good("and only by one", j.At == (at + 1) % j.Rows.Length);
        r.Steer = 0; r.Go(0.4); r.Steer = 0.9f; r.Go(0.6); r.Good("one to the right begins", !j.Shown && p.Side!.Shown); r.Steer = 0; r.Go(4); r.Steer = 0.9f; r.Until(() => p.Side!.Answer != Press.None, 1); r.Good("and answers", p.Side!.Answer == Press.Right); r.Steer = 0; r.Press(Press.Back); r.Good("both hands leave the game", !p.Side.Shown && p.JustRiding);
        r.Steer = 0.9f; r.Go(1); r.Good("then the arms steer again", MathF.Abs(p.Now.Steer) > 0.3f); return r.Lines;
    }
    /// <summary>A race out of a ride with the group, and the group afterwards. In the race only games can be had.</summary>
    static List<string> Race(string[] args)
    {
        var r = new Ride(args); var (p, j) = (r.P, r.J); p.Automatic(Pace1.Easy); r.Go(10); r.Opens("before a race"); int at = Array.FindLastIndex(j.Rows, x => x.Away); string name = j.Rows[at].Name; j.Take(at); r.Go(2); r.Good($"{name} begins", j.Away && p.Routes.Race is { Pack: null }); if (!j.Away) return r.Lines;
        r.Go(20); double t0 = p.Time; r.Good("over in time, and the group is there again", r.Until(() => !j.Away && p.Company != null, 90 * 60) && p.Company!.Pack!.Level == Pace1.Easy); r.Lines.Add($"       after {(p.Time - t0) / 60:0} minutes"); return r.Lines;
    }
    /// <summary>Said instead of pressed.</summary>
    static List<string> Voice(string[] args)
    {
        var r = new Ride(args); var (p, j) = (r.P, r.J); var wants = new Old.Wants { VoiceYes = true, VoiceAlone = true }; using var v = new Spoken(p, wants, ears => ears.Pretend(true)); void Say(string id) { bool known = v.Ears.Phrases.Any(q => q.Id == id); if (!known) r.Good($"\"{id}\" can be said", false); v.Ears.Pretend(new Rider.Voice.Heard(id, id, 0.9f)); v.Step(0.1f, true); r.Go(0.5); v.Step(0.1f, true); }
        p.Automatic(Pace1.Steady); r.Go(10); for (int i = 0; i < 5; i++) v.Step(0.1f, true); r.Good("no words stand twice", v.Ears.Phrases.SelectMany(q => q.Says).GroupBy(q => q).All(g => g.Count() == 1));
        Say("jump"); r.Good("\"jump in\" opens it", j.Shown && j.By == Control.Voice); r.Good("and still no words stand twice", v.Ears.Phrases.SelectMany(q => q.Says).GroupBy(q => q).All(g => g.Count() == 1)); Say("2"); r.Good("a number begins it", !j.Shown && p.Side!.Game == Pastime.Wheel && p.Side.Shown); Say("back to it"); r.Good("\"back to the ride\" leaves it", !p.Side!.Shown && p.Company != null);
        Say("game sort"); r.Good("a game by its name, without the menu", p.Side.Shown && p.Side.Game == Pastime.Sort && p.Company != null); Say("back to it"); Say("jump"); Say($"{r.Row(x => x.Away) + 1}"); r.Go(15); r.Good("something on the way by its number", j.Away); Say("back to it"); r.Good("and back from there", !j.Away && p.Company != null);
        Say("puzzles"); r.Good("a chess puzzle", p.Chess.Wanted && p.Company != null); return r.Lines;
    }
}
