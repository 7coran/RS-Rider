namespace Rider.Rules;

/// <summary>One stretch of a pattern: how long, how hard and how fast the legs turn. Cadence 0 to 0 asks for nothing.</summary>
/// <param name="Call">What the rider is told, three words at most.</param>
/// <param name="Foot">The same for somebody on foot, where the bike's words make no sense there.</param>
public readonly record struct Stretch(float Seconds, float Low, float High, int From, int To, string Call, string? Foot = null)
{
    public string CallOnFoot => Foot ?? Call;
    /// <summary>What it wants of the legs. Heavy is met on foot by high knees, quick by light strides; the calm middle is how anybody jogs.</summary>
    public Legs Legs => To == 0 ? Legs.Any : To <= 76 ? Legs.Heavy : From >= 90 ? Legs.Quick : Legs.Even;
    /// <summary>The line under the call: how the legs should go, or nothing.</summary>
    public string Ask(bool onFoot) => !onFoot ? To == 0 ? "" : $"{From} to {To} rpm" : Legs switch { Legs.Heavy => "High knees", Legs.Quick => $"Light feet, {Ride.QuickStrides:0} strides", _ => "" };

    public bool Fits(in Pedal p, float hard = 1, float wider = 0)
    {
        float rough = (p.OnFoot ? Ride.Rough : 0) + wider;
        if (p.Effort < Low * hard - rough || p.Effort > High * hard + rough) return false;
        return Legs switch
        {
            Legs.Any => true,
            Legs.Heavy when p.OnFoot => p.Knees >= Ride.HighKnees,
            Legs.Quick when p.OnFoot => p.Cadence >= Ride.QuickStrides,
            Legs.Even when p.OnFoot => true,
            _ => p.Cadence >= From && p.Cadence <= To,
        };
    }
}
public enum Legs : byte { Any, Heavy, Even, Quick }

/// <summary>
/// The way a skill is ridden. Every pattern has its hard part and its rest, so an evening of any skill is a sensible workout.
/// Bands are shares of the rider's own hour; Easy, Steady and Hard move them all.
/// </summary>
public sealed record Way(Skill Skill, string Name, string How, Stretch[] Round, string? Foot = null)
{
    public string HowOnFoot => Foot ?? How;
    public float Seconds => Round.Sum(s => s.Seconds);
    public Stretch At(double t) { t %= Seconds; foreach (var s in Round) { if (t < s.Seconds) return s; t -= s.Seconds; } return Round[^1]; }
}

