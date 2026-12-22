using System.IO.Compression;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Sapien.World;

/// <summary>A named spot somebody can stand on. Quests, the map and services use the name, never the position.</summary>
/// <param name="When">"Library:2" for a spot that is only there in the Library's second arrangement; empty for always.</param>
/// <param name="Data">What the rules need to know about it, as the level's maker wrote it.</param>
public sealed record Place(string Name, string Kind, string Service, string Say, string Building, Vector3 At, float Yaw, float Radius, string When = "", JsonElement? Data = null);
public sealed record Person(string Name, string Role, string Place, Vector3 At, float Yaw);
public sealed record Spawn(string Name, string Use, Vector3 At, float Yaw);
/// <summary>A stop of a travel network; <paramref name="Kind"/> is "flight" or "boat".</summary>
public sealed record Stop(string Kind, string Place);
/// <summary>Two spots joined by something that carries you, both ways.</summary>
public sealed record Lift(string Name, string Kind, Vector3 A, Vector3 B, float Seconds);
public sealed record Rope(string Name, Vector3 A, Vector3 B);
/// <summary>A line to slide along: a handrail, a wall's crest, a gutter. The points are at the height of the feet, half a metre apart or more; it ends open at both ends.</summary>
public sealed record Rail(string Name, string Kind, Vector3[] Points);
/// <summary>An archway through a building that has to stay open.</summary>
public sealed record Passage(string Building, Vector3 A, Vector3 B, float Width, float Height);
public sealed record Prop(string Kind, Vector3 At, float Yaw, float Scale);
/// <summary>A building's frame: the middle at floor height, and the way its front looks. Its picture carries the same name and frame.</summary>
/// <param name="When">"Library:2": only there while the Library stands in its second arrangement (numbers from 1). Empty: always.</param>
public sealed record Building(string Name, string Kind, string Type, string Ward, bool Enter, Vector3 At, float Yaw, Vector3 Size, string When = "");
public sealed record Route(string Name, string Kind, Vector3[] Points);

/// <summary>Where a district lies in the file, and the box around everything solid in it (walls may lean over its edge).</summary>
public sealed record DistrictInfo(long Offset, int Packed, int Length, Vector3 Low, Vector3 High);

/// <summary>What a level always keeps in memory: everything with a name, and where the districts are.</summary>
public sealed class LevelHead
{
    public string Name { get; set; } = "";
    /// <summary>South-west corner of the ground, side of a ground cell, side of a district.</summary>
    public float X { get; set; }
    public float Z { get; set; }
    public float Cell { get; set; }
    /// <summary>Ground cells along a district's side.</summary>
    public int DistrictCells { get; set; }
    public int DistrictsX { get; set; }
    public int DistrictsZ { get; set; }
    public float? Water { get; set; }
    public DistrictInfo[] Districts { get; set; } = [];
    public Building[] Buildings { get; set; } = [];
    public Prop[] Props { get; set; } = [];
    public Place[] Places { get; set; } = [];
    public Person[] People { get; set; } = [];
    public Spawn[] Spawns { get; set; } = [];
    public Stop[] Stops { get; set; } = [];
    public Lift[] Lifts { get; set; } = [];
    public Rope[] Ropes { get; set; } = [];
    /// <summary>Their order is part of the level: somebody's state names the rail they ride by its number.</summary>
    public Rail[] Rails { get; set; } = [];
    public Passage[] Passages { get; set; } = [];
    public Route[] Routes { get; set; } = [];
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct Piece
{
    public const byte Solid = 1, Drawn = 2;
    /// <summary>Counted in <see cref="LevelHead.Buildings"/>.</summary>
    public int Building;
    public ushort Vertices, Triangles;
    public byte Flags;
    public Surface Surface;
    readonly ushort _spare;
}

/// <summary>One district unpacked. Its arrays are reused by the next <see cref="Level.Read"/> into the same object, so they may be longer than the counts.</summary>
public sealed class District
{
    /// <summary>Ground points along x and z; none where a level has no ground.</summary>
    public int Columns, Rows;
    public float[] Heights = [];
    public Surface[] Surfaces = [];
    public int Pieces, Vertices, Triangles;
    public Piece[] Piece = [];
    public Vector3[] Vertex = [];
    /// <summary>Three per triangle, counted from its piece's first vertex, clockwise from outside.</summary>
    public ushort[] Corner = [];
    internal byte[] Packed = [], Raw = [];

