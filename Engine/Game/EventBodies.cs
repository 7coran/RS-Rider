using System.Numerics;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Engine;
using Sapien.Foes;
using Sapien.Motion;

namespace Sapien.Game;

/// <summary>
/// The giant of an open event, the chains that hold it and the bells beside it, as finished shapes (Blender/foes/giant.py). Without their packs
/// <see cref="GiantFigures"/> draws them in boxes. Each has a place of its own among the drawn characters.
/// </summary>
sealed class EventBodies
{
    /// <summary>More bells than hang at once: broken ones are still falling.</summary>
    const int Bells = 6, Chains = RingPlaces.Size;
    public const int Most = 1 + Chains + Bells;
    const string Own = "creatures/giant/";
    /// <summary>What chain.glb is: this many pieces, each so long.</summary>
    const int Links = 30;
    const float LinkLong = 0.736f;
    const float FallSeconds = 2.6f;

    struct Bell { public int Id, Health; public Vector3 At; public float Swing, Speed, Floor, Broken; public bool Seen; }

    readonly People _people;
    readonly PersonModel _giant, _chain, _bell;
    readonly int _first;
    readonly GiantFigure _figure = new();
    readonly Bell[] _bells = new Bell[Bells];
    readonly float[] _tight = new float[Chains];
    // what is worked out, in the order the pieces have here, and as the model has them
    readonly Rows[] _rows = new Rows[People.Bones], _put = new Rows[People.Bones];
    readonly int[] _ofGiant, _ofChain, _ofBell;
    int _who, _shown = -1;
    /// <summary>The pieces of a chain and of a bell; what never moves comes first.</summary>
    const int Stays = 0, Anchor = 1, FirstLink = 2, Yoke = 1, Clapper = 2;
    static readonly Vector3 s_pivot = new(0f, 1.62f, 0f);

    EventBodies(People people, string packs, int first)
    {
        (_people, _first, _giant, _chain, _bell) = (people, first, people.Creature(packs, "creatures/giant"), people.Creature(packs, Own + "chain"), people.Creature(packs, Own + "bell"));
        static int[] Order(PersonModel m, IEnumerable<string> names) => [.. names.Select(n => m.Made.Find(n) is var b and >= 0 ? b : throw new InvalidDataException($"{m.Made.Name} has no {n}"))];
        _ofGiant = Order(_giant, GiantFigure.Names);
        _ofChain = Order(_chain, ["Hips", "Anchor", .. Enumerable.Range(0, Links).Select(i => $"Link.{i}")]);
        _ofBell = Order(_bell, ["Hips", "Yoke", "Clapper", "Shard.0", "Shard.1", "Shard.2"]);
    }

    void Show(int place, int[] order, PersonModel model, Vector3 at, float yaw)
    {
        for (int i = 0; i < order.Length; i++) _put[order[i]] = _rows[i];
        _people.Show(_first + place, _put.AsSpan(0, model.Made.Bones.Length), at, yaw);
    }

    public static bool Packed(string packs) => new[] { "creatures/giant", Own + "chain", Own + "bell" }.All(n => File.Exists(Path.Combine(packs, n + ".pack")));
    /// <summary>Before <see cref="People.Ready"/>. The characters from <paramref name="first"/> on are theirs.</summary>
    public static EventBodies Load(People people, string packs, int first) => new(people, packs, first);
    /// <summary>After <see cref="People.Ready"/>.</summary>
    public void Dress() { for (int i = 0; i < Most; i++) _people.Dress(_first + i, i == 0 ? _giant : i <= Chains ? _chain : _bell); }

    /// <summary>What a bell that breaks falls on, from here down; null = far below.</summary>
    public Func<Vector3, float?>? Ground;

    public void Frame(List<BodyNews> all, in EventNews here, double shown, float dt)
    {
        int giant = -1;
        for (int i = 0; i < all.Count; i++) if (all[i].Kind == BodyKind.Giant && (giant < 0 || all[i].Id == here.Giant.Body)) giant = i;
        if (giant < 0) { if (_shown != 0) for (int i = 0; i <= Chains; i++) _people.Hide(_first + i); _shown = 0; }
        else Giant(all[giant], in here, shown, dt);

        for (int i = 0; i < Bells; i++) _bells[i].Seen = false;
        foreach (var o in all) if (o.Kind == BodyKind.Bell && !o.Dead) Hangs(in o);
        for (int i = 0; i < Bells; i++) if (_bells[i].Id != 0) Swing(i, dt);
    }

    void Giant(BodyNews o, in EventNews here, double shown, float dt)
    {
        if (_who != o.Id) { _who = o.Id; _figure.Begin(); }
        _shown = 1;
        var m = new GiantMoment { Now = shown, Dead = o.Dead, Place = o.Feet, Yaw = o.Yaw };
        bool told = here.Giant.Body == o.Id;
        if (told)
        {
            ref readonly var g = ref here.Giant;
            (m.Open, m.Round) = (g.Open, Math.Min(here.Stage / 2, 2));
            int best = 0;
            for (int i = 1; i < GiantSlams.Size; i++) if (g.Slams[i].Lands != 0 && (g.Slams[best].Lands == 0 || g.Slams[i].Lands < g.Slams[best].Lands)) best = i;
            if (g.Slams[best].Lands != 0) (m.Slam, m.SlamAt) = (g.Slams[best].Lands, g.Slams[best].At);
            m.Wave = g.Wave;
        }
        _figure.Update(in m, dt);
        _figure.Write(_rows);
        Show(0, _ofGiant, _giant, _figure.Place, _figure.Yaw);
        for (int i = 0; i < Chains; i++)
            if (told && !o.Dead) Chain(i, here.Giant.Rings[i], here.Giant.Hands[0] > 0 && !here.Giant.Open, dt); else _people.Hide(_first + 1 + i);
    }

