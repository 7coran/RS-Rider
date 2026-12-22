using System.Numerics;
using Sapien.Dungeon;
using Sapien.Mobs;
using Sapien.Zone;

namespace Sapien.Foes;

/// <summary>Little scenes for one creature: what the server would send, second by second. For tests and for looking at them.</summary>
public sealed class FoeScene
{
    public readonly MobKind Kind;
    public readonly string Name;
    public readonly float Seconds;
    readonly Func<float, FoeScene, FoeState> _at;
    public Vector3 Place; public float Yaw, Pace;
    public const float Dt = 1f / 60f;

    FoeScene(MobKind kind, string name, float seconds, Func<float, FoeScene, FoeState> at) { Kind = kind; Name = name; Seconds = seconds; _at = at; }

    public FoeState Step(float t)
    {
        Pace = 0f;
        var s = _at(t, this);
        Place += Maths.Turn(Yaw, new Vector3(0f, 0f, Pace * Dt));
        s.Pos = Place; s.Yaw = Yaw; s.Ahead = Pace;
        return s;
    }

    /// <summary>Shots that meet it: when, near which bone, how far off its middle (metres), which way in its own space, how much health.</summary>
    (float t, Bone near, Vector3 off, Vector3 way, int amount)[] _hits = [];

    /// <summary>Tells the figure of the shots of this moment. Call it before <see cref="FoeFigure.Update"/>.</summary>
    public void Shoot(FoeFigure f, float t)
    {
        foreach (var h in _hits) if (t >= h.t && t < h.t + Dt) f.Struck(Place + Maths.Turn(Yaw, f.At[(int)h.near] + h.off), Maths.Turn(Yaw, Vector3.Normalize(h.way)), h.amount);
    }

    static FoeState Say(MobKind k, FoeMood mood, MobState state = MobState.Idle) => new() { Id = 7, Kind = k, Mood = mood, State = state, Health = FoeState.Whole, Break = FoeState.Unbreakable, Pastime = FoePastime.Watching, Start = -9999, Strike = -9999 };

    public static FoeScene Walk(MobKind k, float speed, FoeMood mood = FoeMood.Hunting) => new(k, $"goes {speed:0.0} m/s", 5f, (t, s) => { s.Pace = speed; return Say(k, mood, MobState.Chase); });

    public static FoeScene Still(MobKind k, string name, FoeMood mood, FoePastime does = FoePastime.Watching, bool ducks = false, bool reloads = false) =>
        new(k, name, 4f, (t, s) => { var x = Say(k, mood); x.Pastime = does; x.Ducks = ducks; x.Reloads = reloads; return x; });

    /// <summary>One attack from start to end; it stands two thirds of a second before and one and a half after.</summary>
    public static FoeScene Attack(MobKind k, int which, int stage = 0)
    {
        var its = FoeCast.Of(k); byte left = stage == 0 ? FoeState.Whole : (byte)(its.Turns[stage - 1] * FoeState.Whole - 1f);
        ref readonly var a = ref (stage == 0 ? its.Profile : its.Later[stage - 1]).Attacks[which];
        float wind = a.WindupTicks / 60f, recover = Math.Max(0.5f, a.RecoverTicks / 60f); var shape = a.Shape; float reach = a.Range;
        return new(k, stage == 0 ? $"blow {which} {a.Shape}" : $"stage {stage + 1} blow {which} {a.Shape}", 0.66f + wind + recover + 1.2f, (t, s) =>
        {
            int start = 40, strike = start + (int)(wind * 60f), now = (int)(t * 60f);
            var x = Say(k, FoeMood.Fighting, now < start || now > strike + recover * 60f ? MobState.Chase : now < strike ? MobState.Windup : MobState.Recover);
            x.Health = left; x.Attack = (byte)which; x.Start = start; x.Strike = strike;
            float after = (now - strike) / 60f;
            x.Carried = shape == AttackShape.Leap && after is >= 0f and < 0.5f || shape == AttackShape.Charge && after is >= 0f and < 0.8f;
            if (shape == AttackShape.Leap && after is >= 0f and < 0.5f) { s.Pace = 7f; s.Place.Y = 3.2f * (after / 0.5f) * (1f - after / 0.5f); } else if (shape == AttackShape.Leap && after >= 0f) s.Place.Y = 0f;
            if (shape == AttackShape.Charge && after is >= 0f and < 0.8f) s.Pace = 8f;
            return x;
        });
    }

    public static FoeScene Dies(MobKind k) => new(k, "dies", 2.4f, (t, s) => { if (t < 0.6f) { s.Pace = 1.5f; return Say(k, FoeMood.Fighting, MobState.Chase); } var x = Say(k, FoeMood.Dead, MobState.Dead); x.Health = 0; return x; });
    /// <summary>One shot at 0.7 s that kills, so many metres a second into its way.</summary>
    static FoeScene Killed(MobKind k, string name, float speed, Bone near, Vector3 off, Vector3 way, int amount) => new(k, name, 4f, (t, s) =>
    {
        if (t < 0.7f) { s.Pace = speed; return Say(k, FoeMood.Fighting, MobState.Chase); }
        var x = Say(k, FoeMood.Dead, MobState.Dead); x.Health = 0; return x;
    }) { _hits = [(0.69f, near, off, way, amount)] };

