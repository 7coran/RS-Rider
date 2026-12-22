using System.Numerics;
using MeshOptimizer;

namespace Sapien.Bake;

/// <summary>
/// One closed skin round a whole building, for looking at from far away. The building is filled into a grid of cells, the air that reaches in from outside is
/// found, and a skin is laid between the two, drawn in to where the surfaces in each cell lie. So a wall of ten thousand loose stones, a roof of single tiles and
/// everything indoors become one shape without a hole, which then takes simplifying well. Colours come from the materials, one for each corner.
/// </summary>
static unsafe class Shell
{
    const long MostCells = 48_000_000, MostFine = 200_000_000;

    struct Cell
    {
        public Vector3 At, Colour; public float Weight;
        public Vector3 Plus, Minus;         // facings, each axis' two directions apart, so that the two faces of a thin sheet don't cancel out

        public void Add(Vector3 at, Vector3 normal, Vector3 colour, float weight)
        {
            At += at * weight; Colour += colour * weight; Weight += weight;
            Plus += Vector3.Max(normal, Vector3.Zero) * weight; Minus += Vector3.Max(-normal, Vector3.Zero) * weight;
        }
        public void Add(in Cell o) { At += o.At; Colour += o.Colour; Weight += o.Weight; Plus += o.Plus; Minus += o.Minus; }
    }

