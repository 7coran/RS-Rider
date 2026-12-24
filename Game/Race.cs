using System.Globalization;
using Rider.Bike;
using Rider.Bike.Company;

namespace Rider.Game;

/// <summary>How somebody spends their strength in a race.</summary>
public enum Temper : byte { Steady, Climber, Sprinter, Attacker, Wheel, Hothead }
/// <param name="Model">Their body in the finished level.</param><param name="Strength">0 to 1 among those who ride.</param>
/// <param name="Beaten">Said when the rider passes them.</param><param name="Passing">Said when they pass the rider.</param>
public sealed record Racer(string Name, string Model, Temper Temper, float Strength, string Beaten, string Passing)
{
    public static string How(Temper t) => t switch { Temper.Climber => "waits for the hills", Temper.Sprinter => "waits for the last corner", Temper.Attacker => "goes again and again", Temper.Wheel => "sits behind others", Temper.Hothead => "starts too fast", _ => "rides even" };
    /// <summary>Content/world/racers.txt; how to write one stands at its top.</summary>
    public static Racer[] All => s_all ??= [.. File.ReadLines(Path.Combine(Start.Content, "world", "racers.txt")).Where(l => l.Length > 0 && l[0] != '#').Select(Read)];
    static Racer[]? s_all;
    static Racer Read(string line)
    {
        var p = line.Split('|', StringSplitOptions.TrimEntries); if (p.Length != 6 || !Enum.TryParse(p[2], out Temper t)) throw new InvalidDataException("racers.txt: " + line);
        return new(p[0], p[1], t, float.Parse(p[3], CultureInfo.InvariantCulture), p[4], p[5]);
    }
}

/// <summary>One of the others in a race.</summary>
public sealed class Rival
{
    public required Racer Who; public required int Number;
    /// <summary>The effort they can hold for the whole of it, as a share of what the rider can.</summary>
    public float Holds, Phase;
    public float Metres, Speed, Across, Effort, Shelter, Turned; public double? Done; internal float Lane; internal (float Metres, float Across) From, To; internal bool Behind = false; internal double SaidAt = -100;
}

/// <summary>
/// A field of others on the same route. They have the rider's own legs, only a little weaker or stronger, so the same race is a race for everybody; they feel the same hills and wind,
/// sit in each other's slipstream and in the rider's, and spend their strength each in their own way. It knows nothing of screens.
/// </summary>
public sealed partial class Race
{
    public const float Dt = 0.1f;
    /// <summary>Metres a second to the side at most, away from a wall.</summary>
    const float Aside = 4;
    /// <summary>Two who only came along, and then the weakest and the strongest of a field, as shares of the effort that gold asks for over the same time.</summary>
    public const float Weakest = 0.80f, Strongest = 1.038f;
    /// <summary>A win makes the next field this much stronger, a bad day weaker; never more than so many steps.</summary>
    public const float Step1 = 0.008f; public const int MostUp = 6, MostDown = 8;
    readonly Track _track; readonly Roads _roads; readonly Mover _legs; float _left, _pace = 1; readonly float _together;
    public readonly Rival[] Field; public double Clock { get; private set; }
    /// <summary>Those who are not made up: the rider.</summary>
    public float Metres { get; private set; } public float Speed { get; private set; } public float Across { get; private set; } public double? Done { get; private set; }
    /// <summary>Somebody went past the rider, or was passed by them.</summary>
    public Action<Rival, bool>? Passed;

    /// <param name="hold">The effort that gold asks for here.</param><param name="form">Wins and bad days so far, <see cref="Step1"/> each.</param>
    public Race(Track track, Roads roads, in Mover legs, int riders, float hold, int form, ulong seed)
    {
        (_track, _roads, _legs) = (track, roads, legs); var dice = new Random((int)(seed ^ seed >> 32)); form = Math.Clamp(form, -MostDown, MostUp);
        var cast = Racer.All.OrderBy(_ => dice.Next()).Take(riders).ToArray(); var ranks = cast.OrderBy(c => c.Strength + dice.NextSingle() * 0.25f).ToList();
        Field = [.. cast.Select((c, i) => new Rival
        {
            Who = c, Number = i, Phase = dice.NextSingle() * 150, Metres = 1.5f + i / 2 * 1.8f, Across = i % 2 == 0 ? 0.6f : -0.4f, Lane = i % 2 == 0 ? 0.6f : -0.4f, Turned = dice.NextSingle() * 6,
            Holds = hold * (ranks.IndexOf(c) < 2 ? 0.72f + 0.04f * ranks.IndexOf(c) : Weakest + (Strongest - Weakest) * MathF.Pow(ranks.IndexOf(c) / MathF.Max(1, riders - 1), 0.7f)) + hold * ((dice.NextSingle() - 0.5f) * 0.02f + form * Step1),
        })];
        foreach (var r in Field) r.From = r.To = (r.Metres, r.Across);
        _together = Field.Average(r => r.Holds);
    }

