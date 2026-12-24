using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Core;

namespace Sapien.Engine;

/// <summary>One hour of a place whose light is worked out ahead: the sky as the finer light draws it, and the lamp in it that throws shadows.</summary>
sealed record SettledHour(string Name, Vector3 Way, Vector3 Colour, Vector3[] Dome, Vector3 Below)
{
    public const int Side = 64;
    /// <summary>The sky in this direction, clouds and all, as smooth as a few hundred rays can make use of.</summary>
    public Vector3 Sky(Vector3 d)
    {
        if (d.Y < 0) return Below;
        float n = MathF.Abs(d.X) + MathF.Abs(d.Z) + d.Y, x = d.X / n, z = d.Z / n;
        int u = Math.Min((int)((x + z + 1) * 0.5f * Side), Side - 1), v = Math.Min((int)((x - z + 1) * 0.5f * Side), Side - 1); return Dome[v * Side + u];
    }
}

/// <summary>
/// Works out the bounced light of a whole level ahead (<see cref="Settled"/>), for places small enough and hours few enough that it fits: rays from every spot of the
/// volume that lies near something, on the processor with Embree (libembree4, only needed here, never in the game). Two rounds: the first gathers the sky and what the sun
/// strikes, the second what that lights in turn.
/// </summary>
sealed unsafe class SettledBake : IDisposable
{
    [DllImport("embree4")] static extern nint rtcNewDevice(byte* config);
    [DllImport("embree4")] static extern nint rtcNewScene(nint device);
    [DllImport("embree4")] static extern nint rtcNewGeometry(nint device, int type);
    [DllImport("embree4")] static extern void* rtcSetNewGeometryBuffer(nint geometry, int type, uint slot, int format, nuint stride, nuint count);
    [DllImport("embree4")] static extern void rtcSetGeometryMask(nint geometry, uint mask);
    [DllImport("embree4")] static extern void rtcCommitGeometry(nint geometry);
    [DllImport("embree4")] static extern void rtcAttachGeometryByID(nint scene, nint geometry, uint id);
    [DllImport("embree4")] static extern void rtcReleaseGeometry(nint geometry);
    [DllImport("embree4")] static extern void rtcCommitScene(nint scene);
    [DllImport("embree4")] static extern int rtcGetDeviceError(nint device);
    [DllImport("embree4"), SuppressGCTransition] static extern void rtcIntersect1(nint scene, Ray* ray, void* args);
    [DllImport("embree4"), SuppressGCTransition] static extern void rtcOccluded1(nint scene, Ray* ray, void* args);
    [DllImport("embree4")] static extern void rtcReleaseScene(nint scene);
    [DllImport("embree4")] static extern void rtcReleaseDevice(nint device);

    [StructLayout(LayoutKind.Sequential)]
    struct Ray { public Vector3 From; public float Near; public Vector3 Way; public float Time; public float Far; public uint Mask, Id, Flags; public Vector3 Face; public float U, V; public uint Triangle, Piece, In, InPart; readonly uint _p0, _p1, _p2; }

    const uint Solid = 1, Leaves = 2, Nothing = uint.MaxValue;
    /// <summary>How far a shape may be off, in metres, and how much of the light a leaf lets by.</summary>
    const float Rough = 0.015f, Through = 0.35f;

    readonly nint _device, _scene; readonly List<(Vector3 Colour, bool Leaf, bool Both)> _pieces = [];
    readonly Settled.Shape _s; readonly bool[] _near; public long Triangles;

