using System.Numerics;
using System.Text.Json;
using Rider.Rules;
using Sapien.Engine;
using Sapien.Motion;
using Pose = Sapien.Engine.Pose;

namespace Rider.Game;

/// <summary>Everybody with a finished body: those the level has standing about, whoever is fought or runs, and the rider. Names of models are known here and nowhere else.</summary>
sealed class Folk
{
    public sealed class Person { public required string Who, Model; public Vector3 At, Home, Moved; public float Yaw, Size, Tall, Faces, Turn, Busy; public int Doing = -1; public int Number; public bool Gone; }

    const float Far = 110, Wide = 0.95f;
    /// <summary>Bodies for foes, hunters and other riders; the first is the rider's own.</summary>
    /// <summary>Bodies for others in a race; those who are nearest have one.</summary>
    public const int Racing = 10; public const int Players = 3 + Racing; const int Foes_ = 12, Moving = Players + Foes_;
    /// <summary>Which model plays a foe, how big, and whether it walks on two legs.</summary>
    static readonly Dictionary<string, (string Model, float Size, bool Legs)> s_foes = new()
    {
        ["rat"] = ("rs_giant_rat", 1, false), ["imp"] = ("rs_imp", 1, false), ["thug"] = ("rs_thug", 1, true), ["guard"] = ("rs_guard", 1, true), ["dark_wizard"] = ("rs_dark_wizard", 1, true), ["gate1"] = ("rs_sergeant_at_arms", 1.3f, true),
        ["skeleton"] = ("rs_skeleton", 1, true), ["barbarian"] = ("rs_barbarian", 1, true), ["gate2"] = ("rs_sir_prysin", 1.3f, true), ["bear"] = ("rs_grizzly_bear", 1, false), ["unicorn"] = ("rs_unicorn", 1, false), ["zombie"] = ("rs_zombie", 1, true),
        ["gate3"] = ("rs_gunthor_the_brave", 1.35f, true), ["ghost"] = ("rs_ghost", 1, false), ["black_knight"] = ("rs_black_knight", 1, true), ["gate4"] = ("rs_curator_haig_halen", 1.4f, true), ["black_unicorn"] = ("rs_black_unicorn", 1, false), ["hill_giant"] = ("rs_hill_giant", 1, true),
        ["gate5"] = ("rs_katrine", 1.5f, true), ["dark_mage"] = ("rs_mage_of_zamorak", 1.05f, true), ["champion"] = ("rs_skeleton_002", 1.2f, true), ["gate6"] = ("rs_grizzly_bear", 1.8f, false), ["foreman"] = ("rs_hill_giant", 1.15f, true), ["gate7"] = ("rs_shilop", 1.6f, true), ["gate8"] = ("rs_ghost", 2.6f, false),
        // our own (Content/models): how they move is in Bosses for those on two legs, in their clips for the others
        ["lesser_demon"] = ("rs_hill_giant", 0.9f, true), ["greater_demon"] = ("rs_hill_giant", 1.05f, true), ["moss_giant"] = ("rs_hill_giant", 1.1f, true), ["ice_giant"] = ("rs_hill_giant", 1.1f, true), ["ankou"] = ("rs_skeleton", 1.1f, true),
        ["hellhound"] = ("hellhound", 1.15f, false), ["green_dragon"] = ("green_dragon", 1.15f, false), ["black_dragon"] = ("black_dragon", 1.3f, false),
        // what is hunted, as big as it is made (tools/models/prey.py)
        ["prey0"] = ("rabbit", 1, false), ["prey1"] = ("fox", 1, false), ["prey2"] = ("kebbit", 1, false), ["prey3"] = ("swamp_lizard", 1, false), ["prey4"] = ("blue_drake", 1, false), ["prey5"] = ("red_salamander", 1, false), ["prey6"] = ("black_drake", 1, false), ["prey7"] = ("hellhound", 1.1f, false),
    };
    static readonly string s_ours = Path.Combine(AppContext.BaseDirectory, "Content", "models");
    static bool Ours(string model) => File.Exists(Path.Combine(s_ours, "creatures", model + ".pack"));
    /// <summary>Whether a foe has a way of winding up for all the seconds a blow is called ahead: such a one turns to the rider for it.</summary>
    public static bool Winds(string id) => Bosses.Tall(id) > 0 || s_foes.TryGetValue(id, out var f) && Ours(f.Model);
    /// <summary>How the quests call somebody, where the level has another name for them.</summary>
    static readonly Dictionary<string, string> s_names = new()
    {
        ["Barter"] = "Bob Barter", ["Matt"] = "Murky Matt", ["Mage"] = "Mage of Zamorak", ["Clerk"] = "Information clerk", ["Tea"] = "Tea seller", ["Crier"] = "Town crier", ["Dog"] = "Stray dog", ["Farmer"] = "Master Farmer", ["Jack"] = "Hooknosed Jack", ["Chef"] = "Head chef",
        ["Sawyer"] = "Sawmill operator", ["Barman"] = "Bartender", ["Sergeant"] = "Sergeant-at-arms", ["Knight"] = "Black Knight", ["Warrior"] = "Warrior woman", ["Bounty clerk"] = "Guard", ["Colin"] = "Relobo Blinyo",
    };

