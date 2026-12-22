using System.Numerics;
using Sapien.Dungeon;
using Sapien.Engine;
using Sapien.Loot;
using Sapien.Net;
using Sapien.Zone;

namespace Sapien.Game;

/// <summary>
/// Plays a whole extraction run without a person, through the same controls and the same line to the server: a task from the sexton, in by the gate, search what is
/// near, shoot what attacks, out by an exit it knows. Pictures are taken when something happens, not at set times.
/// </summary>
sealed class RaidScript(DungeonView under)
{
    readonly DungeonPath _path = new();
    DungeonNav? _nav;
    DungeonMap? _map;
    int _seed, _searched, _waits;
    double _planned = -9, _pressed = -9, _stuckAt;
    Vector3 _was;
    readonly HashSet<int> _done = [];
    /// <summary>What it does now, for the log.</summary>
    public string Doing = "";
    public int Wanted = 4;
    public int Searched => _searched;

    static Vector3 Down(Vector3 at) => at - DungeonPlace.Origin;

    /// <summary>Runs this player had behind them when it began.</summary>
    readonly int _before = under.Goods.Runs;
    /// <summary>Seconds on the spot although there was somewhere to go, and where that was.</summary>
    public double Stood { get; private set; }
    public Vector3 StoodAt { get; private set; }
    /// <summary>In the dungeon's own coordinates.</summary>
    public Vector3 StoodFor { get; private set; }
    /// <summary>Where it wanted to go and the plan knows no way to.</summary>
    public string NoWay = "";
    /// <summary>Containers it cannot walk to. Those on ledges and high roads are meant for whoever jumps.</summary>
    public readonly HashSet<string> NoWalk = [];
    Vector3 _stoodAt;
    double _stoodSince, _followed;
    double _foughtAt = -9;
    Vector3? _foe;
    double _aside, _goalAt, _hitAt, _peace;
    int _hits;
    /// <summary>Never shoots: shows what the creatures do to somebody.</summary>
    public bool Meek;
    int _goal = -1;
    Vector3 _asideTo;
    int _tries, _stop;
    bool _crossed;
    static readonly string[] Stops = ["tasks", "goods", "locker"];
    /// <summary>It has arrived where this window opens.</summary>
    public string Open = "";

    /// <summary>It stands where the plan has no floor: on a crate, or in the middle of a jump.</summary>
    public bool Astray;

    /// <summary>A way to a place from here, in the dungeon's own coordinates. False when there is none.</summary>
    int _smash = -1; double _smashAt = 5;
    /// <summary>Things broken on purpose.</summary>
    public int Smashed;
    Vector3 _look;

    /// <summary>Every quarter of a minute whatever breaks and is close by gets shot at, or struck.</summary>
    bool Smash(ref Wish w, double t, GameView view, Vector3 feet)
    {
        var all = under.Layout.Breakables;
        if (_smash >= 0 && (under.Run.Broken.Has(_smash) || t - _smashAt > 5))
        {
            if (under.Run.Broken.Has(_smash)) { Smashed++; _look = all[_smash].Middle; }
            (_smash, _smashAt) = (-1, t);
        }
        if (_look != default && t - _smashAt < 0.5) { Script.Turn(ref w, view, _look); return true; }     // sees the pieces fly
        _look = default;
        if (_smash < 0)
        {
            if (Meek || t - _smashAt < 15 || under.Goods.OpenStash != 0) return false;
            float near = 9f;
            for (int i = 0; i < all.Length; i++)
            {
                float far = Belongings.Distance(feet, all[i].Middle);
                if (far >= near || under.Run.Broken.Has(i) || !under.Layout.Stands(in all[i], under.Run.Seed) || MathF.Abs(all[i].Low.Y - feet.Y) > 1f) continue;
                (near, _smash) = (far, i);
            }
            _smashAt = _smash < 0 ? t - 14 : t;
            if (_smash < 0) return false;
        }
        var at = all[_smash].Middle;
        Script.Turn(ref w, view, at);
        w.Aim = true; w.Fire = t % 0.7 < 0.4;
        w.Move = new(0f, Vector3.Distance(at, feet) > 1.7f ? 1f : 0f);
        return true;
    }

    bool Plan(Vector3 from, Vector3 to)
    {
        if (_nav == null || _seed != under.Run.Seed)
        {
            _seed = under.Run.Seed;
            _map = new DungeonMap(under.Place.Plan.Arranged(under.Place.Arrangement(_seed)));
            _nav = new DungeonNav(_map, 0.45f, 1.9f);
        }
        Vector3 a = Down(from), b = Down(to);
        Astray = _nav.Near(ref a, 3f) < 0;
        return !Astray && _nav.Near(ref b, 2.4f) >= 0 && _nav.Find(a, b, WayRules.Any, _path);
    }

