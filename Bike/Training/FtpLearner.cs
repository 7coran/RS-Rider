namespace Rider.Bike.Training;

/// <summary>
/// Learns one-hour power from ordinary riding. Every ride sets best averages over three to sixty minutes; what somebody held for five minutes says what they could hold
/// for an hour, once the part that comes from the short-lived reserve is taken off. It goes up at once when riding proves more, and comes down slowly when weeks go by without proof.
/// </summary>
public sealed class FtpLearner
{
    static readonly int[] Spans = [180, 300, 480, 720, 1200, 1800, 3600];
    readonly float[] seconds = new float[3600]; // one a second, the last hour
    readonly double[] sums = new double[Spans.Length];
    int count; float carry; double sum; float part;
    RiderProfile rider;

    public FtpLearner(RiderProfile rider) { this.rider = rider; Ftp = rider.Ftp; }
    /// <summary>0 until riding has shown something.</summary>
    public float Ftp { get; private set; }
    /// <summary>What this ride alone proves.</summary>
    public float Proven { get; private set; }
    public void Set(RiderProfile r) { rider = r; Ftp = r.Ftp; }
    /// <summary>A new ride.</summary>
    public void Begin() { count = 0; carry = 0; sum = 0; part = 0; Proven = 0; Array.Clear(sums); }

    public void Step(float dt, float watts, bool signal)
    {
        // a hole in the signal counts as rest, so it can never prove anything
        if (!signal) watts = 0;
        while (dt > 0)
        {
            var d = Math.Min(dt, 1 - carry); sum += watts * d; carry += d; dt -= d;
            if (carry < .9999f) break;
            Second((float)sum); carry = 0; sum = 0;
        }
    }

    void Second(float w)
    {
        for (var i = 0; i < Spans.Length; i++)
        {
            var n = Spans[i];
            sums[i] += w; if (count >= n) sums[i] -= seconds[(count - n) % 3600];
            if (count + 1 < n) continue;
            // the reserve is taken as a large one, so a strong sprinter is not told they are a strong hour rider
            var says = (float)(sums[i] / n) - rider.ReserveJoules / n;
            if (n == 3600) says = (float)(sums[i] / n);
            if (says > Proven) Proven = says;
        }
        seconds[count % 3600] = w; count++;
        var now = rider.FtpInUse;
        // up at most one percent every ten seconds: nothing in the game jumps, and one wrong minute from a meter does little
        if (Proven > now && ++part >= 10) { part = 0; Ftp = Math.Min(Proven, now * 1.01f); rider = rider with { Ftp = Ftp }; }
    }

    /// <summary>What a fitness test found: taken as it is, up or down.</summary>
    public void Tested(float ftp) { if (ftp is < 40 or > 550 || !float.IsFinite(ftp)) return; Ftp = ftp; rider = rider with { Ftp = ftp }; }

    /// <summary>Called once at the start of a ride. After three weeks without proof near the old value it slips by one percent a week, at most a tenth.</summary>
    public static float Rested(float ftp, double daysSinceProof) => daysSinceProof <= 21 ? ftp : ftp * (1 - Math.Min(.10f, (float)(daysSinceProof - 21) / 7 * .01f));
}