    /// <summary>Whoever plays one body now: what it is busy with and for how long still.</summary>
    struct Act { public string? Key; public bool Used; public int Doing; public float Left, Yaw; public bool Hurt, Struck; }

    public static IEnumerable<string> Foes => s_foes.Keys; public IReadOnlyList<Person> People => _all;
    /// <summary>The model of whoever the quests call by this name, or null.</summary>
    public string? Model(string who) { string name = s_names.GetValueOrDefault(who, who); return (_all.FirstOrDefault(p => p.Who == name) ?? _all.FirstOrDefault(p => p.Who.Split(' ').Contains(name)))?.Model; }
    readonly People _people; readonly string _packs; readonly Ground _ground;
    readonly Person[] _all; readonly PersonModel[] _models; readonly Dictionary<Spot, Person?> _of = [];
    readonly Dictionary<string, PersonModel> _beasts = []; readonly Dictionary<string, Puppet> _puppets = []; readonly Act[] _slots = new Act[Moving]; float _dt;
    string _rider;
    /// <summary>Whose body the player has; another one from one frame to the next, as long as it was made for this.</summary>
    public string Rider { get => _rider; set { if (_puppets.ContainsKey(value)) _rider = value; } }

    public Folk(Scene scene, string packs, JsonElement places, Ground ground, string rider = "rider_m")
    {
        if (rider.StartsWith("rider_") && Guise.All.All(k => k.Id != rider)) rider = Guise.Of(rider).Id; if (!Dresser.Has(rider) && rider.StartsWith("rider_")) rider = "rs_man";
        (_packs, _ground, _rider) = (packs, ground, rider);
        var there = places.EnumerateArray().Where(p => p.GetProperty("kind").GetString() == "person").ToArray();
        var clips = Clips.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "people.clips"))); Strides = new(clips);
        _people = new(scene, new(clips), Moving + there.Length, Moving, 40);
        _all = new Person[there.Length]; _models = new PersonModel[there.Length];
        for (int i = 0; i < there.Length; i++)
        {
            var p = there[i]; var d = p.GetProperty("data"); var at = p.GetProperty("at"); string model = d.GetProperty("model").GetString()!; float size = d.GetProperty("size").GetSingle();
            _models[i] = _people.Animal(packs, model);
            Vector3 v = new(at[0].GetSingle(), at[1].GetSingle(), at[2].GetSingle());
            _all[i] = new() { Who = d.GetProperty("who").GetString()!, Model = model, At = v, Home = v, Yaw = p.GetProperty("yaw").GetSingle(), Faces = p.GetProperty("yaw").GetSingle(), Size = size, Tall = _models[i].Beast!.Middle * 2 * size, Number = Moving + i };
        }
        _dresser = new(_people, scene); bool own = Dresser.Has(rider);
        if (own) foreach (string body in Guise.All.Select(k => k.Id)) { _puppets[body] = new(_dresser.Wearing(body, Outfit.Plain.Pieces(Guise.Of(body)))); _mine[body] = new(_puppets[body].Model); foreach (string piece in Outfit.All) _dresser.Ready(body, piece); }
        foreach (string model in s_foes.Values.Select(f => f.Model).Where(m => m.StartsWith("rs_") || Ours(m)).Append(own ? "rs_man" : rider).Distinct())
            if ((_beasts[model] = _people.Animal(Ours(model) ? s_ours : packs, "creatures/" + model)).Beast!.Find("walk") < 0) Puppet(model);
        if (own) _bosses = new(_dresser);
        // whoever races in a skirt or an apron has a body of ours with trousers for it (tools/models/racers.py): on the bones of the level such clothes tear in the saddle
        foreach (string m in Racer.All.Select(r => r.Model).Distinct()) if (m.StartsWith("rs_") && "racer_" + m[3..] is var cut && Dresser.Has(cut)) _puppets[m] = new(_dresser.Wearing(cut, ("dress", 0)));
        if (!own) Puppet(rider); else _dresser.Room();
        foreach (string m in Racer.All.Select(r => r.Model).Distinct()) if (!_puppets.ContainsKey(m)) { if (File.Exists(Path.Combine(packs, "creatures", m + ".pack"))) Puppet(m); else _puppets[m] = Puppet(rider); }
        _people.Rooms = (Moving, _models.Length == 0 ? 1 : _models.Max(m => m.Parts.Count + m.CarriedParts.Count + m.Arms.Count));
        _people.Ready(scene.Material(Scene.Plain, Scene.Srgb(0.12f, 0.12f, 0.13f), Scene.None, Scene.None, 0.3f, Scene.None)); _bosses?.Bikes(scene);
        for (int i = 0; i < _all.Length; i++) { var a = _all[i]; _people.Dress(a.Number, _models[i], a.Size); a.At.Y = MathF.Abs(ground.Height(a.At.X, a.At.Z) - a.At.Y) < 0.6f ? ground.Height(a.At.X, a.At.Z) : a.At.Y; }
        // the rider, and two who only ride along: their own best time and the pace asked for
        for (int i = 0; i < Players; i++) _people.Dress(i, Puppet(rider).Model);
        // everybody starts where they stand, or the first picture has them all in one heap
        Begin(); foreach (var a in _all) Stand(a); End(default, 1 / 60f, true);
        _people.Settle();
    }

    readonly Dresser _dresser; readonly Bosses? _bosses;
    /// <summary>The fight as it stands, for whoever in it moves by it.</summary>
    public Bosses.Moment? Fights;
    Puppet Puppet(string model) => _puppets.TryGetValue(model, out var p) ? p : _puppets[model] = new(_people, _packs, "creatures/" + model);
    /// <summary>The rider's own body, apart from everybody else's: what they wear changes while playing.</summary>
    readonly Dictionary<string, Puppet> _mine = []; Outfit _worn = Outfit.Plain; Looks? _look; string? _wornBy;
    public Puppet Body => _mine.TryGetValue(Rider, out var own) ? own : _puppets[Rider];
    /// <summary>The rider in these clothes from now on. Costs nothing while they stay the same.</summary>
    public void Wears(in Outfit what, Looks? asked = null) { var look = asked ?? _look; if ((what == _worn && _wornBy == Rider && look == _look) || !_mine.TryGetValue(Rider, out var own)) return; (_worn, _wornBy, _look) = (what, Rider, look); own.Wear(_dresser.Wearing(Rider, look, what.Pieces(Guise.Of(Rider), look))); }

    /// <summary>Whoever a spot is about: the nearest of that name, or nobody.</summary>
    public Person? Of(Spot spot)
    {
        if (_of.TryGetValue(spot, out var known)) return known;
        string name = s_names.GetValueOrDefault(spot.What, spot.What);
        bool Same(Person p) => spot.Kind is "talk" or "contract" ? p.Who == name || p.Who.Split(' ').Contains(name) : spot.Kind == "bank" ? p.Who == "Banker" : false;
        var best = _all.Where(Same).MinBy(p => Vector3.DistanceSquared(p.At, spot.At));
        return _of[spot] = best != null && Vector3.Distance(best.At, spot.At) < 45 ? best : null;
    }

    public void Begin() { for (int i = 0; i < Moving; i++) _slots[i].Used = false; _bosses?.Begin(); }

    /// <summary>Who comes by and how fast: the feet, and the way with its metres a second.</summary>
    public (Vector3 At, Vector3 Way) Passes;

    /// <summary>Whoever stands where somebody rides takes a step to the side, and goes back afterwards.</summary>
    Vector3 Aside(Person p, out float steps)
    {
        Vector3 want = default; float speed = Passes.Way.Length();
        if (speed > 1.5f && MathF.Abs(p.At.Y - Passes.At.Y) < 1.5f)
        {
            Vector3 way = Passes.Way / speed, side = new(way.Z, 0, -way.X), to = p.At - Passes.At; float ahead = Vector3.Dot(to, way), off = Vector3.Dot(to, side);
            if (ahead > -1.2f && ahead < speed * 0.9f + 1 && MathF.Abs(off) < Wide) want = side * ((off < 0 ? -1 : 1) * Wide - off);
        }
        var step = (want - p.Moved) * MathF.Min(1, _dt * (want == default ? 1.5f : 5)); p.Moved += step; steps = _dt > 0 ? step.Length() / _dt : 0;
        if (p.Moved.LengthSquared() < 1e-4f) return p.At;
        var at = p.At + p.Moved; float h = _ground.Height(at.X, at.Z); return at with { Y = MathF.Abs(h - p.At.Y) < 0.5f ? h : p.At.Y };
    }

    void Stand(Person p)
    {
        // whoever is busy with something turns back to it afterwards
        float want = p.Busy > 0 ? p.Turn : p.Yaw; p.Busy -= _dt;
        p.Faces += (MathF.IEEERemainder(want - p.Faces, 360)) * MathF.Min(1, _dt * 5);
        if (p.Busy <= 0) p.Doing = -1;
        var at = Aside(p, out float steps);
        _people.ShowAnimal(p.Number, new() { At = at, Yaw = p.Faces, Speed = steps, Doing = steps > 0.2f ? -1 : p.Doing });
    }

    /// <summary>Somebody turns to a point and makes a gesture, if they have it: "wave", "think", "laugh" ...</summary>
    public void Gesture(Person p, Vector3 to, string clip, float seconds = 0)
    {
        var beast = _models[p.Number - Moving].Beast!; int doing = beast.Find(clip);
        (p.Turn, p.Doing, p.Busy) = (MathF.Atan2(to.X - p.At.X, to.Z - p.At.Z) * 180 / MathF.PI, doing, seconds > 0 ? seconds : doing >= 0 ? beast.Seconds(doing) : 2);
    }
    /// <summary>Whoever stands within reach, nearest first.</summary>
    public Person? Near(Vector3 at, float within) => _all.Where(p => !p.Gone && p.Busy <= 0 && Vector3.DistanceSquared(p.At, at) < within * within).MinBy(p => Vector3.DistanceSquared(p.At, at));

    /// <summary>The rider; <paramref name="tilt"/> is how the bike under them stands, in their own axes.</summary>
    public void Rides(in Puppet.Pose pose, Vector3 at, float yaw, Quaternion tilt, int who = 0, Puppet? body = null)
    {
        body ??= Body; _people.Dress(who, body.Model); var rows = body.Set(pose); Span<Rows> all = stackalloc Rows[rows.Length]; var m = Matrix4x4.CreateFromQuaternion(tilt);
        Vector4 x = new(m.M11, m.M21, m.M31, 0), y = new(m.M12, m.M22, m.M32, 0), z = new(m.M13, m.M23, m.M33, 0);
        for (int k = 0; k < rows.Length; k++) { var r = rows[k]; all[k] = new() { X = r.X * x.X + r.Y * x.Y + r.Z * x.Z, Y = r.X * y.X + r.Y * y.Y + r.Z * y.Z, Z = r.X * z.X + r.Y * z.Y + r.Z * z.Z }; }
        _people.Show(who, all, at, yaw * 180 / MathF.PI);
    }
    public Puppet Racer1(string model) => _puppets.GetValueOrDefault(model, Body);
    /// <summary>One of those who are not really there: a single tone from head to foot.</summary>
    public void Ghost(int who, uint tone) => _people.Paint(who, tone);
    public void Gone(int who) => _people.Hide(who);

    /// <summary>Whether the level has one of these standing about here already.</summary>
    public bool Stands(string foe, Vector3 at, float within)
    {
        // asked for many places every frame, so nothing here may take memory
        const string creatures = "creatures/";
        if (!s_foes.TryGetValue(foe, out var f)) return false;
        foreach (var p in _all) if (Vector3.DistanceSquared(p.At, at) < within * within && p.Model.StartsWith(creatures, StringComparison.Ordinal) && p.Model.AsSpan(creatures.Length).StartsWith(f.Model, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>How the rider's own feet go.</summary>
    public readonly Strides Strides;
    /// <summary>The rider on their own feet as <see cref="Strides"/> has them, with so much of another pose over arms and back, and over everything.</summary>
    public void Walks(in Strides.Going g, in Puppet.Pose other, float arms, float whole) { _people.Dress(0, Body.Model); _people.Show(0, Strides.Rows(arms > 0 || whole > 0 ? Body.Set(other) : default, arms, whole), g.At, g.Yaw * 180 / MathF.PI); }
    /// <summary>The same for a body without named bones, at the pace of the ground under it.</summary>
    public bool Runs(Vector3 at, float yaw, float speed)
    {
        if (Body.Named || _beasts[Rider].Beast!.Find("run") < 0) return false;
        _people.Dress(0, _beasts[Rider], 1); _people.ShowAnimal(0, new() { At = at, Yaw = yaw * 180 / MathF.PI, Speed = speed, Doing = -1 });
        return true;
    }

    /// <summary>A foe somewhere of its own, in place of one that stands in the level. The same key is the same one in every frame.</summary>
    /// <param name="speed">Metres a second over the ground.</param>
    /// <param name="strike">0 to 1 over the last second before its blow lands.</param>
    /// <returns>Whether it is still to be seen: whoever fell lies a while and is gone.</returns>
    public bool Foe(string id, int key, Vector3 at, float yaw, float speed, float strike, bool hurt, float time, float fallen = -1)
    {
        if (!s_foes.TryGetValue(id, out var f)) return false;
        if (_bosses?.Has(id) != true && !_beasts.ContainsKey(f.Model)) return false;
        if (_bosses?.Has(id) == true) return Boss(id, key, at, yaw, speed, hurt, time, fallen);
        string name = id + key; int i = Slot(name); if (i < 0) return false;
        ref var act = ref _slots[i]; float degrees = yaw * 180 / MathF.PI;
        if (act.Key == null) act = new() { Key = name, Doing = -1, Yaw = degrees };
        act.Used = true; act.Yaw += MathF.IEEERemainder(degrees - act.Yaw, 360) * MathF.Min(1, _dt * 9);
        var model = _beasts[f.Model]; var beast = model.Beast!;
        if (beast.Find("walk") < 0 && fallen < 0)
        {
            var body = Puppet(f.Model); _people.Dress(i, body.Model);
            var rows = body.Set(body.Walk(time * (3 + speed), Math.Clamp(speed / 5f, 0, 1), time, strike, hurt ? 1 : 0));
            Span<Rows> big = stackalloc Rows[rows.Length]; for (int k = 0; k < rows.Length; k++) big[k] = new() { X = rows[k].X * f.Size, Y = rows[k].Y * f.Size, Z = rows[k].Z * f.Size };
            _people.Show(i, big, at, act.Yaw);
            return true;
        }
        _people.Dress(i, model, f.Size);
        if (fallen >= 0)
        {
            int death = beast.Find("caught") is >= 0 and var caught ? caught : beast.Find("death"); float lies = (death >= 0 ? beast.Seconds(death) : 0.4f) + 1.2f;
            // without a way of dying it is simply taken off the board
            _people.ShowAnimal(i, new() { At = at - Vector3.UnitY * MathF.Max(0, fallen - lies) * 0.8f, Yaw = act.Yaw, Doing = death >= 0 ? death : beast.Find("hit") });
            return fallen < lies + 2;
        }
        act.Left -= _dt;
        void Do(ref Act a, string clip, string other) { int c = beast.Find(clip); if (c < 0) c = beast.Find(other); if (c >= 0) (a.Doing, a.Left) = (c, beast.Seconds(c)); }
        if (beast.Find("windup") is >= 0 and var winds && key == 0 && Fights is { } m)
        {
            // its clip strikes four seconds in, which is how far ahead a blow is called; between two it snaps at whoever is there
            if (m.Until <= Rules.Fight.Warned && !act.Struck) { act.Struck = true; (act.Doing, act.Left) = (winds, beast.Seconds(winds) - (Rules.Fight.Warned - m.Until)); }
            else if (m.Until > Rules.Fight.Warned + 1) { act.Struck = false; if (act.Left <= -3.5f && m.Until > Rules.Fight.Warned + 2.5f) Do(ref act, ((int)time & 1) == 0 ? "attack" : "attack_2", "attack"); }
            if (hurt && !act.Hurt && act.Left <= 0) Do(ref act, "hit", "parry"); act.Hurt = hurt; if (act.Left <= 0) act.Doing = -1;
            _people.ShowAnimal(i, new() { At = at, Yaw = act.Yaw, Speed = act.Left > 0 ? 0 : speed, Doing = act.Doing });
            return true;
        }
        // the blow of the clip lands past its middle: long ones start late in their own time, so that the warning and the arm agree
        if (strike > 0.35f && !act.Struck) { act.Struck = true; Do(ref act, ((int)(time / 7) & 1) == 0 ? "attack" : "attack_2", "attack"); act.Left = MathF.Min(act.Left, 1.5f); }
        else if (hurt && !act.Hurt && act.Left <= 0) Do(ref act, "hit", "parry");
        if (strike <= 0) act.Struck = false; act.Hurt = hurt;
        if (act.Left <= 0) act.Doing = beast.Find("fight_ready") is >= 0 and var r ? r : beast.Find("ready");
        // whoever strikes has no time for steps: it goes along with the rider in one leap
        _people.ShowAnimal(i, new() { At = at, Yaw = act.Yaw, Speed = act.Left > 0 ? 0 : speed, Doing = act.Doing });
        return true;
    }
    int Slot(string name) { int i = Array.FindIndex(_slots, Players, s => s.Key == name); return i >= 0 ? i : Array.FindIndex(_slots, Players, s => !s.Used && s.Key == null); }
    float _heading; 
    bool Boss(string id, int key, Vector3 at, float yaw, float speed, bool hurt, float time, float fallen)
    {
        // in a fight the way they go is the rider's; whoever only stands about faces where they go
        var m = fallen < 0 && key == 0 && Fights is { } f ? f with { Hurt = hurt } : Bosses.Moment.Peace; if (fallen < 0) _heading = Fights != null && key == 0 ? Heading : yaw; float heading = _heading;
        int first = Slot(id + key + "." + 0); if (first < 0) return false; ref var act = ref _slots[first]; float degrees = yaw * 180 / MathF.PI; if (act.Key == null) act.Yaw = degrees; act.Yaw += MathF.IEEERemainder(degrees - act.Yaw, 360) * MathF.Min(1, _dt * 7);
        float faces = Bosses.Rides(id) ? heading * 180 / MathF.PI : act.Yaw; var way = new Vector3(MathF.Sin(heading), 0, MathF.Cos(heading)); float slope = Bosses.Rides(id) ? MathF.Atan(Math.Clamp((_ground.Height(at.X + way.X * 0.6f, at.Z + way.Z * 0.6f) - _ground.Height(at.X - way.X * 0.5f, at.Z - way.Z * 0.5f)) / 1.1f, -0.4f, 0.4f)) : 0;
        if (fallen > 4) at.Y -= (fallen - 4) * 0.6f;
        _bosses!.Put(id, at, faces * MathF.PI / 180, heading, speed, slope, m, fallen, time, _dt, (body, who, rows) =>
        {
            int i = Slot(id + key + "." + body); if (i < 0) return; _slots[i].Key = id + key + "." + body; _slots[i].Used = true; _people.Dress(i, who.Model); _people.Show(i, rows, at, faces);
        });
        return fallen < 6;
    }
    /// <summary>Radians the rider goes, and with them whoever they fight.</summary>
    public float Heading;
    public static float Tall(string id) => Bosses.Tall(id) is > 0 and var tall && Dresser.Has(id == "gate7" ? "gate7a" : id) ? tall : s_foes.TryGetValue(id, out var f) ? f.Size * (f.Model.Contains("rat") || f.Model.Contains("imp") ? 0.75f : f.Model.Contains("giant") ? 2.6f : f.Model.Contains("dragon") ? 2.2f : f.Model.Contains("hound") ? 1.25f : f.Model.Contains("bear") ? 1.45f : 1.75f) : 1.7f;

    /// <summary>Ends the frame: whoever stands near the eye is drawn.</summary>
    public void End(Vector3 eye, float dt, bool all = false, Func<Vector3, float, bool>? covers = null)
    {
        _dt = dt;
        if (!all) foreach (var p in _all) if (!p.Gone && covers?.Invoke(p.At, 1.7f) != true && Vector3.DistanceSquared(p.At, eye) < Far * Far) Stand(p); else _people.Hide(p.Number);
        for (int i = Players; i < Moving; i++) if (!_slots[i].Used) { _slots[i] = default; _people.Hide(i); }
        _people.Update(eye, dt);
    }
}
