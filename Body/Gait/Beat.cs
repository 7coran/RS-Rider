namespace Rider.Body.Gait;

/// <summary>
/// Walking and jogging as the upper body shows them, for when the legs are out of the picture. With every step head, shoulders and hips rise and fall once, and with every second step they sway over and back:
/// up and down has the beat of the steps, side to side half of it. Hardly anything else that people do in front of a screen does both at once, so small movements are enough: a quiet walk moves the head by two centimetres.
/// Looks at the last two seconds, ten times a second.
/// </summary>
public sealed class Beat
{
    const int N = 60, Quickest = 7, Slowest = 28; const float Tick = 1 / 30f;
    /// <summary>How alike the beats have to be to start (twice running), and to go on. A perfect walk is 2, no beat at all is 0.</summary>
    public float Start = 1, Stay = .5f;
    /// <summary>Less than this is the tracker's own trembling. In trunk lengths.</summary>
    public float Least = .009f;

    /// <summary>A bounce as far as this is a jog.</summary>
    const float Jump = .025f;

    readonly float[] up = new float[N], side = new float[N], u = new float[N], v = new float[N]; readonly float[] score = new float[Slowest + 1];
    double last = double.NaN, next; float lastUp, lastSide; int kept, head, since, sure;
    /// <summary>Steps a minute, 0 for none.</summary>
    public float Rate => Period > 0 ? 60 / Period : 0;
    /// <summary>Seconds from one step to the next, 0 while nobody walks.</summary>
    public float Period { get; private set; }
    /// <summary>How clear the beat is just now, up to 2.</summary>
    public float Clear { get; private set; }
    /// <summary>How far the body goes up and down, in trunk lengths.</summary>
    public float Size { get; private set; }

    /// <param name="high">How high the body is, in trunk lengths.</param>
    /// <param name="aside">How far to one side, the same.</param>
    public void See(double time, float high, float aside)
    {
        if (double.IsNaN(last) || time - last is < 0 or > .4) { Forget(); last = time; next = time; }
        // whatever the camera's pace, the beat is looked for in even steps of time
        var gap = time - last;
        for (; next <= time; next += Tick)
        {
            var k = gap <= 0 ? 1 : (float)Math.Clamp((next - last) / gap, 0, 1); up[head] = lastUp + (high - lastUp) * k; side[head] = lastSide + (aside - lastSide) * k; if (kept == 0) { up[head] = high; side[head] = aside; }
            head = (head + 1) % N; kept = Math.Min(kept + 1, N); if (++since >= 3 && kept == N) { since = 0; Look(); }
        }
        (last, lastUp, lastSide) = (time, high, aside);
    }

    void Look()
    {
        var size = Even(up, u); Even(side, v); Size = size;
        var best = Quickest;
        for (var t = Quickest; t <= Slowest; t++)
        {
            // one step later the body is as high again, but on the other side; two steps later on the same side
            var sway = -Alike(v, t); score[t] = Alike(u, t) + (2 * t <= N - 16 ? (sway + Alike(v, 2 * t)) / 2 : sway); if (score[t] > score[best]) best = t;
        }
        Clear = score[best];
        // whoever runs straight up and down hardly sways, but bounces so far that the bounce alone will do. Slower movements, a squat or a bow, are no beat: they are only alike over short times
        if (Clear < Start && size > Jump)
            for (var t = Quickest + 1; t < Slowest; t++) { var a = Alike(u, t); if (a > .8f && a > Alike(u, t - 1) && a >= Alike(u, t + 1)) { best = t; Clear = Start + a - .8f; break; } }
        // every third fast step looks like a slow one as well: when the body is as high again after a third or half of the time, that was the step
        foreach (var part in (ReadOnlySpan<int>)[3, 2])
        {
            var t = (best + part / 2) / part; if (t < Quickest) continue;
            if (t > Quickest && Alike(u, t - 1) > Alike(u, t)) t--; else if (Alike(u, t + 1) > Alike(u, t)) t++;
            if (Alike(u, t) > .4f && Alike(u, t) > .65f * Alike(u, best)) { best = t; break; }
        }
        var still = Lately(u) < .4f * size;
        if (size < Least || still || Clear < (Period > 0 ? Stay : Start)) { sure = 0; Period = 0; return; }
        if (Period == 0 && ++sure < 2) return;
        // between two ticks, by the neighbours
        var at = (float)best; if (best is > Quickest and < Slowest) { float a = score[best - 1], b = score[best + 1], d = a - 2 * Clear + b; if (d < -1e-4f) at += Math.Clamp((a - b) / (2 * d), -.5f, .5f); }
        Period = at * Tick;
    }

    /// <summary>In order of time, without the slope and the middle. Returns how far it swings.</summary>
    float Even(float[] from, float[] into)
    {
        float sum = 0, lean = 0, all = 0; const float mid = (N - 1) / 2f; for (var i = 0; i < N; i++) { var x = into[i] = from[(head + i) % N]; sum += x; lean += (i - mid) * x; all += (i - mid) * (i - mid); }
        sum /= N; lean /= all; var s = 0f; for (var i = 0; i < N; i++) { into[i] -= sum + (i - mid) * lean; s += into[i] * into[i]; }
        return MathF.Sqrt(s / N);
    }
    static float Alike(float[] x, int later) { float ab = 0, aa = 1e-9f, bb = 1e-9f; for (var i = later; i < N; i++) { float a = x[i], b = x[i - later]; ab += a * b; aa += a * a; bb += b * b; } return ab / MathF.Sqrt(aa * bb); }
    /// <summary>How far it swings in the last two thirds of a second.</summary>
    static float Lately(float[] x) { const int n = 18; float m = 0, s = 0; for (var i = N - n; i < N; i++) m += x[i]; m /= n; for (var i = N - n; i < N; i++) s += (x[i] - m) * (x[i] - m); return MathF.Sqrt(s / n); }

    public void Forget() { kept = head = since = sure = 0; Period = Clear = Size = 0; last = double.NaN; }
}