    /// <param name="parts">Meshes, where they stand and the colour of each.</param>
    /// <param name="cell">Metres; returned larger when the grid would be too big.</param>
    public static Mesh Make(IEnumerable<(Mesh mesh, List<Matrix4x4> places, Vector3 colour)> parts, Vector3 lo, Vector3 hi, ref float cell, bool fine = false)
    {
        var size = hi - lo;
        while ((size.X / cell + 5) * (double)(size.Y / cell + 5) * (size.Z / cell + 5) > (fine ? MostFine : MostCells)) cell *= 1.1f;
        float e = cell;
        int nx = (int)(size.X / e) + 5, ny = (int)(size.Y / e) + 5, nz = (int)(size.Z / e) + 5;
        var origin = lo - new Vector3(2 * e);
        // -1: nothing in it; -2: air from outside; from 0 on: number of a filled cell
        var grid = new int[nx * ny * nz];
        Array.Fill(grid, -1);
        var cells = new List<Cell>();
        int At(int x, int y, int z) => (z * ny + y) * nx + x;

        foreach (var (mesh, places, colour) in parts)
            foreach (var m in places)
            {
                bool still = m.IsIdentity;
                for (int t = 0; t < mesh.Tris.Length; t += 3)
                {
                    uint i = mesh.Tris[t], j = mesh.Tris[t + 1], k = mesh.Tris[t + 2];
                    Vector3 a = mesh.At[i], b = mesh.At[j], c = mesh.At[k];
                    if (!still) { a = Vector3.Transform(a, m); b = Vector3.Transform(b, m); c = Vector3.Transform(c, m); }
                    var n = Vector3.Cross(b - a, c - a);
                    float area = n.Length() / 2;
                    if (area < 1e-12f) continue;
                    n /= area * 2;
                    var tint = colour;
                    if (mesh.Colour != null) { uint q = mesh.Colour[i]; tint *= new Vector3(q & 255, q >> 8 & 255, q >> 16 & 255) / 255; }
                    // enough points that no cell the triangle crosses is missed by much
                    float longest = MathF.Sqrt(MathF.Max((b - a).LengthSquared(), MathF.Max((c - a).LengthSquared(), (c - b).LengthSquared())));
                    int steps = Math.Clamp((int)(longest / (e * 0.45f)) + 1, 1, 4000);
                    float weight = area / (steps * steps);
                    for (int u = 0; u < steps; u++)
                        for (int v = 0; v < 2 * (steps - u) - 1; v++)
                        {
                            // middles of the small triangles it falls into
                            int row = v / 2;
                            float s = (u + (v % 2 == 0 ? 1 / 3f : 2 / 3f)) / steps, r = (row + (v % 2 == 0 ? 1 / 3f : 2 / 3f)) / steps;
                            var p = a + (b - a) * s + (c - a) * r;
                            var g = (p - origin) / e;
                            int at = At((int)g.X, (int)g.Y, (int)g.Z);
                            if (grid[at] < 0) { grid[at] = cells.Count; cells.Add(default); }
                            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(cells)[grid[at]].Add(p, n, tint, weight);
                        }
                }
            }

        // the air, from a corner of the grid, which is always empty
        // whole runs along x at a time: most of the grid is air
        var open = new Stack<(int x, int y, int z)>();
        open.Push((0, 0, 0));
        fixed (int* g = grid)
            while (open.Count > 0)
            {
                var (x, y, z) = open.Pop();
                int* row = g + At(0, y, z);
                if (row[x] != -1) continue;
                int from = x, to = x;
                while (from > 0 && row[from - 1] == -1) from--;
                while (to < nx - 1 && row[to + 1] == -1) to++;
                new Span<int>(row + from, to - from + 1).Fill(-2);
                for (int side = 0; side < 4; side++)
                {
                    int ny2 = y + (side == 0 ? -1 : side == 1 ? 1 : 0), nz2 = z + (side == 2 ? -1 : side == 3 ? 1 : 0);
                    if (ny2 < 0 || ny2 >= ny || nz2 < 0 || nz2 >= nz) continue;
                    int* other = g + At(0, ny2, nz2);
                    for (int i = from; i <= to; i++) if (other[i] == -1 && (i == from || other[i - 1] != -1)) open.Push((i, ny2, nz2));
                }
            }

        // a corner of the skin for each place where eight cells meet and some are air, some not
        var corner = new Dictionary<int, uint>();
        var places2 = new List<Vector3>(); var sums = new List<Cell>();
        uint Corner(int x, int y, int z)
        {
            int key = At(x, y, z);
            if (corner.TryGetValue(key, out uint made)) return made;
            var sum = default(Cell);
            for (int i = 0; i < 8; i++) { int c = grid[At(x - (i & 1), y - (i >> 1 & 1), z - (i >> 2))]; if (c >= 0) sum.Add(cells[c]); }
            var middle = origin + new Vector3(x, y, z) * e;
            places2.Add(sum.Weight > 0 ? Vector3.Lerp(middle, sum.At / sum.Weight, 0.75f) : middle);
            sums.Add(sum);
            return corner[key] = (uint)places2.Count - 1;
        }
        var tris = new List<uint>();
        void Face(uint a, uint b, uint c, uint d) => tris.AddRange([a, b, c, a, c, d]);
        for (int z = 1; z < nz - 1; z++)
            for (int y = 1; y < ny - 1; y++)
                for (int x = 1; x < nx - 1; x++)
                {
                    x += Math.Max(grid.AsSpan(At(x, y, z), nx - 1 - x).IndexOfAnyExcept(-2), 0);
                    int at = At(x, y, z);
                    if (grid[at] == -2) continue;
                    // seen from outside each face runs so that the cross product of its first two edges points out
                    if (grid[at + 1] == -2) Face(Corner(x + 1, y, z), Corner(x + 1, y + 1, z), Corner(x + 1, y + 1, z + 1), Corner(x + 1, y, z + 1));
                    if (grid[at - 1] == -2) Face(Corner(x, y, z), Corner(x, y, z + 1), Corner(x, y + 1, z + 1), Corner(x, y + 1, z));
                    if (grid[at + nx] == -2) Face(Corner(x, y + 1, z), Corner(x, y + 1, z + 1), Corner(x + 1, y + 1, z + 1), Corner(x + 1, y + 1, z));
                    if (grid[at - nx] == -2) Face(Corner(x, y, z), Corner(x + 1, y, z), Corner(x + 1, y, z + 1), Corner(x, y, z + 1));
                    if (grid[at + nx * ny] == -2) Face(Corner(x, y, z + 1), Corner(x + 1, y, z + 1), Corner(x + 1, y + 1, z + 1), Corner(x, y + 1, z + 1));
                    if (grid[at - nx * ny] == -2) Face(Corner(x, y, z), Corner(x, y + 1, z), Corner(x + 1, y + 1, z), Corner(x + 1, y, z));
                }

        var own = new Vector3[places2.Count];
        for (int t = 0; t < tris.Count; t += 3)
        {
            var n = Vector3.Cross(places2[(int)tris[t + 1]] - places2[(int)tris[t]], places2[(int)tris[t + 2]] - places2[(int)tris[t]]);
            for (int k = 0; k < 3; k++) own[tris[t + k]] += n;
        }
        var skin = new Mesh { At = [.. places2], Normal = new Vector3[places2.Count], Uv = new Vector2[places2.Count], Colour = new uint[places2.Count], Tris = [.. tris] };
        for (int i = 0; i < own.Length; i++)
        {
            var s = sums[i];
            var n = Shapes.Unit(own[i]);
            // the true surfaces' facing, of those that look the way the skin does
            var real = new Vector3(n.X >= 0 ? s.Plus.X : -s.Minus.X, n.Y >= 0 ? s.Plus.Y : -s.Minus.Y, n.Z >= 0 ? s.Plus.Z : -s.Minus.Z);
            skin.Normal[i] = real.LengthSquared() > 1e-12f ? Shapes.Unit(Shapes.Unit(real) + n * 0.25f) : n;
            var c = Vector3.Clamp(s.Weight > 0 ? s.Colour / s.Weight : new(0.5f), Vector3.Zero, Vector3.One) * 255 + new Vector3(0.5f);
            skin.Colour[i] = (uint)c.X | (uint)c.Y << 8 | (uint)c.Z << 16 | 255u << 24;
        }
        return skin;
    }

