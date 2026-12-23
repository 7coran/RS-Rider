using System.Globalization;
using System.Text.RegularExpressions;

namespace Rider.Bike.Sim;

/// <summary>Legs without a bike.</summary>
public interface IPedals
{
    void Step(float dt, float ftp, out float watts, out float cadence, out float heart);
}

/// <summary>Rides a script such as "0.65 of FTP at 85 rpm for 60 s, then 1.2 for 15 s, then rest for 10 s". The last part goes on for good, or it starts again with "repeat" at the end.</summary>
public sealed partial class SimRider : IPedals
{
    public readonly record struct Part(float Effort, float Cadence, float Seconds);
    public IReadOnlyList<Part> Script { get; }
    readonly bool again; readonly bool restless; float at, watts, cadence, heart = 70, time; int part;
    public bool Finished { get; private set; }

    /// <summary>Goes through easy, steady, hard and a sprint in under a minute, then again: for trying the settings without a bike.</summary>
    public static SimRider Tour() => new("0.6 at 80 for 15 s, then 0.9 at 88 for 12 s, then 1.2 at 95 for 8 s, then 1.8 at 110 for 4 s, then rest for 5 s, repeat");

    /// <param name="restless">Real legs waver by a few percent; off for exact numbers.</param>
    public SimRider(string script, bool restless = true)
    {
        this.restless = restless;
        again = script.TrimEnd().EndsWith("repeat", StringComparison.OrdinalIgnoreCase);
        var list = new List<Part>(); var rpm = 85f;
        foreach (var piece in Splitter().Split(script))
        {
            var p = piece.Trim(); if (p.Length == 0 || p.Equals("repeat", StringComparison.OrdinalIgnoreCase)) continue;
            var m = Shape().Match(p);
            if (!m.Success) throw new FormatException($"\"{p}\" is not a part of a ride. Write it like: 0.65 of FTP at 85 rpm for 60 s");
            float F(string g) => float.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
            var rest = m.Groups["rest"].Success;
            if (m.Groups["rpm"].Success) rpm = F("rpm");
            list.Add(new(rest ? 0 : F("effort"), rest ? 0 : rpm, m.Groups["n"].Success ? F("n") * (m.Groups["unit"].Value.StartsWith('m') ? 60 : 1) : float.PositiveInfinity));
        }
        if (list.Count == 0) throw new FormatException("An empty ride.");
        Script = list;
    }
    [GeneratedRegex(@"\s*,\s*then\s+|\s*;\s*|\s*,\s*|\s+then\s+")] private static partial Regex Splitter();
    [GeneratedRegex(@"^(?:(?<rest>rest|coast|stop)|(?<effort>\d*\.?\d+)(?:\s+of\s+ftp)?)(?:\s+at\s+(?<rpm>\d*\.?\d+)\s*(?:rpm)?)?(?:\s+for\s+(?<n>\d*\.?\d+)\s*(?<unit>s|sec|seconds?|m|min|minutes?))?$", RegexOptions.IgnoreCase)] private static partial Regex Shape();

    public void Step(float dt, float ftp, out float w, out float c, out float h)
    {
        time += dt; at += dt;
        while (at >= Script[part].Seconds)
        {
            if (part == Script.Count - 1 && !again) { Finished = true; at = Script[part].Seconds; break; }
            at -= Script[part].Seconds; part = (part + 1) % Script.Count;
        }
        var p = Finished ? new Part(0, 0, 0) : Script[part];
        watts += (p.Effort * ftp - watts) * Math.Min(1, dt * 3); cadence += (p.Cadence - cadence) * Math.Min(1, dt * 3);
        if (p.Effort == 0 && watts < 3) watts = cadence = 0;
        heart += (65 + 105 * Math.Min(1.15f, watts / ftp) - heart) * Math.Min(1, dt / 35);
        // waves of different length that never line up: the same every time, so tests can be repeated
        var sway = restless && watts > 0 ? .02f * MathF.Sin(time * 1.9f) + .015f * MathF.Sin(time * 4.7f + 1) : 0;
        w = watts * (1 + sway); c = cadence * (1 + sway * .6f); h = heart;
    }
}

/// <summary>The keyboard pedals: hold a key for more, another for less, another to sprint.</summary>
public sealed class KeyRider : IPedals
{
    public bool More, Less, Sprint, Coast;
    /// <summary>What it settles at, as a share of one-hour power.</summary>
    public float Effort { get; set; } = 0;
    float now;
    public void Step(float dt, float ftp, out float watts, out float cadence, out float heart)
    {
        if (More) Effort = Math.Min(1.3f, Math.Max(Effort, .4f) + .35f * dt);
        if (Less) Effort = Math.Max(0, Effort - .5f * dt);
        var want = Coast ? 0 : Sprint ? 2.2f : Effort;
        now += (want - now) * Math.Min(1, dt * (want < now ? 8 : 4)); if (now < .03f && want == 0) now = 0;
        watts = now * ftp; cadence = now <= 0 ? 0 : 62 + 26 * Math.Min(now, 2); heart = 0;
    }
}
