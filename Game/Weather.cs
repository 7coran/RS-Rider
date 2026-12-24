using System.Numerics;

namespace Rider.Game;

public enum Weather : byte { Clear, Cloud, Fog, Rain, Storm, Snow }
public enum Season : byte { Spring, Summer, Autumn, Winter }

/// <summary>
/// The weather and the time of the year, the same for whoever draws them and whoever makes them sound. Both follow the time somebody has played, not the calendar and not chance:
/// a spell of weather lasts five to eleven minutes, a season three hours, and whoever comes back finds both where they left them. They only change what is seen and heard, never speed, effort or reward.
/// </summary>
public sealed class Sky
{
    const double Spell = 8 * 60, SeasonLasts = 3 * 3600, Turns = 20 * 60;
    /// <summary>What it is now, or is becoming.</summary>
    public Weather Now { get; private set; }
    public Season Season { get; private set; } = Season.Summer;
    /// <summary>How much there is of each, 0 to 1. Cloud: how closed the sky is; Storm: how dark and wild.</summary>
    public float Cloud { get; private set; } public float Fog { get; private set; } public float Rain { get; private set; } public float Storm { get; private set; } public float Snow { get; private set; } public float Wind { get; private set; } = 0.25f;
    /// <summary>How soaked everything under the open sky is, and how much snow lies there, 0 to 1. Both stay a while after it has stopped.</summary>
    public float Wet { get; private set; } public float White { get; private set; }
    /// <summary>How far the land has turned to spring (X), autumn (Y) and winter (Z); all 0 is summer, the land as it was made.</summary>
    public Vector3 Turn { get; private set; }
    /// <summary>One lightning, 0 to 1: it swells and fades once, never flickers, and the next is at least six seconds off. 0 for whoever switched it off.</summary>
    public float Flash { get; private set; }
    /// <summary>Goes up by one when thunder is to be heard, and how many metres off it struck.</summary>
    public int Thunder { get; private set; } public float ThunderFar { get; private set; }
    /// <summary>Which way the last lightning was, as an angle from the south: X is its sine, Z its cosine.</summary>
    public float Struck { get; private set; }

    /// <summary>What the player chose; null: it changes by itself.</summary>
    public Weather? Weather { get; private set; } public Season? Always { get; private set; } public bool Lightning = true;
    double _clock, _strikes = 10, _since = 99, _heard = -1; float _far; int _struck; bool _begun; double _hurry;

    /// <summary>A choice shows within seconds; before the first step it is simply so.</summary>
    public void Choose(Weather? weather, Season? season) { if ((weather, season) == (Weather, Always)) return; (Weather, Always) = (weather, season); _hurry = 8; }
    /// <summary>For pictures: all of it at once, as it is after a while.</summary>
    /// <param name="flash">How much of a lightning.</param><param name="struck">Which way it was.</param>
    public void Show(Weather weather, Season season, float flash = 0, float struck = 0) { (Weather, Always, _begun, Lightning) = (weather, season, false, false); Step(0, _clock, null); (Flash, Struck, Wet) = (flash, struck, weather is Game.Weather.Rain or Game.Weather.Storm ? 1 : 0); if (weather == Game.Weather.Snow) White = 1; }