    /// <summary>Down to so many triangles, or as near to that as the error in metres allows; facings and colours count as well as places. Needs <see cref="Crisp"/> afterwards.</summary>
    public static Mesh Simpler(Mesh m, float error, int triangles, float care)
    {
        var facts = new float[m.At.Length * 6];
        for (int i = 0; i < m.At.Length; i++)
        {
            m.Normal[i].CopyTo(facts, i * 6);
            for (int k = 0; k < 3; k++) facts[i * 6 + 3 + k] = MathF.Sqrt((m.Colour![i] >> 8 * k & 255) / 255f);
        }
        var (lo, hi) = Shapes.Box(m.At);
        // a colour that is quite wrong counts as much as a place that is four times "care" as far off as allowed: windows must stay dark. A facing less: Crisp makes them anew
        float weight = error / MathF.Max((hi - lo).Length(), 1e-6f) * care;
        float[] weights = [weight / 2, weight / 2, weight / 2, weight * 4, weight * 4, weight * 4];
        var next = new uint[m.Tris.Length];
        nuint n;
        fixed (uint* to = next, f = m.Tris)
        fixed (Vector3* v = m.At)
        fixed (float* q = facts, w = weights)
            n = Meshopt.SimplifyWithAttributes(to, f, (nuint)m.Tris.Length, (float*)v, (nuint)m.At.Length, 12, q, 24, w, 6, null, (nuint)triangles * 3, error * MathF.Max(care / 5, 1), (SimplificationOptions)(4 | 8), null);
        return m.Only(next[..(int)n], out _);
    }

    /// <summary>
    /// The facings anew from the triangles that are left, with a hard edge wherever two of them meet at more than some 40 degrees. The facings that came along
    /// belong to walls that are gone, and smear light and shade over the ones that stayed.
    /// </summary>
    public static Mesh Crisp(Mesh m)
    {
        int count = m.Tris.Length / 3;
        var up = new Vector3[count];
        var round = new List<int>[m.At.Length];
        for (int t = 0; t < m.Tris.Length; t += 3)
        {
            up[t / 3] = Vector3.Cross(m.At[m.Tris[t + 1]] - m.At[m.Tris[t]], m.At[m.Tris[t + 2]] - m.At[m.Tris[t]]);
            for (int e = 0; e < 3; e++) (round[m.Tris[t + e]] ??= []).Add(t / 3);
        }
        var from = new List<int>(); var normals = new List<Vector3>();
        var tris = new uint[m.Tris.Length];
        var same = new Dictionary<(uint, Vector3), uint>();
        for (int i = 0; i < tris.Length; i++)
        {
            uint corner = m.Tris[i];
            var own = up[i / 3]; float size = own.Length();
            var sum = Vector3.Zero;
            // in a fixed order, so that triangles that agree get the very same sum
            foreach (int t in round[corner]) if (Vector3.Dot(own, up[t]) > 0.77f * size * up[t].Length()) sum += up[t];
            var way = sum.LengthSquared() > 0 ? Vector3.Normalize(sum) : m.Normal[corner];
            if (!same.TryGetValue((corner, way), out uint at))
            {
                same[(corner, way)] = at = (uint)from.Count;
                from.Add((int)corner); normals.Add(way);
            }
            tris[i] = at;
        }
        T[] P<T>(T[] a) => [.. from.Select(i => a[i])];
        return new() { At = P(m.At), Normal = [.. normals], Uv = P(m.Uv), Uv2 = m.Uv2 == null ? null : P(m.Uv2), Colour = m.Colour == null ? null : P(m.Colour), Free = m.Free == null ? null : P(m.Free), Tris = tris };
    }
}
