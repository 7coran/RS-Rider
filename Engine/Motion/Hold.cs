using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>A place and a turn in the character's own axes, or in a weapon's: x right, y up, z ahead along the barrel or blade.</summary>
public readonly record struct Place(Vector3 At, Quaternion Turn);

/// <summary>
/// Hands on weapons. A gun or a bow is put where it has to be first, the barrel exactly along the aim and the stock in the shoulder, and then
/// both arms reach for it; so it never points anywhere else, whatever the body and however the race moves. Not aiming, a rifle is carried
/// across the chest. A staff stays upright in the fist while its owner walks.
/// </summary>
static class Hold
{
    // ---- fists: z where they punch, y the thumb's side of whatever they grip (Body.FistTurns)
    /// <summary>A blade in the fist: along the thumb's side, its edge towards the punch.</summary>
    static readonly Quaternion InFist = Look(Vector3.UnitY, -Vector3.UnitZ);

    // ---- a rifle, from its pistol grip, at the size it has for the human
    static readonly Vector3 Stock = new(0f, 0.045f, -0.30f), Guard = new(0.018f, 0.026f, 0.27f);
    static readonly Quaternion GripTurn = Look(new(0f, -0.26f, 0.97f), new(0f, 0.97f, 0.26f)) * Y(-28f);       // grips are raked; the wrist is behind them, not beside
    static readonly Quaternion GuardTurn = Look(new(0.80f, 0.58f, -0.10f), new(0.05f, 0.10f, 1f));    // from below and the left, thumb along the barrel

    /// <summary>Degrees a wrist bends before the elbow comes to help.</summary>
    const float Easy = 55f, Room = 0.58f;
    static readonly Vector3 Magazine = new(0f, -0.115f, 0.10f);
    static readonly Quaternion MagazineTurn = Look(new(0.75f, 0.60f, 0.25f), new(-0.10f, -0.30f, 0.95f));

    /// <summary>Everything that eases from frame to frame.</summary>
    public struct Memory
    {
        /// <summary>A weapon just taken up: nothing was shot with it yet.</summary>
        public static Memory Fresh => new() { Since = 10f, Loose = 10f };
        public bool Drawing;
        public float Nock, Up, Since, Carry, Draw, Kick, Upright, Shot, Loose;
    }

    public struct Wish
    {
        public Held Main, Off;
        public Doing Hand;
        public bool Aiming, Free;       // Free: nothing else needs the arms
        public float Pitch, Live, OffFree, Dt, Reload;
    }

    /// <summary>The turn that brings z to <paramref name="ahead"/> and y as near as it can to <paramref name="up"/>.</summary>
    public static Quaternion Look(Vector3 ahead, Vector3 up)
    {
        var z = Vector3.Normalize(ahead);
        var x = Vector3.Normalize(Vector3.Cross(up, z));
        var y = Vector3.Cross(z, x);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
    }

    static bool Shoots(Act a) => a is Act.Fire or Act.BowDraw or Act.SkyShot or Act.Volley;

    /// <summary>These weapons are held by this class while they shoot, not by a pose from angles.</summary>
    public static bool Takes(Held h, Act a) => h is Held.Rifle or Held.Pistol or Held.Bow && (a == Act.None || Shoots(a));

    /// <summary>How far the trunk turns side on, in degrees, before the arms reach.</summary>
    public static float Notice(ref Memory m, in Wish w)
    {
        bool shooting = Shoots(w.Hand.Act), gun = w.Main is Held.Rifle or Held.Pistol, bow = w.Main == Held.Bow;
        m.Since = shooting && w.Hand.Phase != Phase.Recovery ? 0f : m.Since + w.Dt;
        bool up = w.Free && w.Live > 0.5f && (gun && (w.Aiming || shooting || m.Since < 0.6f) || bow && (w.Aiming || shooting || m.Loose < 0.5f));
        m.Up = Towards(m.Up, up ? 1f : 0f, w.Dt / (up ? 0.11f : 0.22f));
        m.Carry = Towards(m.Carry, w.Main == Held.Rifle && w.Free && w.Live > 0.5f ? 1f : 0f, w.Dt / 0.18f);
        m.Upright = Towards(m.Upright, w.Main == Held.Staff && w.Free && w.Live > 0.5f ? 1f : 0f, w.Dt / 0.2f);
        float draw = !bow ? 0f : w.Hand.Act is Act.BowDraw or Act.SkyShot ? w.Hand.Phase switch { Phase.Windup => Smooth(w.Hand.T), Phase.Active => 1f - Clamp01(w.Hand.T * 8f), _ => 0f } : 0f;
        m.Draw = draw > m.Draw ? draw : Towards(m.Draw, draw, w.Dt / 0.06f);
        bool holding = bow && w.Hand.Act is Act.BowDraw or Act.SkyShot && w.Hand.Phase == Phase.Windup;
        m.Loose = !bow || holding ? 10f : m.Drawing ? 0f : m.Loose + w.Dt;
        if (m.Drawing && !holding && bow) m.Kick = 1f;
        m.Drawing = holding;
        m.Nock = Towards(m.Nock, holding || m.Loose < 0.2f ? 1f : 0.35f, w.Dt / 0.14f);
        // a shot throws the weapon back at once; it comes back slowly
        m.Kick *= MathF.Exp(-11f * w.Dt);
        bool shot = gun && w.Hand.Act == Act.Fire && w.Hand.Phase != Phase.Windup;
        float into = shot ? (int)w.Hand.Phase + w.Hand.T : 10f;
        if (shot && into < m.Shot) m.Kick = 1f;
        m.Shot = into;
        return Smooth(m.Up) * (w.Main switch { Held.Bow => 58f, Held.Rifle => 24f, _ => 0f });
    }

