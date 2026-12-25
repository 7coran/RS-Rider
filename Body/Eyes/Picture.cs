namespace Rider.Body.Eyes;

/// <summary>One picture from the camera, three bytes a pixel: red, green, blue. It lives in memory only and is written over by the next one: nothing in this library can save or send a picture.</summary>
public sealed class Picture
{
    public int Wide, High;
    /// <summary>Seen by the eyes alone: the game's pages can't reach it, so a player's real picture never gets onto the screen or into a stream.</summary>
    internal byte[] Rgb = [];
    /// <summary>Seconds on the camera's own clock.</summary>
    public double Time;
    public void Size(int wide, int high) { if (Rgb.Length != wide * high * 3) Rgb = new byte[wide * high * 3]; (Wide, High) = (wide, high); }

    /// <summary>How light it is, 0 to 1, from a few hundred spots.</summary>
    public float Light()
    {
        if (Rgb.Length < 3000) return 0;
        long sum = 0; var n = 0; for (var i = 0; i + 2 < Rgb.Length; i += Rgb.Length / 3 / 400 * 3) { sum += Rgb[i] * 3 + Rgb[i + 1] * 6 + Rgb[i + 2]; n++; }
        return sum / (n * 2550f);
    }

    /// <summary>Whether there is anything in it at all. A camera that another program has taken gives pictures that are black through and through; the darkest room still has some grain.</summary>
    /// <param name="mark">Changes with every picture of a real camera, and stays while the same one comes again and again.</param>
    internal bool Black(out int mark)
    {
        mark = 0; if (Rgb.Length < 3000) return false;
        var top = 0; var h = new HashCode(); for (var i = 0; i + 2 < Rgb.Length; i += Rgb.Length / 3 / 900 * 3) { top = Math.Max(top, Math.Max(Rgb[i], Math.Max(Rgb[i + 1], Rgb[i + 2]))); h.Add(Rgb[i] | Rgb[i + 1] << 8 | Rgb[i + 2] << 16); }
        mark = h.ToHashCode(); return top <= 2;
    }
}

/// <summary>Where pictures come from: a camera, or a film in tests.</summary>
public interface ICamera : IDisposable
{
    string Name { get; }
    /// <summary>What is wrong, in words for the player, or null.</summary>
    string? Trouble { get; }
    /// <summary>The camera's clock now, to tell how old a picture is.</summary>
    double Now { get; }
    /// <summary>Fills in the newest picture and drops older ones. False when nothing new has come.</summary>
    bool Read(Picture into);
}
