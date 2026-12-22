using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Sapien.Core;
using StbImageSharp;

namespace Sapien.Bake;

enum Use { Colour, Facing, Numbers }

/// <summary>
/// PNGs to blocks the card reads directly, with every smaller size. A picture is stored once however many models use it: its name is what is in it.
/// Sections of a pack: "about", "tail" (every size up to 64 pixels), and "m0", "m1", ... for the larger ones, so that a wall far off costs a few kilobytes.
/// </summary>
sealed class Pictures(string packs)
{
    const int Tail = 64;
    /// <summary>Goes up when the same picture would pack to something else.</summary>
    const byte Recipe = 2;
    readonly Dictionary<string, Task<PictureNote>> _made = [];
    public int New;

    /// <summary>Starts packing in the background where it isn't done yet, and returns the picture's name.</summary>
    /// <param name="cut">The least solid a pixel may be (0 to 255) where the picture cuts leaves or hair out; the smaller sizes then keep as much of them as the full one.</param>
    public string Add(ReadOnlyMemory<byte> file, Use use, byte cut = 0)
    {
        string name = Convert.ToHexStringLower(SHA256.HashData([.. file.Span, (byte)use, Recipe, .. cut > 0 ? new[] { cut } : []]))[..16];
        lock (_made) if (!_made.ContainsKey(name)) _made[name] = Task.Run(() => Make(file, use, name, cut));
        return name;
    }

    public PictureNote Wait(string name) { Task<PictureNote> t; lock (_made) t = _made[name]; return t.GetAwaiter().GetResult(); }

    PictureNote Make(ReadOnlyMemory<byte> file, Use use, string name, byte cut)
    {
        string to = Path.Combine(packs, "pictures", name + ".pack");
        using (var old = Pack.Open(to, out _)) if (old != null) return old.Note<PictureNote>();
        if (file.Span.StartsWith("DDS "u8)) return Ready(file, use, name, to);
        var image = ImageResult.FromMemory(file.ToArray(), ColorComponents.RedGreenBlueAlpha);
        int w = image.Width, h = image.Height;
        if (!int.IsPow2(w) || !int.IsPow2(h)) throw new InvalidDataException($"A picture of {w} x {h}: sides must be powers of two");
        var sections = new List<(string, byte[])>();
        using var tail = new MemoryStream();
        int levels = 0, tailFrom = -1;
        byte[] level = image.Data;
        var average = Average(level, use);
        double solid = cut > 0 ? Solid(level, cut) : 0;
        while (true)
        {
            byte[] blocks = Blocks.Pack(cut > 0 && levels > 0 ? Refill(level, cut, solid) : level, w, h, use == Use.Facing);
            if (Math.Max(w, h) <= Tail) { if (tailFrom < 0) tailFrom = levels; tail.Write(blocks); }
            else sections.Add(($"m{levels}", blocks));
            levels++;
            if (w == 1 && h == 1) break;
            (level, w, h) = Half(level, w, h, use);
        }
        var note = new PictureNote(name, image.Width, image.Height, levels, use == Use.Facing ? "bc5" : use == Use.Colour ? "bc7 srgb" : "bc7", average, tailFrom);
        sections.Insert(0, ("about", Notes.Bytes(note)));
        sections.Insert(1, ("tail", tail.ToArray()));
        Pack.Write(to, sections);
        Interlocked.Increment(ref New);
        return note;
    }

    /// <summary>A DDS file of BC7 or BC5 blocks with every size down to one pixel: sorted into the sections, nothing packed again.</summary>
    PictureNote Ready(ReadOnlyMemory<byte> file, Use use, string name, string to)
    {
        uint U(int at) => BitConverter.ToUInt32(file.Span[at..]);
        const int Head = 148;
        bool ten = file.Length > Head && U(84) == 0x30315844;       // "DX10": the format stands in a second head
        if (!ten || U(128) is not (83 or 98 or 99)) throw new InvalidDataException("A DDS must hold BC5 or BC7, with the DX10 head");
        int w = (int)U(16), h = (int)U(12), levels = (int)U(28), at = Head, tailFrom = -1;
        if (levels != int.Log2(Math.Max(w, h)) + 1) throw new InvalidDataException($"A DDS of {w} x {h} needs all its smaller sizes, this one has {levels}");
        var sections = new List<(string, byte[])>();
        using var tail = new MemoryStream();
        for (int l = 0; l < levels; l++)
        {
            int lw = Math.Max(w >> l, 1), lh = Math.Max(h >> l, 1), size = (lw + 3) / 4 * ((lh + 3) / 4) * 16;
            if (at + size > file.Length) throw new InvalidDataException("A DDS that ends too early");
            var blocks = file.Slice(at, size);
            if (Math.Max(lw, lh) <= Tail) { if (tailFrom < 0) tailFrom = l; tail.Write(blocks.Span); }
            else sections.Add(($"m{l}", blocks.ToArray()));
            at += size;
        }
        // its average would take unpacking the blocks: a middle grey stands in
        float[] average = use == Use.Colour ? [0.2f, 0.2f, 0.2f, 1] : [0.5f, 0.5f, 0.5f, 1];
        var note = new PictureNote(name, w, h, levels, U(128) == 83 ? "bc5" : use == Use.Colour ? "bc7 srgb" : "bc7", average, tailFrom);
        sections.Insert(0, ("about", Notes.Bytes(note)));
        sections.Insert(1, ("tail", tail.ToArray()));
        Pack.Write(to, sections);
        Interlocked.Increment(ref New);
        return note;
    }