    /// <summary>Puts weapon and arms where they belong. Joints must be up to date and stay so.</summary>
    public static void Reach(ref Memory m, in Wish w, Body body, Span<Quaternion> turns, Span<Vector3> at)
    {
        float up = Smooth(m.Up) * w.Live, carry = Smooth(m.Carry) * w.Live, size = body.HeldSize;
        if (m.Upright > 0.01f) Upright(body, turns, at, 0.85f * Smooth(m.Upright) * w.Live);
        if (up <= 0.001f && carry <= 0.001f) return;
        var aim = X(w.Pitch);
        Vector3 shoulderR = at[Bone.UpperArmR], shoulderL = at[Bone.UpperArmL], ahead = Turn(aim, Vector3.UnitZ);
        var chest = turns[Bone.Chest];
        float wide = body.Rest[Bone.UpperArmR].X, deep = body.Depth;
        if (w.Main == Held.Bow)
        {
            float skyward = w.Hand.Act == Act.SkyShot ? up : 0f;
            aim = Mix(aim, X(-62f), skyward);
            ahead = Turn(aim, Vector3.UnitZ);
            // loosed, the bow jumps ahead and the string hand flies back past the ear
            var bow = new Place(shoulderL + ahead * (body.ArmReach * 0.97f) - Turn(aim, Vector3.UnitY) * (0.05f * size * m.Kick), aim * X(7f * m.Kick));
            Grip(body, turns, at, 0, bow.At, aim * Look(Vector3.UnitZ, Vector3.UnitY), new(-0.5f, -0.8f, -0.1f), up);
            // the string hand comes back to the corner of the mouth
            var mouth = at[Bone.Head] + Turn(turns[Bone.Head], new Vector3(0.11f, -0.005f, 0.02f) * body.HeadSize);
            float after = m.Loose < 1f ? 1f - Smooth((m.Loose - 0.22f) / 0.33f) : 0f;
            var nock = Vector3.Lerp(bow.At - ahead * (0.20f * size), mouth + Turn(aim, new Vector3(0.16f, 0.02f, -0.24f) * size) * Smooth(m.Loose / 0.09f) * after, MathF.Max(m.Draw, after));
            Grip(body, turns, at, 1, nock, aim * Look(new(-0.15f, 0f, 1f), new(-0.35f, 1f, 0f)), new(0.9f, 0.25f, -0.4f), up * MathF.Max(after, Smooth(m.Nock)));
            return;
        }
        Place gun;
        var kick = m.Kick * up;
        if (w.Main == Held.Pistol)
        {
            // pushed out along the eyes, both hands on it unless the other holds something
            var eye = at[Bone.Head] + Turn(turns[Bone.Head], new Vector3(0f, 0.10f, 0.08f) * body.HeadSize);
            var from = (shoulderL + shoulderR) * 0.5f;
            var out_ = from + ahead * (body.ArmReach * 0.86f);
            gun = new(new Vector3(out_.X, out_.Y, out_.Z) + Turn(aim, new Vector3(0.02f * size, MathF.Min(0.16f * size, (eye.Y - from.Y) * 0.55f), -0.05f * kick)), aim * X(-9f * kick));
            Grip(body, turns, at, 1, gun.At + Turn(gun.Turn, body.Handle), gun.Turn * GripTurn, new(0.55f, -0.85f, -0.1f), up);
            if (w.Off == Held.Nothing) Grip(body, turns, at, 0, gun.At + Turn(gun.Turn, body.Handle + new Vector3(-0.030f, -0.01f, 0.035f) * size), gun.Turn * GripTurn * Y(66f), new(-0.55f, -0.85f, -0.1f), up * w.OffFree);
            return;
        }
        // the stock in the hollow of the shoulder; carried, the rifle hangs across the belly with its muzzle down and to the left
        var pocket = Vector3.Lerp(shoulderR, at[Bone.Chest] + Turn(chest, body.Rest[Bone.UpperArmR] - body.Rest[Bone.Chest]), 0.5f) + Turn(chest, new Vector3(-0.30f * wide, -0.03f * size, deep * 0.36f));
        // the head comes down to the sights, and the sights as far up to the eye as the shoulder lets them
        float lean = body.Snout ? 0.1f * up : up;
        turns[Bone.Neck] = aim * Z(-10f * lean) * X(20f * lean) * Quaternion.Conjugate(aim) * turns[Bone.Neck];
        turns[Bone.Head] = aim * Z(-17f * lean) * X(12f * lean) * Quaternion.Conjugate(aim) * turns[Bone.Head];
        at[Bone.Head] = at[Bone.Neck] + Turn(turns[Bone.Neck], body.Rest[Bone.Head] - body.Rest[Bone.Neck]);
        var sights = at[Bone.Head] + Turn(turns[Bone.Head], new Vector3(0.03f, 0.10f, 0.09f) * body.HeadSize);
        pocket += Turn(aim, Vector3.UnitY) * Math.Clamp(Vector3.Dot(sights - pocket, Turn(aim, Vector3.UnitY)) - 0.08f * size, 0f, (body.Snout ? 0.06f : 0.20f) * size);
        gun = new(pocket - Turn(aim, Stock * size) + ahead * (-0.08f * size * kick), aim * X(-4.5f * kick));
        // long arms would fold up behind so short a gun: it goes out as far as leaves the elbow room
        var wristR = gun.At + Turn(aim, body.Handle) - Turn(aim * GripTurn * Quaternion.Conjugate(body.FistTurns[1]), body.Fists[1]);
        float room = Vector3.Distance(wristR, shoulderR), least = Room * body.ArmReach;
        gun = gun with { At = gun.At + ahead * MathF.Max(0f, least - room) };
        if (up < 0.999f)
        {
            var across = chest * Look(new(-0.70f, -0.52f, 0.52f), new(0.25f, 0.85f, 0.45f));
            var low = at[Bone.Spine] + Turn(turns[Bone.Spine], new Vector3(0.62f * wide, 0.85f * (body.Rest[Bone.Chest].Y - body.Rest[Bone.Spine].Y), deep + 0.09f * size));
            gun = new(Vector3.Lerp(low, gun.At, up), Mix(across, gun.Turn, up));
        }
        float held = MathF.Max(up, carry), r = w.Reload, tilt = r <= 0f ? 0f : Smooth(r / 0.13f) * (1f - Smooth((r - 0.80f) / 0.20f));
        if (tilt > 0f)
        {
            // in front of the chest, muzzle up, the magazine turned to the hand that changes it; it gives a little as the new one goes home
            float home = Smooth((r - 0.60f) / 0.04f) * (1f - Smooth((r - 0.64f) / 0.10f)), pull = Smooth((r - 0.19f) / 0.04f) * (1f - Smooth((r - 0.23f) / 0.08f));
            var near = at[Bone.Chest] + Turn(chest, new Vector3(0.62f * wide, (0.02f + 0.03f * home - 0.02f * pull) * size, deep + 0.15f * size));
            gun = new(Vector3.Lerp(gun.At, near, tilt), Mix(gun.Turn, chest * Look(new(-0.42f, 0.08f - 0.10f * pull + 0.06f * home, 0.82f), new(0.50f, 0.85f, 0f)), tilt));
        }
        Grip(body, turns, at, 1, gun.At + Turn(gun.Turn, body.Handle), gun.Turn * GripTurn, new(0.75f, -0.75f, -0.35f), held, up);
        // the gun is where the right hand got it to
        gun = Where(body, Held.Rifle, 1, turns, at);
        var (support, how) = (gun.At + Turn(gun.Turn, Guard * size), gun.Turn * GuardTurn);
        if (r > 0f)
        {
            // to the magazine, down with it to the belt, up with a full one, and back under the barrel
            float off = Smooth((r - 0.05f) / 0.12f) * (1f - Smooth((r - 0.70f) / 0.16f)), down = Smooth((r - 0.21f) / 0.15f) * (1f - Smooth((r - 0.44f) / 0.15f));
            var belt = at[Bone.Hips] + Turn(turns[Bone.Hips], new Vector3(-0.80f * wide, 0.06f * size, 0.06f * size + 0.6f * deep));
            var there = Vector3.Lerp(gun.At + Turn(gun.Turn, Magazine * size), belt, down) - Vector3.UnitX * (0.10f * size * MathF.Sin(down * MathF.PI));
            var way = Mix(gun.Turn * MagazineTurn, turns[Bone.Hips] * Look(new(0.25f, -0.9f, 0.35f), new(0.3f, 0.35f, 0.9f)), down);
            (support, how) = (Vector3.Lerp(support, there, off), Mix(how, way, off));
        }
        Grip(body, turns, at, 0, support, how, new(-0.55f, -0.95f, 0.0f), held * w.OffFree);
    }

