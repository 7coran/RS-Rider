using System.Numerics;

namespace Sapien.Motion;

/// <summary>
/// A player's own proportions, each -127 to 127 for one end to the other, zero as the race was made. The ends are few percent, so that
/// everybody still looks like their race and armour made for the body follows by its joint weights alone.
/// </summary>
public readonly record struct Sliders(sbyte Height, sbyte Build, sbyte Waist, sbyte Shoulders, sbyte Arms, sbyte Legs, sbyte Head)
{
    public static readonly Sliders Least = new(-127, -127, -127, -127, -127, -127, -127), Most = new(127, 127, 127, 127, 127, 127, 127);

    /// <summary>What one slider does to one bone at its end: a share of the slider's range across, along and towards the front of the bone.</summary>
    readonly record struct Part(string Bone, float Across, float Along, float Front);

    // trials/race-bodies-1222/chosen/sliders.json (the thread that makes the bodies owns the numbers)
    const float HeightRange = 0.06f;
    static readonly (float Range, Part[] Parts)[] Table =
    [
        (0.12f, [new("Hips", 0.85f, 0, 0.85f), new("Spine", 1, 0, 1), new("Chest", 0.85f, 0, 0.85f), new("Neck", 0.8f, 0, 0.8f), new("Shoulder", 0.9f, 0, 0.9f), new("UpperArm", 1, 0, 1), new("LowerArm", 1, 0, 1),
            new("UpperLeg", 1, 0, 1), new("LowerLeg", 1, 0, 1), new("Hand", 0.25f, 0.25f, 0.25f), new("Foot", 0.25f, 0.25f, 0.25f), new("Toe", 0.25f, 0.25f, 0.25f)]),
        (0.18f, [new("Spine", 1, 0, 1), new("Hips", 0.3f, 0, 0.35f), new("Chest", 0.12f, 0, 0.2f)]),
        (0.07f, [new("Chest", 0.55f, 0, 0), new("Shoulder", 0, 1.6f, 0)]),
        (0.05f, [new("UpperArm", 0, 1, 0), new("LowerArm", 0, 1, 0)]),
        (0.05f, [new("UpperLeg", 0, 1, 0), new("LowerLeg", 0, 1, 0)]),
        (0.08f, [new("Head", 1, 1, 1), new("Neck", 0.35f, 0, 0.35f)]),
    ];

    Vector3 Scale(string bone)
    {
        int dot = bone.IndexOf('.');
        if (bone.StartsWith("Plate.")) (bone, dot) = (bone[6..], bone.IndexOf('.', 6) - 6);
        if (dot > 0) bone = bone[..dot];
        if (bone is "FlapF" or "FlapB") bone = "Hips";
        else if (bone is "Jaw" or "Ear") bone = "Head";
        ReadOnlySpan<sbyte> values = [Build, Waist, Shoulders, Arms, Legs, Head];
        var s = Vector3.One;
        for (int k = 0; k < Table.Length; k++)
            foreach (var p in Table[k].Parts)
                if (p.Bone == bone) s *= Vector3.One + Table[k].Range * values[k] / 127f * new Vector3(p.Across, p.Along, p.Front);
        return s;
    }

    /// <summary>Joints and sizes of the bones with these sliders. A bone's size moves its children's joints but is never handed on to them.</summary>
    internal void Apply(Skeleton made, Span<Vector3> rest, Span<(Vector3 X, Vector3 Y, Vector3 Z)> size)
    {
        float tall = 1f + HeightRange * Height / 127f;
        for (int i = 0; i < rest.Length; i++)
        {
            var s = Scale(made.Bones[i]) * tall;
            // axes * scale * axes back again: the same size, told in the character's axes
            Vector3 ax = Maths.Turn(made.Axes[i], Vector3.UnitX), ay = Maths.Turn(made.Axes[i], Vector3.UnitY), az = Maths.Turn(made.Axes[i], Vector3.UnitZ);
            Vector3 Column(Vector3 v) => ax * (s.X * Vector3.Dot(ax, v)) + ay * (s.Y * Vector3.Dot(ay, v)) + az * (s.Z * Vector3.Dot(az, v));
            size[i] = (Column(Vector3.UnitX), Column(Vector3.UnitY), Column(Vector3.UnitZ));
            int p = made.Parent[i];
            if (p < 0) { rest[i] = made.Joints[i] * tall; continue; }
            var (x, y, z) = size[p];
            var d = made.Joints[i] - made.Joints[p];
            rest[i] = rest[p] + x * d.X + y * d.Y + z * d.Z;
        }
        // soles stay on the ground
        float sole = float.MaxValue;
        foreach (int f in (ReadOnlySpan<int>)[Bone.FootL, Bone.ToeL, Bone.FootR, Bone.ToeR]) sole = MathF.Min(sole, rest[f].Y - size[f].Y.Y * made.Joints[f].Y);
        for (int i = 0; i < rest.Length; i++) rest[i].Y -= sole;
    }
}
