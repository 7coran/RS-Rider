using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Sapien.Core;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>Where the water of the finished level ends, how deep it is and what its bed looks like, for every quarter of a metre: NAME.shore beside the world file, 0.4 MB. Water is drawn as solid as stone, so its shallows, foam and wet banks come from here.</summary>
static class Shore
{
    /// <summary>Metres between two places; how far from the water anything is known; and a finer step, to measure by.</summary>
    const float Cell = 0.25f, Reach = 6, Fine = 0.125f;
    static string FileOf(string world) => Path.Combine(AppContext.BaseDirectory, "Content", "world", world + ".shore");

    /// <summary>For a level whose ground has this many half metres across and down: how far a place lies from the bank (metres, below 0 on land) and how high the water stands there; and the bed, its colour (the root of it) and its depth (1: 1.5 m). Null when there is no file, or it was made for another size.</summary>
    public static (Vector2[] Bank, uint[] Bed)? Of(string world, int x, int z)
    {
        if (!File.Exists(FileOf(world))) return null;
        using var from = new DeflateStream(File.OpenRead(FileOf(world)), CompressionMode.Decompress); using var all = new MemoryStream(); from.CopyTo(all);
        var bytes = all.ToArray(); int n = (x * 2 - 1) * (z * 2 - 1); if (bytes.Length != n * 8) return null;
        var halves = MemoryMarshal.Cast<byte, Half>(bytes.AsSpan(0, n * 4)); var bank = new Vector2[n]; for (int i = 0; i < n; i++) bank[i] = new((float)halves[i], (float)halves[n + i]);
        return (bank, MemoryMarshal.Cast<byte, uint>(bytes.AsSpan(n * 4)).ToArray());
    }

    /// <summary>`Rider shore OUT -level DIR`</summary>
    public static int Find(string[] args)
    {
        string level = Town.Find(Start.Option(args, "-level"), "gielinor") ?? throw new DirectoryNotFoundException("No finished level here: -level DIR"), packs = Path.Combine(level, "packs");
        using var text = JsonDocument.Parse(File.ReadAllText(Path.Combine(level, "gielinor.level.json"))); float side = text.RootElement.GetProperty("square").GetSingle();
        var items = text.RootElement.GetProperty("items").EnumerateArray().Select(i => { var a = i.GetProperty("at"); return (Model: i.GetProperty("model").GetString()!, Kind: i.GetProperty("kind").GetString(), At: new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle())); }).ToArray();
        var grounds = items.Where(i => i.Kind == "ground").ToArray(); float x0 = grounds.Min(g => g.At.X) - side / 2, z0 = grounds.Min(g => g.At.Z) - side / 2;
        float wide = grounds.Max(g => g.At.X) + side / 2 - x0, deep = grounds.Max(g => g.At.Z) + side / 2 - z0; int nx = (int)(wide / Fine) + 1, nz = (int)(deep / Fine) + 1, n = nx * nz;
        var water = new float[n]; var ground = new float[n]; var bed = new Vector3[n]; Array.Fill(water, -100); Array.Fill(ground, -100);

        // the water, and the ground under and round it; the squares' upper floors (NAME_1 and on) are no banks
        foreach (var item in items.Where(i => i.Kind == "water")) Each(item, _ => null, (at, p, _, _) => { if (p.Y > water[at]) water[at] = p.Y; });
        foreach (var item in grounds.Where(g => g.Model.EndsWith("_0"))) Each(item, m => m.ColourMap is { } map ? Picture.Read(Path.Combine(packs, "pictures", map + ".pack")) : null, (at, p, uv, map) => { if (p.Y <= ground[at]) return; ground[at] = p.Y; if (map != null && water[at] > -99) bed[at] = map.At(uv); });
        var wet = new bool[n]; for (int i = 0; i < n; i++) wet[i] = water[i] > -99 && ground[i] < water[i];

