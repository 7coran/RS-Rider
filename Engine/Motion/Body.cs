using System.Numerics;

namespace Sapien.Motion;

/// <summary>How a race carries itself, laid over the clips everybody shares. Zero and one mean "like the human".</summary>
public record struct Style()
{
    // ---- walking and running
    /// <summary>Degrees the hips tip over the standing leg at a run: a waddle. Counter: the share of it the chest takes back.</summary>
    public float Roll = 0, Counter = 0;
    /// <summary>Sideways travel of the hips over the standing leg, in leg lengths.</summary>
    public float Sway = 0;
    /// <summary>Up and down travel of the hips, times the clip's.</summary>
    public float Bounce = 1;
    /// <summary>Hips lowered by this share of the leg length.</summary>
    public float Crouch = 0;
    /// <summary>Degrees the trunk leans into a run.</summary>
    public float Lean = 0;
    /// <summary>Degrees the shoulders turn with each step, on top of the clip's.</summary>
    public float Shoulders = 0;
    /// <summary>Size of the arm swing and height the feet are lifted, times the clip's.</summary>
    public float ArmSwing = 1, Lift = 1;
    /// <summary>Distance between the feet, times the body's own.</summary>
    public float Stance = 1;
    /// <summary>Length of a step, times what the legs' size gives: below 1 quick little steps, above 1 long slow ones.</summary>
    public float Stride = 1;
    /// <summary>Extra time in the air at a run: 0.3 is a third longer. The body rises for it.</summary>
    public float Spring = 0;
    /// <summary>Degrees the hips turn with each step, against the shoulders: the spine winds like a lizard's.</summary>
    public float Wind = 0;

    // ---- always
    /// <summary>Degrees the upper arms stand off the body.</summary>
    public float ArmsOut = 0;
    /// <summary>Degrees the elbows bend beyond the clip's while no weapon swings: above 0 tucked up, below 0 hanging straight.</summary>
    public float Elbows = 0;
    /// <summary>Degrees the chest is lifted while standing; below 0 it hangs forward.</summary>
    public float ChestUp = 0;
    /// <summary>Speed of the breathing and shifting while standing, times the clip's.</summary>
    public float IdleRate = 1;
    /// <summary>Share of the trunk's rocking the head takes back.</summary>
    public float SteadyHead = 0;
    /// <summary>Degrees the head darts ahead with each step and then waits for the body, as a bird's does.</summary>
    public float Peck = 0;
}

/// <summary>One level of the trunk (belly, chest, hips) in armour: an ellipse around the spine, standing at rest, in metres.</summary>
public record struct Slice(float Height, float Ahead, float HalfWidth, float HalfDepth);

/// <summary>BodyBone in common.glsl. Parent has its highest bit set for bones of the upper body; for the hips it is the leg length as a float.</summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct CardBone { public Vector3 Offset; public uint Parent; public Vector3 X, Y, Z, Made; }

/// <summary>A race's body as it was made, before anybody's sliders: names, joints and resting axes of its bones, parents before children.</summary>
public sealed class Skeleton
{
    public readonly string Name;
    public readonly string[] Bones;
    public readonly int[] Parent;
    public readonly Vector3[] Joints;
    /// <summary>A bone's own axes at rest: y along it, z towards the front. Only the sliders read them.</summary>
    public readonly Quaternion[] Axes;
    public Style Style;
    /// <summary>What the arms stay out of, lowest level first; empty lets them be. Forearm: thickness (radius) of one in its guard, 0 for the human's.</summary>
    public Slice[] Trunk = [];
    public float Forearm;

