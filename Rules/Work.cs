namespace Rider.Rules;

/// <summary>One stretch of a pattern: how long, how hard and how fast the legs turn. Cadence 0 to 0 asks for nothing.</summary>
/// <param name="Call">What the rider is told, three words at most.</param>
public readonly record struct Stretch(float Seconds, float Low, float High, int From, int To, string Call);

/// <summary>
/// The way a skill is ridden. Every pattern has its hard part and its rest, so an evening of any skill is a sensible workout.
/// Bands are shares of the rider's own hour; Easy, Steady and Hard move them all.
/// </summary>
public sealed record Way(Skill Skill, string Name, string How, Stretch[] Round)
{
    public float Seconds => Round.Sum(s => s.Seconds);
    public Stretch At(double t) { t %= Seconds; foreach (var s in Round) { if (t < s.Seconds) return s; t -= s.Seconds; } return Round[^1]; }
}

public static class Ways
{
    /// <summary>Slow and heavy, then a pry.</summary>
    public static readonly Way Mine = new(Skill.Mining, "The grind", "Big gear, slow legs, stay seated. Then a pry to crack the seam.",
        [new(45, 0.70f, 0.90f, 50, 72, "Grind it out"), new(10, 1.00f, 1.30f, 0, 0, "Pry it loose"), new(20, 0.35f, 0.65f, 0, 0, "Shake it off")]);
    /// <summary>Swing and lift.</summary>
    public static readonly Way Chop = new(Skill.Woodcutting, "The swing", "Ten seconds on, ten off, like an axe.",
        [new(10, 0.88f, 1.10f, 0, 0, "Swing"), new(10, 0.45f, 0.72f, 0, 0, "Lift")]);
    /// <summary>Over and under the hour's best.</summary>
    public static readonly Way Smith = new(Skill.Smithing, "Hammer and quench", "Strike while it is hot, quench, again.",
        [new(30, 0.95f, 1.12f, 0, 0, "Hammer"), new(30, 0.50f, 0.72f, 0, 0, "Quench")]);
    /// <summary>A narrow band and nothing else.</summary>
    public static readonly Way Cook = new(Skill.Cooking, "The simmer", "Hold the flame. Too hard burns it, too soft and it is raw.",
        [new(60, 0.62f, 0.72f, 0, 0, "Simmer"), new(20, 0.72f, 0.82f, 0, 0, "Turn it up")]);
    /// <summary>Quick legs, little force.</summary>
    public static readonly Way Craft = new(Skill.Crafting, "The spindle", "Light gear, quick legs. The needle likes it fast.",
        [new(40, 0.50f, 0.78f, 92, 112, "Spin"), new(20, 0.35f, 0.65f, 0, 0, "Thread it")]);
    /// <summary>Carry a heavy load up to the altar, long and steady.</summary>
    public static readonly Way Haul = new(Skill.Runecraft, "The pilgrimage", "Heavy load, long road. Find a pace you could hold all evening.",
        [new(120, 0.72f, 0.88f, 0, 0, "Carry"), new(30, 0.40f, 0.65f, 0, 0, "Put it down")]);
    /// <summary>Slower than people think.</summary>
    public static readonly Way Pray = new(Skill.Prayer, "The vigil", "Easy and even. The gods can hear you wheeze.",
        [new(60, 0.50f, 0.66f, 78, 92, "Breathe")]);
    /// <summary>Creep up, grab, go.</summary>
    public static readonly Way Steal = new(Skill.Thieving, "The dine and dash", "Creep up quietly. Then leave. Quickly.",
        [new(35, 0.30f, 0.58f, 0, 0, "Act natural"), new(12, 1.10f, 1.60f, 0, 0, "LEG IT"), new(20, 0.35f, 0.65f, 0, 0, "Nothing to see")]);

    public static readonly Way[] All = [Mine, Chop, Smith, Cook, Craft, Haul, Pray, Steal];
    public static Way Of(Skill s) => All.First(w => w.Skill == s);
}

/// <summary>Something to work at. What goes in and comes out are items of <see cref="Items"/>.</summary>
/// <param name="Each">Ordinary seconds for one piece.</param>
public sealed record Job(string Id, Skill Skill, string Name, int Level, float Each, (string Item, int Count)[] In, (string Item, int Count) Out);

/// <summary>Riding a pattern. Being in it fills the groove, the groove makes everything faster, and falling out only lets it sink: nothing is ever lost.</summary>
public sealed class Work(Job job, Way way, float hard = 1)
{
    public readonly Job Job = job; public readonly Way Way = way;
    /// <summary>0.85, 1 or 1.1: easy, steady or hard.</summary>
    public readonly float Hard = hard;
    public double Time; public float Groove, Done; public int Made; public double Points;
    public bool In { get; private set; }

    public static float Rate(float worth, float groove) => worth * (0.8f + 0.6f * groove);

    /// <summary>True when one piece is finished.</summary>
    public bool Step(in Pedal p, float worth, bool supplied = true)
    {
        const float dt = Ride.Dt;
        if (p.Effort < 0.05f) { Groove = MathF.Max(0, Groove - dt / 30); In = false; return false; }     // standing still stops the clock too
        // half a second of grace round every change, a trainer's word comes late
        var s = Way.At(Time); var was = Way.At(Math.Max(0, Time - 2));
        Time += dt;
        In = Fits(s, p) || !was.Equals(s) && Fits(was, p);
        Groove = Math.Clamp(Groove + (In ? dt / 25 : -dt / 12), 0, 1);
        if (!supplied) return false;
        float rate = Rate(worth, Groove);
        Points += Levels.Rate(Job.Level) / 60 * rate * dt;
        Done += rate * dt / Job.Each;
        if (Done < 1) return false;
        Done -= 1; Made++;
        return true;
    }

    bool Fits(in Stretch s, in Pedal p) => p.Effort >= s.Low * Hard && p.Effort <= s.High * Hard && (s.To == 0 || p.Cadence >= s.From && p.Cadence <= s.To);
}
