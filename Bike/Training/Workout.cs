using System.Globalization;
using System.Xml.Linq;

namespace Rider.Bike.Training;

/// <summary>One stretch of a workout. Efforts are shares of one-hour power.</summary>
/// <param name="To">Where it ends when it climbs or falls; the same as <paramref name="From"/> when it is even.</param>
/// <param name="Cadence">Turns a minute asked for, 0 for as you like.</param>
/// <param name="Free">No fixed power: ride as hard as you want to.</param>
public readonly record struct Block(float From, float To, float Seconds, float Cadence = 0, bool Free = false, string Say = "")
{
    public float At(float second) => From + (To - From) * Math.Clamp(second / Math.Max(Seconds, .001f), 0, 1);
}

public enum Aim { Easy, Endurance, Tempo, Threshold, Hard, Sprint, Test }

public sealed record Workout(string Name, string About, Aim Aim, IReadOnlyList<Block> Blocks)
{
    public float Seconds => Blocks.Sum(b => b.Seconds);
    /// <summary>How much it takes out of somebody: an hour at one-hour power is 100.</summary>
    public float Load
    {
        get { var m = new Strain(); foreach (var b in Blocks) for (var s = 0; s < b.Seconds; s++) m.Second(b.Free ? .7f : b.At(s)); return m.Load; }
    }

    /// <summary>Reads a workout file as other programs write it: .zwo, .erg or .mrc.</summary>
    /// <param name="ftp">Needed for .erg, which is in watts.</param>
    public static Workout Read(string text, string name, float ftp)
    {
        if (text.AsSpan().TrimStart('\uFEFF').TrimStart().StartsWith("<")) return Zwo(text.TrimStart('\uFEFF'), name);
        var watts = text.Contains("MINUTES WATTS", StringComparison.OrdinalIgnoreCase); var blocks = new List<Block>(); var inside = false; (float at, float value)? last = null;
        foreach (var line in text.Split('\n').Select(l => l.Trim()))
        {
            if (line.StartsWith("[COURSE DATA]", StringComparison.OrdinalIgnoreCase)) { inside = true; continue; }
            if (line.StartsWith("[END COURSE DATA]", StringComparison.OrdinalIgnoreCase)) break;
            var p = line.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries);
            if (!inside || p.Length < 2 || !float.TryParse(p[0], CultureInfo.InvariantCulture, out var minute) || !float.TryParse(p[1], CultureInfo.InvariantCulture, out var v)) continue;
            v = v / (watts ? ftp : 100);
            if (last is { } l && minute > l.at) blocks.Add(new(Fair(l.value), Fair(v), (minute - l.at) * 60));
            last = (minute, v);
        }
        return Checked(new(name, "", Aim.Endurance, blocks));
    }

    static Workout Zwo(string text, string name)
    {
        XElement x;
        try { x = XDocument.Parse(text).Root!; } catch (System.Xml.XmlException e) { throw new FormatException("This is not a workout file: " + e.Message); }
        static float N(XElement e, string a, float otherwise = 0) => float.TryParse(e.Attribute(a)?.Value, CultureInfo.InvariantCulture, out var v) && float.IsFinite(v) ? v : otherwise;
        static string Say(XElement e) => e.Elements().FirstOrDefault(t => t.Name.LocalName.Equals("textevent", StringComparison.OrdinalIgnoreCase))?.Attribute("message")?.Value ?? "";
        var blocks = new List<Block>();
        foreach (var e in x.Element("workout")?.Elements() ?? [])
        {
            float s = N(e, "Duration"), lo = Fair(N(e, "PowerLow", N(e, "Power"))), hi = Fair(N(e, "PowerHigh", N(e, "Power"))), rpm = N(e, "Cadence");
            switch (e.Name.LocalName)
            {
                case "Warmup" or "Ramp" or "Cooldown": blocks.Add(new(lo, hi, s, rpm, false, Say(e))); break; // a cooldown's "low" is where it starts
                case "SteadyState": blocks.Add(new(Fair(N(e, "Power", (lo + hi) / 2)), Fair(N(e, "Power", (lo + hi) / 2)), s, rpm, false, Say(e))); break;
                case "IntervalsT":
                    for (var i = 0; i < Math.Clamp((int)N(e, "Repeat", 1), 1, 200); i++)
                    {
                        float on = Fair(N(e, "OnPower", (N(e, "PowerOnLow") + N(e, "PowerOnHigh")) / 2)), off = Fair(N(e, "OffPower", (N(e, "PowerOffLow") + N(e, "PowerOffHigh")) / 2));
                        blocks.Add(new(on, on, N(e, "OnDuration"), rpm, false, i == 0 ? Say(e) : "")); blocks.Add(new(off, off, N(e, "OffDuration"), N(e, "CadenceResting")));
                    }
                    break;
                case "FreeRide" or "MaxEffort": blocks.Add(new(0, 0, s, rpm, true, Say(e))); break;
            }
        }
        return Checked(new(x.Element("name")?.Value is { Length: > 0 } n ? n : name, x.Element("description")?.Value ?? "", Aim.Endurance, blocks));
    }
    static float Fair(float v) => float.IsFinite(v) ? Math.Clamp(v, 0, 3) : 0;
    static Workout Checked(Workout w)
    {
        w = w with { Blocks = [.. w.Blocks.Where(b => b.Seconds is > 0 and <= 36000)] };
        return w.Blocks.Count == 0 ? throw new FormatException("There is no riding in this workout.") : w;
    }
}