    static readonly float[] Linear = [.. Enumerable.Range(0, 256).Select(i => { float c = i / 255f; return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f); })];
    static byte Srgb(float c) => (byte)Math.Clamp((c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - 0.055f) * 255 + 0.5f, 0, 255);

    /// <summary>Half the size. Colours are mixed as light, facings are made whole again, and what is cut out doesn't bleed its colour in.</summary>
    static (byte[], int, int) Half(byte[] from, int w, int h, Use use)
    {
        int nw = Math.Max(w / 2, 1), nh = Math.Max(h / 2, 1);
        var to = new byte[nw * nh * 4];
        Parallel.For(0, nh, y =>
        {
            for (int x = 0; x < nw; x++)
            {
                float r = 0, g = 0, b = 0, a = 0, weight = 0;
                for (int k = 0; k < 4; k++)
                {
                    int i = (Math.Min(y * 2 + (k >> 1), h - 1) * w + Math.Min(x * 2 + (k & 1), w - 1)) * 4;
                    if (use == Use.Colour) { float s = from[i + 3] / 255f + 1e-3f; r += Linear[from[i]] * s; g += Linear[from[i + 1]] * s; b += Linear[from[i + 2]] * s; weight += s; }
                    else { r += from[i]; g += from[i + 1]; b += from[i + 2]; }
                    a += from[i + 3];
                }
                int o = (y * nw + x) * 4;
                if (use == Use.Colour) (to[o], to[o + 1], to[o + 2]) = (Srgb(r / weight), Srgb(g / weight), Srgb(b / weight));
                else if (use == Use.Facing)
                {
                    float nx = r / 510 - 1, ny = g / 510 - 1, nz = b / 510 - 1, l = MathF.Max(MathF.Sqrt(nx * nx + ny * ny + nz * nz), 1e-4f);
                    (to[o], to[o + 1], to[o + 2]) = ((byte)((nx / l + 1) * 127.5f + 0.5f), (byte)((ny / l + 1) * 127.5f + 0.5f), (byte)((nz / l + 1) * 127.5f + 0.5f));
                }
                else (to[o], to[o + 1], to[o + 2]) = ((byte)(r / 4 + 0.5f), (byte)(g / 4 + 0.5f), (byte)(b / 4 + 0.5f));
                to[o + 3] = (byte)(a / 4 + 0.5f);
            }
        });
        return (to, nw, nh);
    }

    static double Solid(byte[] p, byte cut)
    {
        long n = 0;
        for (int i = 3; i < p.Length; i += 4) if (p[i] >= cut) n++;
        return n / (p.Length / 4.0);
    }

    /// <summary>Halving thins leaves out until a tree far away is bare: lift the alpha until as much stands as in the full picture (Castano, 2010).</summary>
    static byte[] Refill(byte[] p, byte cut, double solid)
    {
        var many = new int[256];
        for (int i = 3; i < p.Length; i += 4) many[p[i]]++;
        double want = solid * (p.Length / 4), sum = 0;
        int least = 256;
        while (least > 1 && sum + many[least - 1] / 2.0 < want) sum += many[--least];
        if (least > 255) least = 255;
        var to = (byte[])p.Clone();
        for (int i = 3; i < p.Length; i += 4) to[i] = (byte)Math.Min(255, (p[i] * cut + least - 1) / least);
        return to;
    }

    static float[] Average(byte[] p, Use use)
    {
        double r = 0, g = 0, b = 0, a = 0, w = 0;
        for (int i = 0; i < p.Length; i += 4)
        {
            double s = use == Use.Colour ? p[i + 3] / 255.0 : 1;
            r += s * (use == Use.Colour ? Linear[p[i]] : p[i] / 255f); g += s * (use == Use.Colour ? Linear[p[i + 1]] : p[i + 1] / 255f); b += s * (use == Use.Colour ? Linear[p[i + 2]] : p[i + 2] / 255f);
            w += s; a += p[i + 3] / 255.0;
        }
        w = Math.Max(w, 1e-6);
        return [(float)(r / w), (float)(g / w), (float)(b / w), (float)(a / (p.Length / 4))];
    }
}
