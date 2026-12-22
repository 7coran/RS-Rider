using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using ZstdSharp;

namespace Sapien.Core;

/// <summary>
/// A packed file: named sections, each compressed by itself, with their table at the front, so that a reader takes only what it needs.
/// Reading is safe from several threads at once.
/// </summary>
public sealed class Pack : IDisposable
{
    const uint Magic = 0x4b415053;      // SPAK
    /// <summary>Goes up when packs of an older program can't be read any more; the bake then makes them again.</summary>
    public const int Version = 1;

    public readonly record struct Section(long At, int Stored, int Length);

    public readonly string File;
    public readonly IReadOnlyDictionary<string, Section> Sections;
    readonly Microsoft.Win32.SafeHandles.SafeFileHandle _file;
    [ThreadStatic] static Decompressor? _unpack;

    Pack(string file, Microsoft.Win32.SafeHandles.SafeFileHandle handle, Dictionary<string, Section> sections) => (File, _file, Sections) = (file, handle, sections);

    /// <summary>Null, with the reason in <paramref name="why"/>, when the file is missing, broken or of another version.</summary>
    public static Pack? Open(string file, out string? why)
    {
        why = null;
        Microsoft.Win32.SafeHandles.SafeFileHandle? handle = null;
        try
        {
            handle = System.IO.File.OpenHandle(file, options: FileOptions.RandomAccess);
            long length = RandomAccess.GetLength(handle);
            Span<byte> head = stackalloc byte[16];
            if (RandomAccess.Read(handle, head, 0) < 16 || BinaryPrimitives.ReadUInt32LittleEndian(head) != Magic) why = "not a packed file";
            else if (BinaryPrimitives.ReadInt32LittleEndian(head[4..]) != Version) why = $"version {BinaryPrimitives.ReadInt32LittleEndian(head[4..])}, this program reads {Version}";
            else
            {
                int size = BinaryPrimitives.ReadInt32LittleEndian(head[8..]), count = BinaryPrimitives.ReadInt32LittleEndian(head[12..]);
                if (size < 0 || count < 0 || 16L + size > length) { why = "cut short"; handle.Dispose(); return null; }
                var table = new byte[size];
                RandomAccess.Read(handle, table, 16);
                using var r = new BinaryReader(new MemoryStream(table), Encoding.UTF8);
                var sections = new Dictionary<string, Section>(count);
                for (int i = 0; i < count; i++)
                {
                    string name = r.ReadString();
                    var s = new Section(r.ReadInt64() + 16 + size, r.ReadInt32(), r.ReadInt32());
                    if (s.Stored < 0 || s.Length < 0 || s.At + s.Stored > length) { why = "cut short"; handle.Dispose(); return null; }
                    sections[name] = s;
                }
                return new(file, handle, sections);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { why = e.Message; }
        handle?.Dispose();
        return null;
    }

    public bool Has(string section) => Sections.ContainsKey(section);

    /// <summary>Unpacks a section to where the caller wants it, which may be memory the card reads. Section.Length bytes.</summary>
    public void Read(string section, Span<byte> to)
    {
        var s = Sections[section];
        if (to.Length < s.Length) throw new ArgumentException($"{section} needs {s.Length} bytes");
        if (s.Length == 0) return;
        byte[] packed = System.Buffers.ArrayPool<byte>.Shared.Rent(s.Stored);
        try
        {
            int got = 0;
            while (got < s.Stored) { int n = RandomAccess.Read(_file, packed.AsSpan(got, s.Stored - got), s.At + got); if (n == 0) throw new InvalidDataException($"{File}: {section} is cut short"); got += n; }
            if (s.Stored == s.Length) packed.AsSpan(0, s.Length).CopyTo(to);
            else if ((_unpack ??= new()).Unwrap(packed.AsSpan(0, s.Stored), to) != s.Length) throw new InvalidDataException($"{File}: {section} is damaged");
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(packed); }
    }

    public byte[] Read(string section)
    {
        var to = new byte[Sections[section].Length];
        Read(section, to);
        return to;
    }

    public void Dispose() => _file.Dispose();

    /// <summary>Writes the whole file beside its place first, so that a program that stops half way leaves the old one.</summary>
    public static void Write(string file, IReadOnlyList<(string name, byte[] data)> sections, int level = 9)
    {
        var packed = sections.AsParallel().AsOrdered().Select(s =>
        {
            using var c = new Compressor(level);
            byte[] small = c.Wrap(s.data).ToArray();
            return small.Length < s.data.Length * 0.97 ? small : s.data;      // hardly smaller: faster to read as it is
        }).ToArray();
        using var table = new MemoryStream();
        using (var w = new BinaryWriter(table, Encoding.UTF8, true))
        {
            long at = 0;
            for (int i = 0; i < packed.Length; i++) { w.Write(sections[i].name); w.Write(at); w.Write(packed[i].Length); w.Write(sections[i].data.Length); at += packed[i].Length; }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string half = file + ".half";
        using (var w = new BinaryWriter(System.IO.File.Create(half)))
        {
            w.Write(Magic); w.Write(Version); w.Write((int)table.Length); w.Write(packed.Length);
            w.Write(table.ToArray());
            foreach (byte[] p in packed) w.Write(p);
        }
        System.IO.File.Move(half, file, true);
    }
}

/// <summary>Whole arrays in and out of bytes.</summary>
public static class Arrays
{
    public static void Put<T>(this BinaryWriter w, ReadOnlySpan<T> data) where T : unmanaged { w.Write(data.Length); w.Write(MemoryMarshal.AsBytes(data)); }
    public static void Put<T>(this BinaryWriter w, T[]? data) where T : unmanaged => w.Put<T>(data.AsSpan());

    public static T[] Take<T>(this BinaryReader r) where T : unmanaged
    {
        int count = r.ReadInt32();
        long left = r.BaseStream.Length - r.BaseStream.Position;
        if (count < 0 || (long)count * Marshal.SizeOf<T>() > left) throw new InvalidDataException("A list that is longer than its file");
        var data = new T[count];
        r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(data.AsSpan()));
        return data;
    }
}
