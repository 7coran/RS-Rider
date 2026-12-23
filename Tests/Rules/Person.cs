using Rider.Rules;
namespace Rider.Tests;

/// <summary>
/// Somebody on a trainer who has never heard of the numbers inside: they follow what the screen asks, a second late, unsteadily, and tire.
/// </summary>
/// <param name="Usual">The effort they like to ride at when nothing is asked, 0.6 for a relaxed evening, 0.8 for somebody who trains.</param>
/// <param name="Care">How much of what is asked they do: 1 always, 0.7 for somebody who watches a film meanwhile.</param>
/// <param name="feet">Jogs in front of a camera, which sees less exactly than a trainer: effort wavers more, and strides and knees come a little later.</param>
sealed class Person(string name, float usual, float care, int seed, bool feet = false)
{
    public readonly string Name = name;
    public float Usual => usual;
    /// <summary>The same kind of person with luck of their own, so that fights can be played side by side and none depends on those before it.</summary>
    public Person Again(int turn) => new(name, usual, care, seed * 1000 + turn, feet);
    readonly Random _dice = new(seed);
    float _effort = usual, _cadence = 85, _knees = 0.25f, _steer, _wobble, _band = usual;
    bool _heeds = true; double _known; object? _last;

    public Pedal Next(Adventure a)
    {
        float want = usual, legs = feet ? 80 : 85, knees = 0.25f, steer = 0;
        float hard = MathF.Sqrt(usual / 0.72f), k = a.Grade.Asks;      // what the screen shows is a share of Elite
        if (a.Session.Seconds < 300) { want = MathF.Min(want, 0.55f); }
        switch (a.Doing)
        {
            case Doing.Working:
                var s = a.Work!.Way.At(Math.Max(0, a.Work.Time));
                New(s, 0.9);
                if (_heeds) { want = (s.Low + s.High) / 2 * k; if (!feet) legs = s.To > 0 ? (s.From + s.To) / 2 : 85; else if (s.Legs == Legs.Heavy) knees = 0.72f; else if (s.Legs == Legs.Quick) legs = 91; }
                break;
            case Doing.Fighting:
                var f = a.Fight!;
                want = f.Style switch { Style.Melee => MathF.Max(usual * k, 0.93f * k * MathF.Min(1, hard)), Style.Ranged => usual * k * 0.98f, _ => usual * k };
                legs = f.Style == Style.Ranged ? feet ? 89 : 96 : legs; if (f.Style == Style.Melee) knees = 0.65f;
                if (f.Until < Fight.Warned)
                {
                    New((f.Next, f.Met + f.Missed), 0.7);
                    if (_heeds && Now(a)) { if (f.Next == Blow.Ease && f.Until < Fight.Window + 0.4f) want = 0.15f; else if (Fight.Test(f.Next) is var (ask, _))
                    {
                        want = f.Next == Blow.Break ? 1.2f * k : f.Next == Blow.Brace ? 0.87f * k : f.Next == Blow.Gust ? 1.02f * k : MathF.Max(want, 0.85f * k);
                        if (ask.Legs == Legs.Heavy) { legs = 62; knees = 0.75f; } else if (ask.Legs == Legs.Quick) legs = feet ? 94 : 106;
                    } else if (f.Next == Blow.SweepLeft) steer = 0.8f; else if (f.Next == Blow.SweepRight) steer = -0.8f; }
                }
                if (f.CanFinish && care > 0.8f) want = 1.4f * k;
                break;
            case Doing.Hunting:
                var h = a.Hunt!; New((h.Phase, h.Call), 1.0);
                if (_heeds && Now(a)) _band = (h.Band.Low + h.Band.High) / 2 * k;
                else if (!_heeds) _band = usual;
                want = _band;
                break;
            case Doing.Hunted: want = MathF.Max(usual, 1.02f * MathF.Min(1.08f, hard)) * k; break;
            case Doing.Down: want = 0.4f; break;
        }
        // legs follow in about a second, and the trainer reports them a little late
        _wobble += (-_wobble * 0.5f + ((float)_dice.NextDouble() - 0.5f) * (feet ? 0.45f : 0.35f)) * Ride.Dt * 2;
        _effort += (want - _effort) * Ride.Dt / 0.45f;
        _cadence += (legs - _cadence) * Ride.Dt / 1.2f;
        _knees += (knees * (1 + _wobble) - _knees) * Ride.Dt / 0.6f;
        _steer = steer;
        return new(MathF.Max(0, _effort * (1 + _wobble)), _cadence + 6 * _wobble, _steer, OnFoot: feet, Knees: feet ? Math.Clamp(_knees, 0, 1) : 0);
        void New(object what, double after) { if (what.Equals(_last)) return; (_last, _heeds, _known) = (what, _dice.NextDouble() < care, a.Session.Seconds + after); }
        bool Now(Adventure b) => b.Session.Seconds >= _known;
    }
}