    /// <summary>Hits it lives through: shoulder, head, thigh, and a burst into the chest; and deaths by different shots.</summary>
    public static IEnumerable<FoeScene> Shots(MobKind k)
    {
        int some = (int)(FoeCast.Of(k).Health * 0.15f);
        FoeScene Hit(string name, Bone near, Vector3 off, Vector3 way, int times = 1) => new(k, name, 2f, (t, s) => { var x = Say(k, FoeMood.Fighting); if (t > 0.7f) x.Health = 150; return x; }) { _hits = [.. Enumerable.Range(0, times).Select(i => (0.7f + i * 0.1f, near, off, way, some))] };
        yield return Hit("shot in the shoulder", Bone.UpperArmR, new(0f, 0f, 0.05f), -Vector3.UnitZ);
        yield return Hit("shot in the head", Bone.Head, new(0f, 0.1f, 0.08f), new(-0.3f, 0f, -1f));
        yield return Hit("shot in the thigh", Bone.LowerLegL, new(0f, 0.1f, 0.05f), -Vector3.UnitZ);
        yield return Hit("shot in the back", Bone.Chest, new(-0.1f, 0.1f, -0.1f), Vector3.UnitZ);
        yield return Hit("a burst in the chest", Bone.Chest, new(0.08f, 0.12f, 0.1f), new(0.2f, 0f, -1f), 8);
        float run = FoeCast.Of(k).Run;
        yield return Killed(k, "killed standing", 0f, Bone.Chest, new(0.1f, 0.15f, 0.1f), -Vector3.UnitZ, some * 2);
        yield return Killed(k, "killed by the head", 0f, Bone.Head, new(0.03f, 0.1f, 0.08f), -Vector3.UnitZ, some * 2);
        yield return Killed(k, "killed running", run, Bone.Chest, new(-0.1f, 0.1f, 0.1f), new(0.3f, 0f, -1f), some * 2);
        yield return Killed(k, "killed from behind", 0f, Bone.Chest, new(0f, 0.1f, -0.1f), Vector3.UnitZ, some * 2);
        yield return Killed(k, "killed from the side", 1.5f, Bone.UpperArmL, new(0f, 0f, 0f), Vector3.UnitX, some * 2);
    }

    public static FoeScene Wakes(MobKind k) => new(k, "wakes", 3.2f, (t, s) => Say(k, t < 0.8f ? FoeMood.Asleep : FoeMood.Fighting));
    public static FoeScene Staggers(MobKind k) => new(k, "is stopped", 3.2f, (t, s) => { var x = Say(k, FoeMood.Fighting, t is >= 0.7f and < 2.3f ? MobState.Staggered : MobState.Chase); if (t > 0.7f) x.Health = 150; if (x.State == MobState.Staggered) { x.Start = 42; x.Strike = 138; } return x; });

    public static IEnumerable<FoeScene> All(MobKind k)
    {
        var p = FoeCast.Of(k);
        yield return Still(k, "at ease", FoeMood.Calm);
        yield return Walk(k, p.Walk, FoeMood.Calm);
        yield return Walk(k, (p.Walk + p.Run) / 2f);
        yield return Walk(k, p.Run);
        for (int i = 0; i < p.Profile.Attacks.Length; i++) yield return Attack(k, i);
        // a long fight's later stages: it stands and goes another way
        for (int i = 0; i < p.Turns.Length; i++)
        {
            byte left = (byte)(p.Turns[i] * FoeState.Whole - 1f);
            yield return new(k, $"stage {i + 2} stands", 4f, (t, s) => { var x = Say(k, FoeMood.Fighting); x.Health = left; return x; });
            yield return new(k, $"stage {i + 2} goes", 5f, (t, s) => { s.Pace = p.Run; var x = Say(k, FoeMood.Fighting, MobState.Chase); x.Health = left; return x; });
            for (int b = 0; b < p.Profile.Attacks.Length; b++) yield return Attack(k, b, i + 1);
        }
        yield return Still(k, "searches", FoeMood.Calm, FoePastime.Searching);
        yield return Still(k, "talks", FoeMood.Calm, FoePastime.Talking);
        yield return Still(k, "behind cover", FoeMood.Fighting, ducks: true);
        if (FoeCast.Of(k).Magazine > 0) yield return Still(k, "reloads", FoeMood.Fighting, ducks: true, reloads: true);
        yield return Still(k, "binds a wound", FoeMood.Withdrawing);
        yield return Staggers(k);
        foreach (var s in Shots(k)) yield return s;
        if (k is MobKind.Bonewalker or MobKind.Drowned) yield return Wakes(k);
        yield return Dies(k);
    }

    public FoeFigure Start(out FoeState s)
    {
        Place = default; Yaw = 0f;
        var f = new FoeFigure(FoeRig.All[Kind], 7);
        s = _at(0f, this);
        for (int i = 0; i < 90; i++) f.Update(s, 0f, Dt, default, 0f); // settled
        Place = default;
        return f;
    }
}
