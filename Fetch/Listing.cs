using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Rider.Fetch;

/// <summary>A file of the game: where it lies, what it holds, and in which unit it travels.</summary>
public readonly record struct Entry(string Path, long Size, string Sum, int Unit, int Index);
/// <summary>What is downloaded and unpacked in one go. It stands alone, so whoever has some of the files needs only the units of the others.</summary>
/// <param name="Blocks">How long each of its blocks is; <see cref="Squeeze"/> makes several of settled light.</param><param name="Sizes">How long each file in it is, those included that no list names any more.</param>
public sealed record Unit(Way Way, string Sum, int Parcel, long At, int[] Blocks, long[] Sizes) { public long Length => Blocks.Sum(b => (long)b); }
public enum Way : byte { Brotli, Squeezed, Plain }
/// <summary>A file on the server that many units lie in, one after the other. <paramref name="Where"/> is VERSION/NAME: parcels of older versions stay where they are and are used on.</summary>
public sealed record Parcel(string Where, long Size);

/// <summary>Everything one version is made of. The same file tells a computer what there is to fetch and, once installed, what it has.</summary>
public sealed record Listing(string Version, long Build, string News, Parcel[] Parcels, Unit[] Units, Entry[] Files)
{
    /// <summary>The list as it lies on the server, and in the game's folder.</summary>
    public const string Name = "RS-Rider.list";
    static ReadOnlySpan<byte> Magic => "RSRIDER1"u8;

    public byte[] Write()
    {
        using var body = new MemoryStream();
        using (var w = new BinaryWriter(body, Encoding.UTF8, true))
        {
            w.Write(Version); w.Write(Build); w.Write(News);
            w.Write(Parcels.Length); foreach (var p in Parcels) { w.Write(p.Where); w.Write(p.Size); }
            w.Write(Units.Length); foreach (var u in Units) { w.Write((byte)u.Way); w.Write(Convert.FromHexString(u.Sum)); w.Write(u.Parcel); w.Write(u.At); w.Write(u.Blocks.Length); foreach (int b in u.Blocks) w.Write(b); w.Write(u.Sizes.Length); foreach (long s in u.Sizes) w.Write(s); }
            w.Write(Files.Length); foreach (var f in Files) { w.Write(f.Path); w.Write(f.Size); w.Write(Convert.FromHexString(f.Sum)); w.Write(f.Unit); w.Write(f.Index); }
        }
        byte[] all = body.ToArray(); using var to = new MemoryStream(); to.Write(Magic); to.Write(SHA256.HashData(all)); using (var small = new BrotliStream(to, CompressionLevel.SmallestSize, true)) small.Write(all); return to.ToArray();
    }

    /// <exception cref="InvalidDataException">Not such a list, damaged, or one that would write outside of the game's folder.</exception>
    public static Listing Read(byte[] file)
    {
        if (file.Length < 40 || !file.AsSpan(0, 8).SequenceEqual(Magic)) throw new InvalidDataException("That is no list of RS Rider");
        try
        {
            using var body = new MemoryStream(); using (var from = new BrotliStream(new MemoryStream(file, 40, file.Length - 40), CompressionMode.Decompress)) from.CopyTo(body);
            if (!SHA256.HashData(body.GetBuffer().AsSpan(0, (int)body.Length)).AsSpan().SequenceEqual(file.AsSpan(8, 32))) throw new InvalidDataException("The list is damaged");
            body.Position = 0; using var r = new BinaryReader(body, Encoding.UTF8); string Sum() => Convert.ToHexString(r.ReadBytes(32));
            string version = r.ReadString(); long build = r.ReadInt64(); string news = r.ReadString(); var parcels = new Parcel[r.ReadInt32()]; for (int i = 0; i < parcels.Length; i++) parcels[i] = new(r.ReadString(), r.ReadInt64());
            var units = new Unit[r.ReadInt32()];
            for (int i = 0; i < units.Length; i++) { var way = (Way)r.ReadByte(); string sum = Sum(); int parcel = r.ReadInt32(); long at = r.ReadInt64(); var blocks = new int[r.ReadInt32()]; for (int k = 0; k < blocks.Length; k++) blocks[k] = r.ReadInt32(); var sizes = new long[r.ReadInt32()]; for (int k = 0; k < sizes.Length; k++) sizes[k] = r.ReadInt64(); units[i] = new(way, sum, parcel, at, blocks, sizes); }
            var files = new Entry[r.ReadInt32()]; for (int i = 0; i < files.Length; i++) files[i] = new(r.ReadString(), r.ReadInt64(), Sum(), r.ReadInt32(), r.ReadInt32());
            if (files.FirstOrDefault(f => !Tame(f.Path)).Path is { } wild) throw new InvalidDataException("Not a place in the game's folder: " + wild);
            if (files.Any(f => (uint)f.Unit >= units.Length || (uint)f.Index >= units[f.Unit].Sizes.Length || units[f.Unit].Sizes[f.Index] != f.Size) || units.Any(u => (uint)u.Parcel >= parcels.Length)) throw new InvalidDataException("The list doesn't hold together");
            return new(version, build, news, parcels, units, files);
        }
        catch (Exception e) when (e is EndOfStreamException or OverflowException or FormatException or InvalidOperationException) { throw new InvalidDataException("The list is damaged", e); }
    }
    /// <summary>A plain path below the folder, with forward strokes.</summary>
    static bool Tame(string path) => path.Length > 0 && path.IndexOfAny(['\\', ':', '\0', '<', '>', '"', '|', '?', '*']) < 0 && path.Split('/').All(p => p is not ("" or "." or "..") && !p.EndsWith('.') && !p.EndsWith(' '));
}