    /// <summary>The 21 shared bones may come in any order, with whatever else the body has; <see cref="Order"/> says where each came from.</summary>
    /// <param name="parents">Names; null for the hips.</param>
    public Skeleton(string name, IReadOnlyList<string> bones, IReadOnlyList<string?> parents, IReadOnlyList<Vector3> joints, IReadOnlyList<Quaternion>? axes = null)
    {
        (Name, Style) = (name, Styles.For(name));
        var from = bones.Select((b, i) => (b, i)).ToDictionary(x => x.b, x => x.i);
        var order = new List<int>();
        foreach (string b in Bone.Names) order.Add(from.TryGetValue(b, out int i) ? i : throw new InvalidDataException($"{name} has no bone {b}"));
        for (bool more = true; more;)
        {
            more = false;
            for (int i = 0; i < bones.Count; i++)
                if (!order.Contains(i) && parents[i] is { } p && order.Exists(o => bones[o] == p)) { order.Add(i); more = true; }
        }
        if (order.Count != bones.Count) throw new InvalidDataException($"{name}: a bone hangs from nothing");
        if (order.Count > 64) throw new InvalidDataException($"{name}: {order.Count} bones, 64 at most");
        Order = [.. order];
        Bones = [.. order.Select(i => bones[i])];
        Joints = [.. order.Select(i => joints[i])];
        Axes = [.. order.Select(i => axes?[i] ?? Quaternion.Identity)];
        Parent = [.. order.Select((i, k) => k < Bone.Count ? Bone.Parent[k] : Array.IndexOf(Bones, parents[i]))];
    }

    public readonly int[] Order;
    public int Find(string bone) => Array.IndexOf(Bones, bone);

    /// <summary>A bone's axes as FORMAT.md's bodies have them: y along it, z as near to the front as that leaves.</summary>
    public static Quaternion AxesAlong(Vector3 along)
    {
        var y = along.LengthSquared() > 1e-10f ? Vector3.Normalize(along) : Vector3.UnitY;
        var z = Vector3.UnitZ - y * y.Z;
        if (z.LengthSquared() < 1e-4f) z = Vector3.UnitY - y * y.Y;
        z = Vector3.Normalize(z);
        var x = Vector3.Cross(y, z);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
    }

    /// <summary>The body the clips were made on.</summary>
    public static Skeleton Human => new("human", Bone.Names, [.. Bone.Parent.Select(p => p < 0 ? null : Bone.Names[p])], Bone.Human);

    /// <summary>This body with the bones worn things need, where it has none of that name: plates over shoulders, elbows and knees, flaps before and behind, and one in each fist that a weapon is hung on.</summary>
    public Skeleton WithWorn()
    {
        var names = Bones.ToList();
        var parents = Parent.Select(p => p < 0 ? null : Bones[p]).ToList();
        var joints = Joints.ToList();
        var axes = Axes.ToList();
        void Add(string bone, string? parent, Vector3 at, Quaternion turn)
        {
            if (names.Contains(bone)) return;
            names.Add(bone); parents.Add(parent); joints.Add(at); axes.Add(turn);
        }
        foreach (int limb in Worn.Plated) Add("Plate." + Bones[limb], Bones[Parent[limb]], Joints[limb], Axes[limb]);
        var hip = (Joints[Bone.UpperLegL] + Joints[Bone.UpperLegR]) / 2f;
        Add("FlapF", "Hips", hip, Axes[0]);
        Add("FlapB", "Hips", hip, Axes[0]);
        // weapons are made with their grip at 0, z along barrel or blade
        Add("Held.L", "Hand.L", default, Quaternion.Identity);
        Add("Held.R", "Hand.R", default, Quaternion.Identity);
        return new(Name, names, parents, joints, axes) { Style = Style, Trunk = Trunk, Forearm = Forearm };
    }
}