    /// <summary>From the belt to its ring in the ground: it hangs through, and goes tight when somebody pulls.</summary>
    void Chain(int i, Vector3 ring, bool pulled, float dt)
    {
        _tight[i] += ((pulled ? 1f : 0f) - _tight[i]) * (1f - MathF.Exp(-6f * dt));
        // the belt's eye that looks most towards this ring
        Vector3 from = default; float near = float.MaxValue;
        for (int k = 0; k < 3; k++) { var eye = _figure.Eye(k); float d = Vector3.DistanceSquared(eye, ring); if (d < near) (near, from) = (d, eye); }
        Vector3 to = ring + Vector3.UnitY * 0.36f, way = to - from;
        float sag = 1.5f - 1.38f * _tight[i], yaw = MathF.Atan2(way.X, way.Z) * Maths.ToDegrees, flat = new Vector2(way.X, way.Z).Length(), floor = ring.Y - from.Y + 0.07f;
        // in the plane of the chain: z along the ground, y up, from the eye
        Vector3 Hang(float t) { float y = way.Y * t - 4f * sag * t * (1f - t); return new(0f, MathF.Max(y, MathF.Min(floor, 0f)), flat * t); }
        _rows[Stays] = GiantFigure.Row(Quaternion.Identity, default, default);
        _rows[Anchor] = GiantFigure.Row(Quaternion.Identity, default, new(0f, ring.Y - from.Y, flat));
        float t0 = 0f;
        Vector3 at = default;
        for (int k = 0; k < Links; k++)
        {
            Vector3 next = at + new Vector3(0f, -LinkLong, 0f);
            if (t0 < 1f)
            {
                // where it is one piece further on
                float lo = t0, hi = MathF.Min(1f, t0 + 0.2f);
                if (Vector3.Distance(Hang(hi), at) < LinkLong) { next = at + Maths.Unit(Hang(1f) + new Vector3(0f, -0.4f, 0f) - at, Vector3.UnitZ) * LinkLong; t0 = 1f; }
                else { for (int n = 0; n < 12; n++) { float mid = (lo + hi) / 2f; if (Vector3.Distance(Hang(mid), at) < LinkLong) lo = mid; else hi = mid; } t0 = hi; next = Hang(hi); }
            }
            var along = next - at;
            _rows[FirstLink + k] = GiantFigure.Row(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.Atan2(along.Y, along.Z)), new(0f, 0f, LinkLong * k), at);
            at = next;
        }
        Show(1 + i, _ofChain, _chain, from, yaw);
    }

    void Hangs(in BodyNews o)
    {
        int place = -1;
        for (int i = 0; i < Bells; i++) if (_bells[i].Id == o.Id) place = i;
        if (place < 0)
        {
            for (int i = 0; i < Bells; i++) if (_bells[i].Id == 0) { place = i; break; }
            if (place < 0) return;
            _bells[place] = new() { Id = o.Id, Health = o.Health, Speed = 0.8f };
        }
        ref var b = ref _bells[place];
        if (o.Health < b.Health) b.Speed += 1.6f + 3f * (b.Health - o.Health) / MathF.Max(1f, o.MaxHealth);       // it rings
        (b.At, b.Health, b.Seen) = (o.Feet, o.Health, true);
    }

    void Swing(int i, float dt)
    {
        ref var b = ref _bells[i];
        if (!b.Seen && b.Broken == 0f) { b.Floor = (Ground?.Invoke(b.At) ?? b.At.Y - 8f) - b.At.Y; b.Broken = 1e-4f; }
        if (b.Broken > 0f) b.Broken += dt;
        if (b.Broken > FallSeconds) { _people.Hide(_first + 1 + Chains + i); b = default; return; }
        b.Speed += (-9f * b.Swing - 0.5f * b.Speed) * dt;
        b.Swing += b.Speed * dt;
        _rows[Stays] = GiantFigure.Row(Quaternion.Identity, default, default);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, b.Swing * 0.35f);
        _rows[Yoke] = GiantFigure.Row(turn, s_pivot, s_pivot);
        float t = b.Broken;
        for (int k = 0; k < 4; k++)
        {
            // the clapper, then its three pieces, which part and drop
            Vector3 rest = k == 0 ? new(0f, 1f, 0f) : new(0f, 0.6f, 0f), at = s_pivot + Vector3.Transform(rest - s_pivot, turn);
            var own = k == 0 ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.Sin(b.Swing * 4f) * 0.3f) * turn : turn;
            if (t > 0f)
            {
                var way = k == 0 ? default : Maths.Turn(120f * k + 40f, new Vector3(0f, 0f, 1f));
                float low = b.Floor + (k == 0 ? 0.12f : 0.42f), y = at.Y + 0.6f * t - 9.81f * t * t, falls = (0.6f + MathF.Sqrt(0.36f + 4f * 9.81f * MathF.Max(0f, at.Y - low))) / (2f * 9.81f), until = MathF.Min(t, falls);
                at = new Vector3(at.X, MathF.Max(y, low), at.Z) + way * 1.5f * until;
                own = Quaternion.CreateFromAxisAngle(k == 0 ? Vector3.UnitX : Maths.Turn(90f, way), until * 2.4f) * own;
            }
            _rows[Clapper + k] = GiantFigure.Row(own, rest, at);
        }
        Show(1 + Chains + i, _ofBell, _bell, b.At, 0f);
    }
}
