namespace Sapien.Interface;

/// <summary>One thing on the compass.</summary>
public struct CompassMark
{
    /// <summary>Degrees clockwise from north.</summary>
    public float Way;
    public uint Tint;
    public MapIcon Icon;
}

/// <summary>
/// The strip at the top of the screen: which way one looks, what lies in that direction, and one line of news from the
/// senses. Elements only move; nothing is made or laid out anew while playing.
/// </summary>
public sealed class CompassStrip
{
    const float Wide = 560f, Shown = 150f; // pixels, degrees
    const int Most = 24;
    static readonly string[] Letters = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

    public readonly List<CompassMark> Marks = new();

    readonly Element _root;
    readonly Element[] _letter = new Element[72], _mark = new Element[Most];
    readonly Label _say;
    readonly int[] _had = new int[Most];
    readonly uint[] _tint = new uint[Most];

    public CompassStrip(Screen root)
    {
        _root = Ui.Box(root, "compass");
        Ui.Box(_root, "compass-ground");
        Element strip = Ui.Box(_root, "compass-strip");
        for (int i = 0; i < _letter.Length; i++) // every 5 degrees a tick, every 15 a longer one, every 45 a letter
            _letter[i] = i % 9 == 0 ? Ui.Text(strip, i % 18 == 0 ? "compass-letter" : "compass-letter small", Letters[i / 9]) : Ui.Box(strip, i % 3 == 0 ? "compass-tick long" : "compass-tick");
        for (int i = 0; i < Most; i++) { _mark[i] = Ui.Box(strip, "compass-mark gone"); _had[i] = -1; }
        Ui.Box(_root, "compass-needle");
        _say = Ui.Text(_root, "compass-say gone");
    }

    public void Show(bool on) => Ui.On(_root, "gone", !on);

    /// <summary>One line below the strip ("" = none).</summary>
    public void Say(string text, bool warning)
    {
        Ui.On(_say, "gone", text.Length == 0);
        Ui.On(_say, "warning", warning);
        Ui.Say(_say, text);
    }

    public void Turn(float yaw)
    {
        for (int i = 0; i < _letter.Length; i++) Place(_letter[i], i * 5f - yaw, i % 9 == 0 ? 24f : 1f);
        for (int i = 0; i < Most; i++)
        {
            bool on = i < Marks.Count;
            Ui.On(_mark[i], "gone", !on);
            if (!on) continue;
            CompassMark m = Marks[i];
            if (_had[i] != (int)m.Icon)
            {
                _had[i] = (int)m.Icon;
                _mark[i].Image = Art.Map(m.Icon);
            }
            if (_tint[i] != m.Tint)
            {
                _tint[i] = m.Tint;
                _mark[i].Tint = Colour.Rgba(m.Tint);
            }
            // What lies behind waits at the edge.
            Place(_mark[i], Math.Clamp(Between(yaw, m.Way), -Shown * 0.46f, Shown * 0.46f), 13f);
        }
    }

    /// <summary>From one direction to another the short way, -180 to 180.</summary>
    static float Between(float from, float to)
    {
        float d = (to - from) % 360f;
        return d > 180f ? d - 360f : d < -180f ? d + 360f : d;
    }

    static void Place(Element e, float degrees, float half)
    {
        float x = Between(0f, degrees) / Shown;
        bool on = MathF.Abs(x) < 0.5f;
        Ui.On(e, "away", !on);
        if (!on) return;
        e.Shift = new((x + 0.5f) * Wide - half, 0f);
        e.Fade = MathF.Round(20f * (1f - MathF.Pow(MathF.Abs(x) * 2f, 2.4f))) / 20f;     // the strip has no ends, it fades
    }
}