/// <summary>
/// One character's body, sliders applied: everything that follows from it alone. Made when somebody appears or changes a slider and shared by all
/// who chose the same. The clips are fitted from it: arms and straight legs start from the human's resting direction, hips and feet travel
/// by leg length.
/// </summary>
public sealed class Body
{
    public readonly Skeleton Made;
    public readonly Sliders Sliders;
    public readonly Style Style;
    /// <summary>Joints at rest, in metres of the finished body, soles at height 0.</summary>
    public readonly Vector3[] Rest;
    /// <summary>What turns the made mesh into this body, bone by bone: its size around the joint (three columns), before any pose.</summary>
    public readonly (Vector3 X, Vector3 Y, Vector3 Z)[] Size;
    public readonly int[] Parent;
    /// <summary>Leg and arm length next to the human's.</summary>
    public readonly float Leg, Arm;
    /// <summary>The body the clips were made on, moving the human's way: nothing to fit.</summary>
    public readonly bool IsHuman;
    /// <summary>Everything the body can reach from its middle (one <see cref="Middle"/> above the ground), for hiding what is out of sight.</summary>
    public readonly float Radius, Middle;

    /// <summary>How big weapons are made for this body, next to the human's: they grow with the arms, but less.</summary>
    public readonly float HeldSize;
    /// <summary>The middle of what each fist holds (0 left, 1 right), from the wrist, in the resting space of the clips' body.</summary>
    public readonly Vector3[] Fists;
    /// <summary>How each fist is turned there: z where it punches, y the thumb's side of whatever it grips.</summary>
    public readonly Quaternion[] FistTurns;
    /// <summary>The middle of a gun's handle, from the gun's own zero at its top; a hand that is big for the gun sits lower, its thumb under the breech.</summary>
    public readonly Vector3 Handle;
    /// <summary>From the spine to the front of the chest, the reach of an arm to its wrist, the size of the head next to the human's.</summary>
    internal readonly float Depth, ArmReach, HeadSize;
    /// <summary>A muzzle or a beak: it goes over a gun, not beside it.</summary>
    internal readonly bool Snout;
    internal readonly Quaternion[] Align;
    internal readonly Slice[] Trunk;
    internal readonly Vector3 PathScale;
    internal readonly float LegReach, Forearm, NodLimit, TurnLimit;
    internal readonly Worn Worn;

    /// <summary>Ground covered by a step, times the human's at this leg length.</summary>
    internal float StepLength => IsHuman ? 1f : Style.Stride;