    /// <summary>The effort they want at this moment. At first the whole field rides together, then the road sorts them.</summary>
    float Wants(Rival r, float slope)
    {
        float share = r.Metres / _track.Length, left = _track.Length - r.Metres, e = _together + (r.Holds - _together) * Math.Clamp((share - 0.12f) / 0.3f, 0, 1); e *= (slope < -0.02f ? 0.85f : 1);
        e *= r.Who.Temper switch
        {
            Temper.Climber => slope > 0.02f ? 1.02f : 0.99f,
            Temper.Sprinter => left < 250 ? 1.4f : 0.98f,
            Temper.Attacker => (Clock + r.Phase) % 150 < 22 ? 1.28f : 0.96f,
            Temper.Wheel => left < 150 ? 1.25f : 0.99f,
            Temper.Hothead => share < 0.3f ? 1.09f : share > 0.65f ? 0.95f : 1,
            _ => 1,
        };
        if (left < 200) e *= 1.12f;
        // a wheel is worth holding on to for a while
        if (r.Shelter is > 0.05f and < 0.6f && left > 200) e *= 1.05f;
        // whoever is far in front looks round and eases, whoever is far behind digs: a race stays one
        float gap = r.Metres - Metres; if (Done == null) e *= gap > 60 ? 0.96f : gap < -60 ? 1.03f : 1;
        return e;
    }

    /// <param name="metres">Where the rider is on the route.</param><param name="pace">How far all of them get in a second, as a share of what their legs give: less than 1 against mouse and keyboard. The clock is everybody's own.</param>
    public void Step(float dt, float metres, float speed, float across, float pace = 1)
    {
        (Metres, Speed, Across, _pace) = (metres, speed / pace, across, pace);
        if (Pack != null) { (Speed, _pace) = (speed, 1); Packed(dt, pace); return; }
        for (_left += dt; _left >= Dt - 1e-5f; _left -= Dt) Once();
    }
    /// <summary>Where one of them is just now: the race goes on in tenths of a second, the picture glides from where one step sees them next to where the following one does, without a jump and without being late.</summary>
    public (float Metres, float Turned, float Across) Seen(Rival r)
    {
        if (r.Done != null) return (r.Metres, r.Turned, r.Across); float on = Math.Clamp(_left / Dt, 0, 1);
        return (MathF.Min(float.Lerp(r.From.Metres, r.To.Metres, on), _track.Length), r.Turned + _left * Spins(r), float.Lerp(r.From.Across, r.To.Across, on));
    }
    /// <summary>Radians a second, of the cranks or of the stride.</summary>
    float Spins(Rival r) => r.Effort > 0.2f ? _legs.OnFoot ? 16.5f : 8.6f + r.Who.Strength : 0;
    /// <summary>All of them set off at the pace of whoever rolls over the line.</summary>
    public void Go(float speed) { if (Pack != null) { Sets(speed); return; } foreach (var r in Field) r.Speed = Math.Clamp(speed, _legs.OnFoot ? 1.5f : 4, _legs.OnFoot ? 4 : 9); }

