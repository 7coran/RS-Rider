using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Core;

namespace Sapien.Engine;

/// <summary>
/// The bounced light of a level that was worked out ahead (<see cref="SettledBake"/>): a box of spots over the ground, half a metre apart and closer together near the ground
/// than high up, each knowing how much light comes from all around and from where. The finer light reads it (shaders/ahead.glsl) in place of its probes and its rays.
/// </summary>
sealed class Settled
{
    /// <summary>The box: where its first spot lies, how many there are, and how high the ground is under each column.</summary>
    public sealed record Shape(float X0, float Z0, float Cell, int X, int Y, int Z, float Under, float High, float[] Ground)
    {
        public int Count => X * Y * Z;
        public int At(int x, int y, int z) => (z * Y + y) * X + x;
        // spots lie closer near the ground: with t from 0 to 1 they are High * (Low t + (1 - Low) t²) over the lowest
        public const float Low = 0.35f;
        public float Floor(float x, float z)
        {
            x = Math.Clamp(x, 0, X - 1.001f); z = Math.Clamp(z, 0, Z - 1.001f); int i = (int)x, k = (int)z; x -= i; z -= k; float G(int a, int b) => Ground[Math.Min(b, Z - 1) * X + Math.Min(a, X - 1)];
            return (G(i, k) * (1 - x) + G(i + 1, k) * x) * (1 - z) + (G(i, k + 1) * (1 - x) + G(i + 1, k + 1) * x) * z;
        }
        /// <summary>In spots, from the first.</summary>
        public Vector3 Cells(Vector3 at)
        {
            float x = (at.X - X0) / Cell, z = (at.Z - Z0) / Cell, h = MathF.Max(at.Y - Floor(x, z) + Under, 0) / High, t = (MathF.Sqrt(Low * Low + 4 * (1 - Low) * h) - Low) / (2 * (1 - Low));
            return new(x, t * (Y - 1), z);
        }
        public Vector3 Place(int x, int y, int z) { float t = (float)y / (Y - 1); return new(X0 + x * Cell, Ground[z * X + x] - Under + High * (Low * t + (1 - Low) * t * t), Z0 + z * Cell); }
    }

    /// <summary>Light: from all around, for each spot packed into 32 bits (B10G11R11); Ways: for red, green and blue the side it comes from, three signed bytes.</summary>
    public sealed record Hour(string Name, Vector3 Way, Vector3 Colour, uint[] Light, uint[][] Ways);
    sealed record About(int Version, float X0, float Z0, float Cell, int X, int Y, int Z, float Under, float High, string[] Hours, float[][] Suns);
    const int Now = 1;

    public required Shape Box; readonly Dictionary<string, Hour> _hours = []; string _file = "";
    public IReadOnlyCollection<string> Names { get; private set; } = [];

    public static void Write(string file, Shape s, Hour[] hours)
    {
        var parts = new List<(string, byte[])> { ("about", Notes.Bytes(new About(Now, s.X0, s.Z0, s.Cell, s.X, s.Y, s.Z, s.Under, s.High, [.. hours.Select(h => h.Name)], [.. hours.Select(h => new[] { h.Way.X, h.Way.Y, h.Way.Z, h.Colour.X, h.Colour.Y, h.Colour.Z })]))), ("ground", Bytes(s.Ground)) };
        foreach (var h in hours) { parts.Add((h.Name, Bytes(h.Light))); for (int c = 0; c < 3; c++) parts.Add(($"{h.Name}.{c}", Bytes(h.Ways[c]))); }
        Pack.Write(file, parts); static byte[] Bytes<T>(T[] a) where T : unmanaged => MemoryMarshal.AsBytes(a.AsSpan()).ToArray();
    }

    /// <summary>Null when there is none, or one of another version.</summary>
    public static Settled? Open(string file)
    {
        if (!File.Exists(file)) return null; using var p = Pack.Open(file, out string? why); if (p == null) { Log.Warn($"{file}: {why}"); return null; }
        var a = p.Note<About>(); if (a.Version != Now) { Log.Warn($"{file} is of another version: work the light out again"); return null; }
        return new() { Box = new(a.X0, a.Z0, a.Cell, a.X, a.Y, a.Z, a.Under, a.High, MemoryMarshal.Cast<byte, float>(p.Read("ground")).ToArray()), Names = a.Hours, _file = file };
    }

    /// <summary>One hour's numbers, read when it is asked for.</summary>
    public Hour Read(string name)
    {
        using var p = Pack.Open(_file, out string? why) ?? throw new InvalidDataException($"{_file}: {why}"); var a = p.Note<About>(); var s = a.Suns[Array.IndexOf(a.Hours, name)]; uint[] Get(string part) => MemoryMarshal.Cast<byte, uint>(p.Read(part)).ToArray();
        return new(name, new(s[0], s[1], s[2]), new(s[3], s[4], s[5]), Get(name), [Get(name + ".0"), Get(name + ".1"), Get(name + ".2")]);
    }

    /// <summary>The same for the card, part by part: the light, then red, green and blue.</summary>
    public unsafe void Read(string name, Taken to)
    {
        using var p = Pack.Open(_file, out string? why) ?? throw new InvalidDataException($"{_file}: {why}"); int size = Box.Count * 4; void* room = NativeMemory.Alloc((nuint)size);
        try { for (int i = 0; i < 4; i++) { var all = new Span<byte>(room, size); p.Read(i == 0 ? name : $"{name}.{i - 1}", all); to(i, all); } } finally { NativeMemory.Free(room); }
    }
    public delegate void Taken(int part, ReadOnlySpan<byte> texels);

    /// <summary>B10G11R11, as the card unpacks it.</summary>
    public static uint Small(Vector3 c)
    {
        static uint F(float v, int bits) { if (!(v > 6.2e-5f)) return 0; int e = (int)MathF.Floor(MathF.Log2(v)), m = (int)MathF.Round((v / MathF.Pow(2, e) - 1) * (1 << bits)); if (m == 1 << bits) (m, e) = (0, e + 1); return e > 15 ? (uint)(30 << bits | (1 << bits) - 1) : (uint)(e + 15 << bits | m); }
        return F(c.X, 6) | F(c.Y, 6) << 11 | F(c.Z, 5) << 22;
    }
}
