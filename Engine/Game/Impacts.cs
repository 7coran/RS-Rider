using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Engine;
using Sapien.Sound;

namespace Sapien.Game;

/// <summary>What a shot meets, for the eye.</summary>
enum Struck : byte { Stone, Wood, Cloth, Earth, Metal, Glass, Water, Bone, Flesh }

/// <summary>
/// Everything small and quick a shot leaves: its light and flash, the streak it draws, what it knocks out of whatever it meets, and the hole.
/// Only to look at: nothing here is asked by any rule. Dust, chips and drops are <see cref="Renderer.Sparks"/> and cost nothing while there are none.
/// </summary>
sealed class Impacts(ISolids solids, (uint dark, uint pale, uint wood, uint glow) tones)
{
    enum Bit : byte { Dust, Chip, Glint, Drop, /** burns, then smokes */ Fire }
    struct Piece { public Vector3 At, Speed, Colour; public float Size, Grows, Age, Life, Drag, Falls, Thick; public Bit Is; }
    struct Streak { public Vector3 From, Way; public float Far, Gone, Speed; public bool Dark; }
    struct Flash { public Vector3 At, Way; public float Left, Size, Seconds, Reach, Shines; public int Seed; public bool Round; }
    struct Beam { public Vector3 From, Way; public float Far, Left; }
    /// <summary>A ring of light, running ahead and wider.</summary>
    struct Hoop { public Vector3 At, Way; public float Wide, Far, Age; }
    struct Hole { public Pose At; public float Size; public uint Tone; public bool Shut; }

    const int MostPieces = 2560, MostHoles = 96;
    /// <summary>Nothing is thrown up farther away than this: it would be smaller than a pixel.</summary>
    const float Far = 80f;
    const float FlashSeconds = 0.045f;

    readonly Piece[] _pieces = new Piece[MostPieces];
    readonly Hole[] _holes = new Hole[MostHoles];
    readonly List<Streak> _streaks = [];
    readonly List<Flash> _flashes = [];
    readonly List<Beam> _beams = [];
    readonly List<(Vector3 at, Vector3 way)> _bullets = [];
    readonly List<Hoop> _hoops = [];
    readonly Random _luck = new(7);
    int _next, _hole, _holed;
    Vector3 _eye;

    /// <summary>How bright dust is: less where the sun does not come.</summary>
    public float Daylight = 1f;

    /// <summary>Places where shots end but nothing is drawn: no dust and no mark in the air there.</summary>
    public Func<Vector3, bool>? Unseen;

    float Any(float a, float b) => a + (b - a) * _luck.NextSingle();
    /// <summary>A way within a cone round another; <paramref name="wide"/> 1 is half the sphere.</summary>
    Vector3 Cone(Vector3 round, float wide)
    {
        var v = new Vector3(Any(-1f, 1f), Any(-1f, 1f), Any(-1f, 1f));
        return Vector3.Normalize(round + v * wide + new Vector3(1e-4f));
    }

    void Throw(in Piece p) { _pieces[_next] = p; _next = (_next + 1) % MostPieces; }

    void Dust(Vector3 at, Vector3 way, int count, Vector3 colour, float quick, float size, float thick, float life)
    {
        for (int i = 0; i < count; i++)
            Throw(new() { Is = Bit.Dust, At = at + way * 0.02f, Speed = Cone(way, 0.7f) * Any(0.25f, 1f) * quick, Colour = colour * Any(0.85f, 1.1f), Size = size * Any(0.6f, 1f), Grows = size * Any(3f, 5f), Life = life * Any(0.6f, 1.1f), Drag = 6f, Falls = -0.25f, Thick = thick });
    }

    void Chips(Vector3 at, Vector3 way, int count, Vector3 colour, float quick, float size, float wide = 0.8f)
    {
        for (int i = 0; i < count; i++)
            Throw(new() { Is = Bit.Chip, At = at + way * 0.02f, Speed = Cone(way, wide) * Any(0.35f, 1f) * quick, Colour = colour * Any(0.7f, 1.2f), Size = size * Any(0.6f, 1.3f), Life = Any(0.35f, 0.8f), Drag = 0.8f, Falls = 9.8f, Thick = 1f });
    }