        // what stands in the water: wherever a side of it goes through the surface, foam gathers as on a bank
        var stands = new bool[n]; int through = 0;
        Parallel.ForEach(items.Where(i => i.Kind is not ("water" or "ground")), new ParallelOptions { MaxDegreeOfParallelism = 4 }, item => Triangles(item, m => m.CutOut > 0 || m.Kind is "foliage" or "water", (a, b, c, _, _, _, _) =>
        {
            var middle = (a + b + c) / 3; int x = (int)((middle.X - x0) / Fine + 0.5f), z = (int)((middle.Z - z0) / Fine + 0.5f); if ((uint)x >= nx || (uint)z >= nz) return;
            float top = Math.Max(a.Y, Math.Max(b.Y, c.Y)), low = Math.Min(a.Y, Math.Min(b.Y, c.Y)); if (top < -1 || low > 8) return;
            float w = water[z * nx + x]; if (w < -99) { foreach (var q in (Vector3[])[a, b, c]) { int i = (int)((q.X - x0) / Fine + 0.5f), k = (int)((q.Z - z0) / Fine + 0.5f); if ((uint)i < nx && (uint)k < nz) w = Math.Max(w, water[k * nx + i]); } }
            // a leaf that lies on the water goes through it nowhere: only what stands up a little counts
            if (w < -99 || low >= w || top <= w || top - low < 0.12f) return;
            Vector3? one = null; foreach (var (p, q) in ((Vector3, Vector3)[])[(a, b), (b, c), (c, a)])
            {
                if (p.Y < w == q.Y < w) continue; var s = Vector3.Lerp(p, q, (w - p.Y) / (q.Y - p.Y)); if (one is not { } r) { one = s; continue; }
                int steps = (int)((s - r).Length() / (Fine * 0.5f)) + 1; for (int i = 0; i <= steps; i++) { var o = Vector3.Lerp(r, s, (float)i / steps); int u = (int)((o.X - x0) / Fine + 0.5f), v = (int)((o.Z - z0) / Fine + 0.5f); if ((uint)u < nx && (uint)v < nz && wet[v * nx + u]) stands[v * nx + u] = true; }
                Interlocked.Increment(ref through);
            }
        }));

        // how far every place is from the other side
        var (toBank, _) = Away(i => !wet[i] && (ground[i] > -99)); var (toWater, whose) = Away(i => wet[i]); var (toThing, _) = Away(i => stands[i]);
        int mx = (int)(wide / Cell) + 1, mz = (int)(deep / Cell) + 1; var bank = new Half[mx * mz * 2]; var beds = new uint[mx * mz]; int shown = 0;
        Parallel.For(0, mz, z =>
        {
            for (int x = 0; x < mx; x++)
            {
                int to = z * mx + x; float far = 0, all = 0, under = 0; Vector3 colour = default; float some = 0; int here = z * 2 * nx + x * 2, w = whose[here];
                for (int k = -1; k <= 1; k++) for (int i = -1; i <= 1; i++)
                {
                    int u = x * 2 + i, v = z * 2 + k; if ((uint)u >= nx || (uint)v >= nz) continue; int at = v * nx + u; float s = (2 - Math.Abs(k)) * (2 - Math.Abs(i));
                    // from the middle of one spot to the middle of the next: the bank lies half way
                    far += s * (wet[at] ? Math.Min(Math.Min(toBank[at] - Fine / 2, toThing[at]), Reach) : -Math.Min(toWater[at] - Fine / 2, Reach)); all += s;
                    if (water[at] < -99 || ground[at] < -99) continue; under += s * Math.Clamp(water[at] - ground[at], 0, 1.5f); colour += s * bed[at]; some += s;
                }
                far /= all; bank[to] = (Half)(MathF.Round(far * 100) / 100); bank[mx * mz + to] = (Half)(w < 0 || far <= -Reach + 0.01f ? -100 : water[w]);
                if (some == 0) continue; colour /= some; under /= some; Interlocked.Increment(ref shown);
                static uint B(float v) => (uint)Math.Clamp(v * 255 + 0.5f, 0, 255);
                beds[to] = B(MathF.Sqrt(colour.X)) | B(MathF.Sqrt(colour.Y)) << 8 | B(MathF.Sqrt(colour.Z)) << 16 | B(under / 1.5f) << 24;
            }
        });
        // past the water's own edge the colours go on a little, so that nothing mixes with black there
        for (int round = 0; round < 3; round++)
        {
            var was = (uint[])beds.Clone();
            Parallel.For(1, mz - 1, z => { for (int x = 1; x < mx - 1; x++) { int to = z * mx + x; if (was[to] != 0) continue; uint r = 0, v = 0, b = 0, many = 0; for (int i = 0; i < 9; i++) if (was[to + (i / 3 - 1) * mx + i % 3 - 1] is var o && o != 0) { r += o & 255; v += o >> 8 & 255; b += o >> 16 & 255; many++; } if (many > 0) beds[to] = r / many | v / many << 8 | b / many << 16; } });
        }
        using (var file = new DeflateStream(File.Create(args[1]), CompressionLevel.SmallestSize)) { file.Write(MemoryMarshal.AsBytes(bank.AsSpan())); file.Write(MemoryMarshal.AsBytes(beds.AsSpan())); }
        Console.WriteLine($"{mx} x {mz}, {shown * Cell * Cell:0} m² of water, {through} sides stand in it, up to {beds.Max(b => b >> 24) / 170f:0.0} m deep, {new FileInfo(args[1]).Length >> 10} KB"); return 0;