    internal static void Fit<T>(ref T[] a, int n) { if (a.Length < n) a = new T[n + n / 4]; }
}

/// <summary>
/// A level file: "SAPL", version, length of the head packed and unpacked, the head (JSON), then the districts, each packed by itself.
/// Reading is safe from many threads as long as each brings its own <see cref="District"/>.
/// </summary>
public sealed class Level : IDisposable
{
    public const int Version = 1;
    static readonly JsonSerializerOptions s_json = new() { IncludeFields = true };
    readonly SafeFileHandle _file;
    readonly long _start;
    readonly Dictionary<string, Place> _places = [];

    public LevelHead Head { get; }
    /// <summary>The file it is read from; what belongs to it lies beside it.</summary>
    public string Path { get; }
    Rivers? _rivers;
    /// <summary>Where its water is; null without any. Worked out when first asked for.</summary>
    public Rivers? Rivers => _rivers ??= Rivers.Of(this);
    public float DistrictSize => Head.Cell * Head.DistrictCells;
    /// <summary>The place with this name, or null.</summary>
    public Place? Place(string name) => _places.GetValueOrDefault(name);

    public Level(string path)
    {
        Path = path;
        _file = File.OpenHandle(path, options: FileOptions.RandomAccess);
        try
        {
            Span<int> top = stackalloc int[4];
            Get(MemoryMarshal.AsBytes(top), 0);
            if (top[0] != Magic) throw new InvalidDataException($"{path} is not a level");
            if (top[1] != Version) throw new InvalidDataException($"{path} is level version {top[1]}, this program reads {Version}: pack it again");
            byte[] packed = new byte[top[2]], raw = new byte[top[3]];
            Get(packed, 16);
            Unpack(packed, packed.Length, raw);
            Head = JsonSerializer.Deserialize<LevelHead>(raw, s_json) ?? throw new InvalidDataException($"{path} has no head");
            if (Head.Districts.Length != Head.DistrictsX * Head.DistrictsZ) throw new InvalidDataException($"{path} misses districts");
            _start = 16 + packed.Length;
        }
        catch { _file.Dispose(); throw; }
        foreach (var p in Head.Places) _places[p.Name] = p;
    }

    /// <summary>What is there when every room stands in arrangement <paramref name="number"/> (from 1); a room with fewer stands in its last. For <see cref="LevelSolids"/>.</summary>
    public HashSet<string> Arranged(int number)
    {
        var most = new Dictionary<string, int>();
        foreach (string when in Head.Buildings.Select(b => b.When).Concat(Head.Places.Select(p => p.When)))
        {
            int cut = when.LastIndexOf(':');
            if (cut > 0 && int.TryParse(when.AsSpan(cut + 1), out int n)) most[when[..cut]] = Math.Max(most.GetValueOrDefault(when[..cut]), n);
        }
        return [.. most.Select(m => $"{m.Key}:{Math.Clamp(number, 1, m.Value)}")];
    }

    const int Magic = 'S' | 'A' << 8 | 'P' << 16 | 'L' << 24;

    void Get(Span<byte> into, long at)
    {
        while (into.Length > 0)
        {
            int n = RandomAccess.Read(_file, into, at);
            if (n == 0) throw new EndOfStreamException("the level is cut short");
            into = into[n..]; at += n;
        }
    }

    static void Unpack(byte[] packed, int length, Span<byte> into)
    {
        using var s = new DeflateStream(new MemoryStream(packed, 0, length), CompressionMode.Decompress);
        s.ReadExactly(into);
        if (s.ReadByte() >= 0) throw new InvalidDataException("the level holds more than it says");
    }

    /// <summary>South-west corner of a district.</summary>
    public Vector3 Corner(int district) => new(Head.X + district % Head.DistrictsX * DistrictSize, 0, Head.Z + district / Head.DistrictsX * DistrictSize);

