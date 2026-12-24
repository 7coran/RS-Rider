using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Sapien.Core;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>What grows where in the finished level: NAME.grass beside the world file, found out from the colours its ground is painted in. For every quarter metre how much grass there is and how many small stones, for every metre the grass's colour.</summary>
static class Lawn
{
    const int PerMetre = 4; const float Cell = 1f / PerMetre;
    static string FileOf(string world) => Path.Combine(AppContext.BaseDirectory, "Content", "world", world + ".grass");

    /// <summary>Puts the grass into the scene, over the ground's own heights; nothing without the file. `roads`: grass is worn away where wheels go and stands thicker beside them, and the stones of the ash lie along their edges.</summary>
    public static void Sow(Scene scene, string world, Vector2 lo, int nx, int nz, float[] ground, Roads roads)
    {
        if (!File.Exists(FileOf(world))) return;
        using var from = new DeflateStream(File.OpenRead(FileOf(world)), CompressionMode.Decompress); using var all = new MemoryStream(); from.CopyTo(all); var data = all.ToArray();
        int wide = 2 * (nx - 1), deep = 2 * (nz - 1), cx = wide / PerMetre + 1, cz = deep / PerMetre + 1; if (data.Length != wide * deep + 2 * cx * cz) { Log.Warn($"{world}.grass was made for another size: no grass"); return; }
        var grows = data[..(wide * deep)]; var colours = MemoryMarshal.Cast<byte, ushort>(data.AsSpan(wide * deep)); var height = (float[])ground.Clone(); for (int i = 0; i < height.Length; i++) if (float.IsNaN(height[i])) height[i] = i > 0 ? height[i - 1] : 0;
        for (int z = 0; z < nz - 1; z++) for (int x = 0; x < nx - 1; x++)
        {
            bool free = true; for (int q = 0; q < 4; q++) { int at = (z + q / 2) * nx + x + q % 2; if (float.IsNaN(ground[at])) free = false; }
            if (!free) for (int q = 0; q < 4; q++) grows[(2 * z + q / 2) * wide + 2 * x + q % 2] = 0;
        }
        var tint = new ushort[nx * nz];
        for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
        {
            Vector3 sum = default; for (int q = 0; q < 4; q++) { ushort c = colours[(z + q / 2) / 2 * cx + (x + q % 2) / 2]; sum += new Vector3(c >> 11, c >> 5 & 63, c & 31) / 4; }
            tint[z * nx + x] = (ushort)((int)(sum.X + 0.5f) << 11 | (int)(sum.Y + 0.5f) << 5 | (int)(sum.Z + 0.5f));
        }
        var beside = Beside(roads, lo, wide, deep);
        for (int z = 0; z < deep; z++) for (int x = 0; x < wide; x++)
        {
            int at = z * wide + x; int grass = grows[at] & 15, stone = grows[at] >> 4; if ((grass | stone) == 0) continue; float off = beside[at]; ushort c = tint[(z / 2) * nx + x / 2];
            // the numbers grass.glsl reads: up to 12 how dense it stands, 13 to 15 as dense and higher
            if (grass > 0) { grass = grass * 12 / 15; if (off < -0.4f) grass = off < Worn ? 0 : Math.Min(grass, 4); else if (grass == 12 && off < 3.5f) grass += off < 2 ? 3 : off < 2.8f ? 2 : 1; }
            // no road is painted on the ash, so the file can't know where wheels push the stones to
            if (stone > 0 && (c >> 5 & 63) < (c >> 11) * 2.14f) stone = (int)(off < -0.3f ? 0.6f : off < 1.2f ? 9 : 1 + 8 * MathF.Exp(-(off - 1.2f) / 1.5f) + 0.5f);
            grows[at] = (byte)(grass | stone << 4);
        }
        scene.Sow(new(lo, nx, nz, height, grows, tint));
    }