/// <summary>Riding a workout. Waits while the rider does, and turns what the block wants into what the trainer is asked.</summary>
public sealed class WorkoutRun(Workout workout)
{
    readonly float[] inside = new float[workout.Blocks.Count], ridden = new float[workout.Blocks.Count];
    float still;
    public Workout Workout => workout;
    public int Index { get; private set; }
    /// <summary>Seconds into this block.</summary>
    public float At { get; private set; }
    public bool Waiting { get; private set; } = true;
    public bool Paused { get; set; }
    public bool Done => Index >= workout.Blocks.Count;
    /// <summary>Everything a bit harder or easier, the rider's choice during the ride.</summary>
    public float Bias { get; private set; } = 1;
    /// <summary>Off: the rider holds the power with gears and legs, and the road is felt.</summary>
    public bool Fixed { get; set; } = true;
    public Block Block => Done ? default : workout.Blocks[Index];
    public float Target => Done || Block.Free ? 0 : Block.At(At) * Bias;
    public float Left => Done ? 0 : Block.Seconds - At;

    public void Harder(float by) => Bias = Math.Clamp(Bias + by, .5f, 1.3f);
    public void Skip() { if (!Done) { Index++; At = 0; } }
    public void Back() { if (At < 5 && Index > 0) Index--; At = 0; }

    public void Step(float dt, in BikeNow b)
    {
        if (Done || Paused) return;
        still = b.Pedalling ? 0 : still + dt;
        Waiting = still > 3 || Waiting && !b.Pedalling;
        if (Waiting) return;
        while (dt > 0 && !Done)
        {
            var d = Math.Min(dt, Left); var want = Target;
            // a few seconds at the start of a block are for getting there, and nobody holds a number exactly
            if (At > 4 || Block.Seconds <= 12) { ridden[Index] += d; if (Block.Free ? b.Pedalling : MathF.Abs(b.Effort - want) <= MathF.Max(.07f, want * .08f)) inside[Index] += d; }
            At += d; dt -= d;
            if (Left <= 1e-4f) { Index++; At = 0; }
        }
    }

    /// <summary>The share of this block ridden as asked.</summary>
    public float Kept(int block) => ridden[block] > 0 ? inside[block] / ridden[block] : 0;
    /// <summary>The same for the whole workout; skipped blocks count as not ridden.</summary>
    public float Score { get { float a = 0, all = 0; for (var i = 0; i < inside.Length; i++) { a += Kept(i) * workout.Blocks[i].Seconds; all += workout.Blocks[i].Seconds; } return a / all; } }

    /// <summary>What to ask the trainer for, given the road the rider is on.</summary>
    public BikeAsk Ask(in BikeAsk road) => Done || Waiting || Paused || Block.Free || !Fixed ? road : road with { FixedEffort = Target };
}

/// <summary>A mean of effort that counts hard minutes more, and what a ride took out of the rider.</summary>
public sealed class Strain
{
    readonly float[] last = new float[30]; int n; double sum, fourth; long count;
    public void Second(float effort)
    {
        effort = RideModel.Clean(effort, 0, 12); sum += effort - last[n % 30]; last[n % 30] = effort; n++;
        var mean = Math.Max(0, sum / Math.Min(n, 30)); fourth += mean * mean * mean * mean; count++;
    }
    public float Weighted => count == 0 ? 0 : (float)Math.Pow(fourth / count, .25);
    public float Load => count / 36f * Weighted * Weighted;
}