    public void Read(int district, District d)
    {
        var info = Head.Districts[district];
        District.Fit(ref d.Packed, info.Packed); District.Fit(ref d.Raw, info.Length);
        Get(d.Packed.AsSpan(0, info.Packed), _start + info.Offset);
        var raw = d.Raw.AsSpan(0, info.Length);
        Unpack(d.Packed, info.Packed, raw);

        var counts = Take<int>(ref raw, 5);
        (d.Columns, d.Rows, d.Pieces, d.Vertices, d.Triangles) = (counts[0], counts[1], counts[2], counts[3], counts[4]);
        int points = d.Columns * d.Rows;
        District.Fit(ref d.Heights, points); District.Fit(ref d.Surfaces, points);
        District.Fit(ref d.Piece, d.Pieces); District.Fit(ref d.Vertex, d.Vertices); District.Fit(ref d.Corner, d.Triangles * 3);
        Take<float>(ref raw, points).CopyTo(d.Heights);
        Take<Piece>(ref raw, d.Pieces).CopyTo(d.Piece);
        Take<Vector3>(ref raw, d.Vertices).CopyTo(d.Vertex);
        Take<ushort>(ref raw, d.Triangles * 3).CopyTo(d.Corner);
        Take<Surface>(ref raw, points).CopyTo(d.Surfaces);
        if (raw.Length != 0) throw new InvalidDataException($"district {district} does not end where it should");
    }

    static Span<T> Take<T>(ref Span<byte> from, int n) where T : struct
    {
        int bytes = n * Unsafe.SizeOf<T>();
        var r = MemoryMarshal.Cast<byte, T>(from[..bytes]);
        from = from[bytes..];
        return r;
    }

    public void Dispose() => _file.Dispose();

    /// <summary>Writes a level; <paramref name="district"/> gives each district in turn. Fills in <see cref="LevelHead.Districts"/>.</summary>
    public static void Write(string path, LevelHead head, Func<int, District> district)
    {
        var body = new MemoryStream();
        head.Districts = new DistrictInfo[head.DistrictsX * head.DistrictsZ];
        for (int i = 0; i < head.Districts.Length; i++)
        {
            var d = district(i);
            var raw = new MemoryStream();
            int points = d.Columns * d.Rows;
            raw.Write(MemoryMarshal.AsBytes<int>([d.Columns, d.Rows, d.Pieces, d.Vertices, d.Triangles]));
            raw.Write(MemoryMarshal.AsBytes(d.Heights.AsSpan(0, points)));
            raw.Write(MemoryMarshal.AsBytes(d.Piece.AsSpan(0, d.Pieces)));
            raw.Write(MemoryMarshal.AsBytes(d.Vertex.AsSpan(0, d.Vertices)));
            raw.Write(MemoryMarshal.AsBytes(d.Corner.AsSpan(0, d.Triangles * 3)));
            raw.Write(MemoryMarshal.AsBytes(d.Surfaces.AsSpan(0, points)));
            float side = head.Cell, x = head.X + i % head.DistrictsX * side * head.DistrictCells, z = head.Z + i / head.DistrictsX * side * head.DistrictCells;
            Vector3 low = new(float.MaxValue), high = new(float.MinValue);
            if (points > 0) (low, high) = (new(x, float.MaxValue, z), new(x + (d.Columns - 1) * side, float.MinValue, z + (d.Rows - 1) * side));
            foreach (float h in d.Heights.AsSpan(0, points)) { low.Y = MathF.Min(low.Y, h); high.Y = MathF.Max(high.Y, h); }
            int at = 0;
            foreach (var p in d.Piece.AsSpan(0, d.Pieces))
            {
                if ((p.Flags & Piece.Solid) != 0) foreach (var v in d.Vertex.AsSpan(at, p.Vertices)) { low = Vector3.Min(low, v); high = Vector3.Max(high, v); }
                at += p.Vertices;
            }
            if (low.X > high.X) low = high = new(x, 0, z); // nothing solid
            byte[] packed = Pack(raw.ToArray());
            head.Districts[i] = new(body.Length, packed.Length, (int)raw.Length, low, high);
            body.Write(packed);
        }
        byte[] text = JsonSerializer.SerializeToUtf8Bytes(head, s_json), top = Pack(text);
        using var f = File.Create(path);
        f.Write(MemoryMarshal.AsBytes<int>([Magic, Version, top.Length, text.Length]));
        f.Write(top);
        body.WriteTo(f);
    }

    static byte[] Pack(byte[] raw)
    {
        var m = new MemoryStream();
        using (var s = new DeflateStream(m, CompressionLevel.SmallestSize, true)) s.Write(raw);
        return m.ToArray();
    }
}