    public Wish At(double t, GameView view)
    {
        var w = new Wish();
        var feet = view.Me.State.Position;
        ref readonly var me = ref under.Goods;
        if (t < 0.5 || me.RideTick != 0) return w;
        void Press(ref Wish wish) { if (t - _pressed > 0.8) _pressed = t; wish.Interact = t - _pressed < 0.15; }
        if (!me.Inside)
        {
            if (me.Runs > _before) { Doing = "out again"; return w; }
            // between any two of them over the middle of the quay, which is kept free: tables and barrels stand round the rest
            if (!_crossed)
            {
                Doing = "over the quay";
                if (Belongings.Distance(feet, under.Layout.Outside) < 1f) _crossed = true; else Walk(ref w, view, under.Layout.Outside, 0.6f);
                return w;
            }
            // first whoever has work, then what the boatman sells, then the Locker
            if (_stop < 3)
            {
                var stop = _stop == 0 ? under.Layout.Givers[(int)Giver.Sexton] : _stop == 1 ? under.Layout.Givers[(int)Giver.Boatman] : under.Layout.Locker;
                Doing = Stops[_stop];
                if (Belongings.Distance(feet, stop) < 2f) { Open = Doing; _stop++; _crossed = false; } else Walk(ref w, view, stop, 0.6f);
                return w;
            }
            Doing = "to the gate";
            var gate = under.Layout.Gate;
            if (Belongings.Distance(feet, gate) < 3f) Press(ref w); else Walk(ref w, view, gate, 1f);
            return w;
        }
        // whoever is close and seen is shot at, whatever else there is to do
        var foe = view.Nearest();
        bool fights = !Meek && t > _peace && foe is { } at && Vector3.Distance(at, feet) < 28f;
        // somebody at the edge of sight comes and goes: it turns to them once, not at every blink
        if (!fights && t - _foughtAt < 0.4 && _foe is { } still) (fights, foe) = (true, still);
        else if (fights) (_foughtAt, _foe) = (t, foe);
        if (view.Hits != _hits || t - _foughtAt > 3) (_hits, _hitAt) = (view.Hits, t);
        else if (t - _hitAt > 6) (_peace, fights) = (t + 8, false);        // seen, but not to be hit from here
        if (fights)
        {
            Script.Turn(ref w, view, foe!.Value);
            w.Aim = true; w.Fire = t % 0.9 < 0.6;
            if (view.Me.Kit.Loadout.AbilityOnSlot(1) == Abilities.SkillIds.Hounds && view.Me.Kit.Minions < 4 && t % 2 < 0.1) w.Keys = 1u << 1;
            w.Move = new(MathF.Sin((float)t * 1.7f), Vector3.Distance(foe.Value, feet) < 6f ? -0.8f : 0f);
            Doing = "fighting";
            return w;
        }
        if (Smash(ref w, t, view, feet)) { Doing = "breaking something"; return w; }
        if (me.OpenStash != 0)
        {
            Doing = "searching";
            if (me.Seen >= me.Count) Press(ref w);
            return w;
        }
        if (me.LeaveTick != 0) { Doing = "leaving"; return w; }
        if (_searched < Wanted)
        {
            // stays with the one it picked: ways differ from distances, and the nearest changes on the way
            int best = _goal; float near = best < 0 ? float.MaxValue : Belongings.Distance(feet, RaidLayout.V(under.Layout.Stands(best, under.Run.Seed)));
            if (best >= 0 && (_done.Contains(best) || me.SeenEmpty[best] || t - _goalAt > 40)) { if (_done.Add(best)) _searched++; best = _goal = -1; near = float.MaxValue; }
            for (int i = 0; _goal < 0 && i < under.Layout.Containers.Length; i++)
            {
                if (_done.Contains(i) || me.SeenEmpty[i] || !under.Layout.IsThere(i, under.Run.Seed) || under.Layout.Containers[i].Spot.Locked) continue;
                float far = Belongings.Distance(feet, RaidLayout.V(under.Layout.Stands(i, under.Run.Seed)));
                if (far < near) (near, best) = (far, i);
            }
            if (best < 0) { _searched = Wanted; return w; }
            if (_goal != best) (_goal, _goalAt) = (best, t);
            var to = RaidLayout.V(under.Layout.Stands(best, under.Run.Seed));
            Doing = $"to {under.Layout.Containers[best].Prompt.ToLowerInvariant()}";
            if (near < 2f)
            {
                Press(ref w);
                if (++_waits > 180) { _done.Add(best); _searched++; _waits = 0; }
                return w;
            }
            if (!Follow(ref w, t, view, to)) { _done.Add(best); NoWalk.Add($"{best} at {Down(to):0.0}"); }
            return w;
        }
        int exit = -1; float least = float.MaxValue;
        for (int i = 0; i < under.Layout.Exits.Length; i++)
        {
            var e = under.Layout.Exits[i];
            if (!me.KnowsExit(i) || !me.IsExitOpen(i) || e.NeedsLever || e.NoPack || e.Windows.Length > 0 || e.Side != RaidSide.Any && e.Side != me.Side) continue;
            float far = Belongings.Distance(feet, e.At);
            if (far < least) (least, exit) = (far, i);
        }
        if (exit < 0) { Doing = "knows no way out"; return w; }
        Doing = $"to the exit {under.Layout.Exits[exit].Name}";
        if (least < 1.8f) Press(ref w); else if (!Follow(ref w, t, view, under.Layout.Exits[exit].At)) { Doing = "no way to the exit"; if (NoWay.Length < 200) NoWay += $"to the exit {under.Layout.Exits[exit].Name} from {Down(feet):0.0}; "; }
        return w;
    }