    /// <summary>So far in from a road's edge grass is worn away altogether.</summary>
    const float Worn = -0.9f;
    /// <summary>For every quarter metre how far it is from the edge of the next road, less than 0 on it; 9 where none is near.</summary>
    static float[] Beside(Roads roads, Vector2 lo, int wide, int deep)
    {
        const float Reach = 7; var off = new float[wide * deep]; Array.Fill(off, 9);
        foreach (var road in roads.All) for (int i = 1; i < road.Points.Length; i++)
        {
            Vector2 a = new(road.Points[i - 1].X, road.Points[i - 1].Z), b = new(road.Points[i].X, road.Points[i].Z), way = b - a, from = (Vector2.Min(a, b) - lo - new Vector2(Reach)) * PerMetre, to = (Vector2.Max(a, b) - lo + new Vector2(Reach)) * PerMetre; float long_ = MathF.Max(way.LengthSquared(), 1e-6f);
            for (int z = Math.Max(0, (int)from.Y); z < Math.Min(deep, to.Y); z++) for (int x = Math.Max(0, (int)from.X); x < Math.Min(wide, to.X); x++)
            {
                var p = lo + new Vector2(x + 0.5f, z + 0.5f) * Cell; float far = Vector2.Distance(p, a + way * Math.Clamp(Vector2.Dot(p - a, way) / long_, 0, 1)) - road.Wide / 2; if (far < off[z * wide + x]) off[z * wide + x] = far;
            }
        }
        return off;
    }

