using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Sapien.Core;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>The highest thing over every half metre of the finished level, so that rain knows what stays dry: NAME.roofs beside the world file, 0.3 MB. Leaves let the rain through.</summary>
static class Roofs
{
    static string FileOf(string world) => Path.Combine(AppContext.BaseDirectory, "Content", "world", world + ".roofs");

    /// <summary>Null when there is none, or it was made for another size.</summary>
    public static float[]? Of(string world, int count)
    {
        if (!File.Exists(FileOf(world))) return null;
        using var from = new DeflateStream(File.OpenRead(FileOf(world)), CompressionMode.Decompress); using var all = new MemoryStream(); from.CopyTo(all);
        var halves = MemoryMarshal.Cast<byte, Half>(all.ToArray()); if (halves.Length != count) return null;
        var tops = new float[count]; for (int i = 0; i < count; i++) tops[i] = (float)halves[i]; return tops;
    }

    /// <summary>`Rider roofs OUT -level DIR`</summary>
    public static int Find(string[] args)
    {
        const float Cell = 0.5f; string level = Town.Find(Start.Option(args, "-level"), "gielinor") ?? throw new DirectoryNotFoundException("No finished level here: -level DIR");
        using var text = JsonDocument.Parse(File.ReadAllText(Path.Combine(level, "gielinor.level.json"))); float side = text.RootElement.GetProperty("square").GetSingle();
        var items = text.RootElement.GetProperty("items").EnumerateArray().Select(i => { var a = i.GetProperty("at"); return (Model: i.GetProperty("model").GetString()!, Kind: i.GetProperty("kind").GetString(), At: new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle())); }).ToArray();
        var grounds = items.Where(i => i.Kind == "ground").ToArray(); float x0 = grounds.Min(g => g.At.X) - side / 2, z0 = grounds.Min(g => g.At.Z) - side / 2;
        int nx = (int)((grounds.Max(g => g.At.X) + side / 2 - x0) / Cell) + 1, nz = (int)((grounds.Max(g => g.At.Z) + side / 2 - z0) / Cell) + 1; var tops = new float[nx * nz]; Array.Fill(tops, -100);
        Parallel.ForEach(items.Where(i => i.Kind != "water"), new ParallelOptions { MaxDegreeOfParallelism = 4 }, item =>
        {
            using var pack = Pack.Open(Path.Combine(level, "packs", item.Model + ".pack"), out _); if (pack == null) return; var model = new Model(pack);
            var places = model.Places(); int place = 0; var steps = Enumerable.Range(0, model.Steps).Select(model.Step).ToArray();
            for (int p = 0; p < model.About.Parts.Length; place += model.About.Parts[p++].Places)
            {
                if (model.About.Materials[model.About.Parts[p].Material].CutOut > 0 || steps.LastOrDefault(s => s[p] != null)?[p] is not { } shape) continue;
                for (int i = 0; i < model.About.Parts[p].Places; i++)
                {
                    var r = places[place + i]; var at = shape.Corners.Select(c => item.At + new Vector3(Vector4.Dot(r.X, new(c.At, 1)), Vector4.Dot(r.Y, new(c.At, 1)), Vector4.Dot(r.Z, new(c.At, 1)))).ToArray();
                    lock (tops) for (int t = 0; t + 2 < shape.Triangles.Length; t += 3) Put(at[shape.Triangles[t]], at[shape.Triangles[t + 1]], at[shape.Triangles[t + 2]]);
                }
            }
        });
        void Put(Vector3 a, Vector3 b, Vector3 c)
        {
            float det = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z); if (MathF.Abs(det) < 1e-6f) return;
            for (int z = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - z0) / Cell)); z < nz && z0 + z * Cell <= MathF.Max(a.Z, MathF.Max(b.Z, c.Z)); z++)
                for (int x = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.X, MathF.Min(b.X, c.X)) - x0) / Cell)); x < nx && x0 + x * Cell <= MathF.Max(a.X, MathF.Max(b.X, c.X)); x++)
                {
                    float px = x0 + x * Cell, pz = z0 + z * Cell, u = ((b.Z - c.Z) * (px - c.X) + (c.X - b.X) * (pz - c.Z)) / det, v = ((c.Z - a.Z) * (px - c.X) + (a.X - c.X) * (pz - c.Z)) / det, w = 1 - u - v;
                    if (u >= -1e-4f && v >= -1e-4f && w >= -1e-4f) tops[z * nx + x] = MathF.Max(tops[z * nx + x], u * a.Y + v * b.Y + w * c.Y);
                }
        }
        using (var to = new DeflateStream(File.Create(args[1]), CompressionLevel.SmallestSize)) to.Write(MemoryMarshal.AsBytes(tops.Select(t => (Half)t).ToArray().AsSpan()));
        Console.WriteLine($"{nx} x {nz}, up to {tops.Max():0.0} m, {tops.Count(t => t < -99)} open, {new FileInfo(args[1]).Length >> 10} KB"); return 0;
    }
}
