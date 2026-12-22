namespace Sapien.Engine;

/// <summary>Remembers what each step of each frame took, to tell what the slowest hundredth of a measured run spent its time on: the averages hide it.</summary>
sealed class SlowFrames(int steps)
{
    readonly float[] _all = new float[400000 * steps];
    int _frames;

    public void Clear() => _frames = 0;

    public void Add(ReadOnlySpan<double> took)
    {
        if ((_frames + 1) * steps > _all.Length) return;
        for (int i = 0; i < steps; i++) _all[_frames * steps + i] = (float)took[i];
        _frames++;
    }

    public static string Columns(IEnumerable<string> names) => string.Join(",", names.Select(s => "slow_" + s.Replace(' ', '_') + "_us"));

    /// <summary>What each step took on average in the hundredth of the frames that took the card longest, in millionths of a second.</summary>
    public string Means()
    {
        var worst = Enumerable.Range(0, _frames).OrderByDescending(f => { float sum = 0; for (int i = 0; i < steps; i++) sum += _all[f * steps + i]; return sum; }).Take(Math.Max(1, _frames / 100)).ToArray();
        return string.Join(",", Enumerable.Range(0, steps).Select(i => worst.Length == 0 ? "" : (worst.Average(f => _all[f * steps + i]) * 1000).ToString("0")));
    }
}