        void Triangles((string Model, string? Kind, Vector3 At) item, Func<MaterialNote, bool> without, Action<Vector3, Vector3, Vector3, Vector2, Vector2, Vector2, MaterialNote> put)
        {
            using var pack = Pack.Open(Path.Combine(packs, item.Model + ".pack"), out _); if (pack == null) return; var model = new Model(pack);
            var places = model.Places(); int place = 0; var steps = Enumerable.Range(0, model.Steps).Select(model.Step).ToArray();
            for (int p = 0; p < model.About.Parts.Length; place += model.About.Parts[p++].Places)
            {
                var m = model.About.Materials[model.About.Parts[p].Material]; if (without(m) || steps.LastOrDefault(s => s[p] != null)?[p] is not { } shape) continue;
                for (int i = 0; i < model.About.Parts[p].Places; i++)
                {
                    var r = places[place + i]; var at = shape.Corners.Select(c => item.At + new Vector3(Vector4.Dot(r.X, new(c.At, 1)), Vector4.Dot(r.Y, new(c.At, 1)), Vector4.Dot(r.Z, new(c.At, 1)))).ToArray();
                    for (int t = 0; t + 2 < shape.Triangles.Length; t += 3) { uint a = shape.Triangles[t], b = shape.Triangles[t + 1], c = shape.Triangles[t + 2]; put(at[a], at[b], at[c], shape.Corners[a].Uv, shape.Corners[b].Uv, shape.Corners[c].Uv, m); }
                }
            }
        }
        void Each((string Model, string? Kind, Vector3 At) item, Func<MaterialNote, Picture?> read, Action<int, Vector3, Vector2, Picture?> put)
        {
            var maps = new Dictionary<MaterialNote, Picture?>();
            Triangles(item, _ => false, (a, b, c, ua, ub, uc, m) =>
            {
                if (!maps.TryGetValue(m, out var map)) maps[m] = map = maps.Values.FirstOrDefault(v => v?.Name == m.ColourMap) ?? read(m);
                float det = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z); if (MathF.Abs(det) < 1e-6f) return;
                for (int z = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - z0) / Fine - 0.01f)); z < nz && z0 + z * Fine <= MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) + 0.001f; z++)
                    for (int x = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.X, MathF.Min(b.X, c.X)) - x0) / Fine - 0.01f)); x < nx && x0 + x * Fine <= MathF.Max(a.X, MathF.Max(b.X, c.X)) + 0.001f; x++)
                    {
                        float px = x0 + x * Fine, pz = z0 + z * Fine, u = ((b.Z - c.Z) * (px - c.X) + (c.X - b.X) * (pz - c.Z)) / det, v = ((c.Z - a.Z) * (px - c.X) + (a.X - c.X) * (pz - c.Z)) / det, w = 1 - u - v;
                        if (u >= -1e-3f && v >= -1e-3f && w >= -1e-3f) put(z * nx + x, new(px, u * a.Y + v * b.Y + w * c.Y, pz), u * ua + v * ub + w * uc, map);
                    }
            });
        }
        // the nearest of them for every place within reach, by going over the rows and then the columns (Felzenszwalb's lower envelope is no faster for so short a reach)
        (float[], int[]) Away(Func<int, bool> of)
        {
            int most = (int)(Reach / Fine); var row = new int[n]; var far = new float[n]; var who = new int[n]; Array.Fill(far, Reach); Array.Fill(who, -1);
            Parallel.For(0, nz, z => { int last = -9999; for (int x = 0; x < nx; x++) { if (of(z * nx + x)) last = x; row[z * nx + x] = last; } last = 99999; for (int x = nx - 1; x >= 0; x--) { int at = z * nx + x; if (row[at] == x) last = x; if (last - x < x - row[at]) row[at] = last; } });
            Parallel.For(0, nx, x => { for (int z = 0; z < nz; z++) { int at = z * nx + x; float least = Reach * Reach; for (int k = Math.Max(z - most, 0); k <= Math.Min(z + most, nz - 1); k++) { int i = row[k * nx + x]; float dx = (i - x) * Fine, dz = (k - z) * Fine, d = dx * dx + dz * dz; if (d < least) { least = d; who[at] = k * nx + i; } } if (who[at] >= 0) far[at] = MathF.Sqrt(least); } });
            return (far, who);
        }
    }

    /// <summary>A colour map as the bake packed it (Bake/Blocks.cs knows only one of the format's eight ways), at about twelve centimetres a pixel.</summary>
    sealed class Picture
    {
        public string Name = ""; int _w, _h; byte[] _at = [];
        static readonly int[] Steps = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];

        public static Picture? Read(string file)
        {
            using var pack = Pack.Open(file, out _); if (pack == null) return null; var about = pack.Note<PictureNote>(); int l = 0; while (l + 1 < about.TailFrom && about.Width >> l > 512) l++;
            var blocks = pack.Read($"m{l}"); int w = about.Width >> l, h = about.Height >> l; var to = new byte[w * h * 3];
            for (int b = 0; b * 16 < blocks.Length; b++)
            {
                var bits = BitConverter.ToUInt128(blocks, b * 16); int at = 7; int Take(int n) { int v = (int)(uint)(bits >> at & (1u << n) - 1); at += n; return v; }
                if ((bits & 127) != 64) throw new InvalidDataException($"{file}: packed in another way than ours");
                Span<int> ends = stackalloc int[8]; for (int i = 0; i < 8; i++) ends[i] = Take(7) * 2; int one = Take(1), two = Take(1);
                for (int i = 0; i < 16; i++) { int s = Steps[Take(i == 0 ? 3 : 4)], x = b % (w / 4) * 4 + i % 4, y = b / (w / 4) * 4 + i / 4; for (int c = 0; c < 3; c++) to[(y * w + x) * 3 + c] = (byte)(((64 - s) * (ends[c * 2] + one) + s * (ends[c * 2 + 1] + two) + 32) >> 6); }
            }
            return new() { Name = Path.GetFileNameWithoutExtension(file), _w = w, _h = h, _at = to };
        }
        /// <summary>Linear.</summary>
        public Vector3 At(Vector2 uv)
        {
            int x = Math.Clamp((int)((uv.X - MathF.Floor(uv.X)) * _w), 0, _w - 1), y = Math.Clamp((int)((uv.Y - MathF.Floor(uv.Y)) * _h), 0, _h - 1), i = (y * _w + x) * 3; return new(L(_at[i]), L(_at[i + 1]), L(_at[i + 2]));
            static float L(byte b) { float c = b / 255f; return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f); }
        }
    }
}
