using Rider.Rules;
namespace Rider.Tests;

/// <summary>
/// Somebody on a trainer who has never heard of the numbers inside: they follow what the screen asks, a second late, unsteadily, and tire.
/// </summary>
/// <param name="Usual">The effort they like to ride at when nothing is asked, 0.6 for a relaxed evening, 0.8 for somebody who trains.</param>
/// <param name="Care">How much of what is asked they do: 1 always, 0.7 for somebody who watches a film meanwhile.</param>
sealed class Person(string name, float usual, float care, int seed)
{
    public readonly string Name = name;
    public float Usual => usual;
    readonly Random _dice = new(seed);
    float _effort = usual, _cadence = 85, _steer, _wobble;
    bool _heeds = true; double _known; object? _last;

    public Pedal Next(Adventure a)
    {
        float want = usual, legs = 85, steer = 0;
        float hard = MathF.Sqrt(usual / 0.72f);
        if (a.Session.Seconds < 300) { want = MathF.Min(want, 0.55f); }
        switch (a.Doing)
        {
            case Doing.Working:
                var s = a.Work!.Way.At(Math.Max(0, a.Work.Time));
                New(s, 0.9);
                if (_heeds) { want = (s.Low + s.High) / 2 * a.Hard; legs = s.To > 0 ? (s.From + s.To) / 2 : 85; }
                break;
            case Doing.Fighting:
                var f = a.Fight!;
                want = f.Style switch { Style.Melee => MathF.Max(usual, 0.93f * MathF.Min(1, hard)), Style.Ranged => usual * 0.98f, _ => usual };
                legs = f.Style == Style.Ranged ? 96 : 85;
                if (f.Until < Fight.Warned)
                {
                    New((f.Next, f.Met + f.Missed), 0.7);
                    if (_heeds && Now(a)) { if (f.Next == Blow.Ease && f.Until < Fight.Window + 0.4f) want = 0.15f; else if (f.Next == Blow.Break) want = 1.2f; else if (f.Next == Blow.SweepLeft) steer = 0.8f; else if (f.Next == Blow.SweepRight) steer = -0.8f; }
                }
                if (f.CanFinish && care > 0.8f) want = 1.4f;
                break;
            case Doing.Hunted: want = MathF.Max(usual, 1.02f * MathF.Min(1.08f, hard)); break;
            case Doing.Down: want = 0.4f; break;
        }
        // legs follow in about a second, and the trainer reports them a little late
        _wobble += (-_wobble * 0.5f + ((float)_dice.NextDouble() - 0.5f) * 0.35f) * Ride.Dt * 2;
        _effort += (want - _effort) * Ride.Dt / 0.45f;
        _cadence += (legs - _cadence) * Ride.Dt / 1.2f;
        _steer = steer;
        return new(MathF.Max(0, _effort * (1 + _wobble)), _cadence + 6 * _wobble, _steer);
        void New(object what, double after) { if (what.Equals(_last)) return; (_last, _heeds, _known) = (what, _dice.NextDouble() < care, a.Session.Seconds + after); }
        bool Now(Adventure b) => b.Session.Seconds >= _known;
    }
}