    public Body(Skeleton made, Sliders sliders = default)
    {
        (Made, Sliders, Style, Parent) = (made, sliders, made.Style, made.Parent);
        int n = made.Joints.Length;
        Rest = new Vector3[n];
        Size = new (Vector3, Vector3, Vector3)[n];
        sliders.Apply(made, Rest, Size);

        float off = 0f;
        for (int i = 0; i < Bone.Count; i++) off = MathF.Max(off, (Rest[i] - Bone.Human[i]).Length());
        IsHuman = off < 0.01f && Style == new Style();
        Leg = Rest[Bone.UpperLegL].Y / Bone.Human[Bone.UpperLegL].Y;
        Arm = ArmLength(Rest) / ArmLength(Bone.Human);
        Align = new Quaternion[Bone.Count];
        Array.Fill(Align, Quaternion.Identity);
        float tall = Rest[Bone.Head].Y;
        (Middle, Radius) = (tall * 0.6f, tall * 1.1f);
        for (int i = 0; i < n; i++) if (!made.Bones[i].StartsWith("Held")) Radius = MathF.Max(Radius, (Rest[i] - Rest[Bone.Spine]).Length() + tall * 0.6f);

        // the trunk grows with the bones it hangs on
        Trunk = [.. made.Trunk];
        for (int i = 0; i < Trunk.Length; i++)
        {
            ref var t = ref Trunk[i];
            int bone = t.Height > made.Joints[Bone.Chest].Y ? Bone.Chest : t.Height > made.Joints[Bone.Spine].Y ? Bone.Spine : Bone.Hips;
            var p = Grown(bone, new Vector3(0f, t.Height, t.Ahead) - made.Joints[bone]) + Rest[bone];
            t = new(p.Y, p.Z, Grown(bone, new(t.HalfWidth, 0f, 0f)).Length(), Grown(bone, new(0f, 0f, t.HalfDepth)).Length());
        }
        Forearm = made.Forearm > 0f ? made.Forearm * Grown(Bone.LowerArmL, Vector3.UnitZ).Length() : 0.08f * Arm;

        for (int s = 0; s < 2; s++)
        {
            int up = Bone.Arm(s) + 1, leg = Bone.Leg(s);
            Straighten(up);
            Straighten(up + 1);
            Align[up + 2] = Align[up + 1];
            Straighten(leg);
            Straighten(leg + 1);
        }
        const int foot = Bone.FootL, knee = Bone.LowerLegL, hip = Bone.UpperLegL;
        PathScale = new(MathF.Min(Leg, MathF.Abs(Rest[foot].X / Bone.Human[foot].X)), Leg, Leg);
        LegReach = ((Rest[knee] - Rest[hip]).Length() + (Rest[foot] - Rest[knee]).Length()) * 0.995f;
        // a head carried in front of the chest has a collar right under it
        bool collar = Vector3.Normalize(Rest[Bone.Head] - Rest[Bone.Neck]).Y < 0.6f;
        (NodLimit, TurnLimit) = collar ? (4f, 35f) : (25f, 60f);
        float hands = 0f;
        Fists = [Fit.FistL * Arm, Fit.FistR * Arm];
        FistTurns = [Hold.Look(Fit.EdgeL, Fit.BladeL), Hold.Look(Fit.Edge, Fit.Blade)];
        for (int s = 0; s < 2; s++) if (Fist(made, s) is var (at, way, size)) (Fists[s], FistTurns[s], hands) = (at, way, size);
        // big hands need something to close round, so weapons grow with the hands as well as with the arms
        HeldSize = MathF.Max(1f + (Arm - 1f) * 0.8f, MathF.Min(0.2f + 0.8f * hands, 1.42f));
        int thumbR = made.Find("Thumb.R");
        Handle = new(0f, -0.045f * HeldSize - (thumbR < 0 ? 0f : MathF.Max(0.7f * ((Rest[thumbR] - Rest[Bone.HandR]).Length() - 0.046f), 0f)), -0.036f * HeldSize);
        for (int s = 0; s < 2; s++)
        {
            int hand = Bone.Arm(s) + 3, held = made.Find(s == 0 ? "Held.L" : "Held.R");
            if (held < 0) continue;
            Rest[held] = Rest[hand] + Maths.Turn(Quaternion.Conjugate(Align[hand]), Fists[s]);
            Size[held] = (Vector3.UnitX * HeldSize, Vector3.UnitY * HeldSize, Vector3.UnitZ * HeldSize);
        }
        ArmReach = (Rest[Bone.LowerArmR] - Rest[Bone.UpperArmR]).Length() + (Rest[Bone.HandR] - Rest[Bone.LowerArmR]).Length();
        HeadSize = tall / Bone.Human[Bone.Head].Y;
        Snout = made.Find("Jaw") >= 0;
        Depth = 0.13f * HeadSize;
        foreach (var t in Trunk) if (t.Height > Rest[Bone.Chest].Y && t.Height < Rest[Bone.UpperArmR].Y) Depth = MathF.Max(Depth, t.Ahead + t.HalfDepth - Rest[Bone.Chest].Z);
        Worn = new(this);
    }

    Vector3 Grown(int bone, Vector3 v) { var (x, y, z) = Size[bone]; return x * v.X + y * v.Y + z * v.Z; }

    static float ArmLength(ReadOnlySpan<Vector3> p) => (p[Bone.LowerArmL] - p[Bone.UpperArmL]).Length() + (p[Bone.HandL] - p[Bone.LowerArmL]).Length();

