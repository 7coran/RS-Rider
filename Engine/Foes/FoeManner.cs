using System.Numerics;
using Sapien.Zone;

namespace Sapien.Foes;

/// <summary>Where the weapon is: the grip measured from the middle of the chest in arm lengths (right, up, ahead), the way its business end points, its upper side (of a haft or blade: the way the fingers point).</summary>
public struct Hold
{
    public Vector3 Grip, Along, Up;
    /// <summary>1: the left hand is on the weapon too, this far along it from the right one and beside it (metres for a man of 1.8 m: right, up, along).</summary>
    public float Both;
    public Vector3 Left;
    /// <summary>Where the left hand is when it is free, from the middle of the chest in arm lengths.</summary>
    public Vector3 Free;

    public Hold(Vector3 grip, Vector3 along, Vector3 up, Vector3 free, float both = 0f, Vector3 left = default) { Grip = grip; Along = along; Up = up; Free = free; Both = both; Left = left; }

    public static Hold Mix(in Hold a, in Hold b, float t) => new(Vector3.Lerp(a.Grip, b.Grip, t), Way(a.Along, b.Along, t), Way(a.Up, b.Up, t), Vector3.Lerp(a.Free, b.Free, t), a.Both + (b.Both - a.Both) * t, Vector3.Lerp(a.Left, b.Left, t));

    /// <summary>Turns from one way to another at an even pace, also when they are nearly opposite.</summary>
    static Vector3 Way(Vector3 a, Vector3 b, float t)
    {
        a = Maths.Unit(a, Vector3.UnitZ); b = Maths.Unit(b, Vector3.UnitZ);
        float c = Math.Clamp(Vector3.Dot(a, b), -1f, 1f);
        if (c > 0.9995f) return Maths.Unit(Vector3.Lerp(a, b, t), b);
        Vector3 side = b - a * c;
        if (side.LengthSquared() < 1e-6f) side = MathF.Abs(a.Y) < 0.9f ? Vector3.Cross(a, Vector3.UnitY) : Vector3.UnitX;
        float w = MathF.Acos(c) * t;
        return a * MathF.Cos(w) + Vector3.Normalize(side) * MathF.Sin(w);
    }
}

/// <summary>A moment of a blow for the hands: before it lands a share of the wind-up (-1 to 0), after it seconds. The trunk goes by <see cref="Sapien.Dungeon.FoePosture"/>, at the same moments.</summary>
public readonly struct Beat
{
    public readonly float At;
    public readonly Hold Hold;
    public Beat(float at, in Hold hold) { At = at; Hold = hold; }
}

/// <summary>How one kind carries itself. Angles in degrees, lengths as shares of its leg.</summary>
public sealed class FoeManner
{
    /// <summary>How it stands with its feet apart.</summary>
    public float Stance = 0.2f;
    /// <summary>The sway of the hips while walking; the bounce; how high the feet come.</summary>
    public float Sway = 0.03f, Bounce = 0.03f, Lift = 0.14f;
    /// <summary>Steps are so much longer than a person's; one leg drags (0..1).</summary>
    public float Long = 1f, Drags;
    /// <summary>How far the shoulders turn against the hips.</summary>
    public float Turn = 9f;
    /// <summary>How the free arms swing (0 = held still).</summary>
    public float Swing = 1f;
    /// <summary>Goes smoothly, as if on wheels (a robe hides the feet).</summary>
    public bool Glides;
    /// <summary>Falls apart when it dies, lies in a heap while it sleeps.</summary>
    public bool Heap;
    /// <summary>At ease, roused and going, taking aim.</summary>
    public Hold Ease, Ready, Aim;
    /// <summary>The blows, one list an attack of the kind (null: it takes aim and shoots, or a charge or leap carries it).</summary>
    public Beat[]?[] Blows = System.Array.Empty<Beat[]?>();
    /// <summary>Blows that go another way in the last stage of a long fight (null: as before).</summary>
    public Beat[]?[] Last = System.Array.Empty<Beat[]?>();

    static Vector3 V(float x, float y, float z) => new(x, y, z);

