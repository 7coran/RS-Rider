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
    public sealed class Person { public required string Who, Model; public Vector3 At, Home; public float Yaw, Size, Tall; public int Number; public bool Gone; }

    const float Far = 110;
    /// <summary>Bodies for foes, hunters and other riders; the first is the rider's own.</summary>
    const int Players = 1, Foes_ = 12, Moving = Players + Foes_;
    /// <summary>Which model plays a foe, how big, and whether it walks on two legs.</summary>
    static readonly Dictionary<string, (string Model, float Size, bool Legs)> s_foes = new()
    {
        ["rat"] = ("rs_giant_rat", 1, false), ["imp"] = ("rs_imp", 1, false), ["thug"] = ("rs_thug", 1, true), ["guard"] = ("rs_guard", 1, true), ["dark_wizard"] = ("rs_dark_wizard", 1, true), ["gate1"] = ("rs_sergeant_at_arms", 1.3f, true),
        ["skeleton"] = ("rs_skeleton", 1, true), ["barbarian"] = ("rs_barbarian", 1, true), ["gate2"] = ("rs_sir_prysin", 1.3f, true), ["bear"] = ("rs_grizzly_bear", 1, false), ["unicorn"] = ("rs_unicorn", 1, false), ["zombie"] = ("rs_zombie", 1, true),
        ["gate3"] = ("rs_gunthor_the_brave", 1.35f, true), ["ghost"] = ("rs_ghost", 1, false), ["black_knight"] = ("rs_black_knight", 1, true), ["gate4"] = ("rs_curator_haig_halen", 1.4f, true), ["black_unicorn"] = ("rs_black_unicorn", 1, false), ["hill_giant"] = ("rs_hill_giant", 1, true),
        ["gate5"] = ("rs_katrine", 1.5f, true), ["dark_mage"] = ("rs_mage_of_zamorak", 1.05f, true), ["champion"] = ("rs_skeleton_002", 1.2f, true), ["gate6"] = ("rs_grizzly_bear", 1.8f, false), ["foreman"] = ("rs_hill_giant", 1.15f, true), ["gate7"] = ("rs_shilop", 1.6f, true), ["gate8"] = ("rs_ghost", 2.6f, false),
    };
    /// <summary>How the quests call somebody, where the level has another name for them.</summary>
    static readonly Dictionary<string, string> s_names = new()
    {
        ["Barter"] = "Bob Barter", ["Matt"] = "Murky Matt", ["Mage"] = "Mage of Zamorak", ["Clerk"] = "Information clerk", ["Tea"] = "Tea seller", ["Crier"] = "Town crier", ["Dog"] = "Stray dog", ["Farmer"] = "Master Farmer", ["Jack"] = "Hooknosed Jack", ["Chef"] = "Head chef",
        ["Sawyer"] = "Sawmill operator", ["Barman"] = "Bartender", ["Sergeant"] = "Sergeant-at-arms", ["Knight"] = "Black Knight", ["Warrior"] = "Warrior woman", ["Bounty clerk"] = "Guard", ["Colin"] = "Relobo Blinyo",
    };

    public static IEnumerable<string> Foes => s_foes.Keys;
    readonly People _people; readonly string _packs; readonly Ground _ground;
    readonly Person[] _all; readonly PersonModel[] _models; readonly Dictionary<Spot, Person?> _of = [];
    readonly Dictionary<string, PersonModel> _beasts = []; readonly Dictionary<string, Puppet> _puppets = []; readonly (string Id, bool Used)[] _slots = new (string, bool)[Moving]; int _next;
    public readonly string Rider;

    public Folk(Scene scene, string packs, JsonElement places, Ground ground, string rider = "rs_man")
    {
        (_packs, _ground, Rider) = (packs, ground, rider);
        var there = places.EnumerateArray().Where(p => p.GetProperty("kind").GetString() == "person").ToArray();
        _people = new(scene, new(Clips.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "people.clips")))), Moving + there.Length, Moving, 40);
        _all = new Person[there.Length]; _models = new PersonModel[there.Length];
        for (int i = 0; i < there.Length; i++)
        {
            var p = there[i]; var d = p.GetProperty("data"); var at = p.GetProperty("at"); string model = d.GetProperty("model").GetString()!; float size = d.GetProperty("size").GetSingle();
            _models[i] = _people.Animal(packs, model);
            Vector3 v = new(at[0].GetSingle(), at[1].GetSingle(), at[2].GetSingle());
            _all[i] = new() { Who = d.GetProperty("who").GetString()!, Model = model, At = v, Home = v, Yaw = p.GetProperty("yaw").GetSingle(), Size = size, Tall = _models[i].Beast!.Middle * 2 * size, Number = Moving + i };
        }
        foreach (var (model, _, legs) in s_foes.Values) if (legs) Puppet(model); else _beasts[model] = _people.Animal(packs, "creatures/" + model);
        Puppet(rider);
        _people.Ready(scene.Material(Scene.Plain, Scene.Srgb(0.12f, 0.12f, 0.13f), Scene.None, Scene.None, 0.3f, Scene.None));
        for (int i = 0; i < _all.Length; i++) { var a = _all[i]; _people.Dress(a.Number, _models[i], a.Size); a.At.Y = MathF.Abs(ground.Height(a.At.X, a.At.Z) - a.At.Y) < 0.6f ? ground.Height(a.At.X, a.At.Z) : a.At.Y; }
        _people.Dress(0, Puppet(rider).Model);
        // everybody starts where they stand, or the first picture has them all in one heap
        Begin(); foreach (var a in _all) Stand(a); End(default, 1 / 60f, true);
        _people.Settle();
    }

    Puppet Puppet(string model) => _puppets.TryGetValue(model, out var p) ? p : _puppets[model] = new(_people, _packs, "creatures/" + model);
    public Puppet Body => _puppets[Rider];

    /// <summary>Whoever a spot is about: the nearest of that name, or nobody.</summary>
    public Person? Of(Spot spot)
    {
        if (_of.TryGetValue(spot, out var known)) return known;
        string name = s_names.GetValueOrDefault(spot.What, spot.What);
        bool Same(Person p) => spot.Kind is "talk" or "contract" ? p.Who == name || p.Who.Split(' ').Contains(name) : spot.Kind == "bank" ? p.Who == "Banker" : false;
        var best = _all.Where(Same).MinBy(p => Vector3.DistanceSquared(p.At, spot.At));
        return _of[spot] = best != null && Vector3.Distance(best.At, spot.At) < 45 ? best : null;
    }

    public void Begin() { _next = Players; Array.Clear(_slots); }
    void Stand(Person p) => _people.ShowAnimal(p.Number, new() { At = p.At, Yaw = p.Yaw, Doing = -1 });

    /// <summary>The rider; <paramref name="tilt"/> is how the bike under them stands, in their own axes.</summary>
    public void Rides(in Puppet.Pose pose, Vector3 at, float yaw, Quaternion tilt)
    {
        var rows = Body.Set(pose); Span<Rows> all = stackalloc Rows[rows.Length]; var m = Matrix4x4.CreateFromQuaternion(tilt);
        Vector4 x = new(m.M11, m.M21, m.M31, 0), y = new(m.M12, m.M22, m.M32, 0), z = new(m.M13, m.M23, m.M33, 0);
        for (int k = 0; k < rows.Length; k++) { var r = rows[k]; all[k] = new() { X = r.X * x.X + r.Y * x.Y + r.Z * x.Z, Y = r.X * y.X + r.Y * y.Y + r.Z * y.Z, Z = r.X * z.X + r.Y * z.Y + r.Z * z.Z }; }
        _people.Show(0, all, at, yaw * 180 / MathF.PI);
    }

    /// <summary>Whether the level has one of these standing about here already.</summary>
    public bool Stands(string foe, Vector3 at, float within) => s_foes.TryGetValue(foe, out var f) && _all.Any(p => p.Model.StartsWith("creatures/" + f.Model) && Vector3.DistanceSquared(p.At, at) < within * within);

    /// <summary>A foe somewhere of its own, in place of one that stands in the level.</summary>
    /// <param name="stride">Radians of its step; <paramref name="speed"/> in metres a second.</param>
    public void Foe(string id, Vector3 at, float yaw, float stride, float speed, float strike, bool hurt, float time)
    {
        if (_next >= Moving || !s_foes.TryGetValue(id, out var f)) return;
        int i = _next++; float degrees = yaw * 180 / MathF.PI;
        if (f.Legs)
        {
            var body = Puppet(f.Model); _people.Dress(i, body.Model);
            var rows = body.Set(body.Walk(stride, Math.Clamp(speed / 5f, 0, 1), time, strike, hurt ? 1 : 0));
            if (f.Size == 1) { _people.Show(i, rows, at, degrees); return; }
            Span<Rows> big = stackalloc Rows[rows.Length]; for (int k = 0; k < rows.Length; k++) big[k] = new() { X = rows[k].X * f.Size, Y = rows[k].Y * f.Size, Z = rows[k].Z * f.Size };
            _people.Show(i, big, at, degrees);
            return;
        }
        // four legs without a walk of their own: they come in bounds
        var ahead = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)); float hop = id is "ghost" or "gate8" ? 0.25f + 0.1f * MathF.Sin(time * 2) : speed > 0.3f ? 0.16f * MathF.Abs(MathF.Sin(stride * 0.5f)) * f.Size : 0;
        _people.Dress(i, _beasts[f.Model], f.Size);
        _people.ShowAnimal(i, new() { At = at + Vector3.UnitY * (hop + MathF.Max(0, strike < 0.5f ? strike : 1 - strike) * 0.7f) + ahead * (strike > 0.5f ? (1 - MathF.Abs(strike * 4 - 3)) * 0.8f : -strike * 0.5f), Yaw = degrees, Doing = -1 });
    }
    public static float Tall(string id) => s_foes.TryGetValue(id, out var f) ? f.Size * (f.Model.Contains("rat") || f.Model.Contains("imp") ? 0.75f : f.Model.Contains("giant") ? 2.6f : f.Model.Contains("bear") ? 1.45f : 1.75f) : 1.7f;

    /// <summary>Ends the frame: whoever stands near the eye is drawn.</summary>
    public void End(Vector3 eye, float dt, bool all = false)
    {
        if (!all) foreach (var p in _all) if (!p.Gone && Vector3.DistanceSquared(p.At, eye) < Far * Far) Stand(p); else _people.Hide(p.Number);
        for (int i = _next; i < Moving; i++) _people.Hide(i);
        _people.Update(eye, dt);
    }
}