    void Straighten(int bone) => Align[bone] = Maths.FromTo(Rest[bone + 1] - Rest[bone], Bone.Human[bone + 1] - Bone.Human[bone]);

    /// <summary>This body as the card needs it to stand far people up by itself: for each bone where it hangs on its parent, its parent, its size and its joint in the made mesh.</summary>
    public void Card(Span<CardBone> to)
    {
        ulong upper = FarMoves.UpperBones(Made);
        for (int i = 0; i < Rest.Length; i++)
            to[i] = new() { Offset = i == 0 ? Rest[0] : Rest[i] - Rest[Parent[i]], Parent = i == 0 ? BitConverter.SingleToUInt32Bits(Leg) : (uint)Parent[i] | (uint)(upper >> i & 1) << 31, X = Size[i].X, Y = Size[i].Y, Z = Size[i].Z, Made = Made.Joints[i] };
    }

    /// <summary>The bones of a finished pose as the card wants them: from the made mesh at rest to its place in the character's own axes.</summary>
    /// <param name="turns">Each bone's turn from rest. <paramref name="at"/>: its joint.</param>
    public void Write(ReadOnlySpan<Quaternion> turns, ReadOnlySpan<Vector3> at, Span<Rows> to)
    {
        var joints = Made.Joints;
        for (int i = 0; i < joints.Length; i++)
        {
            var q = turns[i];
            var (sx, sy, sz) = Size[i];
            Vector3 x = Maths.Turn(q, sx), y = Maths.Turn(q, sy), z = Maths.Turn(q, sz), rest = joints[i];
            var p = at[i] - x * rest.X - y * rest.Y - z * rest.Z;
            to[i] = new() { X = new(x.X, y.X, z.X, p.X), Y = new(x.Y, y.Y, z.Y, p.Y), Z = new(x.Z, y.Z, z.Z, p.Z) };
        }
    }

    /// <summary>The way a palm faces: square to its length and to the thumb's edge, on the side that its fingers were modelled bent to.</summary>
    internal static Vector3 Palm(Skeleton made, int side, Vector3 ahead, Vector3 edge)
    {
        string end = side == 0 ? ".L" : ".R";
        var palm = Vector3.Normalize(Vector3.Cross(edge - ahead * Vector3.Dot(edge, ahead), ahead));
        Vector3 Along(string bone) => Maths.Turn(made.Axes[made.Find(bone + end)], Vector3.UnitY);
        return Vector3.Dot(palm, Along("Fingers2") - Along("Fingers")) < 0f ? -palm : palm;
    }

    /// <summary>Where a hand with fingers holds things: in front of its knuckles, on the palm's side; and its size against a man's.</summary>
    (Vector3 At, Quaternion Way, float Size)? Fist(Skeleton made, int side)
    {
        string end = side == 0 ? ".L" : ".R";
        int hand = Bone.Arm(side) + 3, near = made.Find("Fingers" + end), far = made.Find("Fingers2" + end), thumb = made.Find("Thumb" + end);
        if (near < 0 || far < 0 || thumb < 0) return null;
        Vector3 knuckles = Rest[near] - Rest[hand], edge = Rest[thumb] - Rest[hand];
        float length = knuckles.Length(), finger = (Rest[far] - Rest[near]).Length(), size = (length + finger + edge.Length()) / 0.25f;
        var ahead = knuckles / length;
        var palm = Palm(made, side, ahead, edge);
        edge = Vector3.Normalize(edge - ahead * Vector3.Dot(edge, ahead));
        // halfway between straight on and the palm, as fists punch; what is held lies a little askew in them
        var way = Hold.Look(Maths.Turn(Align[hand], ahead * 0.74f + palm * 0.66f), Maths.Turn(Align[hand], edge * 0.976f - palm * 0.2f + ahead * 0.08f));
        return (Maths.Turn(Align[hand], ahead * (0.84f * length) + palm * (0.6f * finger + 0.02f)), way, size);
    }
}