    /// <param name="without">Pictures whose shapes are left out: the lamps themselves, when it is asked what stands in their way.</param>
    public SettledBake(string packs, string level, Settled.Shape shape, string[]? without = null)
    {
        _s = shape; _near = new bool[shape.Count]; _device = rtcNewDevice(null); _scene = rtcNewScene(_device); if (_device == 0) throw new InvalidOperationException("No Embree device");
        using var pack = Pack.Open($"{packs}/{level}.pack", out string? why) ?? throw new InvalidDataException($"{level}: {why}"); var about = LevelNote.Of(pack);
        var items = MemoryMarshal.Cast<byte, LevelNote.Item>(pack.Read("items")).ToArray(); var gate = new Lock();
        Parallel.ForEach(items.Where(i => about.There(i, null, null)).GroupBy(i => i.Model), new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, group =>
        {
            using var p = Pack.Open($"{packs}/{about.Models[group.Key]}.pack", out _); if (p == null) return;
            var model = new Model(p); var note = model.About; var places = model.Places(); int steps = model.Steps, place = 0;
            var want = note.Parts.Select(q => Array.FindLastIndex(q.Errors, e => e <= Rough) is var k && k < 0 ? 0 : k).ToArray();        // from the finest
            var read = new Dictionary<int, Level?[]>();
            for (int i = 0; i < note.Parts.Length; i++)
            {
                var part = note.Parts[i]; int step = part.Errors.Length - 1 - want[i]; if (!read.TryGetValue(step, out var all)) read[step] = all = model.Step(step);
                var m = note.Materials[part.Material]; var l = all[i]; int first = place; place += part.Places; if (l == null || m.Kind == "water" || m.ColourMap != null && without?.Contains(m.ColourMap) == true) continue;
                var colour = new Vector3(m.Average[0], m.Average[1], m.Average[2]);
                if (l.Colour.Length > 0) { Vector3 sum = default; foreach (uint c in l.Colour) sum += new Vector3(c & 255, c >> 8 & 255, c >> 16 & 255) / 255; colour *= sum / l.Colour.Length; }
                foreach (var item in group) for (int k = first; k < place; k++) Put(l, places[k], item.At, colour, m.CutOut > 0 || m.Kind == "foliage", m.BothSides, gate);
            }
        });
        rtcCommitScene(_scene); if (rtcGetDeviceError(_device) is not 0 and var e) throw new InvalidOperationException($"Embree says {e}");
    }

    void Put(Level l, Place a, Place b, Vector3 colour, bool leaf, bool both, Lock gate)
    {
        nint g = rtcNewGeometry(_device, 0);
        var at = (Vector3*)rtcSetNewGeometryBuffer(g, 1, 0, 0x9003, 12, (nuint)l.Corners.Length); var t = (uint*)rtcSetNewGeometryBuffer(g, 0, 0, 0x5003, 12, (nuint)(l.Triangles.Length / 3));
        static Vector3 Move(Place p, Vector3 v) { var q = new Vector4(v, 1); return new(Vector4.Dot(p.X, q), Vector4.Dot(p.Y, q), Vector4.Dot(p.Z, q)); }
        for (int i = 0; i < l.Corners.Length; i++) at[i] = Move(b, Move(a, l.Corners[i].At));
        l.Triangles.CopyTo(new Span<uint>(t, l.Triangles.Length));
        // what lies near a surface is worth looking round from
        for (int i = 0; i < l.Triangles.Length; i += 3) Near(at[t[i]], at[t[i + 1]], at[t[i + 2]]);
        rtcSetGeometryMask(g, leaf ? Leaves : Solid); rtcCommitGeometry(g);
        lock (gate) { rtcAttachGeometryByID(_scene, g, (uint)_pieces.Count); _pieces.Add((colour, leaf, both)); Triangles += l.Triangles.Length / 3; }
        rtcReleaseGeometry(g);
    }

    void Near(Vector3 a, Vector3 b, Vector3 c)
    {
        // small triangles touch a few cells; large ones are walked over
        float longest = MathF.Max((b - a).Length(), MathF.Max((c - b).Length(), (a - c).Length())); int n = Math.Clamp((int)MathF.Ceiling(longest / (_s.Cell * 0.7f)), 1, 400);
        for (int i = 0; i <= n; i++) for (int j = 0; j <= n - i; j++)
        {
            var q = _s.Cells(a + (b - a) * ((float)i / n) + (c - a) * ((float)j / n)); int x = (int)MathF.Floor(q.X), y = (int)MathF.Floor(q.Y), z = (int)MathF.Floor(q.Z);
            for (int k = -1; k <= 2; k++) for (int m = -1; m <= 2; m++) for (int o = -1; o <= 2; o++) if ((uint)(x + o) < _s.X && (uint)(y + m) < _s.Y && (uint)(z + k) < _s.Z) _near[_s.At(x + o, y + m, z + k)] = true;
        }
    }