    bool Follow(ref Wish w, double t, GameView view, Vector3 to)
    {
        var feet = view.Me.State.Position;
        if (t - _planned > 1.5) { _planned = t; if (!Plan(feet, to)) { if (!Astray) return false; _planned = t - 1; if (_aside < t) { _aside = t + 0.5; _asideTo = feet + Maths.Turn(_tries++ * 137f, Vector3.UnitZ) * 4f; } } }
        if (Vector3.Distance(_stoodAt, feet) > 2.5f || t - _followed > 0.5) (_stoodAt, _stoodSince) = (feet, t);
        else if (t - _stoodSince > Stood) (Stood, StoodAt, StoodFor) = (t - _stoodSince, feet, _path.Done ? Down(to) : _path.At[_path.Next]);
        _followed = t;
        if (t - _stuckAt > 1.0)
        {
            bool stuck = Vector3.Distance(_was, feet) < 0.6f;
            if (stuck) w.Jump = true;
            if (t - _stuckAt > 1.3)
            {
                (_stuckAt, _was) = (t, feet);
                // caught on something the plan doesn't know: a few steps back the other way, a different one each time
                if (stuck) { _aside = t + 0.7; _asideTo = feet + Maths.Turn(_tries++ * 137f, Vector3.UnitZ) * 4f; }
            }
        }
        if (t < _aside) { Walk(ref w, view, _asideTo, 1f); return true; }
        while (!_path.Done && Flat(_path.At[_path.Next] - Down(feet)) < 0.7f && MathF.Abs(_path.At[_path.Next].Y - Down(feet).Y) < 2f) _path.Next++;
        Walk(ref w, view, _path.Done ? to : _path.At[_path.Next] + DungeonPlace.Origin, 1f);
        return true;
    }

    static float Flat(Vector3 v) => new Vector2(v.X, v.Z).Length();

    static void Walk(ref Wish w, GameView view, Vector3 to, float pace)
    {
        var d = to - view.Me.State.Position;
        float off = Maths.AngleBetween(view.Camera.Yaw, MathF.Atan2(d.X, d.Z) * Maths.ToDegrees);
        w.Right = Math.Clamp(off * 0.25f, -8f, 8f);
        w.Down = (4f - view.Camera.Pitch) * 0.1f;
        // walks where it has to go, whichever way it looks
        float a = off * Maths.ToRadians;
        w.Move = new Vector2(MathF.Sin(a), MathF.Cos(a)) * pace;
    }

    // ---------------------------------------------------------------- a run from start to end