    /// <param name="clock">Seconds this character has been played.</param>
    /// <param name="lap">On a route: whether this lap has rain. Rain makes a route's road slow, so there it only falls when the lap says so. Null in free riding.</param>
    public void Step(float dt, double clock, bool? lap)
    {
        _clock = clock; float quick = (_hurry -= dt) > 0 ? 8 : 1; bool at = !_begun; _begun = true;
        Season = Always ?? SeasonAt(clock); Turn = at || _hurry <= 0 && Always == null ? Turned(clock) : Vector3.Lerp(Turn, Turned(clock), MathF.Min(1, dt * 0.8f));
        Now = Weather ?? WeatherAt(clock); if (lap == true) Now = Game.Weather.Rain; else if (lap == false && Now is Game.Weather.Rain or Game.Weather.Storm) Now = Game.Weather.Cloud;
        var (cloud, fog, rain, storm, snow, wind) = Now switch
        {
            Game.Weather.Cloud => (0.7f, 0f, 0f, 0f, 0f, 0.4f), Game.Weather.Fog => (0.55f, 1f, 0f, 0f, 0f, 0.05f), Game.Weather.Rain => (1f, 0.1f, 0.8f, 0f, 0f, 0.45f),
            Game.Weather.Storm => (1f, 0.2f, 1f, 1f, 0f, 1f), Game.Weather.Snow => (0.95f, 0.3f, 0f, 0f, 1f, 0.3f), _ => (0f, 0f, 0f, 0f, 0f, 0.25f),
        };
        float To(float a, float b, float seconds) => at ? b : a < b ? MathF.Min(b, a + dt * quick / seconds) : MathF.Max(b, a - dt * quick / seconds);
        // clouds draw in before anything falls out of them, and stay until it has stopped
        bool closed = Cloud > 0.75f || at;
        (Cloud, Fog, Storm, Wind) = (To(Cloud, MathF.Max(cloud, Rain + Snow > 0.05f ? 0.9f : 0), 40), To(Fog, fog, 60), To(Storm, storm, 40), To(Wind, wind, 40));
        (Rain, Snow) = (To(Rain, closed ? rain : 0, 25), To(Snow, closed ? snow : 0, 35));
        Wet = To(Wet, Rain > 0.05f ? 1 : 0, Rain > 0.05f ? 30 / MathF.Max(Rain, 0.3f) : 75);
        // in winter some snow always lies; rain washes it away
        float lies = 0.55f * Turn.Z, falls = MathF.Max(lies, Snow > 0.05f ? 1 : 0) * (1 - 0.7f * Rain); White = To(White, falls, White < falls ? 80 : 160 / (1 + 2 * Rain));
        Strike(dt);
    }

    void Strike(float dt)
    {
        _since += dt; float t = (float)_since; Flash = Lightning && _since < 1.6 ? MathF.Min(1, t / 0.12f) * MathF.Exp(-MathF.Max(0, t - 0.12f) * 3.2f) * Math.Clamp(1.2f - _far / 4000, 0.25f, 1) : 0;
        if (_heard >= 0 && (_heard -= dt) < 0) { Thunder++; ThunderFar = _far; }
        if (Storm < 0.6f || _heard >= 0) return;
        if ((_strikes -= dt) > 0) return;
        int n = ++_struck; _far = 350 + 3600 * Chance(n, 11) * Chance(n, 12); _heard = _far / 340; Struck = MathF.Tau * Chance(n, 14); _since = 0; _strikes = 7 + 22 * Chance(n, 13);
    }

    /// <summary>The first ride begins in summer, in the land as it was made.</summary>
    static Season SeasonAt(double clock) => (Season)(((int)(clock / SeasonLasts) + 1) % 4);
    Vector3 Turned(double clock)
    {
        static Vector3 Of(Season s) => s switch { Season.Spring => Vector3.UnitX, Season.Autumn => Vector3.UnitY, Season.Winter => Vector3.UnitZ, _ => default };
        if (Always is { } one) return Of(one);
        // the last twenty minutes of a season already belong half to the next
        double left = SeasonLasts - clock % SeasonLasts; return Vector3.Lerp(Of(SeasonAt(clock)), Of((Season)(((int)SeasonAt(clock) + 1) % 4)), (float)Math.Clamp(1 - left / Turns, 0, 1));
    }