    void Glints(Vector3 at, Vector3 way, int count, float quick)
    {
        for (int i = 0; i < count; i++)
            Throw(new() { Is = Bit.Glint, At = at + way * 0.02f, Speed = Cone(way, 0.9f) * Any(0.3f, 1f) * quick, Colour = new(7f, 3.4f, 1.1f), Size = Any(0.005f, 0.010f), Life = Any(0.06f, 0.24f), Drag = 3f, Falls = 9.8f });
    }

    static Struck Of(Surface s) => Walls.MatterOf(s) switch
    {
        Matter.Wood => Struck.Wood, Matter.Cloth => Struck.Cloth, Matter.Earth => Struck.Earth, Matter.Metal => Struck.Metal, Matter.Glass => Struck.Glass, Matter.Water => Struck.Water, Matter.Bone => Struck.Bone, _ => Struck.Stone,
    };

    /// <summary>A shot ends in the still world. Finds out by itself what is there and which way it faces.</summary>
    /// <param name="strong">1 for a bullet of the rifle.</param>
    public void World(Vector3 at, Vector3 way, float strong = 1f)
    {
        if (Vector3.DistanceSquared(at, _eye) > Far * Far) return;
        bool wall = solids.Ray(at - way * 0.4f, way, 0.8f, out var hit);
        if (wall && Unseen?.Invoke(hit.Point) == true) return;
        var face = wall ? hit.Normal : -way;
        var what = wall ? Of(hit.Surface) : Struck.Stone;
        // most flies back out of the hole, some the way a ball would have bounced
        var bounce = Vector3.Normalize(face * 1.2f + Vector3.Reflect(way, face) * 0.7f);
        Meet(what, at, bounce, strong);
        if (!wall || what is Struck.Water or Struck.Cloth or Struck.Glass or Struck.Earth) return;
        float size = (what == Struck.Wood ? 0.028f : 0.045f) * Any(0.8f, 1.25f) * MathF.Sqrt(strong);
        var side = Vector3.Normalize(Vector3.Cross(MathF.Abs(face.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY, face));
        float turn = Any(0f, MathF.Tau);
        side = side * MathF.Cos(turn) + Vector3.Cross(face, side) * MathF.Sin(turn);
        // in a narrow dark place only the hole itself: lamps shine through walls onto what is not part of the street, and pale chips would glow there
        int shut = 0;
        for (int i = 0; i < 5; i++)
            if (solids.Ray(hit.Point + face * 0.03f, Vector3.Normalize(face + side * (i switch { 1 => 1.2f, 2 => -1.2f, _ => 0f }) + Vector3.Cross(side, face) * (i switch { 3 => 1.2f, 4 => -1.2f, _ => 0f })), 3f, out _)) shut++;
        _holes[_hole] = new() { Shut = shut >= 4, At = new(side, face, Vector3.Cross(side, face), hit.Point), Size = size, Tone = what == Struck.Wood ? tones.wood : tones.pale };
        _hole = (_hole + 1) % MostHoles;
        _holed = Math.Min(_holed + 1, MostHoles);
    }

    /// <summary>A shot or a blow lands in a body.</summary>
    /// <param name="way">The way it flew.</param>
    /// <param name="strong">1 as usual, more for a weak spot or a kill.</param>
    public void Body(Struck what, Vector3 at, Vector3 way, float strong = 1f)
    {
        if (Vector3.DistanceSquared(at, _eye) > Far * Far) return;
        Meet(what, at, -way, strong);
        if (what != Struck.Flesh) return;
        // and out on the other side
        Dust(at + way * 0.25f, way, (int)(3 * strong), new(0.16f, 0.012f, 0.010f), 3.2f, 0.05f, 0.5f, 0.35f);
        Drops(at + way * 0.2f, way, (int)(7 * strong), 4.5f);
    }

    /// <summary>A slug goes off in a body: a ball of fire, sparks and a ring of smoke.</summary>
    public void Pop(Vector3 at, Vector3 way, float strong)
    {
        _flashes.Add(new() { At = at, Way = way, Left = 1f, Size = 0.34f * strong, Seed = _luck.Next() });
        if (Vector3.DistanceSquared(at, _eye) > Far * Far) return;
        Throw(new() { Is = Bit.Glint, At = at, Colour = new Vector3(9f, 4.6f, 1.4f), Size = 0.30f * strong, Life = 0.09f });
        Glints(at, way, (int)(9 * strong), 12f);
        Dust(at, way, (int)(4 * strong), new(0.34f, 0.29f, 0.25f), 4.5f, 0.10f, 0.5f, 0.8f);
        Chips(at, way, (int)(5 * strong), new(0.55f, 0.36f, 0.14f), 7f, 0.012f, 1.1f);
    }

    // ---------------------------------------------------------------- skills

    /// <summary>What a foot, a shield or a blast throws up from the ground there.</summary>
    static (Vector3 dust, bool hard) Under(Struck what) => what switch
    {
        Struck.Wood => (new(0.52f, 0.41f, 0.28f), false), Struck.Earth => (new(0.27f, 0.21f, 0.14f), false), Struck.Water => (new(0.6f, 0.66f, 0.7f), false), Struck.Metal => (new(0.4f, 0.39f, 0.38f), true), _ => (new(0.62f, 0.57f, 0.50f), true),
    };
    /// <summary>The ground below a place, or null.</summary>
    public (Vector3 at, Vector3 up, Struck what)? Ground(Vector3 from, float deep) => solids.Ray(from, -Vector3.UnitY, deep, out var hit) ? (hit.Point, hit.Normal, Of(hit.Surface)) : null;

    /// <summary>A grenade: a ball of fire that turns to smoke, stones, sparks, and a ring of dust running out over the ground.</summary>
    /// <param name="reach">How far it hurts: the ring runs out as far.</param>
    public void Blast(Vector3 at, float reach)
    {
        _flashes.Add(new() { At = at + Vector3.UnitY * 0.3f, Way = Vector3.UnitY, Left = 1f, Size = 0.36f * reach, Seconds = 0.16f, Reach = reach * 4f, Shines = 26f, Round = true, Seed = _luck.Next() });
        if (Vector3.DistanceSquared(at, _eye) > Far * Far) return;
        for (int i = 0; i < 64; i++)
            Throw(new() { Is = Bit.Fire, At = at + Vector3.UnitY * 0.2f, Speed = Cone(Vector3.UnitY, 1.5f) * Any(0.15f, 1f) * reach * 3.4f, Colour = new Vector3(5.2f, 2.9f, 1.1f) * Any(0.35f, 1.25f), Size = Any(0.035f, 0.10f) * reach, Grows = Any(0.10f, 0.20f) * reach, Life = Any(0.6f, 1.7f), Drag = 7.5f, Falls = -1.1f, Thick = 0.6f });
        Glints(at, Vector3.UnitY, 46, 24f);
        var (dust, hard) = Under(Ground(at + Vector3.UnitY * 0.3f, 1.2f)?.what ?? Struck.Stone);
        for (int i = 0; i < 3; i++) Ring(at + Vector3.UnitY * 0.12f, Vector3.UnitY, 16, reach * (5.2f - 1.3f * i), dust, 0.05f * reach, 0.42f, 1.1f);
        Chips(at, Vector3.UnitY, 34, dust * 0.65f, 13f, hard ? 0.020f : 0.014f, 1f);
    }

    /// <summary>Dust running out from a middle, all round.</summary>
    public void Ring(Vector3 at, Vector3 up, int count, float quick, Vector3 colour, float size, float thick, float life, Vector3 along = default)
    {
        var side = Vector3.Normalize(Vector3.Cross(MathF.Abs(up.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY, up));
        var other = Vector3.Cross(up, side);
        for (int i = 0; i < count; i++)
        {
            float a = (i + Any(-0.3f, 0.3f)) / count * MathF.Tau;
            var way = side * MathF.Cos(a) + other * MathF.Sin(a);
            Throw(new() { Is = Bit.Dust, At = at + way * 0.15f, Speed = way * (quick * Any(0.8f, 1.05f)) + along + up * Any(0f, 0.5f), Colour = colour * Any(0.85f, 1.1f), Size = size * Any(0.7f, 1.1f), Grows = size * Any(2f, 3.4f), Life = life * Any(0.6f, 1f), Drag = 5f, Falls = -0.2f, Thick = thick });
        }
    }

    /// <summary>The front of a concussion shell: rings running ahead and wider, and dust off the ground below them.</summary>
    public void Wave(Vector3 from, Vector3 way, float length, float radius)
    {
        _flashes.Add(new() { At = from + way * 0.5f, Way = way, Left = 1f, Size = 0.42f, Seconds = 0.09f, Reach = 11f, Seed = _luck.Next() });
        for (int i = 0; i < 3; i++) Ring(from + way * (0.7f + 0.5f * i), way, 30, radius * (5.2f - 1.1f * i), new(0.66f, 0.62f, 0.56f), 0.13f, 0.36f - 0.06f * i, 0.6f, way * (length * (4.6f - 1.2f * i)));
        _hoops.Add(new() { At = from + way * 0.8f, Way = way, Wide = radius * 1.15f, Far = length * 0.9f });
        Glints(from + way * 0.6f, way, 26, 20f);
        var flat = new Vector3(way.X, 0f, way.Z);
        if (flat.LengthSquared() < 0.2f) return;
        for (float far = 1.2f; far < length; far += 0.7f)
            if (Ground(from + way * far + Vector3.UnitY * 0.2f, 2.2f) is { } g)
                for (int k = 0; k < 4; k++) Dust(g.at + Vector3.Normalize(new Vector3(-flat.Z, 0f, flat.X)) * (Any(-0.6f, 0.6f) * radius * far / length * 1.4f), Vector3.Normalize(flat + Vector3.UnitY * 0.35f), 1, Under(g.what).dust, 7f, 0.09f, 0.55f, 0.9f);
    }

    /// <summary>A round that goes through everything on its line: a bar of light for a moment, and smoke that hangs where it flew.</summary>
    public void Lance(Vector3 from, Vector3 to)
    {
        var way = to - from;
        float far = way.Length();
        if (far < 0.5f) return;
        way /= far;
        _beams.Add(new() { From = from, Way = way, Far = far, Left = 1f });
        _flashes.Add(new() { At = from, Way = way, Left = 1f, Size = 0.30f, Seconds = 0.12f, Reach = 10f, Shines = 4.5f, Seed = _luck.Next() });
        Glints(from, way, 18, 18f);
        for (float at = 0.8f; at < MathF.Min(far, 45f); at += 0.45f + at * 0.012f)
            Throw(new() { Is = Bit.Dust, At = from + way * at, Speed = Cone(way, 1.6f) * Any(0.1f, 0.5f), Colour = new Vector3(0.72f, 0.66f, 0.58f), Size = 0.035f, Grows = Any(0.07f, 0.15f), Life = Any(0.5f, 1.1f), Drag = 2f, Falls = -0.3f, Thick = 0.30f });
    }

    /// <summary>What that round does to a body: a hole of light and sparks out of the back.</summary>
    public void Pierced(Vector3 at, Vector3 way)
    {
        Throw(new() { Is = Bit.Glint, At = at, Colour = new Vector3(9f, 5.6f, 2.4f), Size = 0.32f, Life = 0.10f });
        Glints(at + way * 0.2f, way, 22, 17f);
        Ring(at + way * 0.15f, way, 12, 3.2f, new(0.62f, 0.56f, 0.5f), 0.04f, 0.4f, 0.5f, way * 3f);
    }

    /// <summary>Light drawn into a point, brighter as it fills.</summary>
    /// <param name="full">0 to 1.</param>
    public void Gather(Vector3 at, Vector3 way, float full, float dt)
    {
        for (float n = (14f + 60f * full) * dt; n > 0f; n -= 1f)
        {
            if (n < 1f && Any(0f, 1f) > n) break;
            var off = Cone(-way * 0.2f, 1.4f) * Any(0.22f, 0.45f);
            const float Life = 0.16f;
            Throw(new() { Is = Bit.Glint, At = at + off, Speed = -off / Life, Colour = new Vector3(5f, 3f, 1.1f) * (0.4f + 0.6f * full), Size = 0.006f, Life = Life });
        }
        Throw(new() { Is = Bit.Glint, At = at, Colour = new Vector3(4.2f, 2.5f, 0.9f) * (full * full * 0.6f), Size = 0.02f + 0.07f * full, Life = 0.035f });
    }

    /// <summary>Somebody slides over the ground: dust and grit behind them, sparks off stone.</summary>
    /// <param name="boot">Where the leading foot is.</param>
    public void Skid(Vector3 boot, Vector3 velocity, float dt)
    {
        float quick = new Vector2(velocity.X, velocity.Z).Length();
        if (quick < 2f || Vector3.DistanceSquared(boot, _eye) > 40f * 40f || Ground(boot + Vector3.UnitY * 0.3f, 0.7f) is not { } g) return;
        var ahead = new Vector3(velocity.X, 0f, velocity.Z) / quick;
        var (dust, hard) = Under(g.what);
        for (float n = quick * dt / 0.10f; n > 0f; n -= 1f)
        {
            if (n < 1f && Any(0f, 1f) > n) break;
            var side = new Vector3(-ahead.Z, 0f, ahead.X) * Any(-1f, 1f);
            Throw(new() { Is = Bit.Dust, At = g.at + side * 0.22f - ahead * Any(0f, 0.5f), Speed = side * 1.6f + ahead * (quick * 0.25f) + Vector3.UnitY * Any(0.3f, 1.1f), Colour = dust * Any(0.85f, 1.1f), Size = 0.05f, Grows = Any(0.16f, 0.30f), Life = Any(0.45f, 0.95f), Drag = 4f, Falls = -0.15f, Thick = 0.5f });
            if (Any(0f, 1f) < 0.35f) Chips(g.at, Vector3.Normalize(side - ahead * 0.4f + Vector3.UnitY * 0.8f), 1, dust * 0.7f, 4f, 0.010f);
            if (hard && Any(0f, 1f) < 0.5f) Glints(g.at + Vector3.UnitY * 0.02f, Vector3.Normalize(-ahead + Vector3.UnitY * 0.45f + side * 0.3f), 1, 6f);
        }
    }

    /// <summary>Something heavy comes down along a line.</summary>
    public void Slam(Vector3 at, Vector3 right, float half, int count = 26)
    {
        var (dust, hard) = Under(Ground(at + Vector3.UnitY * 0.5f, 1.5f)?.what ?? Struck.Stone);
        var ahead = Vector3.Cross(right, Vector3.UnitY);
        for (int i = 0; i < count; i++)
        {
            float x = Any(-1f, 1f);
            var way = Vector3.Normalize(ahead * (i % 2 == 0 ? 1f : -1f) + right * (x * 0.6f) + Vector3.UnitY * Any(0.1f, 0.5f));
            Throw(new() { Is = Bit.Dust, At = at + right * (x * half) + Vector3.UnitY * 0.04f, Speed = way * Any(1.8f, 4.5f), Colour = dust * Any(0.85f, 1.1f), Size = 0.06f, Grows = Any(0.18f, 0.32f), Life = Any(0.5f, 1.0f), Drag = 5f, Falls = -0.15f, Thick = 0.55f });
        }
        Chips(at, Vector3.UnitY, count / 2, dust * 0.65f, 4.5f, 0.012f, 1.3f);
        if (hard) for (int i = -1; i <= 1; i++) Glints(at + right * (i * half * 0.7f), Vector3.UnitY, 5, 7f);
    }

    /// <summary>Metal rings: sparks where a shot met it.</summary>
    public void Clang(Vector3 at, Vector3 way, float strong = 1f) => Meet(Struck.Metal, at, way, strong);
    /// <summary>A thread of smoke and the spit of a fuse.</summary>
    public void Fuse(Vector3 at, Vector3 up, float dt, float burns)
    {
        if (Any(0f, 1f) < dt * 70f) Throw(new() { Is = Bit.Dust, At = at, Speed = up * 0.3f, Colour = new(0.62f, 0.60f, 0.58f), Size = 0.014f, Grows = 0.045f, Life = 0.4f, Drag = 2f, Falls = -0.5f, Thick = 0.2f });
        if (Any(0f, 1f) < dt * 80f) Glints(at, up, 1, 3f);
        Throw(new() { Is = Bit.Glint, At = at, Colour = new Vector3(6f, 2.2f, 0.5f) * burns, Size = 0.03f + 0.05f * burns, Life = 0.03f });
    }

    void Drops(Vector3 at, Vector3 way, int count, float quick)
    {
        for (int i = 0; i < count; i++)
            Throw(new() { Is = Bit.Drop, At = at, Speed = Cone(way, 0.55f) * Any(0.3f, 1f) * quick, Colour = new Vector3(0.20f, 0.010f, 0.008f) * Any(0.7f, 1.2f), Size = Any(0.008f, 0.018f), Life = Any(0.3f, 0.7f), Drag = 0.6f, Falls = 9.8f, Thick = 1f });
    }

    void Meet(Struck what, Vector3 at, Vector3 way, float strong)
    {
        int N(float n) => (int)(n * strong);
        // the blow itself: one bright point for two or three pictures, so that the eye finds the place
        if (what is not (Struck.Water or Struck.Cloth or Struck.Earth or Struck.Flesh)) Throw(new() { Is = Bit.Glint, At = at + way * 0.04f, Colour = new(3.4f, 2.4f, 1.3f), Size = 0.10f * MathF.Sqrt(strong), Life = 0.05f });
        switch (what)
        {
            case Struck.Stone: Dust(at, way, N(12), new(0.62f, 0.57f, 0.50f), 5.5f, 0.075f, 0.62f, 0.95f); Chips(at, way, N(14), new(0.40f, 0.37f, 0.33f), 7f, 0.015f); Glints(at, way, N(4), 11f); break;
            case Struck.Wood: Dust(at, way, N(7), new(0.56f, 0.42f, 0.27f), 3.6f, 0.06f, 0.5f, 0.65f); Chips(at, way, N(18), new(0.62f, 0.42f, 0.22f), 6.5f, 0.012f, 0.6f); break;
            case Struck.Cloth: Dust(at, way, N(6), new(0.5f, 0.48f, 0.45f), 1.3f, 0.05f, 0.25f, 0.7f); break;
            case Struck.Earth: Dust(at, way, N(6), new(0.25f, 0.19f, 0.13f), 3f, 0.06f, 0.5f, 0.6f); Chips(at, Vector3.Normalize(way + Vector3.UnitY), N(12), new(0.16f, 0.11f, 0.07f), 5f, 0.012f, 0.5f); break;
            case Struck.Metal: Glints(at, way, N(24), 14f); Dust(at, way, N(3), new(0.35f, 0.34f, 0.33f), 1.5f, 0.02f, 0.25f, 0.4f); break;
            case Struck.Glass: Chips(at, way, N(18), new(0.7f, 0.8f, 0.82f), 5f, 0.007f); Glints(at, way, N(4), 7f); break;
            case Struck.Water: Chips(at, Vector3.UnitY, N(16), new(0.55f, 0.62f, 0.66f), 5.5f, 0.012f, 0.3f); Dust(at, Vector3.UnitY, N(4), new(0.6f, 0.66f, 0.7f), 3f, 0.05f, 0.3f, 0.4f); break;
            case Struck.Bone: Chips(at, way, N(12), new(0.62f, 0.57f, 0.46f), 5.5f, 0.008f); Dust(at, way, N(5), new(0.55f, 0.51f, 0.43f), 2.2f, 0.04f, 0.35f, 0.6f); break;
            case Struck.Flesh: Dust(at, way, N(6), new(0.30f, 0.020f, 0.015f), 2.4f, 0.06f, 0.7f, 0.32f); Drops(at, way, N(9), 3.4f); break;
        }
    }

    /// <summary>A round flies from the muzzle to where it ends.</summary>
    /// <param name="dark">An enemy's: less bright, so that one's own stand out.</param>
    public void Fly(Vector3 from, Vector3 to, float speed = 420f, bool dark = false)
    {
        var way = to - from;
        float far = way.Length();
        if (far > 2f) _streaks.Add(new() { From = from, Way = way / far, Far = far, Speed = speed, Dark = dark });
    }

    /// <summary>An enemy's round where it is in this picture: a short thin stroke, that does not fill the view of whoever it passes.</summary>
    public void Bullet(Vector3 at, Vector3 way) => _bullets.Add((at, way));

    /// <summary>The flash of a gun nobody holds up to the eye: other people's, and one's own seen from behind.</summary>
    public void Muzzle(Vector3 at, Vector3 way, float size = 0.16f) => _flashes.Add(new() { At = at, Way = way, Left = 1f, Size = size, Seed = _luck.Next() });

    /// <summary>Once a picture, between Begin and End of the boxes.</summary>
    public void Draw(Boxes boxes, List<StreetCrowd.Spark>? sparks, List<Lamp>? lamps, Vector3 eye, float dt)
    {
        _eye = eye;
        for (int i = 0; i < _holed; i++)
        {
            ref readonly var h = ref _holes[i];
            if (Vector3.DistanceSquared(h.At.At, eye) > 35f * 35f) continue;
            // chips broken out all round, each its own length, and a hole with eight sides: one square on another reads as a sign somebody put up
            if (!h.Shut) { Turned(in h, 0f, 1.9f, 0.9f, 0.0030f, h.Tone); Turned(in h, 0.95f, 1.5f, 0.7f, 0.0034f, h.Tone); Turned(in h, 2.2f, 1.75f, 0.6f, 0.0038f, h.Tone); }
            Turned(in h, 0.4f, 0.8f, 0.8f, 0.0060f, tones.dark); Turned(in h, 0.4f + MathF.PI / 4f, 0.8f, 0.8f, 0.0064f, tones.dark);
        }
        void Turned(in Hole h, float turn, float along, float across, float up, uint tone)
        {
            var (sin, cos) = MathF.SinCos(turn);
            boxes.Put(h.At with { Right = h.At.Right * cos + h.At.Ahead * sin, Ahead = h.At.Ahead * cos - h.At.Right * sin }, new(h.Size * along, up, h.Size * across), tone);
        }
        void Add(Vector3 at, Vector3 tail, float size, Vector3 colour, float cover, float soft = 1f, bool near = false)
        {
            // nothing covers the eye itself: what drifts past close by thins out
            float clear = near ? 1f : Math.Clamp((Vector3.Distance(at, eye) - 0.35f) / 0.9f, 0f, 1f);
            (colour, cover) = (colour * clear, cover * clear);
            sparks?.Add(new() { X = at.X, Y = at.Y, Z = at.Z, DX = tail.X, DY = tail.Y, DZ = tail.Z, Size = size, Soft = soft, R = colour.X, G = colour.Y, B = colour.Z, A = cover });
        }

        foreach (ref var p in _pieces.AsSpan())
        {
            if (p.Life <= 0f) continue;
            p.Age += dt;
            if (p.Age >= p.Life) { p.Life = 0f; continue; }
            p.Speed *= MathF.Exp(-p.Drag * dt);
            p.Speed.Y -= p.Falls * dt;
            p.At += p.Speed * dt;
            float k = p.Age / p.Life;
            switch (p.Is)
            {
                case Bit.Dust:
                    float thick = p.Thick * (1f - k) * (1f - k) * MathF.Min(1f, k * 20f + 0.4f);
                    Add(p.At, default, p.Size + p.Grows * MathF.Sqrt(k), p.Colour * (Daylight * thick), thick);
                    break;
                case Bit.Fire:
                    // hot for a quarter of its life, going from yellow to deep red, then its own smoke; it hides what
                    // burns behind it from the start, or a ball of fire is one flat patch
                    float hot = MathF.Max(0f, 1f - k * 4f), smoke = p.Thick * (1f - k) * (1f - k);
                    var grey = Vector3.Lerp(new(0.10f, 0.085f, 0.075f), new(0.34f, 0.31f, 0.29f), k) * Daylight;
                    Add(p.At, default, p.Size + p.Grows * MathF.Sqrt(k), p.Colour * new Vector3(hot * hot * hot, hot * hot * hot, hot * hot * hot * hot) + grey * (smoke * (1f - hot)), smoke);
                    break;
                case Bit.Glint: Add(p.At, -p.Speed * 0.012f, p.Size, p.Colour * (1f - k), 0f); break;
                default:
                    // a hard little thing: a short stroke along its way, gone at the end rather than fading all along
                    float there = MathF.Min(1f, (1f - k) * 4f);
                    Add(p.At, -p.Speed * 0.006f, p.Size, p.Colour * (Daylight * there), there, 0.6f);
                    break;
            }
        }
        foreach (var (at, way) in _bullets) Add(at, way * -MathF.Min(1.1f, 0.3f + 0.1f * Vector3.Distance(at, eye)), 0.009f, new Vector3(5.5f, 2.0f, 0.6f), 0f);
        _bullets.Clear();
        for (int i = _streaks.Count - 1; i >= 0; i--)
        {
            var s = _streaks[i];
            // in the first picture it has already left the barrel, so that a press shows it at once
            s.Gone += MathF.Max(s.Speed * dt, s.Gone == 0f ? 6f : 0f);
            float head = MathF.Min(s.Gone, s.Far), tail = MathF.Max(0f, s.Gone - 9f);
            if (tail >= s.Far) { _streaks.RemoveAt(i); continue; }
            _streaks[i] = s;
            Add(s.From + s.Way * head, s.Way * (tail - head), 0.011f, s.Dark ? new Vector3(2.6f, 1.0f, 0.5f) : new Vector3(5f, 3.2f, 1.5f), 0f);
        }
        for (int i = _hoops.Count - 1; i >= 0; i--)
        {
            var h = _hoops[i];
            h.Age += dt / 0.22f;
            if (h.Age >= 1f) { _hoops.RemoveAt(i); continue; }
            _hoops[i] = h;
            float k = 1f - (1f - h.Age) * (1f - h.Age), lit = (1f - h.Age) * (1f - h.Age), wide = h.Wide * (0.2f + 0.8f * k);
            var side = Vector3.Normalize(Vector3.Cross(MathF.Abs(h.Way.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY, h.Way));
            var other = Vector3.Cross(h.Way, side);
            const int Parts = 22;
            Vector3 On(int j) { float a = j * MathF.Tau / Parts; return h.At + h.Way * (h.Far * k) + (side * MathF.Cos(a) + other * MathF.Sin(a)) * wide; }
            for (int j = 0; j < Parts; j++) { var a = On(j); var b = On(j + 1); Add(a, b - a, 0.05f + 0.05f * k, new Vector3(2.4f, 1.7f, 0.95f) * lit, 0f); Add(b, a - b, 0.05f + 0.05f * k, new Vector3(2.4f, 1.7f, 0.95f) * lit, 0f); }
        }
        for (int i = _beams.Count - 1; i >= 0; i--)
        {
            var b = _beams[i];
            float lit = b.Left * b.Left;
            // from both ends, for a stroke fades towards its tail
            foreach (var (tip, tail) in (ReadOnlySpan<(Vector3, Vector3)>)[(b.From, b.Way * b.Far), (b.From + b.Way * b.Far, -b.Way * b.Far)])
            {
                Add(tip, tail, 0.022f + 0.02f * b.Left, new Vector3(10f, 7.2f, 3.6f) * lit, 0f, near: true);
                Add(tip, tail, 0.055f, new Vector3(1.9f, 0.95f, 0.28f) * lit, 0f, near: true);
            }
            b.Left -= dt / 0.20f;
            if (b.Left <= 0f) _beams.RemoveAt(i); else _beams[i] = b;
        }
        for (int i = _flashes.Count - 1; i >= 0; i--)
        {
            var f = _flashes[i];
            float lit = f.Left * f.Left, big = f.Size * (0.6f + 0.4f * f.Left);
            Add(f.At, default, big, new Vector3(2.2f, 0.95f, 0.28f) * lit, 0f);
            if (f.Round) Add(f.At, default, big * 0.55f, new Vector3(7f, 4.6f, 2f) * (lit * lit), 0f);
            else Add(f.At, f.Way * big * 2.2f, big * 0.34f, new Vector3(13f, 6.5f, 2f) * lit, 0f);
            var side = Vector3.Normalize(Vector3.Cross(f.Way, Vector3.UnitY) + new Vector3(1e-4f));
            float turn = f.Seed % 628 / 100f;
            for (int j = 0; j < 3; j++) { float a = turn + j * 2.1f; Add(f.At, (side * MathF.Cos(a) + Vector3.Cross(side, f.Way) * MathF.Sin(a) + f.Way * 0.7f) * big * 0.7f, big * 0.2f, new Vector3(8f, 3.4f, 0.9f) * lit, 0f); }
            lamps?.Add(new() { At = f.At + f.Way * 0.1f, Range = f.Reach > 0f ? f.Reach : 6f, Colour = new Vector3(1f, 0.48f, 0.15f) * ((f.Shines > 0f ? f.Shines : 8f) * lit), Closest = 0.15f });
            f.Left -= dt / (f.Seconds > 0f ? f.Seconds : FlashSeconds);
            if (f.Left <= 0f) _flashes.RemoveAt(i); else _flashes[i] = f;
        }
    }
}