    void Once()
    {
        Clock += Dt; Array.Sort(Field, (a, b) => b.Metres.CompareTo(a.Metres)); Span<float> shadows = stackalloc float[Field.Length + 1];
        for (int i = 0; i < Field.Length; i++)
        {
            var r = Field[i]; if (r.Done != null) continue;
            // the wheel in front, whose shadow they ride in, and who is beside them
            float near = float.MaxValue, its = 0, wheel = float.MaxValue, rolls = 0; int n = 0; float push = 0;
            void Look(float m, float x, float v, Span<float> s)
            {
                float gap = m - r.Metres; if (gap is > 0.05f and < 14) { s[n++] = Draft.Behind(gap - 1.5f + 0.01f, x - r.Across); if (gap < near && MathF.Abs(x - r.Across) < 0.75f) (near, its) = (gap, v); if (gap < wheel && MathF.Abs(x - r.Across) < 0.4f) (wheel, rolls) = (gap, v); }
                if (MathF.Abs(gap) < 1.7f && MathF.Abs(x - r.Across) < 0.8f) push += x > r.Across || x == r.Across && gap > 0 ? -1 : 1;
            }
            for (int k = Math.Max(0, i - 8); k < Math.Min(Field.Length, i + 4); k++) if (k != i && Field[k].Done == null) Look(Field[k].Metres, Field[k].Across, Field[k].Speed, shadows);
            if (Done == null) Look(Metres, Across, Speed, shadows);
            r.Shelter = _legs.OnFoot ? 0 : Draft.Together(shadows[..n]);

            var (at, ahead) = _track.At(r.Metres); float slope = _track.Slope(r.Metres); r.Effort += (Wants(r, slope) - r.Effort) * Dt / 1.5f;
            float v = _legs.Step(r.Speed, Dt, r.Effort, _track.Feels(r.Metres, _track.Ground(r.Metres), ahead, Track.Under(_roads, at), r.Speed, _legs.Mass, r.Shelter));
            // hardly faster than the wheel in front: stay on it and save something. Clearly faster: go round it
            var (left, right) = _track.Room(r.Metres); if (near < 2.6f && v > its && its > 1)
            {
                bool round = v - its > (r.Who.Temper == Temper.Wheel ? 0.8f : 0.4f) || _track.Length - r.Metres < 200; if (!round) v = MathF.Min(v, its + (near - 1.9f) * 0.4f); else push += r.Across > (right - left) / 2 ? -1 : 1;
            }
            // where an alley leaves no room beside it, a bike needs its own length behind the next
            if (wheel < 1.7f && rolls > 1) v = MathF.Min(v, rolls - (1.7f - wheel) * 1.2f);
            r.Speed = MathF.Max(v, 0.8f);
            float aside = Math.Clamp(r.Across + Math.Clamp(push * 1.1f + (push == 0 ? (r.Lane - r.Across) * 0.3f : 0), -1.4f, 1.4f) * Dt, -MathF.Min(left, 2.4f), MathF.Min(right, 2.4f));
            // where the way gets narrow they come in quickly, but nobody is suddenly somewhere else
            r.Across += Math.Clamp(aside - r.Across, -Aside * Dt, Aside * Dt);
            r.Metres += r.Speed * Dt * _legs.Roll * _pace; (r.From, r.To) = (r.To, (MathF.Max(r.To.Metres, r.Metres + r.Speed * Dt * _legs.Roll * _pace), r.Across)); /* a hard brake in an alley is no way back */ r.Turned += Dt * Spins(r);
            if (r.Metres >= _track.Length) { r.Done = Clock - (r.Metres - _track.Length) / (r.Speed * _legs.Roll * _pace); r.Metres = _track.Length; }
            if (Done != null) continue;
            bool behind = r.Metres < Metres - 0.7f || r.Behind && r.Metres < Metres + 0.7f; if (behind == r.Behind) continue; r.Behind = behind;
            if (Clock > 15 && Clock - r.SaidAt > 60) { r.SaidAt = Clock; Passed?.Invoke(r, behind); }
        }
    }

    /// <summary>From 1.</summary>
    public int Place => 1 + Field.Count(r => Done is { } d ? r.Done < d : r.Done != null || r.Metres > Metres);
    /// <summary>How much of the wind the others keep off the rider.</summary>
    public float Shelter
    {
        get { if (_legs.OnFoot) return 0; if (Pack != null) return 1 - You.Share; Span<float> s = stackalloc float[Field.Length]; int n = 0; foreach (var r in Field) if (r.Done == null && r.Metres > Metres) s[n++] = Draft.Behind(r.Metres - Metres - 1.49f, r.Across - Across); return Draft.Together(s[..n]); }
    }
    /// <summary>Everybody in the order of the road: null is the rider, and the seconds they are in front of the rider, below 0 behind.</summary>
    public List<(Rival? Who, float Ahead)> Order()
    {
        float v = MathF.Max(3, Speed) * _pace; var all = Field.Select(r => (Who: (Rival?)r, Ahead: r.Done is { } d ? (float)((Done ?? Clock) - d) + (Done == null ? (_track.Length - Metres) / v : 0) : (r.Metres - Metres) / v)).Append((null, 0)).ToList();
        all.Sort((a, b) => b.Ahead.CompareTo(a.Ahead)); return all;
    }
    /// <summary>The rider is there. The others ride on, on paper, so that the table has everybody in it.</summary>
    /// <param name="early">Seconds since they crossed the line within this step.</param>
    public void Finish(double early = 0) { Done = Clock - early; Metres = _track.Length; for (int i = 0; i < 36000 && Field.Any(r => r.Done == null); i++) Once(); }
    public List<(string Name, double Seconds, bool You)> Table() => [.. Field.Where(r => r.Done != null).Select(r => (r.Who.Name, r.Done!.Value, false)).Append(("", Done ?? 0, true)).OrderBy(r => r.Item2)];

    /// <summary>What a place pays on top of the ride, as a share of it.</summary>
    public static float Prize(int place, int riders) => place switch { 1 => 1, 2 => 0.6f, 3 => 0.4f, _ => place <= (riders + 2) / 2 ? 0.15f : 0 };
    public static int Medal(int place) => Math.Max(0, 4 - place);
    /// <summary>What a place does to the next field.</summary>
    public static int Form(int place, int riders) => place == 1 ? 1 : place > (riders + 1) * 2 / 3 ? -1 : 0;
    public static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
}
