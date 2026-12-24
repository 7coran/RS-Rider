using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Rules;
using Legs = Rider.Rules.Legs;

namespace Rider.Game;

/// <summary>
/// `Rider coach [-tell]`: made-up riders go through work, fights, a hunt, a workout and a race with the coach talking, and every line is timed. No picture, no sound.
/// Fails when it talks too much or too little, over itself, too late, or with a line that nobody has written.
/// </summary>
public static class CoachTrial
{
    enum Habit : byte { Obeys, Weak, Edge, Wild, Lazy }
    /// <summary>Legs that see what is asked and do it, or half of it, or waver at its upper edge, or go wild whatever is asked, or push as they should with lazy feet. They follow about a second late, as real ones do.</summary>
    sealed class Somebody(Habit habit) : IPedals, IBody
    {
        public Play? Play; public bool Stops, Walks; float _effort, _turn, _knees, _steer, _at, _asked;
        void Move(float dt)
        {
            var n = Play!.Need; _at += dt; bool foot = Play.Now.OnFoot, open = n.High >= Need.Open, rests = n.Must && n.High <= 0.45f; float want = !n.Must ? Play.Training.Run is { Done: false } ? 0.6f : 0.65f : rests ? 0 : n.Aim;
            if (n.Must && !rests && habit == Habit.Weak) want = n.Low * 0.7f; if (n.Must && !rests && habit == Habit.Edge) want = (open ? n.Low : n.High) + 0.03f * MathF.Sin(_at * 1.7f) + 0.02f * MathF.Sin(_at * 4.1f);
            if (habit == Habit.Wild) want = open ? 0.5f : rests ? 0.7f : n.To > 0 ? n.Aim : n.Must ? n.High * 1.3f : 0.65f; if (Stops) want = 0;
            float turn = want == 0 ? 0 : foot ? n.Legs == Legs.Quick ? 90 : 80 : habit != Habit.Wild && n.Cadence > 0 ? n.Cadence : 84; if (habit == Habit.Weak && n.Legs == Legs.Quick) turn = 78; if (habit == Habit.Lazy && turn > 0) turn = foot ? 74 : n.Legs == Legs.Heavy ? 84 : 78;
            _asked += (want - _asked) * MathF.Min(1, dt * 3); _effort += (_asked - _effort) * MathF.Min(1, dt * 3); _turn += (turn - _turn) * MathF.Min(1, dt * 2); _knees += ((n.Legs == Legs.Heavy && habit is not (Habit.Weak or Habit.Wild or Habit.Lazy) ? 0.75f : 0.3f) - _knees) * MathF.Min(1, dt * 2); _steer = habit == Habit.Weak ? 0 : n.Steer;
        }
        public void Step(float dt, float ftp, out float watts, out float cadence, out float heart) { Move(dt); (watts, cadence, heart) = (_effort < 0.02f ? 0 : _effort * ftp, _turn < 5 ? 0 : _turn, 0); if (!Play!.Now.OnFoot) Play.Bike.Steer(_steer); }
        BodyNow IBody.Step(float dt) { Move(dt); return new() { Seen = true, Walks = Walks, Effort = _effort, Cadence = _turn, Knees = _knees, Steer = _steer, Delay = 0.15f }; }
    }

    static bool s_tell; static int s_bad; static readonly SortedDictionary<string, int> s_heard = [];
    static void Good(string what, bool ok) { if (!ok) { s_bad++; Console.WriteLine("WRONG  " + what); } }

