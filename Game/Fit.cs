namespace Rider.Game;

/// <summary>
/// Finds out once for each card and screen whether the card keeps up. One that is slower than 45 FPS draws fewer pixels from the next start on, and the frames before
/// fill in the rest; the game starts again by itself for that when it is still on the first page.
/// </summary>
public sealed class Fit(Old.Wants wants, string card, bool asked)
{
    const double Slow = 1000 / 45d, Wish = 1000 / 70d, Settle = 4, Look = 3;
    bool _done = asked || wants.FitFor == card; double _time, _sum; int _count; string? _told;
    /// <summary>Another start would run better.</summary>
    public bool Again { get; private set; }
    /// <summary>What to tell a rider who is under way already, once.</summary>
    public string? Told { get { var t = _told; _told = null; return t; } }

    /// <param name="took">Milliseconds the card worked on a picture; 0 when it didn't say.</param>
    public void Frame(double took, float dt)
    {
        if (_done || (_time += dt) < Settle) return;
        if (took > 0) { _sum += took; _count++; }
        if (_time < Settle + Look || _count < 5) return;
        _done = true; took = _sum / _count; wants.FitFor = card; float share = Share(took); Sapien.Core.Log.Say($"{took:0.0} ms a picture on the card: draws {share:0.##} of the width");
        if (share < wants.Share) { wants.Share = share; Again = true; _told = "Your graphics card is a little slow for the whole picture. From the next start it draws fewer pixels. Settings can change that."; }
    }
    /// <summary>The work goes with the number of pixels, more or less.</summary>
    public static float Share(double took) => took <= Slow ? 1 : (float)Math.Clamp(Math.Floor(Math.Sqrt(Wish / took) * 20) / 20, 0.5, 1);
}