    static Weather WeatherAt(double clock)
    {
        // borders lie every eight minutes, each moved by up to a minute and a half to either side
        static double Border(int n) => n <= 0 ? n * Spell : n * Spell + (Chance(n, 1) - 0.5) * 180;
        int k = (int)(clock / Spell); if (clock < Border(k)) k--; else if (clock >= Border(k + 1)) k++; return Kind(Math.Max(k, 0));
    }
    // the first is always clear; of two neighbours the odd one is never what the even ones beside it are
    static Weather Kind(int n) => n == 0 ? Game.Weather.Clear : (n & 1) == 0 ? Draw(n, null, null) : Draw(n, Kind(n - 1), Kind(n + 1));
    static Weather Draw(int n, Weather? not, Weather? nor)
    {
        // out of a hundred: clear, cloud, fog, rain, storm, snow. RuneScape's days are blue and gold, so most are
        ReadOnlySpan<int> all = SeasonAt((n + 0.5) * Spell) switch { Season.Spring => [36, 24, 9, 23, 8, 0], Season.Summer => [50, 25, 3, 12, 10, 0], Season.Autumn => [24, 25, 20, 21, 10, 0], _ => [28, 18, 13, 4, 1, 36] };
        int sum = 0; for (int i = 0; i < all.Length; i++) if (i != (int?)not && i != (int?)nor) sum += all[i];
        float at = Chance(n, 2) * sum; for (int i = 0; i < all.Length; i++) if (i != (int?)not && i != (int?)nor && (at -= all[i]) < 0) return (Weather)i;
        return Game.Weather.Clear;
    }
    static float Chance(int n, int which) { uint h = (uint)(n * 73856093) ^ (uint)(which * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; h *= 0x27d4eb2d; h ^= h >> 13; return (h & 0xffffff) / 16777216f; }

    /// <summary>`Rider weather [-hours 13]`: what somebody who plays that long sees, and whether it keeps its promises.</summary>
    public static int Told(string[] args)
    {
        double hours = Start.Number(args, "-hours", 13); var sky = new Sky(); var wrong = new List<string>(); const float dt = 0.1f; var took = new Dictionary<string, double>(); double since = 0, flash = -9; Weather was = Game.Weather.Clear; Season season = Season.Summer; int thunder = 0; float lit = 0;
        void Must(bool so, string what) { if (!so && !wrong.Contains(what)) wrong.Add(what); }
        for (double t = 0; t < hours * 3600; t += dt)
        {
            float white = sky.White, rain = sky.Rain, turn = sky.Turn.Length(); sky.Step(dt, t, null); if (t == 0) { was = sky.Now; season = sky.Season; }
            if (sky.Now != was || sky.Season != season) { Console.WriteLine($"{since / 3600:0.00} h  {season,-6} {was,-5} {(t - since) / 60:0} min"); Must(sky.Now == was || t - since is > 290 and < 670 || sky.Season != season || since / SeasonLasts % 1 < 0.02, "a spell lasts five to eleven minutes"); (was, season, since) = (sky.Now, sky.Season, t); }
            took[$"{sky.Season} {sky.Now}"] = took.GetValueOrDefault($"{sky.Season} {sky.Now}") + dt;
            Must(MathF.Abs(sky.White - white) < 0.01f && MathF.Abs(sky.Rain - rain) < 0.01f && (t == 0 || MathF.Abs(sky.Turn.Length() - turn) < 0.01f), "nothing jumps"); Must(sky.Rain + sky.Snow < 0.05f || sky.Cloud > 0.6f, "rain and snow fall out of clouds");
            Must(sky.Season == Season.Winter || sky.Snow == 0 || sky.Turn.Z > 0 || sky.Snow < 1, "snow falls in winter"); if (sky.Flash > 0.05f && lit <= 0.05f) { Must(t - flash > 6, "two lightnings are six seconds apart"); Must(sky.Storm > 0.3f, "lightning belongs to storms"); flash = t; } lit = sky.Flash; thunder = sky.Thunder;
        }
        foreach (var s in took.GroupBy(k => k.Key.Split(' ')[0])) Console.WriteLine($"{s.Key}: {string.Join(", ", s.OrderByDescending(k => k.Value).Select(k => $"{k.Key.Split(' ')[1]} {k.Value / s.Sum(o => o.Value):P0}"))}"); Console.WriteLine($"{thunder} thunders");
        // on a route it rains when the lap says so, and only then
        var other = new Sky(); other.Choose(Game.Weather.Storm, Season.Autumn); other.Step(0, 0, false); Must(other.Rain == 0 && other.Storm == 0, "no rain on a dry lap"); for (int i = 0; i < 1200; i++) other.Step(dt, i * dt, true); Must(other.Rain > 0.7f && other.Wet > 0.9f && other.Turn == Vector3.UnitY, "rain on a wet lap"); other.Choose(Game.Weather.Clear, Season.Summer); for (int i = 0; i < 600; i++) other.Step(dt, i * dt, null); Must(other.Rain == 0 && other.Cloud == 0 && other.Turn.Length() < 0.01f, "a choice shows within a minute");
        Falling.Told(Must);
        foreach (string w in wrong) Console.WriteLine("WRONG: not so: " + w); return wrong.Count == 0 ? 0 : 1;
    }
}