    // Long arms' reach is 1; the shoulders are at about (±0.4, 0.35, 0), the belt at -0.4.
    static readonly Hold s_pistolEase = new(V(0.46f, -0.62f, 0.22f), V(0f, -0.95f, 0.3f), V(0f, 0.3f, 0.95f), V(-0.46f, -0.62f, 0.2f));
    static readonly Hold s_pistolReady = new(V(0.16f, -0.12f, 0.62f), V(-0.12f, -0.55f, 0.83f), V(0f, 0.83f, 0.55f), V(-0.2f, -0.2f, 0.5f), 1f, V(-0.035f, -0.03f, -0.005f));
    static readonly Hold s_pistolAim = new(V(0.08f, 0.52f, 0.86f), V(0f, 0f, 1f), V(0f, 1f, 0f), V(-0.1f, 0.4f, 0.8f), 1f, V(-0.035f, -0.03f, -0.005f));
    static readonly Hold s_rifleEase = new(V(0.36f, -0.36f, 0.26f), V(-0.55f, -0.6f, 0.58f), V(-0.2f, 0.75f, 0.62f), V(-0.2f, -0.3f, 0.5f), 1f, V(0f, 0.045f, 0.27f));
    static readonly Hold s_rifleAim = new(V(0.27f, 0.36f, 0.52f), V(-0.02f, 0f, 1f), V(0f, 1f, 0f), V(-0.1f, 0.2f, 0.8f), 1f, V(0f, 0.045f, 0.3f));
    static readonly Hold s_knifeBack = new(V(0.42f, -0.1f, -0.05f), V(0f, 0.15f, 1f), V(0f, -1f, 0.15f), V(-0.35f, 0.05f, 0.5f));
    static readonly Hold s_knifeOut = new(V(0.1f, 0.2f, 0.95f), V(-0.1f, 0f, 1f), V(0f, -1f, 0f), V(-0.45f, -0.2f, 0.1f));

    static Beat[] Stab() => new[]
    {
        new Beat(-1f, s_knifeBack), new Beat(-0.35f, s_knifeBack), new Beat(0f, s_knifeOut), new Beat(0.12f, s_knifeOut), new Beat(0.42f, s_knifeBack),
    };

    static readonly FoeManner s_hand = new()
    {
        Ease = s_pistolEase, Ready = s_pistolReady, Aim = s_pistolAim,
        Blows = new Beat[]?[] { Stab(), null },
    };

    static readonly FoeManner s_lookout = new()
    {
        Ease = s_rifleEase, Ready = s_rifleEase, Aim = s_rifleAim, Swing = 0f,
        // With the butt of the rifle: both hands stay on it.
        Blows = new Beat[]?[]
        {
            new[]
            {
                new Beat(-1f, s_rifleEase), new Beat(-0.4f, new Hold(V(0.42f, 0.1f, 0.12f), V(0.2f, 0.95f, 0.25f), V(0f, -0.25f, 0.97f), V(0f, 0f, 0.5f), 1f, V(0f, 0.045f, 0.27f))),
                new Beat(0f, new Hold(V(0.12f, 0.22f, 0.7f), V(0.1f, 0.95f, -0.45f), V(0f, 0.45f, 0.9f), V(0f, 0.3f, 0.6f), 1f, V(0f, 0.045f, 0.27f))), new Beat(0.45f, s_rifleEase),
            }, null, null,
        },
    };

