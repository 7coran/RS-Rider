using System.IO.Compression;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Rider.Rules;

namespace Rider.Game;

/// <summary>What a camera has to know about one moment: metres of the level, the time in seconds of the take.</summary>
/// <param name="Foe">The feet of whoever is fought, and how tall they are.</param>
record struct Fact(double At, Vector3 Rider, Vector3 Ahead, float Speed, Hour Hour, Vector3? Foe, float FoeTall);

/// <summary>
/// A piece of a ride as it stood on the stage: who and what was where, thirty times a second. It holds places and poses, never a picture, so it can be looked at from anywhere later, and nothing of the
/// camera that watches a jogger is in it. <see cref="Taker"/> notes it down and puts it back.
/// </summary>
sealed class Take
{
    // one note: a head, then so many bodies (each with its bones), things and loose shapes, each kind in the order of its places
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Head { public double At; public Vector3 Rider, Ahead, Foe; public float Speed, Tall; public byte Hour, Fights; public ushort Bodies, Things, Loose; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Body { public byte Place, Bones; public ushort Model; public float Size, Yaw, Speed; public uint Paint; public int Doing; public Vector3 At; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Thing { public ushort Place, Made; public byte Tier; public uint All; public Vector3 At; public Turned Turned; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Loose { public ushort Place; public uint Material; public Vector4 X, Y, Z, Sphere; }
    [InlineArray(9)] public struct Turned { short _0; }
    /// <summary>Turns and joints are kept in steps of an eighth of a millimetre, up to four metres.</summary>
    public const float Steps = 8192; public static short Short(float v) => (short)Math.Clamp(MathF.Round(v * Steps), -32767, 32767);

    /// <summary>"race", "fight" or "moment", and a few words for the album.</summary>
    public string Kind = "moment", Title = "", World = ""; public DateTime When = DateTime.Now;
    /// <summary>What the numbers in the notes stand for, by names that hold from one start of the game to the next; and how many materials there were, for those that have no name.</summary>
    public string[] Models = [], Mades = []; public int Materials;
    public byte[] Notes = []; public int[] From = [0]; public Fact[] Facts = [];
    public int Count => From.Length - 1; public ReadOnlySpan<byte> this[int note] => Notes.AsSpan(From[note]..From[note + 1]);
    /// <summary>Seconds from its first note to its last.</summary>
    public double Length => Facts.Length == 0 ? 0 : Facts[^1].At;

    /// <summary>The note before a second and the one after it, and how far between them that second is.</summary>
    public (int Before, int After, float Part) Around(double t)
    {
        int lo = 0, hi = Facts.Length - 1; if (hi <= 0 || t <= 0) return (0, 0, 0); if (t >= Facts[hi].At) return (hi, hi, 0);
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (Facts[mid].At <= t) lo = mid; else hi = mid; }
        return (lo, hi, (float)((t - Facts[lo].At) / Math.Max(Facts[hi].At - Facts[lo].At, 1e-6)));
    }
    /// <summary>Farther than this between two notes and somebody was put elsewhere: nobody glides there.</summary>
    public const float Jump = 4;
    public Fact At(double t)
    {
        if (Facts.Length == 0) return default; var (i, j, k) = Around(t); var (a, b) = (Facts[i], Facts[j]); if (Vector3.Distance(a.Rider, b.Rider) > Jump) return a;
        var ahead = Vector3.Lerp(a.Ahead, b.Ahead, k); return a with { At = t, Rider = Vector3.Lerp(a.Rider, b.Rider, k), Ahead = ahead.LengthSquared() > 0.01f ? Vector3.Normalize(ahead) : a.Ahead, Speed = a.Speed + (b.Speed - a.Speed) * k, Foe = a.Foe is { } f && b.Foe is { } g && Vector3.Distance(f, g) < Jump ? Vector3.Lerp(f, g, k) : a.Foe };
    }

    /// <summary>One value after the other out of a note. Whoever reads too far gets an exception, never somebody else's bytes.</summary>
    public ref struct Reads(ReadOnlySpan<byte> all)
    {
        ReadOnlySpan<byte> _left = all; public readonly int Left => _left.Length;
        public T Next<T>() where T : unmanaged { var v = MemoryMarshal.Read<T>(_left); _left = _left[Unsafe.SizeOf<T>()..]; return v; }
        public ReadOnlySpan<short> Shorts(int n) { var s = MemoryMarshal.Cast<byte, short>(_left[..(n * 2)]); _left = _left[(n * 2)..]; return s; }
    }
    /// <summary>The facts out of the notes; throws when a note doesn't hold what it says.</summary>
    public void Read()
    {
        Facts = new Fact[Count]; double was = 0, first = 0;
        for (int i = 0; i < Count; i++)
        {
            var r = new Reads(this[i]); var h = r.Next<Head>(); if (i == 0) was = first = h.At;
            if (!double.IsFinite(h.At) || h.At < was || h.At - was > 60 || !Fine(h.Rider) || !Fine(h.Ahead) || h.Hour > (byte)Hour.Night) throw new InvalidDataException($"note {i} is no note"); was = h.At;
            for (int k = 0; k < h.Bodies; k++) { var b = r.Next<Body>(); r.Shorts(b.Bones * 12); if (b.Model >= Models.Length || b.Bones > 64) throw new InvalidDataException($"note {i} has a body of no model"); }
            for (int k = 0; k < h.Things; k++) if (r.Next<Thing>().Made >= Mades.Length) throw new InvalidDataException($"note {i} has a thing of no model");
            for (int k = 0; k < h.Loose; k++) r.Next<Loose>(); if (r.Left != 0) throw new InvalidDataException($"note {i} is too long");
            Facts[i] = new(h.At - first, h.Rider, h.Ahead, h.Speed, (Hour)h.Hour, h.Fights != 0 ? h.Foe : null, h.Tall);
        }
        static bool Fine(Vector3 v) => float.IsFinite(v.X + v.Y + v.Z);
    }

    // ---- the file: a mark, a sum over all that follows, what the album shows, the names, and the notes made small
    const uint Mark = 0x31_54_53_52; /// <summary>No take is larger than this, and no file is opened that says so.</summary>
    public const int Most = 24 << 20;
    public byte[] Write()
    {
        using var to = new MemoryStream(); using var w = new BinaryWriter(to, Encoding.UTF8);
        w.Write(Mark); w.Write(0u); w.Write(Kind); w.Write(Title); w.Write(World); w.Write(When.Ticks); w.Write(Length); w.Write(Materials);
        foreach (var names in (string[][])[Models, Mades]) { w.Write(names.Length); foreach (string n in names) w.Write(n); }
        w.Write(Count); for (int i = 0; i < Count; i++) w.Write(From[i + 1] - From[i]);
        w.Flush(); using (var small = new DeflateStream(to, CompressionLevel.Fastest, true)) small.Write(Notes); w.Flush();
        var all = to.ToArray(); BitConverter.TryWriteBytes(all.AsSpan(4), Sum(all)); return all;
    }
    static uint Sum(byte[] all) { uint sum = 2166136261; foreach (ulong part in MemoryMarshal.Cast<byte, ulong>(all.AsSpan(8))) sum = (uint)((sum ^ part ^ part >> 32) * 16777619); foreach (byte b in all.AsSpan(8 + (all.Length - 8) / 8 * 8)) sum = (sum ^ b) * 16777619; return sum; }
    /// <summary>Reads one back; throws an <see cref="InvalidDataException"/> for whatever isn't whole.</summary>
    /// <param name="inside">False: only what the album shows. The sum is looked at in any case.</param>
    public static (Take Take, double Seconds) Open(byte[] all, bool inside)
    {
        try
        {
            if (all.Length < 40 || BitConverter.ToUInt32(all) != Mark || BitConverter.ToUInt32(all, 4) != Sum(all)) throw new InvalidDataException("not a whole take");
            using var from = new MemoryStream(all); using var r = new BinaryReader(from, Encoding.UTF8); from.Position = 8; var t = new Take { Kind = r.ReadString(), Title = r.ReadString(), World = r.ReadString(), When = new(r.ReadInt64()) }; double seconds = r.ReadDouble(); t.Materials = r.ReadInt32();
            if (!inside) return (t, seconds); int Many(int most) { int n = r.ReadInt32(); return n >= 0 && n <= most ? n : throw new InvalidDataException("more than there can be"); }
            string[] Names() { var n = new string[Many(ushort.MaxValue)]; for (int i = 0; i < n.Length; i++) n[i] = r.ReadString(); return n; } (t.Models, t.Mades) = (Names(), Names());
            t.From = new int[Many(20000) + 1]; for (int i = 0; i < t.Count; i++) { int n = Many(Most); t.From[i + 1] = checked(t.From[i] + n); if (t.From[i + 1] > Most) throw new InvalidDataException("too large"); }
            t.Notes = new byte[t.From[^1]]; using (var small = new DeflateStream(from, CompressionMode.Decompress)) small.ReadExactly(t.Notes); t.Read(); return (t, seconds);
        }
        catch (Exception e) when (e is not InvalidDataException) { throw new InvalidDataException(e.Message, e); }
    }
}
