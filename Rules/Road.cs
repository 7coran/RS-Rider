namespace Rider.Rules;

/// <summary>Seconds of ordinary lessons, for the skills the road teaches beside Agility.</summary>
public readonly record struct Lessons(double Strength, double Hitpoints, double Defence, double Attack);

/// <summary>
/// What riding itself teaches, by how it is ridden: climbing Strength, steady riding Hitpoints, a held tempo Defence and sprints Attack. Agility comes with every metre and
/// is counted in <see cref="Adventure.Step"/>. All together it is about 40% of what a job teaches in the same time, shared out, so that quests, fights and jobs stay
/// the better way and an hour of nothing but riding still gets somebody on. The one place for these numbers.
/// </summary>
public sealed class Road
{
    /// <summary>Where somebody stops chatting along: tempo, up to and over what they can hold for an hour. And where a sprint begins.</summary>
    public const float Tempo = 0.76f, Sprint = Ride.Push;
    /// <summary>Of a job's lesson: steady riding, a held tempo, and what goes on teaching Hitpoints while something else is learnt.</summary>
    public const float Steady = 0.24f, Holding = 0.35f, Beside = 0.08f;
    /// <summary>Sprints are short, so a second of one is worth more than a second of work. Only fresh legs learn from it: half a minute, and every second comes back in ten.</summary>
    public const float Sprinting = 2.4f, Fresh = 30, Back = 1 / 10f;
    /// <summary>A tempo teaches once it was held this long, and a short dip (a corner, a sip) is forgiven.</summary>
    public const float Held = 60, Forgives = 20;
    /// <summary>Seconds of a job's lesson in Strength for every metre up: 300 m in an hour are six minutes.</summary>
    public const float Up = 1.2f;

    /// <summary>In the adventure the road pays this much of it: its fights and jobs teach the same skills, and the way to them shouldn't do their work.</summary>
    public const float Afield = 0.3f;

    // legs waver and trainers flicker: what counts is the last second or two
    float _effort, _held, _fresh = Fresh;

    /// <param name="p">Measured against the difficulty already, as everything is.</param>
    /// <param name="worth">What the session says this effort is worth. Nothing for legs that hang, and once somebody rode hard for long enough, no more than steady riding.</param>
    public Lessons Step(in Pedal p, float climbed, float worth, bool enough)
    {
        const float dt = Ride.Dt;
        _effort += (p.Effort - _effort) * dt / 1.5f; float e = enough ? MathF.Min(_effort, 0.9f) : _effort;
        bool sprints = e >= Sprint; _held = Math.Clamp(_held + (e >= Tempo - p.Rough ? dt : -3 * dt), 0, Held + 3 * Forgives);
        bool learns = sprints && _fresh > 0; _fresh = sprints ? MathF.Max(0, _fresh - dt) : MathF.Min(Fresh, _fresh + dt * Back);
        if (worth <= 0) return default;
        // a hill is as high for everybody; only whoever has done enough hard riding gets no more out of hurrying up it
        double up = climbed * Up * Math.Min(1, worth / Ride.Worth(p.Effort)), t = worth * dt;
        if (learns) return new(up, t * Beside, 0, t * Sprinting);
        if (_held >= Held) return new(up, t * Beside, t * Holding, 0);
        return new(up, e >= Ride.Eased ? t * Steady : 0, 0, 0);
    }
}

public sealed partial class Adventure
{
    readonly Road _road = new();
    /// <summary>The road's lessons, paid like everything else: difficulty, auto-travel and a rested start count.</summary>
    void Rode(in Pedal p, float climbed, float worth)
    {
        var got = _road.Step(p, climbed, worth, Session.Tired); float pays = Quiet ? 1 : Road.Afield;
        void Teach(Skill s, double seconds) => Learn(s, seconds * pays / 60 * Levels.Rate(Hero[s]));
        Teach(Skill.Strength, got.Strength); Teach(Skill.Hitpoints, got.Hitpoints); Teach(Skill.Defence, got.Defence); Teach(Skill.Attack, got.Attack);
    }
}