    /// <param name="show">Windows to open for the pictures, one after the other: raid, map, gear. The game goes on meanwhile.</param>
    public static int Play(Renderer renderer, GameView view, Way way, Func<Renderer, GameView, Way, Way> lit, Action<string, byte[]> save, double most, int pictures, bool meek, string[] show, SoundFilm? film, string dir, Action<double>? meanwhile = null)
    {
        const float Dt = 1 / 120f;
        if (view.Deep is not { } under) { Console.WriteLine("There is no dungeon among the data"); return 1; }
        var me = new RaidScript(under) { Meek = meek };
        string did = "";
        int saved = 0, health = view.Me.Health, lost = 0;
        double last = -9, worst = 0, total = 0; int frames = 0, creatures = 0;
        double t = 0, brokeAt = -1, inside = -1; int smashed = 0, pressed = 0;
        Eye eye = default;
        void Wait(int count)
        {
            for (int k = 0; k < count; k++, t += Dt)
            {
                view.Controls.Take(new Wish());
                meanwhile?.Invoke(Dt);
                renderer.Quads.Clear();
                eye = view.Frame(Dt, renderer.Quads);
                film?.Take();
            }
        }
        void Picture(string name, string open)
        {
            view.Screens.Windows.Open(open);
            if (open != "") Wait(90);
            var flat = renderer.Quads.ToArray();
            renderer.Load(eye, lit(renderer, view, way), 20);
            renderer.Cut();
            for (int k = 0; k < 2; k++) { renderer.Quads.Clear(); renderer.Quads.AddRange(flat); renderer.Draw(eye, lit(renderer, view, way)); }
            renderer.Finish();
            save(name + ".png", renderer.Read());
            Console.WriteLine($"         {name}.png: {did}{(open == "" ? "" : ", " + open)}");
            view.Screens.Windows.Open("");
        }
        for (; t < most; t += Dt)
        {
            var hands = me.At(t, view);
            if (inside < 0 && under.Goods.Inside) inside = t;
            if (inside >= 0 && did != "searching") Script.Press(ref hands, t - inside);
            view.Controls.Take(hands);
            meanwhile?.Invoke(Dt);
            renderer.Quads.Clear();
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            eye = view.Frame(Dt, renderer.Quads);
            film?.Take();
            double took = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (t > 1) { worst = Math.Max(worst, took); total += took; frames++; }
            creatures = Math.Max(creatures, view.Others.Count(o => o.Foe.Id != 0));
            if (view.Me.Health < health) lost += health - view.Me.Health;
            health = view.Me.Health;
            bool changed = me.Doing != did;
            if (changed)
            {
                did = me.Doing;
                var p = Down(view.Me.Feet);
                Console.WriteLine($"{t,6:0.0} s  {did,-40} at {p.X:0.0} {p.Y:0.0} {p.Z:0.0} in {under.Layout.RoomName(under.Layout.RoomAt(view.Me.Feet)) ?? "-"}, health {view.Me.Health}, {view.Hits} hits, {view.Kills} kills, {under.Goods.RunPoints} points");
            }
            bool end = under.Goods.Runs > 0 && under.Goods.RideTick == 0;
            bool faced = false;      // a creature close by, ahead and in plain sight is worth a picture whatever goes on
            foreach (var o in view.Others) faced |= o.Foe.Id != 0 && Vector3.Distance(o.Feet, view.Me.Feet) is > 2f and < 10f && Vector3.Dot(Vector3.Normalize(o.Feet - view.Camera.At), view.Camera.Ahead) > 0.93f && !view.Hidden(view.Camera.At, o.Feet + Vector3.UnitY * 1.3f);
            if (me.Open != "")
            {
                Picture(me.Open, me.Open);
                // E: takes on the first task, buys the first thing
                if (me.Open != "locker") { view.Screens.Windows.Open(me.Open); Wait(30); view.Screens.Windows.Take(new() { Use = true }); Wait(60); view.Screens.Windows.Open(""); }
                Console.WriteLine($"         tasks on: {TaskCatalog.All.Count(x => under.Goods.Tasks.Get(x.Id) == Loot.TaskStatus.Active)}");
                me.Open = "";
                continue;
            }
            // while the pieces fly
            if (me.Smashed != smashed) (smashed, brokeAt) = (me.Smashed, t);
            // what a skill of `-press` shows, a second later
            if (inside >= 0 && pressed < Script.Presses.Length && t - inside > Script.Presses[pressed].at + 1.2) { Picture($"skill{++pressed}", ""); if (show.Length > 0) Picture($"skill{pressed}-{show[0]}", show[0]); }
            if (brokeAt >= 0 && t - brokeAt > 0.25 && me.Open == "") { last = t; brokeAt = -1; if (smashed <= 3) Picture($"broken{smashed}", ""); }
            else if ((t - last > 3 && faced || t - last > 6 && did is "fighting" or "searching" or "leaving" || t - last > 20 || end) && saved < pictures && view.Dark == 0f)
            {
                last = t;
                Picture($"raid{++saved}", show.Length == 0 || end ? "" : show[(saved - 1) % show.Length]);
            }
            if (end) break;
        }
        Console.WriteLine($"{(under.Goods.Runs == 0 ? "Still inside" : under.Goods.GotOut ? "Got out" : "Died")}: {under.Goods.RunTotal} points, {under.Goods.RunMarks} marks; {creatures} creatures at most, {view.Foes.Heard[(int)FoeEventKind.Fired]} shots and {view.Foes.Heard[(int)FoeEventKind.Blow]} blows from them, {lost} health lost; {total / Math.Max(1, frames):0.000} ms a frame without drawing, worst {worst:0.00}; {view.Me.Corrections} corrections");
        film?.Save(Path.Combine(dir, "raid.wav"));
        return under.Goods.GotOut ? 0 : 1;
    }
}
