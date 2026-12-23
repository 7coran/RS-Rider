namespace Rider.Bike;

/// <summary>
/// One minute that shows whether the trainer does what it is told: it goes flat, then up a hill, then flat, then holds a power, and compares. The rider only pedals evenly.
/// Everything asked for passes the <see cref="Guard"/> as always.
/// </summary>
public sealed class Tryout
{
    public enum Verdict : byte { Waiting, Now, Good, Bad }
    static readonly (string Name, string Say, float Seconds)[] s_parts =
        [("Your legs are seen", "Pedal easily and evenly", 10), ("It makes a hill", "Keep the same rhythm. It gets heavier", 16), ("It lets go again", "Same rhythm. It gets light", 12), ("It holds a power", "Just keep turning", 20)];
    public const float Hill = .025f, Held = .5f;
    readonly Verdict[] is_ = [Verdict.Now, 0, 0, 0]; readonly string[] found = ["", "", "", ""];
    float at, sum, count, flat, hill; int part;
    public int Part => part; public bool Done => part >= s_parts.Length;
    public bool AllGood => is_.All(v => v == Verdict.Good);
    public string Say => Done ? AllGood ? "All of it works." : "Something is missing, see above." : Idle ? "Start pedalling" : s_parts[part].Say;
    public float Left => Done ? 0 : s_parts[part].Seconds - at;
    public bool Idle { get; private set; } = true;
    public IEnumerable<(string Name, Verdict Is, string Found)> Lines => s_parts.Select((p, i) => (p.Name, is_[i], found[i]));

    public BikeAsk Ask => part switch { 1 => BikeAsk.Exactly(Hill), 3 => BikeAsk.Fixed(Held), _ => BikeAsk.Exactly(0) };

    public void Step(float dt, in BikeNow b)
    {
        if (Done) return;
        Idle = !b.Pedalling; if (Idle) return;
        at += dt; var p = s_parts[part];
        // the last seconds of each part count, once everything has settled
        if (at > p.Seconds - 5) { sum += part == 3 ? b.Watts : Pull(b) * dt; count += part == 3 ? 1 : dt; }
        if (at < p.Seconds) return;
        float mean = count > 0 ? sum / count : 0; bool good; string say;
        switch (part)
        {
            case 0: flat = mean; good = b.Watts > 0 && (b.Live & Parts.Power) != 0; say = good ? $"{b.Watts:0} W" + ((b.Live & Parts.Cadence) != 0 ? $", {b.Cadence:0} rpm" : ", no cadence") + (b.RealGear > 0 ? $", gear {b.RealGear:0.0}" : "") : "No power is told"; break;
            case 1: hill = mean; good = hill > flat * 1.25f; say = flat > 0 ? $"{(hill / flat - 1) * 100:+0;-0}% heavier" : ""; break;
            case 2: good = mean < hill * .85f; say = hill > 0 ? $"{(1 - mean / hill) * 100:0}% lighter" : ""; break;
            default: float want = Held * b.Ftp; good = MathF.Abs(mean - want) < MathF.Max(12, want * .12f); say = $"{mean:0} W, asked for {want:0}"; break;
        }
        (is_[part], found[part]) = (good ? Verdict.Good : Verdict.Bad, say); part++; (at, sum, count) = (0, 0, 0); if (!Done) is_[part] = Verdict.Now;
    }
    /// <summary>Force at the wheel where its speed is known, at the cranks otherwise.</summary>
    static float Pull(in BikeNow b) => b.Watts / (b.WheelSpeed > 1 ? b.WheelSpeed : MathF.Max(b.Cadence, 30) / 60);
}
