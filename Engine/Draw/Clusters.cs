using System.Numerics;
using System.Runtime.InteropServices;

namespace Sapien.Engine;

[StructLayout(LayoutKind.Sequential)] struct Vertex { public Vector3 At; public uint Normal; public Vector2 Uv; }
[StructLayout(LayoutKind.Sequential)] struct Cluster { public Vector3 Centre; public float Radius; public Vector3 Axis; public float Cutoff; public uint Vertices, Triangles, Counts, Pad; }

/// <summary>
/// Cuts a mesh into clusters of up to 64 corners and 124 triangles that lie together and face alike, each with a sphere round it and
/// a cone of its facings, so a whole cluster can be thrown away with two small sums.
/// </summary>
static class Clusters
{
    public const int MaxVertices = 64, MaxTriangles = 124;

    public static (List<Cluster> clusters, List<int> vertices, List<uint> local, List<int> triangles) Cut(Vector3[] at, int[] tris)
    {
        int count = tris.Length / 3;
        // corners at the same place count as one: finding the triangle needs places only, and texture seams would otherwise fill the clusters
        var place = new Dictionary<Vector3, int>();
        var same = new int[at.Length];
        for (int i = 0; i < at.Length; i++) same[i] = place.TryGetValue(at[i], out int p) ? p : place[at[i]] = i;
        var first = new int[at.Length + 1];
        foreach (int v in tris) first[same[v] + 1]++;
        for (int i = 0; i < at.Length; i++) first[i + 1] += first[i];
        var fill = (int[])first.Clone();
        var around = new int[tris.Length];
        for (int i = 0; i < tris.Length; i++) around[fill[same[tris[i]]]++] = i / 3;

        var normal = new Vector3[count];
        var centre = new Vector3[count];
        for (int t = 0; t < count; t++)
        {
            Vector3 a = at[tris[t * 3]], b = at[tris[t * 3 + 1]], c = at[tris[t * 3 + 2]], n = Vector3.Cross(b - a, c - a);
            normal[t] = n.LengthSquared() > 0 ? Vector3.Normalize(n) : Vector3.Zero;
            centre[t] = (a + b + c) / 3;
        }

        var clusters = new List<Cluster>();
        var vertices = new List<int>();
        var local = new List<uint>();
        var order = new List<int>();
        var used = new bool[count];
        var slot = new int[at.Length];
        Array.Fill(slot, -1);
        var near = new HashSet<int>();
        var mine = new List<int>();
        var members = new List<int>();
        int seed = 0;
        for (int left = count; left > 0;)
        {
            while (seed < count && used[seed]) seed++;
            // go on beside the last cluster when there is something left there
            int next = near.Count > 0 ? near.Min() : seed;
            near.Clear(); mine.Clear(); members.Clear();
            Vector3 middle = Vector3.Zero, facing = Vector3.Zero;
            while (next >= 0)
            {
                used[next] = true;
                near.Remove(next);
                left--;
                uint packed = 0;
                for (int k = 0; k < 3; k++)
                {
                    int v = same[tris[next * 3 + k]];
                    if (slot[v] < 0) { slot[v] = mine.Count; mine.Add(v); }
                    packed |= (uint)slot[v] << 8 * k;
                    for (int e = first[v]; e < first[v + 1]; e++) if (!used[around[e]]) near.Add(around[e]);
                }
                local.Add(packed);
                order.Add(tris[next * 3]); order.Add(tris[next * 3 + 1]); order.Add(tris[next * 3 + 2]);
                members.Add(next);
                middle += centre[next]; facing += normal[next];
                if (members.Count == MaxTriangles) break;
                Vector3 m = middle / members.Count, f = facing.LengthSquared() > 1e-9f ? Vector3.Normalize(facing) : Vector3.Zero;
                next = -1;
                float best = float.MaxValue;
                foreach (int t in near)
                {
                    int extra = 0;
                    for (int k = 0; k < 3; k++) if (slot[same[tris[t * 3 + k]]] < 0) extra++;
                    if (mine.Count + extra > MaxVertices) continue;
                    float cost = (centre[t] - m).Length() * (1.6f - 0.6f * Vector3.Dot(f, normal[t])) * (1 + 0.35f * extra);
                    if (cost < best || cost == best && t < next) { best = cost; next = t; }
                }
            }
            clusters.Add(Measure(at, mine, members, normal, (uint)vertices.Count, (uint)(local.Count - members.Count)));
            vertices.AddRange(mine);
            foreach (int v in mine) slot[v] = -1;
        }
        return (clusters, vertices, local, order);
    }

    static Cluster Measure(Vector3[] at, List<int> corners, List<int> members, Vector3[] normal, uint vertices, uint triangles)
    {
        Vector3 lo = at[corners[0]], hi = lo;
        foreach (int v in corners) { lo = Vector3.Min(lo, at[v]); hi = Vector3.Max(hi, at[v]); }
        Vector3 c = (lo + hi) / 2, axis = Vector3.Zero;
        float r = 0;
        foreach (int v in corners) r = MathF.Max(r, (at[v] - c).Length());
        foreach (int t in members) axis += normal[t];
        axis = axis.LengthSquared() > 1e-9f ? Vector3.Normalize(axis) : Vector3.UnitY;
        float narrow = 1;
        foreach (int t in members) if (normal[t] != Vector3.Zero) narrow = MathF.Min(narrow, Vector3.Dot(axis, normal[t]));
        // seen from behind when the view direction is within 90 degrees less the cone's half angle of the axis; 2: never
        float cutoff = narrow <= 0.1f ? 2 : MathF.Sqrt(1 - narrow * narrow) + 1e-3f;
        return new Cluster { Centre = c, Radius = r * 1.0001f + 1e-5f, Axis = axis, Cutoff = cutoff, Vertices = vertices, Triangles = triangles, Counts = (uint)corners.Count | (uint)members.Count << 8 };
    }
}