    // the next thing in the way, leaves by chance; how many of them it went through counts for nothing
    bool Meets(Ray* r, ref uint seed)
    {
        for (int i = 0; i < 6; i++)
        {
            r->Piece = Nothing; r->Mask = Solid | Leaves; rtcIntersect1(_scene, r, null); if (r->Piece == Nothing) return false;
            if (!_pieces[(int)r->Piece].Leaf || Chance(ref seed) > Through) return true;
            r->Near = r->Far + 0.01f; r->Far = 500;
        }
        return true;
    }
    float Reaches(Ray* r, Vector3 from, Vector3 way)
    {
        (r->From, r->Way, r->Near, r->Far, r->Mask) = (from, way, 0.01f, 500, Solid); rtcOccluded1(_scene, r, null); if (r->Far < 0) return 0;
        (r->Near, r->Far) = (0.01f, 500); float left = 1;
        for (int i = 0; i < 4; i++) { r->Piece = Nothing; r->Mask = Leaves; rtcIntersect1(_scene, r, null); if (r->Piece == Nothing) break; left *= Through; r->Near = r->Far + 0.05f; r->Far = 500; }
        return left;
    }
    static float Chance(ref uint s) { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s >> 8) / 16777216f; }

    /// <summary>How far the light of each lamp gets, all around it: for each a square of <see cref="LampShades.Side"/> directions, folded out as Octa in fine.glsl does it.</summary>
    public byte[] Around(Vector3[] lamps, float range)
    {
        const int Side = LampShades.Side, Looks = 3; var far = new byte[lamps.Length * Side * Side];
        Parallel.For(0, lamps.Length * Side, row =>
        {
            Ray* r = (Ray*)NativeMemory.AlignedAlloc((nuint)sizeof(Ray), 64); *r = default;
            for (int x = 0; x < Side; x++)
            {
                // the farthest of nine looks: what is seen at a slant lies partly nearer, and would stand in its own shade
                float most = 0;
                for (int k = 0; k < Looks * Looks; k++)
                {
                    float u = (x + (k % Looks + 0.5f) / Looks) / Side * 2 - 1, v = (row % Side + (k / Looks + 0.5f) / Looks) / Side * 2 - 1, up = 1 - MathF.Abs(u) - MathF.Abs(v), t = MathF.Max(-up, 0);
                    var way = Vector3.Normalize(new(u + (u >= 0 ? -t : t), v + (v >= 0 ? -t : t), up));
                    (r->From, r->Way, r->Near, r->Far, r->Mask, r->Piece) = (lamps[row / Side], way, LampShades.Own, range, Solid, Nothing); rtcIntersect1(_scene, r, null); most = MathF.Max(most, r->Piece == Nothing ? range : r->Far);
                }
                far[row * Side + x] = (byte)MathF.Ceiling(most / range * 255);
            }
            NativeMemory.AlignedFree(r);
        });
        return far;
    }

    /// <summary>What one spot knows: the light from all around, and for each colour which way it comes from.</summary>
    struct Spot { public Vector3 All, X, Y, Z; }

    /// <summary>The finished numbers for each hour.</summary>
    public Settled.Hour[] Work(SettledHour[] hours, int rays, Action<string> say)
    {
        int count = _s.Count; var wanted = new List<int>();
        for (int z = 0; z < _s.Z; z++) for (int y = 0; y < _s.Y; y++) for (int x = 0; x < _s.X; x++) { int i = _s.At(x, y, z); if (_near[i] || (x & 3) == 0 && (z & 3) == 0 && (y & 1) == 0) wanted.Add(i); }
        say($"{_pieces.Count} pieces, {Triangles / 1e6:0.0} million triangles; {wanted.Count / 1e6:0.0} of {count / 1e6:0.0} million spots looked round from");
        var now = hours.Select(_ => new Spot[count]).ToArray(); Spot[][]? before = null; var good = new byte[count];        // 0 unknown, 1 inside something, 2 good
        for (int round = 0; round < 2; round++)
        {
            int many = round == 0 ? rays / 3 : rays; var clock = Stopwatch.StartNew(); var got = hours.Select(_ => new Spot[count]).ToArray(); var fine = new byte[count];
            Parallel.ForEach(Partitioner.Create(0, wanted.Count, 2048), range =>
            {
                var sum = new Spot[hours.Length]; Ray* r = (Ray*)NativeMemory.AlignedAlloc((nuint)(2 * sizeof(Ray)), 64), shade = r + 1; *r = *shade = default;     // Embree wants them at multiples of sixteen
                for (int w = range.Item1; w < range.Item2; w++)
                {
                    int i = wanted[w]; uint seed = (uint)i * 2654435761u + 977u * (uint)(round + 1) | 1; for (int k = 0; k < 4; k++) Chance(ref seed);
                    var at = _s.Place(i % _s.X, i / _s.X % _s.Y, i / (_s.X * _s.Y)); Array.Clear(sum); int backs = 0, hits = 0; var turn = Turn(ref seed);
                    for (int k = 0; k < many; k++)
                    {
                        float up = 1 - (2 * k + 1f) / many, side = MathF.Sqrt(1 - up * up), a = k * 2.39996323f; var way = Vector3.Transform(new Vector3(side * MathF.Cos(a), up, side * MathF.Sin(a)), turn);
                        (r->From, r->Way, r->Near, r->Far) = (at, way, 0, 500);
                        if (!Meets(r, ref seed)) { for (int h = 0; h < hours.Length; h++) Add(ref sum[h], hours[h].Sky(way), way); continue; }
                        hits++; var (colour, leaf, both) = _pieces[(int)r->Piece]; var n = Vector3.Normalize(r->Face); float d = Vector3.Dot(n, way);
                        if (d > 0) { n = -n; if (!both && !leaf) { backs++; continue; } }
                        var there = at + way * r->Far + n * 0.01f;
                        for (int h = 0; h < hours.Length; h++)
                        {
                            Vector3 light = before != null ? Light(before[h], good, there + n * _s.Cell * 0.7f, n) : default; float nl = Vector3.Dot(n, hours[h].Way); if (leaf) nl = MathF.Abs(nl) * 0.7f;
                            if (nl > 0) light += hours[h].Colour * (nl * Reaches(shade, there, hours[h].Way));
                            Add(ref sum[h], colour * light, way);
                        }
                    }
                    fine[i] = backs > many / 5 ? (byte)1 : (byte)2; float part = 1f / Math.Max(many - backs, 1);
                    for (int h = 0; h < hours.Length; h++) got[h][i] = new() { All = sum[h].All * part, X = sum[h].X * part, Y = sum[h].Y * part, Z = sum[h].Z * part };
                }
                NativeMemory.AlignedFree(r);
            });
            good = fine; int inside = good.Count(g => g == 1); foreach (var h in got) Smooth(h, good); before = now = got;
            say($"round {round + 1}: {wanted.Count * (long)many / clock.Elapsed.TotalSeconds / 1e6:0.0} million rays a second, {clock.Elapsed.TotalSeconds:0} s, {inside} spots lie inside something");
        }
        foreach (var h in now) Fill(h, (byte[])good.Clone());
        return [.. hours.Select((h, i) => Packed(h, now[i]))];
    }

    static void Add(ref Spot s, Vector3 light, Vector3 way) { light = Vector3.Min(light, new(60)); s.All += light; s.X += way * light.X; s.Y += way * light.Y; s.Z += way * light.Z; }
    static Quaternion Turn(ref uint s) { float a = Chance(ref s), b = Chance(ref s) * MathF.Tau, c = Chance(ref s) * MathF.Tau; return new(MathF.Sqrt(1 - a) * MathF.Sin(b), MathF.Sqrt(1 - a) * MathF.Cos(b), MathF.Sqrt(a) * MathF.Sin(c), MathF.Sqrt(a) * MathF.Cos(c)); }

    /// <summary>What falls on a surface there, as the shader works it out (ahead.glsl).</summary>
    Vector3 Light(Spot[] all, byte[] good, Vector3 at, Vector3 n)
    {
        var q = _s.Cells(at); int x = (int)MathF.Floor(q.X), y = (int)MathF.Floor(q.Y), z = (int)MathF.Floor(q.Z); float fx = q.X - x, fy = q.Y - y, fz = q.Z - z; Vector3 sum = default; float whole = 0;
        for (int k = 0; k < 8; k++)
        {
            int a = x + (k & 1), b = y + (k >> 1 & 1), c = z + (k >> 2); if ((uint)a >= _s.X || (uint)b >= _s.Y || (uint)c >= _s.Z) continue; int i = _s.At(a, b, c); if (good[i] != 2) continue;
            float w = ((k & 1) == 0 ? 1 - fx : fx) * ((k >> 1 & 1) == 0 ? 1 - fy : fy) * (k >> 2 == 0 ? 1 - fz : fz) + 1e-4f; ref var s = ref all[i];
            sum += w * new Vector3(Falls(s.All.X, s.X, n), Falls(s.All.Y, s.Y, n), Falls(s.All.Z, s.Z, n)); whole += w;
        }
        return whole > 0 ? sum / whole : default;
    }
    // never below nothing, and close to the truth for light from one side (Geomerics)
    static float Falls(float all, Vector3 way, Vector3 n)
    {
        float l = way.Length(); if (all <= 1e-6f) return 0; float r = MathF.Min(l / all, 0.99f), q = 0.5f * (1 + (l > 1e-6f ? Vector3.Dot(way / l, n) : 0)), p = 1 + 2 * r, a = (1 - r) / (1 + r);
        return all * (a + (1 - a) * (p + 1) * MathF.Pow(MathF.Max(q, 0), p));
    }

    // a spot shares what it knows with good ones beside it that know about the same
    void Smooth(Spot[] all, byte[] good)
    {
        var from = (Spot[])all.Clone(); ReadOnlyMemory<(int, int, int)> beside = new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
        Parallel.For(1, _s.Z - 1, z =>
        {
            for (int y = 1; y < _s.Y - 1; y++) for (int x = 1; x < _s.X - 1; x++)
            {
                int i = _s.At(x, y, z); if (good[i] != 2) continue; var s = from[i]; float whole = 1, mine = s.All.X + s.All.Y + s.All.Z;
                foreach (var (a, b, c) in beside.Span)
                {
                    int k = _s.At(x + a, y + b, z + c); if (good[k] != 2) continue; ref var o = ref from[k]; float theirs = o.All.X + o.All.Y + o.All.Z, w = 0.5f * MathF.Exp(-MathF.Abs(mine - theirs) / (0.12f * (mine + theirs) + 1e-6f));
                    s.All += o.All * w; s.X += o.X * w; s.Y += o.Y * w; s.Z += o.Z * w; whole += w;
                }
                s.All /= whole; s.X /= whole; s.Y /= whole; s.Z /= whole; all[i] = s;
            }
        });
    }

    // spots inside walls and in the open air take after the good ones nearest to them, a ring at a time
    void Fill(Spot[] all, byte[] good)
    {
        for (int ring = 0; ring < 6; ring++)
        {
            var was = (byte[])good.Clone();
            Parallel.For(0, _s.Z, z =>
            {
                for (int y = 0; y < _s.Y; y++) for (int x = 0; x < _s.X; x++)
                {
                    int i = _s.At(x, y, z); if (was[i] == 2) continue; Spot s = default; float whole = 0;
                    for (int c = -1; c <= 1; c++) for (int b = -1; b <= 1; b++) for (int a = -1; a <= 1; a++)
                    {
                        if ((uint)(x + a) >= _s.X || (uint)(y + b) >= _s.Y || (uint)(z + c) >= _s.Z) continue; int k = _s.At(x + a, y + b, z + c); if (was[k] != 2) continue;
                        float w = 1f / (a * a + b * b + c * c); s.All += all[k].All * w; s.X += all[k].X * w; s.Y += all[k].Y * w; s.Z += all[k].Z * w; whole += w;
                    }
                    if (whole > 0) { s.All /= whole; s.X /= whole; s.Y /= whole; s.Z /= whole; all[i] = s; good[i] = 2; }
                }
            });
        }
    }

    Settled.Hour Packed(SettledHour h, Spot[] all)
    {
        var light = new uint[all.Length]; var way = new uint[3][]; for (int c = 0; c < 3; c++) way[c] = new uint[all.Length];
        Parallel.For(0, all.Length, i =>
        {
            ref var s = ref all[i]; light[i] = Settled.Small(s.All);
            way[0][i] = Three(s.X, s.All.X); way[1][i] = Three(s.Y, s.All.Y); way[2][i] = Three(s.Z, s.All.Z);
        });
        return new(h.Name, h.Way, h.Colour, light, way);
        static uint Three(Vector3 v, float all) { if (all > 1e-6f) v /= all; else v = default; static uint B(float f) => (byte)(sbyte)MathF.Round(Math.Clamp(f, -1, 1) * 127); return B(v.X) | B(v.Y) << 8 | B(v.Z) << 16; }
    }

    public void Dispose() { rtcReleaseScene(_scene); rtcReleaseDevice(_device); }
}
