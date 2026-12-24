namespace Rider.Rules;

/// <summary>What goes on by itself while somebody only rides: its name's sake, how far it is (0 to 1), and for a fight the health of both.</summary>
public readonly record struct Sideline(Doing Doing, Job? Job, Foe? Foe, float Done, float Mine, float Theirs, int Made);

/// <summary>
/// Work, fights and hunts that go on beside the ride. The rules are the same ones, and so is what comes out of them; only the hands are somebody else's: every pattern is ridden as it
/// asks, every blow but the odd one is met. The real legs decide how fast time passes there: whoever rides at a talk's pace gets on at the usual speed, whoever pushes gets on faster, and
/// when the legs rest, everything waits. For everybody outside the rider is riding.
/// </summary>
public sealed partial class Adventure
{
    /// <summary>What was begun last goes on by itself.</summary>
    public bool Aside { get; private set; }
    /// <summary>Set while something is begun that shall go on by itself.</summary>
    public bool ByItself;
    /// <summary>The game goes on by itself for now: nobody comes after the rider in the Wilderness, or the road would stop at every hunter.</summary>
    public bool Along;

    /// <summary>The effort the rules are told, and what it is worth. A groove that nobody watches stays shallower, and so jumping in pays a little more.</summary>
    /// <summary>What nobody lent a hand to teaches this much of what it teaches the hands.</summary>
    public const float Alone = 0.85f; float _alone = 1;
    const float Usual = 0.72f, Deepest = 0.6f; double _due; int _blow = -1; bool _meets;

    /// <summary>What goes on by itself now, or null.</summary>
    public Sideline? Sideline => !Aside ? null : _on switch
    {
        Doing.Working => new(_on, _work!.Job, null, MathF.Min(1, _work.Done), 1, 0, _work.Made),
        Doing.Hunting => new(_on, _hunt!.Prey, null, MathF.Min(1, _hunt.Phase == Stalk.Rest ? 0 : _hunt.Held / _hunt.Need), 1, 0, _hunt.Caught),
        Doing.Fighting => new(_on, null, _fight!.Foe, 1 - _fight.FoeHealth / _fight.Foe.Health, MathF.Max(0, _fight.Health / _fight.MaxHealth), _fight.FoeHealth / _fight.Foe.Health, 0),
        Doing.Hunted => new(_on, null, null, Math.Clamp(_chase!.Gap / Chase.Away, 0, 1), 1, 0, 0),
        Doing.Down => new(_on, null, null, 0, 0, 0, 0),
        _ => null,
    };
    /// <summary>The rider takes it into their own hands, in the middle of it. False when there is nothing to take.</summary>
    public bool TakeOver() { if (!Aside || _on is Doing.Riding or Doing.Down or Doing.Hunted) return false; Aside = false; if (_work != null) _work.Most = Held ? 0.75f : 1; return true; }
    /// <summary>Somebody comes after the rider, for a quest that asks for it. It is ridden away from by itself.</summary>
    public bool Flee() { if (Doing != Doing.Riding || Aside && _on != Doing.Riding) return false; Leave(); Aside = true; _chase = new(0.82f, 0.3f); _on = Doing.Hunted; News.Add(new(What.Hunted, "")); return true; }

    void Beside(float worth)
    {
        _alone = Alone;
        for (_due += worth / Ride.Worth(Usual); _due >= 1 && Aside; _due--)
        {
            float usual = Ride.Worth(Usual);
            switch (_on)
            {
                case Doing.Working: Toil(Rides(_work!.Way.At(_work.Time)), usual); break;
                case Doing.Hunting: var (low, high) = _hunt!.Band; var p = new Pedal((low + high) / 2, 85); Stalking(p, Ride.Worth(p.Effort)); break;
                case Doing.Fighting: Battle(Stands(_fight!), usual); break;
                case Doing.Hunted:
                    _chase!.Step(new(1, 90), Ride.Worth(_chase.Against + 0.15f)); if (_chase.Won == null) break;
                    _on = Doing.Riding; News.Add(new(What.Escaped)); Learn(Skill.Agility, Levels.Rate(Hero[Skill.Agility]) * 2); Tell(Aim.Chase, "hunter"); break;
                case Doing.Down: Down -= Ride.Dt; if (Down <= 0) _on = Doing.Riding; break;
            }
        }
        _alone = 1; if (_on == Doing.Riding) _due = 0;
    }
    static Pedal Rides(Stretch s) => new((s.Low + MathF.Min(s.High, s.Low + 0.3f)) / 2, s.To == 0 ? 85 : (s.From + s.To) / 2f);
    /// <summary>Somebody who knows how: the style as it wants to be ridden, blows met when they are called, one in five missed.</summary>
    Pedal Stands(Fight f)
    {
        int blow = f.Met + f.Missed; if (blow != _blow) (_blow, _meets) = (blow, Roll() > 0.2f);
        var p = f.Style switch { Style.Melee => new Pedal(0.95f, 80), Style.Ranged => new Pedal(0.75f, 100), _ => new Pedal(0.78f, 85) };
        if (f.Spirit >= 1) p = p with { Special = true };
        if (!_meets || f.Until > Fight.Warned) return p;
        if (Fight.Test(f.Next) is var (ask, _)) return Rides(ask) with { Special = p.Special };
        return f.Next switch { Blow.SweepLeft when f.Until < 1 => p with { Steer = 1 }, Blow.SweepRight when f.Until < 1 => p with { Steer = -1 }, Blow.Ease when f.Until < 1.2f => p with { Effort = 0.1f }, _ => p };
    }
}