    // The hammer rests on the right shoulder, comes over it, and drags the whole man round.
    static readonly Hold s_maulEase = new(V(0.34f, 0.02f, 0.42f), V(0.12f, 0.86f, -0.5f), V(0f, 0.5f, 0.86f), V(-0.74f, -0.5f, 0.24f));
    static readonly Hold s_maulReady = new(V(0.3f, -0.05f, 0.5f), V(0.18f, 0.92f, -0.3f), V(0f, 0.3f, 0.95f), V(0f, -0.2f, 0.5f), 1f, V(0f, 0f, -0.24f));
    static readonly Hold s_maulBack = new(V(0.5f, 0.5f, -0.02f), V(0.5f, 0.35f, -0.8f), V(0f, 0.9f, 0.4f), V(0f, 0.4f, 0.3f), 1f, V(0f, 0f, -0.24f));
    static readonly Hold s_maulHit = new(V(0.02f, -0.06f, 0.92f), V(-0.12f, -0.12f, 0.98f), V(0f, -0.98f, -0.12f), V(0f, -0.2f, 0.6f), 1f, V(0f, 0f, -0.24f));
    static readonly Hold s_maulPast = new(V(-0.28f, -0.45f, 0.56f), V(-0.75f, -0.6f, 0.3f), V(0f, -0.3f, 0.95f), V(-0.3f, -0.4f, 0.4f), 1f, V(0f, 0f, -0.24f));

    static Beat[] Fell() => new[]
    {
        new Beat(-1f, s_maulReady), new Beat(-0.45f, s_maulBack), new Beat(-0.2f, s_maulBack), new Beat(0f, s_maulHit),
        new Beat(0.14f, s_maulPast), new Beat(0.34f, s_maulPast), new Beat(0.75f, s_maulReady),
    };

    // Lifted as high as it goes and brought down on the flagstones: they jump.
    static readonly Hold s_maulHigh = new(V(0.1f, 0.98f, 0.12f), V(0.1f, 0.25f, -0.96f), V(0f, 0.96f, 0.25f), V(0f, 0.8f, 0.3f), 1f, V(0f, 0f, -0.24f));
    static readonly Hold s_maulOver = new(V(0.08f, 0.62f, 0.72f), V(0.04f, 0.94f, 0.34f), V(0f, -0.34f, 0.94f), V(0f, 0.4f, 0.6f), 1f, V(0f, 0f, -0.24f));
    static readonly Hold s_maulDown = new(V(0.02f, -0.4f, 0.9f), V(0f, -0.12f, 0.99f), V(0f, -0.99f, -0.12f), V(0f, -0.7f, 0.6f), 1f, V(0f, 0f, -0.24f));
    static readonly Beat[] s_slam =
    {
        new(-1f, s_maulReady), new(-0.55f, s_maulHigh), new(-0.3f, s_maulHigh), new(-0.13f, s_maulOver), new(0f, s_maulDown),
        new(0.06f, s_maulDown), new(0.5f, s_maulDown), new(0.95f, s_maulReady),
    };

    // Dragged far back, its head near the floor behind them, held, and brought over the top in one go.
    static readonly Hold s_maulFar = new(V(0.52f, -0.5f, -0.3f), V(0.45f, -0.35f, -0.82f), V(0f, 0.9f, -0.4f), V(0f, -0.4f, 0.2f), 1f, V(0f, 0f, -0.24f));
    static readonly Beat[] s_long =
    {
        new(-1f, s_maulReady), new(-0.62f, s_maulFar), new(-0.38f, s_maulFar), new(-0.24f, s_maulBack), new(-0.12f, s_maulOver), new(0f, s_maulDown), new(0.45f, s_maulDown), new(1f, s_maulReady),
    };

    static readonly FoeManner s_bruiser = new()
    {
        Ease = s_maulEase, Ready = s_maulReady, Aim = s_maulReady, Stance = 0.3f, Sway = 0.05f, Bounce = 0.035f, Long = 1.05f, Turn = 12f,
        Blows = new Beat[]?[] { Fell(), s_slam, null, s_long },
    };