    /// <summary>Listens to one ride: writes down what is said and what the rider would have needed to hear.</summary>
    sealed class Ear
    {
        public Coach Coach => _coach; readonly Coach _coach; readonly Play _play; readonly Dictionary<string, double> _last = []; double _t, _until, _silent, _fine, _needed = -1; bool _spoke, _blow, _stop; int _told; public int Lines, Calls, Blows; public double Time => _t; public readonly string Name;
        public Ear(string name, Play play, Talks how)
        {
            (Name, _play) = (name, play); _coach = new(Start.Content) { How = how, Say = Heard }; Good("not in coach.txt: " + string.Join(", ", _coach.Missing), _coach.Missing.Count == 0); if (s_tell) Console.WriteLine($"\n{name}");
        }
        void Heard(string line, bool urgent)
        {
            var (says, takes) = _coach.Told(line); var n = _play.Need; string name = line.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'); s_heard[name] = s_heard.GetValueOrDefault(name) + 1; Good($"{Name}: \"{says}\" to somebody who walks", !_play.Now.Walks || !says.Contains("Run!") && !says.Contains("Sprint") && !says.Contains(" run")); Good($"{Name}: \"{line}\" is not in coach.txt", says != ""); Good($"{Name}: talks though it is off", _coach.How != Talks.Off);
            if (s_tell) Console.WriteLine($"{_t,6:0.0}  {(urgent ? "! " : "  ")}{says,-34} {n.Low * 100,3:0} to {(n.High >= Need.Open ? "any" : $"{n.High * 100:0}"),3} %, rides {_play.Now.Effort * 100:0} % at {_play.Now.Cadence:0}");
            if (urgent) { Calls++; _spoke = true; } else { Lines++; Good($"{Name}: \"{says}\" at {_t:0.0} is said over another line", _t >= _until); Good($"{Name}: \"{says}\" twice within six seconds at {_t:0.0}", _t - _last.GetValueOrDefault(line, -99) >= 6); }
            _last[line] = _t; _until = _t + takes; _silent = 0; if (name is "CoachMuchMore" or "CoachMore") _told++;
        }
        public void Step(float dt)
        {
            _t += dt; _spoke = false; _coach.Step(_play, dt); if (_coach.How == Talks.Off) return;
            // every blow is called at once, and the word to stop comes with the moment to stop
            var n = _play.Need; bool stop = n.Blow && n.High <= Ride.Eased; if (n.Blow && (!_blow || stop && !_stop)) { _needed = _t; if (!_blow) Blows++; } (_blow, _stop) = (n.Blow, stop);
            if (_spoke) { if (n.Blow && n.Steer != 0) Good($"{Name}: told to steer {_play.Game.Fight!.Until:0.0} s before the blow", _play.Game.Fight!.Until > 2.5f); if (stop) Good($"{Name}: told to stop {_play.Game.Fight!.Until:0.0} s before the blow", _play.Game.Fight!.Until > 1.5f); _needed = -1; }
            if (_needed >= 0 && _t - _needed > 0.5) { Good($"{Name}: a blow at {_needed:0.0} was not called", false); _needed = -1; }
            // whoever does too little in anything but a rest is not left alone with it, but not nagged either
            bool wrong = n.Must && !n.Blow && n.Low > 0.6f && _play.Now.Effort < n.Low - 0.08f; _silent = wrong ? _silent + dt : 0; _fine = n.Must && n.Low > 0.6f && !wrong ? _fine + dt : 0; if (_fine > 5) _told = 0; if (_silent > (_told < 2 ? 20 : 65)) { Good($"{Name}: rides too weakly for {_silent:0} seconds at {_t:0.0} and hears nothing", false); _silent = -1000; }
        }
        public void End(double most) { double each = Lines / Math.Max(1, _t / 60); if (most > 0) Good($"{Name}: {each:0.0} lines a minute, {most:0} at most", each <= most); Console.WriteLine($"{Name,-46} {each,5:0.0} lines a minute, {Blows} blows, {Calls} calls, {_t:0} s"); }
    }