public static class Ways
{
    /// <summary>Slow and heavy, then a pry.</summary>
    public static readonly Way Mine = new(Skill.Mining, "The grind", "Big gear, slow legs, stay seated. Then a pry to crack the seam.",
        [new(20, 0.70f, 0.90f, 50, 72, "Grind it out", "Knees up"), new(6, 0.45f, 0.70f, 0, 0, "Shift your grip"), new(20, 0.72f, 0.92f, 50, 72, "And again", "Knees up"), new(10, 1.00f, 1.30f, 0, 0, "Pry it loose"), new(20, 0.35f, 0.65f, 0, 0, "Shake it off")],
        "High knees, slow and strong. Then a burst to crack the seam.");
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
        [new(40, 0.50f, 0.78f, 92, 112, "Spin", "Quick feet"), new(20, 0.35f, 0.65f, 0, 0, "Thread it")],
        "Small steps, quick feet. The needle likes it fast.");
    /// <summary>Carry a heavy load up to the altar, long and steady.</summary>
    public static readonly Way Haul = new(Skill.Runecraft, "The pilgrimage", "Heavy load, long road. Find a pace you could hold all evening.",
        [new(120, 0.72f, 0.88f, 0, 0, "Carry"), new(30, 0.40f, 0.65f, 0, 0, "Put it down")]);
    /// <summary>Slower than people think.</summary>
    public static readonly Way Pray = new(Skill.Prayer, "The vigil", "Easy and even. The gods can hear you wheeze.",
        [new(60, 0.50f, 0.66f, 78, 92, "Breathe")]);
    /// <summary>Creep up, grab, go.</summary>
    public static readonly Way Steal = new(Skill.Thieving, "The dine and dash", "Creep up quietly. Then leave. Quickly.",
        [new(35, 0.30f, 0.58f, 0, 0, "Act natural"), new(12, 1.10f, 1.60f, 0, 0, "LEG IT"), new(20, 0.35f, 0.65f, 0, 0, "Nothing to see")]);

    /// <summary>Mostly waiting, which is the easiest ride there is, and then a fish.</summary>
    public static readonly Way Fish = new(Skill.Fishing, "The bite", "Sit back and wait. When something bites, reel hard and slow.",
        [new(55, 0.48f, 0.68f, 0, 0, "Wait for it"), new(14, 0.92f, 1.15f, 50, 76, "Reel it in", "Knees up, reel"), new(11, 0.35f, 0.62f, 0, 0, "Next bait")],
        "Jog easy and wait. When something bites, knees up and reel.");
    /// <summary>Up a ladder and down again at once.</summary>
    public static readonly Way Burn = new(Skill.Firemaking, "The bellows", "A little more air each time, until it roars. Then let it burn.",
        [new(20, 0.55f, 0.72f, 0, 0, "Tinder"), new(20, 0.72f, 0.88f, 0, 0, "Kindling"), new(20, 0.88f, 1.05f, 0, 0, "Make it roar"), new(25, 0.40f, 0.62f, 0, 0, "Let it burn")]);
    /// <summary>The same effort all along; only the legs change gear.</summary>
    public static readonly Way Shave = new(Skill.Fletching, "The shave", "Long slow cuts, then quick fine ones. The effort stays the same.",
        [new(25, 0.62f, 0.86f, 58, 74, "Long cuts", "Knees up"), new(25, 0.58f, 0.82f, 92, 114, "Fine cuts", "Quick feet"), new(10, 0.38f, 0.65f, 0, 0, "Blow it clean")],
        "High knees for the long cuts, quick feet for the fine ones.");
    /// <summary>Short pinches out of an even stir.</summary>
    public static readonly Way Brew = new(Skill.Herblore, "The stir", "Stir evenly. A quick pinch when it bubbles, then let it settle.",
        [new(24, 0.66f, 0.84f, 78, 98, "Stir"), new(6, 0.95f, 1.35f, 0, 0, "Pinch"), new(15, 0.42f, 0.66f, 0, 0, "Let it settle")]);
    /// <summary>Half a minute and the seed is in.</summary>
    public static readonly Way Sow = new(Skill.Farming, "The furrow", "Dig in slow and heavy, rake it easy, stamp it down.",
        [new(12, 0.80f, 1.00f, 50, 74, "Dig in", "Knees up"), new(10, 0.45f, 0.70f, 0, 0, "Rake it"), new(8, 0.90f, 1.15f, 0, 0, "Stamp it down")],
        "Knees up to dig, easy to rake, then stamp it down.");
    /// <summary>Bent over, quick, and then the back wants a word.</summary>
    public static readonly Way Reap = new(Skill.Farming, "The harvest", "Pick quickly with light legs, carry it over, stretch your back.",
        [new(16, 0.55f, 0.80f, 90, 112, "Pick, pick, pick", "Quick feet"), new(10, 0.80f, 0.98f, 0, 0, "Carry it over"), new(10, 0.35f, 0.62f, 0, 0, "Stretch your back")],
        "Pick with quick feet, carry it over, stretch your back.");
    /// <summary>What a hunt mostly is. The real one follows the prey: <see cref="Hunt"/>.</summary>
    public static readonly Way Track = new(Skill.Hunter, "The breakaway", "Get up to it, sit in its shadow until it tires, then sprint.",
        [new(16, 0.88f, 1.06f, 0, 0, "Close in"), new(30, 0.65f, 0.80f, 0, 0, "Stay behind it"), new(4, 1.10f, 1.50f, 0, 0, "Now! Sprint"), new(18, 0.35f, 0.65f, 0, 0, "Let it breathe")]);
    /// <summary>Up with the beam, nail it before it slips, look at it from a distance.</summary>
    public static readonly Way Raise = new(Skill.Construction, "The barn raising", "Lift it slow and heavy, nail it quickly, step back and look.",
        [new(18, 0.76f, 0.96f, 50, 74, "Lift", "Knees up"), new(10, 0.80f, 1.02f, 90, 112, "Nail it", "Quick feet"), new(20, 0.40f, 0.66f, 0, 0, "Step back, look")],
        "Knees up to lift, quick feet to nail, step back and look.");
    public static readonly Way[] All = [Mine, Chop, Smith, Cook, Craft, Haul, Pray, Steal, Fish, Burn, Shave, Brew, Sow, Reap, Track, Raise];
    public static Way Of(Skill s) => All.First(w => w.Skill == s);
    public static Way Of(Job j) => j.Id.StartsWith("reap") ? Reap : Of(j.Skill);
}

/// <summary>Something to work at. What goes in and comes out are items of <see cref="Items"/>.</summary>
/// <param name="Each">Ordinary seconds for one piece.</param>
/// <param name="Teaches">How much better than other work of its level it teaches: above 1 for what uses up something hard to come by.</param>
public sealed record Job(string Id, Skill Skill, string Name, int Level, float Each, (string Item, int Count)[] In, (string Item, int Count) Out, float Teaches = 1);

/// <summary>Riding a pattern. Being in it fills the groove, the groove makes everything faster, and falling out only lets it sink: nothing is ever lost.</summary>
/// <param name="own">The rider's level in it, 0 for just the job's own.</param>
public sealed class Work(Job job, Way way, float hard = 1, int own = 0)
{
    readonly double _pays = Levels.Pays(job.Level, own > 0 ? own : job.Level) * job.Teaches;
    public readonly Job Job = job; public readonly Way Way = way;
    /// <summary>0.85, 1 or 1.1: easy, steady or hard.</summary>
    public readonly float Hard = hard;
    /// <summary>How much further from the band still counts, for practised hands.</summary>
    public float Wider;
    public double Time; public float Groove, Done; public int Made; public double Points;
    public bool In { get; private set; }

    public static float Rate(float worth, float groove) => worth * (0.8f + 0.6f * groove);

    /// <summary>True when one piece is finished.</summary>
    /// <param name="quick">Practised hands make more pieces of the same work, but learn no more from it.</param>
    public bool Step(in Pedal p, float worth, bool supplied = true, float quick = 1)
    {
        const float dt = Ride.Dt;
        if (p.Effort < 0.05f) { Groove = MathF.Max(0, Groove - dt / 30); In = false; return false; }     // standing still stops the clock too
        // half a second of grace round every change, a trainer's word comes late
        var s = Way.At(Time); var was = Way.At(Math.Max(0, Time - 2));
        Time += dt;
        In = s.Fits(p, Hard, Wider) || !was.Equals(s) && was.Fits(p, Hard, Wider);
        Groove = Math.Clamp(Groove + (In ? dt / 25 : -dt / 12), 0, 1);
        if (!supplied) return false;
        float rate = Rate(worth, Groove);
        Points += _pays / 60 * rate * dt;
        Done += rate * quick * dt / Job.Each;
        if (Done < 1) return false;
        Done -= 1; Made++;
        return true;
    }
}