    static readonly Hold s_swordEase = new(V(0.5f, -0.72f, 0.02f), V(0.02f, -0.62f, 0.78f), V(0f, -0.78f, -0.62f), V(-0.42f, -0.6f, 0.3f));
    static readonly Hold s_swordReady = new(V(0.56f, -0.15f, 0.2f), V(0.3f, 0.5f, -0.8f), V(0f, 0.8f, 0.55f), V(-0.3f, 0.1f, 0.75f));
    static readonly FoeManner s_bones = new()
    {
        Ease = s_swordEase, Ready = s_swordReady, Aim = s_swordReady, Heap = true, Drags = 0.45f, Sway = 0.045f, Turn = 16f, Lift = 0.17f,
        // Down across from the right, back up from the left.
        Blows = new Beat[]?[]
        {
            new[]
            {
                new Beat(-1f, s_swordReady), new Beat(-0.35f, new Hold(V(0.48f, 0.72f, -0.02f), V(0.35f, 0.5f, -0.8f), V(0f, 0.85f, 0.5f), V(-0.3f, 0.2f, 0.7f))),
                new Beat(0f, new Hold(V(0.05f, 0.1f, 0.85f), V(-0.5f, -0.1f, 0.86f), V(-0.6f, -0.7f, 0.3f), V(-0.55f, -0.2f, 0f))),
                new Beat(0.13f, new Hold(V(-0.4f, -0.25f, 0.5f), V(-0.95f, -0.2f, 0.05f), V(0f, -0.6f, 0.8f), V(-0.55f, -0.3f, -0.1f))),
                new Beat(0.28f, new Hold(V(0.15f, 0.15f, 0.85f), V(0.45f, 0.1f, 0.88f), V(0.6f, -0.7f, 0.3f), V(-0.5f, -0.2f, 0.1f))),
                new Beat(0.42f, new Hold(V(0.75f, 0.3f, 0.3f), V(0.95f, 0.3f, -0.1f), V(0f, 0.5f, 0.86f), V(-0.4f, 0f, 0.4f))), new Beat(0.7f, s_swordReady),
            },
        },
    };

    static readonly Hold s_limp = new(V(0.46f, -0.68f, 0.16f), V(0f, 0.3f, 1f), V(0f, -1f, 0.3f), V(-0.46f, -0.66f, 0.12f));
    static readonly Hold s_grasping = new(V(0.24f, 0.24f, 0.82f), V(-0.2f, 0.9f, 0.3f), V(0f, -0.2f, 1f), V(-0.26f, 0.05f, 0.76f));
    static readonly FoeManner s_drowned = new()
    {
        Ease = s_limp, Ready = s_grasping, Aim = s_grasping, Drags = 0.7f, Sway = 0.06f, Long = 0.9f, Turn = 14f, Stance = 0.24f, Swing = 0.5f,
        Blows = new Beat[]?[]
        {
            null,
            new[]
            {
                new Beat(-1f, s_grasping), new Beat(-0.4f, new Hold(V(0.72f, 0.5f, 0.25f), V(0f, 1f, 0.1f), V(0f, -0.1f, 1f), V(-0.74f, 0.5f, 0.22f))),
                new Beat(0f, new Hold(V(0.1f, 0.2f, 0.92f), V(-0.5f, 0.8f, 0.3f), V(0f, -0.3f, 1f), V(-0.12f, 0.12f, 0.9f))), new Beat(0.25f, new Hold(V(0.08f, -0.1f, 0.62f), V(-0.6f, 0.75f, 0.2f), V(0f, -0.3f, 1f), V(-0.1f, -0.15f, 0.6f))),
                new Beat(0.6f, s_grasping),
            },
        },
    };

    // The hands meet before the belly, one over the other, the needle hanging from the upper one; it glides.
    static readonly Hold s_folded = new(V(0.13f, -0.36f, 0.56f), V(-0.35f, -0.86f, 0.36f), V(-0.5f, 0.45f, 0.74f), V(-0.2f, -0.46f, 0.44f));
    static readonly FoeManner s_mourner = new()
    {
        Ease = s_folded, Ready = new Hold(V(0.4f, -0.3f, 0.3f), V(0f, -0.3f, 0.95f), V(0f, -0.95f, -0.3f), V(-0.3f, -0.1f, 0.6f)), Aim = s_folded, Glides = true, Long = 0.5f, Sway = 0.012f, Bounce = 0.006f, Lift = 0.06f, Turn = 3f,
        Stance = 0.14f, Swing = 0f, Blows = new Beat[]?[] { Stab() },
    };