    [Verb("coach")]
    public static int Run(string[] args)
    {
        s_tell = args.Contains("-tell"); string? only = Start.Option(args, "-only"); const float dt = 1 / 60f;
        void Ride(string what, Habit habit, bool foot, Talks how, float seconds, Action<Play> begins, Func<Play, bool>? goes = null, Style style = Style.Melee, Action<Ear, Somebody>? each = null, bool walks = false)
        {
            string name = $"{what}, {(walks ? "walking" : foot ? "on foot" : "bike")}, {habit}, {how}"; if (only != null && !name.Contains(only, StringComparison.OrdinalIgnoreCase)) return; var legs = new Somebody(habit) { Walks = walks }; var play = Start.Game([.. args, "-ftp", "200"], legs, null); legs.Play = play; if (foot) play.Bike.Body = legs;
            for (int i = 0; i < Levels.Count; i++) play.Hero.Points[i] = Levels.Total(45); (play.Hero.Seals, play.Hero.Style) = (8, style); play.Hero.Counts.Clear(); play.Game.EatsAlone = false; Hero.Add(play.Hero.Bag, "food4", 6); foreach (var j in Jobs.List) foreach (var (i, _) in j.In) Hero.Add(play.Hero.Bank, i, 5000);
            void Step() { play.Bike.Pump(play.Time); play.Step(dt); if (play.Choices.Length > 0) play.Bike.Press(Press.Ok); }
            while (play.Time < 8) Step(); var ear = new Ear(name, play, how); begins(play); while (ear.Time < seconds && (goes == null || goes(play))) { Step(); each?.Invoke(ear, legs); ear.Step(dt); if (goes == null && play.Game.Doing == Doing.Riding) { play.Game.PutAway(); begins(play); } } for (int i = 0; i < 240; i++) { Step(); ear.Step(dt); }
            ear.End(how == Talks.Off ? 0.001 : habit is Habit.Weak or Habit.Wild or Habit.Lazy || each != null || goes != null && what.StartsWith("fight") ? 0 : how == Talks.Key ? 5 : 11);
        }
        Action<Play> Works(string id) => p => { var j = Jobs.List.First(j => j.Id == id); foreach (var (i, _) in j.In) Hero.Add(p.Hero.Bank, i, 500); Good(id + " begins", p.Game.Begin(j)); };
        foreach (var habit in new[] { Habit.Obeys, Habit.Weak, Habit.Edge, Habit.Wild }) foreach (bool foot in new[] { false, true }) foreach (var how in new[] { Talks.Key, Talks.All })
        {
            foreach (string id in new[] { "mine2", "craft2", "chop2", "fish2" }) Ride(id, habit, foot, how, 420, Works(id));
            foreach (var (id, style) in new[] { ("guard", Style.Melee), ("gate1", Style.Magic), ("gate2", Style.Ranged) }) Ride("fight " + id, habit, foot, how, 400, p => Good(id + " begins", p.Game.Begin(Foes.Of(id))), p => p.Game.Fight != null, style);
            Ride("hunt2", habit, foot, how, 420, Works("hunt2"));
            foreach (string w in new[] { "Four fours", "Quick feet", "Late for supper", "Low gear mill" }) if (Rider.Bike.Training.Library.All.FirstOrDefault(x => x.Name == w) is { } workout) Ride("workout " + w, habit, foot, how, 4000, p => p.Training.Begin(workout), p => p.Training.Run != null);
        }
        // every kind of blow there is
        foreach (bool foot in new[] { false, true }) foreach (string id in new[] { "gate3", "gate4", "gate5", "gate6", "gate7", "gate8" }) Ride("fight " + id, Habit.Obeys, foot, Talks.All, 400, p => { for (int i = 0; i < Levels.Count; i++) p.Hero.Points[i] = Levels.Total(80); Good(id + " begins", p.Game.Begin(Foes.Of(id))); }, p => p.Game.Fight != null);
        // lazy feet, walkers, every workout there is, and the Wilderness with somebody after your bags
        foreach (bool foot in new[] { false, true }) Ride("workout, the easiest", Habit.Wild, foot, Talks.All, 2000, p => p.Training.Begin(Rider.Bike.Training.Library.All.MinBy(w => w.Blocks.Min(b => b.Free ? 1 : MathF.Min(b.From, b.To)))!), p => p.Training.Run != null);
        foreach (bool foot in new[] { false, true }) foreach (string id in new[] { "mine2", "craft2" }) Ride(id, Habit.Lazy, foot, Talks.Key, 420, Works(id));
        foreach (var how in new[] { Talks.Key, Talks.All }) { foreach (string id in new[] { "mine2", "craft2", "hunt2" }) Ride(id, Habit.Obeys, true, how, 420, Works(id), walks: true); foreach (string id in new[] { "guard", "gate1", "gate2", "gate3" }) Ride("fight " + id, Habit.Obeys, true, how, 400, p => p.Game.Begin(Foes.Of(id)), p => p.Game.Fight != null, walks: true); }
        foreach (var w in Rider.Bike.Training.Library.All) Ride("workout " + w.Name, Habit.Obeys, w.Name.Length % 2 == 0, Talks.All, 6000, p => p.Training.Begin(w), p => p.Training.Run != null, walks: w.Name.Length % 4 == 0);
        foreach (var habit in new[] { Habit.Obeys, Habit.Weak }) { bool met = false; Ride("wilds", habit, false, Talks.Key, 1800, p => p.Riding.Put(Array.FindIndex(p.Roads.At, at => p.Roads.Depth(at) > 10)), p => { if (p.Wish == null && p.Game.Doing == Doing.Riding) p.Lead(p.Roads.At.Where(at => p.Roads.Depth(at) > 10).MaxBy(at => System.Numerics.Vector3.Distance(at, p.Riding.At))); met |= p.Game.Doing == Doing.Hunted; return !met || p.Game.Doing is Doing.Hunted or Doing.Fighting; }); if (only == null) Good($"nobody came after somebody who {habit}", met); }
        Trainer(args, only);
        // somebody stops, the trainer goes quiet, a quest is told, and the coach is turned off and on again
        Ride("odds", Habit.Obeys, false, Talks.Key, 300, p => p.Training.Begin(Rider.Bike.Training.Library.All.First(w => w.Name == "Over and under")), p => p.Training.Run != null, each: (ear, legs) =>
        {
            var p = legs.Play!; legs.Stops = ear.Time is > 60 and < 75; if (ear.Time > 100) p.Bike.Pretend = ear.Time < 110 ? null : legs; ear.Coach.Quest = () => ear.Time is > 150 and < 200; if (ear.Time is > 220 and < 222) ear.Coach.How = Talks.Off; else if (ear.Time > 222) ear.Coach.How = Talks.All;
        });
        if (only == null || "odds".Contains(only)) foreach (string w in new[] { "Waits", "Gone", "Back", "Hello" }) Good($"nobody heard {w}", s_heard.ContainsKey("Coach" + w));
        Ride("mine2", Habit.Weak, false, Talks.Off, 120, Works("mine2")); Ride("fight gate1", Habit.Weak, false, Talks.Off, 200, p => p.Game.Begin(Foes.Of("gate1")), p => p.Game.Fight != null);
        foreach (var how in new[] { Talks.Key, Talks.All }) foreach (bool foot in new[] { false, true }) Races(args, how, foot, only); Races(args, Talks.All, false, only, 0.5f);
        var coach = new Coach(Start.Content); Console.WriteLine("Nobody says: " + string.Join(", ", coach.Unused)); Console.WriteLine("Not heard in these rides: " + string.Join(", ", Enum.GetNames<Coach.Word>().Where(w => !s_heard.ContainsKey("Coach" + w))));
        Console.WriteLine(s_bad == 0 ? "All good" : $"{s_bad} things are wrong"); return s_bad == 0 ? 0 : 1;
    }

