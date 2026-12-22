using System.Globalization;

namespace Sapien.Interface;

/// <summary>What the player chose in the settings. The menu changes them, whoever they concern listens to <see cref="Changed"/>, and a file keeps them.</summary>
public sealed class Choices
{
    public static readonly string[] FrameNames = ["Match the screen", "60", "120", "144", "240", "No limit"];
    /// <summary>Frames a second, 0 to wait for the screen, -1 for as many as there are.</summary>
    public static readonly int[] FrameLimits = [0, 60, 120, 144, 240, -1];
    public static readonly string[] WindowNames = ["Full screen", "Window"], OffOn = ["Off", "On"];
    /// <summary>In the order of the sounds' own groups (Sound/Rules/SoundSheet.cs).</summary>
    public static readonly string[] SoundNames = ["Weapons and skills", "Footsteps and movement", "Voices", "Surroundings", "Interface"];
    const float SlowestMouse = 0.2f, FastestMouse = 1.8f;

    public bool Windowed, ShowFrames = true, InvertLook, AutoHop = true, Hints = true;
    /// <summary>Keys that need no telling any more, a bit each (<see cref="LessonLine"/>).</summary>
    public ulong Learnt;
    public int Frames;
    /// <summary>Along their sliders, 0 to 1.</summary>
    public float Mouse = 0.5f, Volume = FirstVolume;
    /// <summary>Quiet until the player turns it up: nobody's first start may be loud.</summary>
    public const float FirstVolume = 0.25f;
    public readonly float[] Sounds = [1f, 1f, 1f, 1f, 1f];
    /// <summary>Keys of the bar's places that are not where they come from, by place.</summary>
    public readonly SortedDictionary<int, int> Keys = [];

    /// <summary>Frames a second at most, or 0.</summary>
    public int Limit => Math.Max(0, FrameLimits[Frames]);

    /// <summary>Factor on how far the mouse turns the view.</summary>
    public float MouseFactor => SlowestMouse + (FastestMouse - SlowestMouse) * Mouse;

    public event Action? Changed;
    public void Set(Action change) { change(); Changed?.Invoke(); }

    // ---------------------------------------------------------------- the file

    /// <summary>As many bits as a number in the file keeps exactly.</summary>
    const int PartBits = 20;
    const ulong Part = (1ul << PartBits) - 1;

    static string N(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    public string Write()
    {
        var w = new System.Text.StringBuilder();
        void Line(string name, string value) => w.Append(name).Append(' ').Append(value).Append('\n');
        Line("window", Windowed ? "1" : "0"); Line("frames", Frames.ToString()); Line("counter", ShowFrames ? "1" : "0");
        Line("mouse", N(Mouse)); Line("invert", InvertLook ? "1" : "0"); Line("autohop", AutoHop ? "1" : "0"); Line("loudness", N(Volume));
        for (int i = 0; i < Sounds.Length; i++) Line("sound" + i, N(Sounds[i]));
        Line("hints", Hints ? "1" : "0"); Line("learnt0", (Learnt & Part).ToString()); Line("learnt1", (Learnt >> PartBits & Part).ToString());
        foreach (var (place, key) in Keys) Line("key" + place, key.ToString());
        return w.ToString();
    }

    /// <summary>Lines that make no sense are passed over: a file from another version must not keep anybody out of the game.</summary>
    public void Read(string text)
    {
        foreach (string line in text.Split('\n'))
        {
            int gap = line.IndexOf(' ');
            if (gap <= 0 || !float.TryParse(line.AsSpan(gap + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) || !float.IsFinite(v)) continue;
            string name = line[..gap];
            float part = Math.Clamp(v, 0f, 1f);
            switch (name)
            {
                case "window": Windowed = v != 0f; break;
                case "frames": Frames = Math.Clamp((int)v, 0, FrameLimits.Length - 1); break;
                case "counter": ShowFrames = v != 0f; break;
                case "mouse": Mouse = part; break;
                case "invert": InvertLook = v != 0f; break;
                case "autohop": AutoHop = v != 0f; break;
                // "volume" in older files was full without anybody having asked for it: not read any more
                case "loudness": Volume = part; break;
                case "hints": Hints = v != 0f; break;
                case "learnt0": Learnt |= (ulong)Math.Max(0f, v) & Part; break;
                case "learnt1": Learnt |= ((ulong)Math.Max(0f, v) & Part) << PartBits; break;
                default:
                    if (name.StartsWith("sound") && int.TryParse(name.AsSpan(5), out int group) && (uint)group < (uint)Sounds.Length) Sounds[group] = part;
                    else if (name.StartsWith("key") && int.TryParse(name.AsSpan(3), out int place) && place is > 0 and < 64) Keys[place] = (int)v;
                    break;
            }
        }
    }
}