    /// <summary>Brings a fist to a place: z where it punches, y the thumb's side. The elbow goes towards <paramref name="elbow"/>, and the forearm takes half of the hand's twist.</summary>
    static void Grip(Body body, Span<Quaternion> turns, Span<Vector3> at, int side, Vector3 fist, Quaternion turn, Vector3 elbow, float weight, float help = 1f)
    {
        if (weight <= 0.001f) return;
        int up = Bone.Arm(side) + 1, lo = up + 1, hand = up + 2;
        var back = Quaternion.Conjugate(body.Align[hand]);
        var free = turn * Quaternion.Conjugate(body.FistTurns[side]);
        var wrist = fist - Turn(free, body.Fists[side]);
        Quaternion oldUp = turns[up], oldLo = turns[lo], oldHand = turns[hand], want = free * body.Align[hand];
        // a full solve first, then as much of it as is asked for
        Fit.Limb(body, turns, at, up, wrist, elbow, true);
        // a wrist bent too far: the elbow goes to where the forearm lies more along the hand
        var straight = Turn(want, Vector3.Normalize(body.Rest[hand] - body.Rest[lo]));
        float bent = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(at[hand] - at[lo]), straight), -1f, 1f)) * Deg;
        if (bent > Easy && help > 0f)
        {
            var u = Vector3.Normalize(wrist - at[up]);
            Vector3 asked = elbow - u * Vector3.Dot(elbow, u), better = u * Vector3.Dot(straight, u) - straight;
            Fit.Limb(body, turns, at, up, wrist, asked / asked.Length() + better * (3f * help * Share(Easy, Easy + 45f, bent)), true);
        }
        // the hand's turn against the forearm, and the part of it about the forearm's own length
        var along = Vector3.Normalize(at[hand] - at[lo]);
        var against = want * Quaternion.Conjugate(turns[lo] * Quaternion.Conjugate(body.Align[lo]) * body.Align[hand]);
        if (against.W < 0f) against = -against;
        float twist = 2f * MathF.Atan2(Vector3.Dot(new(against.X, against.Y, against.Z), along), against.W) * Deg;
        turns[lo] = About(along, Math.Clamp(twist * 0.7f, -95f, 95f)) * turns[lo];
        turns[hand] = want;
        Fit.Elbow(body, turns, side);
        if (weight < 0.999f)
        {
            turns[up] = Mix(oldUp, turns[up], weight);
            turns[lo] = Mix(oldLo, turns[lo], weight);
            turns[hand] = Mix(oldHand, turns[hand], weight);
            Fit.Elbow(body, turns, side);
            for (int i = lo; i <= hand; i++) at[i] = at[i - 1] + Turn(turns[i - 1], body.Rest[i] - body.Rest[i - 1]);
        }
    }

    /// <summary>A staff in the right fist stands up, whatever the arm does; its owner leans a little on it.</summary>
    static void Upright(Body body, Span<Quaternion> turns, Span<Vector3> at, float weight)
    {
        const int hand = Bone.HandR;
        var now = turns[hand] * Quaternion.Conjugate(body.Align[hand]);
        var thumb = Turn(now, Turn(body.FistTurns[1], Vector3.UnitY));
        turns[hand] = Part(FromTo(thumb, new(0.05f, 1f, 0.10f)), weight) * turns[hand];
    }

    /// <summary>Where a weapon is that a fist holds: blades and staffs along the thumb's side, guns along the punch, their grip in the middle of the fist.</summary>
    public static Place Where(Body body, Held what, int side, ReadOnlySpan<Quaternion> turns, ReadOnlySpan<Vector3> at)
    {
        int hand = Bone.Arm(side) + 3;
        var free = turns[hand] * Quaternion.Conjugate(body.Align[hand]);
        var fist = at[hand] + Turn(free, body.Fists[side]);
        if (what is Held.Rifle or Held.Pistol)
        {
            var gun = free * body.FistTurns[side] * Quaternion.Conjugate(GripTurn);
            return new(fist - Turn(gun, body.Handle), gun);
        }
        return what switch
        {
            Held.Bow or Held.Shield => new(fist, free * body.FistTurns[side]),
            _ => new(fist, free * body.FistTurns[side] * InFist),
        };
    }
}
