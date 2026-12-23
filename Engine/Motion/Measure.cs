using System.Numerics;
using static Sapien.Motion.Maths;

namespace Sapien.Motion;

/// <summary>Finds out from a body's skin what the movement has to know about its shape: how wide the trunk is, how thick a forearm. No body needs numbers written by hand.</summary>
public static class Measure
{
    const int Slices = 13;

    /// <param name="at">The skin's points in the made body's resting place.</param>
    /// <param name="bone">For each point the bone that moves it most.</param>
    public static void Shape(Skeleton made, ReadOnlySpan<Vector3> at, ReadOnlySpan<int> bone)
    {
        // a thing that only borrows a body's bones, like a chain, has none of this
        if (bone.IndexOfAnyInRange(Bone.Spine, Bone.Count - 1) < 0) return;
        var j = made.Joints;
        float low = j[Bone.UpperLegL].Y - 0.02f, high = j[Bone.Neck].Y - 0.03f, band = 0.6f * (high - low) / (Slices - 1), widest = MathF.Abs(j[Bone.UpperArmR].X) * 0.92f;
        var trunk = new Slice[Slices];
        for (int s = 0; s < Slices; s++)
        {
            float height = Lerp(low, high, s / (Slices - 1f)), wide = 0f, front = float.MinValue, back = float.MaxValue;
            // smooth clothes may have no points for a hand's breadth: look further up and down then
            for (float reach = band; wide <= 0f && reach < 0.3f; reach *= 2) for (int i = 0; i < at.Length; i++)
            {
                if (MathF.Abs(at[i].Y - height) > reach || bone[i] is not (>= Bone.Hips and <= Bone.Neck or Bone.ShoulderL or Bone.ShoulderR or Bone.UpperLegL or Bone.UpperLegR)) continue;
                wide = MathF.Max(wide, MathF.Abs(at[i].X));
                (front, back) = (MathF.Max(front, at[i].Z), MathF.Min(back, at[i].Z));
            }
            if (wide <= 0f) throw new InvalidOperationException($"{made.Name} has no skin round its trunk at {height:F2} m");
            trunk[s] = new(height, (front + back) / 2f, MathF.Min(wide, widest) + 0.03f, (front - back) / 2f + 0.03f);
        }
        made.Trunk = trunk;

        Vector3 elbow = j[Bone.LowerArmR], along = j[Bone.HandR] - elbow;
        float sum = 0f; int n = 0;
        for (int i = 0; i < at.Length; i++)
        {
            if (bone[i] != Bone.LowerArmR) continue;
            float t = Vector3.Dot(at[i] - elbow, along) / along.LengthSquared();
            if (t is < 0.15f or > 0.6f) continue;
            sum += (at[i] - elbow - along * t).Length(); n++;
        }
        if (n > 0) made.Forearm = sum / n + 0.015f;
    }
}