    static readonly Hold s_chainEase = new(V(0.5f, -0.42f, 0.36f), V(0f, -1f, 0f), V(0f, 0f, 1f), V(-0.58f, -0.62f, 0.2f));
    static readonly Hold s_chainBack = new(V(0.78f, 0.35f, -0.15f), V(0.75f, 0.1f, -0.65f), V(0f, 1f, 0f), V(-0.4f, 0f, 0.55f));
    static readonly Hold s_chainHit = new(V(0.12f, 0.02f, 0.86f), V(0.1f, -0.15f, 1f), V(0f, 1f, 0.15f), V(-0.6f, -0.1f, 0f));
    static readonly Hold s_chainPast = new(V(-0.42f, -0.1f, 0.6f), V(-0.95f, -0.12f, 0.25f), V(0f, 1f, 0f), V(-0.6f, -0.2f, -0.1f));
    static readonly Hold s_bellDown = new(V(0.42f, -0.55f, 0.5f), V(0f, -1f, 0.1f), V(0f, 0.1f, 1f), V(-0.42f, -0.55f, 0.5f));
    static readonly Hold s_bellUp = new(V(0.5f, 0.82f, -0.12f), V(0f, -1f, -0.1f), V(0f, -0.1f, 1f), V(-0.5f, 0.82f, -0.12f));
    static readonly Hold s_bellFront = new(V(0.62f, 0.1f, 0.72f), V(0f, -1f, 0f), V(0f, 0f, 1f), V(-0.62f, 0.1f, 0.72f));
    static readonly Hold s_bellWide = new(V(0.86f, 0.05f, 0.25f), V(0f, -1f, 0f), V(0f, 0f, 1f), V(-0.86f, 0.05f, 0.25f));
    static readonly FoeManner s_warden = new()
    {
        Ease = s_chainEase, Ready = s_chainEase, Aim = s_chainEase, Stance = 0.34f, Sway = 0.07f, Bounce = 0.05f, Long = 0.95f, Lift = 0.16f, Turn = 14f, Swing = 0.7f,
        // Round once from the right, and once more back.
        Blows = new Beat[]?[]
        {
            null, null,
            new[]
            {
                new Beat(-1f, s_chainEase), new Beat(-0.5f, s_chainBack), new Beat(-0.2f, s_chainBack), new Beat(0f, s_chainHit), new Beat(0.13f, s_chainPast),
                new Beat(0.34f, s_chainPast), new Beat(0.5f, s_chainHit), new Beat(0.68f, s_chainBack), new Beat(1.05f, s_chainEase),
            },
            // Both arms go up and back to the bell, heave it over and come down with it, twice.
            new[]
            {
                new Beat(-1f, s_chainEase), new Beat(-0.72f, s_bellDown), new Beat(-0.62f, s_bellFront), new Beat(-0.5f, s_bellUp), new Beat(-0.4f, s_bellFront), new Beat(-0.3f, s_bellDown), new Beat(-0.2f, s_bellFront), new Beat(-0.08f, s_bellUp),
                new Beat(0f, s_bellWide), new Beat(0.9f, s_bellWide), new Beat(1.6f, s_chainEase),
            },
        },
        // At the last it comes round a third time.
        Last = new Beat[]?[]
        {
            null, null,
            new[]
            {
                new Beat(-1f, s_chainEase), new Beat(-0.5f, s_chainBack), new Beat(-0.2f, s_chainBack), new Beat(0f, s_chainHit), new Beat(0.13f, s_chainPast), new Beat(0.34f, s_chainPast),
                new Beat(0.5f, s_chainHit), new Beat(0.68f, s_chainBack), new Beat(0.8f, s_chainBack), new Beat(1f, s_chainHit), new Beat(1.13f, s_chainPast), new Beat(1.6f, s_chainEase),
            },
        },
    };

    public static FoeManner Of(MobKind kind) => kind switch
    {
        MobKind.SmugglerLookout => s_lookout, MobKind.SmugglerBruiser => s_bruiser, MobKind.Bonewalker => s_bones, MobKind.Drowned => s_drowned,
        MobKind.Mourner => s_mourner, MobKind.BellWarden => s_warden, _ => s_hand,
    };
}