    /// <summary>A trainer that brakes like a real one: the wrong gear, a heart that races, pedals that are let go, and a signal that is lost and comes back.</summary>
    static void Trainer(string[] args, string? only)
    {
        void One(string what, string script, Action<Play, SimTrainer, double> each, float rolls, params string[] hears)
        {
            string name = "trainer, " + what; if (only != null && !name.Contains(only)) return; var t = new SimTrainer(SimKind.Kickr, "sim:1", new SimRider(script)) { Rolls = rolls, Ratio = 2.27f }; var strap = new SimTrainer(SimKind.HeartStrap, "sim:2", new SimRider(script)); var radio = new SimRadio(t, strap); var play = Start.Game([.. args, "-ftp", "200"], null, null, null, null, radio); play.Bike.Pair(new("sim:1", "KICKR", [], -50)); play.Bike.Pair(new("sim:2", "Strap", [], -50));
            for (int i = 0; i < Levels.Count; i++) play.Hero.Points[i] = Levels.Total(45); double time = 100; const float dt = 1 / 60f; void Step() { time += dt; radio.Step(time); play.Bike.Pump(time); play.Step(dt); if (play.Choices.Length > 0) play.Bike.Press(Press.Ok); } while (time < 108) Step(); var before = new Dictionary<string, int>(s_heard); var ear = new Ear(name, play, Talks.Key);
            while (ear.Time < 150) { if (play.Game.Doing == Doing.Riding) play.Game.Begin(Jobs.List.First(j => j.Id == "mine2")); each(play, t, ear.Time); Step(); ear.Step(dt); }
            ear.End(0); foreach (string h in hears) Good($"{name}: nobody heard {h}", s_heard.GetValueOrDefault("Coach" + h) > before.GetValueOrDefault("Coach" + h));
        }
        One("too light a gear", "0.6 at 84", (_, t, _) => t.Ratio = 0.8f, 75, "HarderGear"); One("too heavy a gear", "0.6 at 84", (_, t, _) => t.Ratio = 5, 75, "EasierGear");
        One("a racing heart", "0.8 at 80", (p, t, at) => p.Bike.Rider = p.Bike.Rider with { HeartLimit = at > 20 ? 60 : 0 }, 0, "Pulse"); One("let go", "0.8 at 80", (p, _, at) => { if (at is > 30 and < 40) p.Bike.Stop(); else p.Bike.Resume(); }, 0, "LetsGo"); One("gone and back", "0.8 at 80", (_, t, at) => t.Mishaps.Mute = at is > 30 and < 50, 0, "Gone", "Back");
    }

    static void Races(string[] args, Talks how, bool foot, string? only, float strong = 0.9f)
    {
        string name = $"race, {(foot ? "on foot" : "bike")}, {how}{(strong < 0.9f ? ", slow" : "")}"; if (only != null && !name.Contains(only, StringComparison.OrdinalIgnoreCase)) return; const float dt = 1 / 60f;
        var (play, legs) = RouteTrial.Game([.. args, "-world", "gielinor"], new("ordinary", 200, 75, strong, 1, foot), 60, 8); var robot = new RouteRobot(play, legs, new("ordinary", 200, 75, strong, 1, foot), 1); var race = play.Routes.All.Where(r => r.Riders > 0).MinBy(r => play.Routes.Lay(r).Length)!;
        Good(name + " begins", play.Routes.Begin(race)); Ear? ear = null; while (play.Time < 3600 && play.Routes.Last == null) { robot.Step(); play.Bike.Pump(play.Time); play.Step(dt); if (ear == null && play.Routes.Now == RouteRide.Stage.On) ear = new(name, play, how); ear?.Step(dt); }
        Good(name + " is ridden to its end", play.Routes.Last != null); ear?.End(how == Talks.Key ? 5 : 11);
    }
}
