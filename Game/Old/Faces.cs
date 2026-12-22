namespace Rider.Game.Old;

/// <summary>What `Rider heads` and `Rider chart` photographed in the level itself: whoever speaks, for the chatbox, and the land from above, for the maps. Both lie beside the level; without them the chatbox shows words alone and the maps are drawn.</summary>
sealed class Faces(string level, Folk folk)
{
    const int Side = 104;
    readonly Dictionary<string, Sprite?> _known = [];
    static readonly Dictionary<string, int[]> s_where = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Content", "world", "heads.txt")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split(' ')).ToDictionary(p => p[0], p => (int[])[.. p.Skip(1).Select(int.Parse)]);

    public Sprite? Of(string who)
    {
        if (_known.TryGetValue(who, out var known)) return known;
        string? model = who == "You" ? folk.Rider : folk.Model(who); string file = Path.Combine(level, "heads", Path.GetFileName(model ?? "nobody") + ".png");
        return _known[who] = File.Exists(file) ? Cut(file) : null;
    }

    static Sprite Cut(string file)
    {
        var (pixels, w, h) = Sprites.Picture(file); int[] at = s_where.GetValueOrDefault(Path.GetFileNameWithoutExtension(file)["rs_".Length..]) ?? [320, 232, 210]; float left = at[0] - at[2] / 2f, top = at[1] - at[2] / 2f, step = at[2] / (float)Side; var to = new uint[Side * Side];
        // the middle of all that falls on a pixel; the fourth number counts with it, so an edge keeps its colour
        for (int y = 0; y < Side; y++) for (int x = 0; x < Side; x++)
        {
            uint r = 0, g = 0, b = 0, a = 0, n = 0;
            for (int v = (int)(top + y * step); v < Math.Max((int)(top + (y + 1) * step), (int)(top + y * step) + 1); v++) for (int u = (int)(left + x * step); u < Math.Max((int)(left + (x + 1) * step), (int)(left + x * step) + 1); u++) { n++; if (u < 0 || v < 0 || u >= w || v >= h) continue; uint p = pixels[v * w + u]; r += p & 255; g += p >> 8 & 255; b += p >> 16 & 255; a += p >> 24; }
            to[y * Side + x] = r / n | g / n << 8 | b / n << 16 | a / n << 24;
        }
        return new(to, Side, 0, 0, Side, Side);
    }

    public (Sprite Picture, float X, float Z, float Scale)? Land()
    {
        string file = Path.Combine(level, "map.png"); if (!File.Exists(file)) return null;
        float[] at = [.. File.ReadAllText(Path.ChangeExtension(file, ".txt")).Trim().Split(' ').Select(float.Parse)]; return (Sprites.Whole(file), at[0], at[1], at[2]);
    }
}