    /// <summary>`Rider grass OUT -level DIR`</summary>
    public static int Find(string[] args)
    {
        string level = Town.Find(Start.Option(args, "-level"), "gielinor") ?? throw new DirectoryNotFoundException("No finished level here: -level DIR");
        using var text = JsonDocument.Parse(File.ReadAllText(Path.Combine(level, "gielinor.level.json"))); int side = (int)text.RootElement.GetProperty("square").GetSingle(), wide = side * PerMetre;
        var items = text.RootElement.GetProperty("items").EnumerateArray().Select(i => { var a = i.GetProperty("at"); return (Model: i.GetProperty("model").GetString()!, Kind: i.GetProperty("kind").GetString(), At: new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle())); }).ToArray();
        var grounds = items.Where(i => i.Kind == "ground").ToArray(); float x0 = grounds.Min(g => g.At.X) - side / 2f, z0 = grounds.Min(g => g.At.Z) - side / 2f; int sx = (int)((grounds.Max(g => g.At.X) - x0) / side + 0.5f), sz = (int)((grounds.Max(g => g.At.Z) - z0) / side + 0.5f), nx = sx * wide, nz = sz * wide;
        var colour = new Vector3[nx * nz]; float[] earth = new float[nx * nz], water = new float[nx * nz]; Array.Fill(earth, -100); Array.Fill(water, -100); var there = new bool[sx * sz];
        Parallel.ForEach(grounds.Concat(items.Where(i => i.Kind == "water")).GroupBy(i => i.At), new ParallelOptions { MaxDegreeOfParallelism = 4 }, square => { foreach (var item in square)
        {
            using var pack = Pack.Open(Path.Combine(level, "packs", item.Model + ".pack"), out string? why) ?? throw new InvalidDataException($"{item.Model}: {why}"); var model = new Model(pack);
            if (item.Kind == "water")
            {
                var places = model.Places(); int place = 0; var steps = Enumerable.Range(0, model.Steps).Select(model.Step).ToArray();
                for (int p = 0; p < model.About.Parts.Length; place += model.About.Parts[p++].Places) if (steps.LastOrDefault(s => s[p] != null)?[p] is { } shape) for (int i = 0; i < model.About.Parts[p].Places; i++)
                    { var r = places[place + i]; Put(water, shape.Corners.Select(c => item.At + new Vector3(Vector4.Dot(r.X, new(c.At, 1)), Vector4.Dot(r.Y, new(c.At, 1)), Vector4.Dot(r.Z, new(c.At, 1)))).ToArray(), shape.Triangles); }
                continue;
            }
            foreach (var (note, solid) in model.About.Solids.Zip(model.Solids())) if (note.Material == "earth") Put(earth, solid.At.Select(a => a + item.At).ToArray(), solid.Triangles);
            // the ground itself; what is numbered 1 and on are floors of houses above it
            if (!item.Model.EndsWith("_0")) continue;
            int cx = (int)((item.At.X - x0) / side), cz = (int)((item.At.Z - z0) / side); lock (there) there[cz * sx + cx] = true; Paint(model.About.Materials[0].ColourMap!, cx, cz);
        } });
        // what stands or lies on the ground: nothing grows through rocks, walls and floors, but well between the leaves of larger plants
        var covered = new bool[nx * nz];
        Parallel.ForEach(items.Where(i => i.Kind != "water" && !(i.Kind == "ground" && i.Model.EndsWith("_0"))), new ParallelOptions { MaxDegreeOfParallelism = 3 }, item =>
        {
            using var pack = Pack.Open(Path.Combine(level, "packs", item.Model + ".pack"), out _); if (pack == null) return; var model = new Model(pack);
            var places = model.Places(); int place = 0; var steps = Enumerable.Range(0, model.Steps).Select(model.Step).ToArray();
            for (int p = 0; p < model.About.Parts.Length; place += model.About.Parts[p++].Places)
            {
                var m = model.About.Materials[model.About.Parts[p].Material]; if (m.CutOut > 0 || Growing.Is(m.ColourMap) || steps.LastOrDefault(s => s[p] != null)?[p] is not { } shape) continue;
                for (int i = 0; i < model.About.Parts[p].Places; i++) { var r = places[place + i]; Each(shape.Corners.Select(c => item.At + new Vector3(Vector4.Dot(r.X, new(c.At, 1)), Vector4.Dot(r.Y, new(c.At, 1)), Vector4.Dot(r.Z, new(c.At, 1)))).ToArray(), shape.Triangles, (at, y) => { if (y - earth[at] is > 0.04f and < 1.8f) covered[at] = true; }); }
            }
        });
        void Paint(string picture, int cx, int cz)
        {
            // one picture lies over the whole square, north up: a block of four by four pixels is one of our quarter metres at one of its sizes
            using var pack = Pack.Open(Path.Combine(level, "packs", "pictures", picture + ".pack"), out _)!; var about = pack.Note<PictureNote>(); int size = 0; while (about.Width >> size > wide * 4) size++;
            if (about.Width >> size != wide * 4 || size >= about.TailFrom) throw new InvalidDataException($"The ground's picture {picture} is {about.Width} wide"); var blocks = pack.Read("m" + size);
            for (int v = 0; v < wide; v++) for (int u = 0; u < wide; u++) colour[(cz * wide + wide - 1 - v) * nx + cx * wide + u] = Middle(blocks.AsSpan((v * wide + u) * 16, 16));
        }
        void Put(float[] into, Vector3[] at, uint[] triangles) => Each(at, triangles, (i, y) => into[i] = MathF.Max(into[i], y));
        void Each(Vector3[] at, uint[] triangles, Action<int, float> tell)
        {
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                Vector3 a = at[triangles[t]], b = at[triangles[t + 1]], c = at[triangles[t + 2]]; float det = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z); if (MathF.Abs(det) < 1e-6f) continue;
                int X(float x) => (int)MathF.Ceiling((x - x0) / Cell - 0.5f); int Z(float z) => (int)MathF.Ceiling((z - z0) / Cell - 0.5f);
                for (int z = Math.Max(0, Z(MathF.Min(a.Z, MathF.Min(b.Z, c.Z)))); z < Math.Min(nz, Z(MathF.Max(a.Z, MathF.Max(b.Z, c.Z))) + 1); z++) for (int x = Math.Max(0, X(MathF.Min(a.X, MathF.Min(b.X, c.X)))); x < Math.Min(nx, X(MathF.Max(a.X, MathF.Max(b.X, c.X))) + 1); x++)
                {
                    float px = x0 + (x + 0.5f) * Cell, pz = z0 + (z + 0.5f) * Cell, u = ((b.Z - c.Z) * (px - c.X) + (c.X - b.X) * (pz - c.Z)) / det, v = ((c.Z - a.Z) * (px - c.X) + (a.X - c.X) * (pz - c.Z)) / det, w = 1 - u - v;
                    if (u >= -1e-3f && v >= -1e-3f && w >= -1e-3f) tell(z * nx + x, u * a.Y + v * b.Y + w * c.Y);
                }
            }
        }
        static bool Ash(Vector3 c) => c.Z >= c.X * 0.98f && (c.X + c.Y + c.Z) / 3 is > 0.15f and < 0.36f;
        static float Step(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
        // painted grass is greener than it is red, and much greener than it is blue; roads, floors, rock, ash and water are not
        var green = colour.Select((c, i) => water[i] > earth[i] - 0.05f ? 0 : Step(-0.05f, 0.1f, (c.Y - MathF.Max(c.X, c.Z)) / MathF.Max(c.Y, 0.01f)) * Step(0.2f, 0.4f, (c.Y - c.Z) / MathF.Max(c.Y, 0.01f))).ToArray();
        var around = Blur(green, 3); var further = Blur(green, 5); var grows = new byte[nx * nz]; long blades = 0, stones = 0;
        for (int i = 0; i < grows.Length; i++)
        {
            var c = colour[i]; float wet = water[i] > earth[i] - 0.05f ? 0 : 1;
            // stones gather where grass gives way to a road, and lie here and there on the ash of the Wilderness, which is dark and bluish
            float edge = Step(0.05f, 0.3f, further[i]) * Step(0.8f, 0.5f, further[i]) * Step(1, 0.4f, green[i]), ash = Ash(c) ? 0.22f : 0;
            // four steps are enough and keep the file small; the lowest and thinnest also where the painter let green fade into a road
            int grass = Math.Max((int)(green[i] * Step(0.1f, 0.5f, around[i]) * 3 + 0.5f), green[i] > 0.05f && around[i] > 0.12f ? 1 : 0) * 5, stone = (int)(MathF.Max(edge * 0.8f, ash * (1 - around[i])) * wet * 5 + 0.5f) * 3; if (covered[i]) grass = stone = 0; grows[i] = (byte)(grass | stone << 4); blades += grass; stones += stone;
        }
        // the colour of the ash, evened out over sixteen metres: enough for its stones to be of the same family
        var bare = new Vector4[(nx / 32 + 1) * (nz / 32 + 1)]; for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++) { int i = z * nx + x; if (Ash(colour[i]) && water[i] <= earth[i] - 0.05f) bare[z / 32 * (nx / 32 + 1) + x / 32] += new Vector4(colour[i], 1); }
        Vector3 Bare(float x, float z)
        {
            // squares of eight metres, each spot between the four next to it
            Vector4 sum = default; x = x / 32 - 0.5f; z = z / 32 - 0.5f; int i0 = (int)MathF.Floor(x), k0 = (int)MathF.Floor(z);
            for (int k = k0; k <= k0 + 1; k++) for (int i = i0; i <= i0 + 1; i++) if (i >= 0 && k >= 0 && i <= nx / 32 && k <= nz / 32) sum += bare[k * (nx / 32 + 1) + i] * ((1 - MathF.Abs(x - i)) * (1 - MathF.Abs(z - k)));
            return sum.W > 250 ? new Vector3(sum.X, sum.Y, sum.Z) / sum.W : new(0.33f, 0.33f, 0.24f);
        }
        int mx = nx / PerMetre + 1, mz = nz / PerMetre + 1; var tint = new ushort[mx * mz];
        for (int z = 0; z < mz; z++) for (int x = 0; x < mx; x++)
        {
            // the grass's own colour, not that of the road beside it; and just some brown green where there is neither grass nor ash, so that the file is no picture of the ground
            Vector3 sum = default; float much = 0;
            for (int b = Math.Max(0, z * PerMetre - 5); b < Math.Min(nz, z * PerMetre + 5); b++) for (int a = Math.Max(0, x * PerMetre - 5); a < Math.Min(nx, x * PerMetre + 5); a++) { int i = b * nx + a; float g = green[i] * green[i]; sum += colour[i] * g; much += g; }
            var c = Vector3.Clamp((much > 0.5f ? sum / much : Bare(x * PerMetre, z * PerMetre)) / Grass.Brightest, default, Vector3.One); tint[z * mx + x] = (ushort)((int)(c.X * 31 + 0.5f) << 11 | (int)(c.Y * 63 + 0.5f) << 5 | (int)(c.Z * 31 + 0.5f));
        }
        // a square that is missing is its western neighbour turned over: Town
        for (int k = 0; k < sz; k++) for (int i = 1; i < sx; i++) if (!there[k * sx + i])
        {
            for (int z = k * wide; z < (k + 1) * wide; z++) for (int x = i * wide; x < (i + 1) * wide; x++) grows[z * nx + x] = grows[z * nx + 2 * i * wide - 1 - x];
            for (int z = k * side + (k > 0 ? 1 : 0); z <= (k + 1) * side; z++) for (int x = i * side + 1; x <= (i + 1) * side; x++) tint[z * mx + x] = tint[z * mx + 2 * i * side - x];
        }
        using (var to = new DeflateStream(File.Create(args[1]), CompressionLevel.SmallestSize)) { to.Write(grows); to.Write(MemoryMarshal.AsBytes(tint.AsSpan())); }
        Console.WriteLine($"{nx} x {nz}: grass on {blades / 15 * Cell * Cell:0} m2, stones by {stones / 15 * Cell * Cell:0} m2, {new FileInfo(args[1]).Length >> 10} KB"); return 0;

        float[] Blur(float[] of, int r)
        {
            var one = new float[of.Length]; var two = new float[of.Length];
            Parallel.For(0, nz, z => { for (int x = 0; x < nx; x++) { float s = 0; for (int k = -r; k <= r; k++) s += of[z * nx + Math.Clamp(x + k, 0, nx - 1)]; one[z * nx + x] = s / (2 * r + 1); } });
            Parallel.For(0, nz, z => { for (int x = 0; x < nx; x++) { float s = 0; for (int k = -r; k <= r; k++) s += one[Math.Clamp(z + k, 0, nz - 1) * nx + x]; two[z * nx + x] = s / (2 * r + 1); } });
            return two;
        }
    }

    static readonly int[] s_steps = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];
    /// <summary>The middle colour of a block as our bake packs them: BC7, always its mode 6, which is one line between two colours and sixteen places on it.</summary>
    static Vector3 Middle(ReadOnlySpan<byte> block)
    {
        var bits = new UInt128(BitConverter.ToUInt64(block[8..]), BitConverter.ToUInt64(block)); int at = 0; int Take(int n) { int v = (int)(ulong)(bits >> at) & (1 << n) - 1; at += n; return v; }
        if (Take(7) != 64) throw new InvalidDataException("A block of another mode than 6"); var end = new int[8]; for (int i = 0; i < 8; i++) end[i] = Take(7); int p0 = Take(1), p1 = Take(1); float sum = Take(3); sum = s_steps[(int)sum]; for (int i = 1; i < 16; i++) sum += s_steps[Take(4)];
        float t = sum / 16 / 64; float One(int c) => ((end[c * 2] * 2 + p0) * (1 - t) + (end[c * 2 + 1] * 2 + p1) * t) / 255; return new(One(0), One(1), One(2));
    }
}
