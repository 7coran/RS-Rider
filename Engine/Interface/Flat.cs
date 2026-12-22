using System.Numerics;
using System.Runtime.InteropServices;

namespace Sapien.Interface;

/// <summary>One shape of a frame, as the card reads it (Draw/shaders/flat.vert, flat.frag): everything the interface shows is a row of these. In pixels.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct Flat
{
    public const uint Fill = 0, Edge = 1, Blend = 2, Glow = 3, Shadow = 4, Hollow = 5, Letter = 6, Picture = 7, Tiles = 8, Arc = 9, Down = 128;
    public Vector4 Box;         // middle, half the size
    public Vector4 Uv;          // left, top, right, bottom of the picture; of a blend, where its stops are; of an arc, from and to, clockwise from the top
    public Vector4 Clip;        // nothing is drawn outside: left, top, right, bottom
    public Vector4 Round;       // corners: top left, top right, bottom right, bottom left
    public Vector4 Edges;       // an edge's widths: left, top, right, bottom; of a shadow: moved by, spread; of an arc: how thick
    public uint Ink, Ink1, Ink2, Ink3;
    public Vector2 Turn;        // cosine and sine
    public uint Kind;           // above, and from bit 8 the picture's page
    public float Blur;
    public Vector2 Lean;        // the shape and what it is cut to lean over to the right, by this much for every pixel up
}

/// <summary>A picture, or a part of one: a page and where on it, 0 to 1.</summary>
public readonly record struct Picture(int Page, Vector4 Uv, Vector2 Size)
{
    public bool Is => Size.X > 0;
    /// <summary>Whether there is one.</summary>
    public static implicit operator bool(Picture p) => p.Is;
    /// <summary>A part, in pixels from the top left.</summary>
    public Picture Part(float x, float y, float w, float h)
    {
        var whole = new Vector2(Uv.Z - Uv.X, Uv.W - Uv.Y) / Size;
        return new(Page, new(Uv.X + x * whole.X, Uv.Y + y * whole.Y, Uv.X + (x + w) * whole.X, Uv.Y + (y + h) * whole.Y), new(w, h));
    }
}

/// <summary>The pictures the interface may show, each a page of its own; the card can reach all of them in one go. Files are read when first asked for.</summary>
public sealed class Album(string folder)
{
    public const int Most = 64;
    public sealed class Page { public string Name = ""; public byte[]? Pixels; public int Width, Height, Version; }
    /// <summary>All pages so far. A page's version goes up with every new content.</summary>
    public readonly List<Page> Pages = [];
    readonly Dictionary<string, Picture> _known = [];

    /// <param name="name">A file under Look without its ending, such as Art/Frame or LootArt, or a part of one: Panes#t72_o_lit.</param>
    public Picture Find(string name)
    {
        if (name.StartsWith("Kit/")) name = name[4..];
        if (_known.TryGetValue(name, out var p)) return p;
        if (name.IndexOf('#') is > 0 and var cut) return Parts(name[..cut])[name];
        string file = Path.Combine(folder, name + ".png");
        if (!File.Exists(file)) throw new FileNotFoundException("The interface has no picture " + name, file);
        var got = StbImageSharp.ImageResult.FromMemory(File.ReadAllBytes(file), StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        return _known[name] = Make(name, got.Width, got.Height, got.Data);
    }

    /// <summary>A sheet with a list of what lies where beside it: NAME.txt, a line for every part with its name, left, top, width, height.</summary>
    Dictionary<string, Picture> Parts(string sheet)
    {
        var whole = Find(sheet);
        foreach (string line in File.ReadLines(Path.Combine(folder, sheet + ".txt")))
        {
            string[] at = line.Split(' ');
            _known[sheet + "#" + at[0]] = whole.Part(int.Parse(at[1]), int.Parse(at[2]), int.Parse(at[3]), int.Parse(at[4]));
        }
        return _known;
    }

    /// <summary>A page the game paints itself, such as a map. Change its pixels and raise its version.</summary>
    public Picture Make(string name, int width, int height, byte[]? pixels)
    {
        if (Pages.Count == Most) throw new InvalidOperationException("More pictures than the interface has pages");
        Pages.Add(new() { Name = name, Width = width, Height = height, Pixels = pixels, Version = 1 });
        return new(Pages.Count - 1, new(0, 0, 1, 1), new(width, height));
    }
}
