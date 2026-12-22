using System.Numerics;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Events;
using Sapien.Loot;
using Sapien.Skills;
using WeakSpot = Sapien.Mobs.WeakSpot;

namespace Sapien.Online;

/// <summary>
/// The giant of an open event. While it stands its shell cannot be hurt: three jobs open it, all at once with many people and one after the
/// other for a single one (hold the chains, break the bells above, bring embers to its feet). Then it kneels and its heart is open for a while.
/// No job asks for a class. It hits the ground where somebody stands, after a warning, and sends a wave along the ground that is jumped over.
/// </summary>
public sealed class Giant
{
    public const float RingRadius = 3f, SlamRadius = 4.5f, WaveSpeed = 12f, WaveFrom = 2f, WaveTo = 32f, FeetRadius = 5f;
    /// <summary>What one person does for one share of a job: seconds held, bells broken, embers brought.</summary>
    public const float HoldSeconds = 10f, Bells = 3f, Embers = 4f;
    /// <summary>More hands than these on one chain do not pull harder.</summary>
    public const int HandsAChain = 4;
    const int SlamTicks = 72, WaveTicks = 66, Hz = 60, BellHealth = 120;
    const float SlamDamage = 34f, WaveDamage = 22f, Reach = 34f;
    /// <summary>In the chest, where a sword still reaches it, from the front half only.</summary>
    public static readonly WeakSpot Heart = new() { Id = 1, Name = "Heart", A = new(0f, 2.3f, 1.3f), B = new(0f, 2.9f, 1.3f), Radius = 0.6f, Facing = new(0f, 0f, 1f), MinCos = 0.35f };

    /// <summary>Stone does not move, is not held and forgets nothing.</summary>
    sealed class Stone : IMind { public void Slow(float f, float s) { } public void Pin(float s) { } public void Shove(Vector3 v) { } public void Break(int p) { } }

    public readonly Body Body;
    public bool Open { get; private set; }
    readonly Fight _fight;
    readonly Vector3 _middle;
    readonly Vector3[] _rings = new Vector3[RingPlaces.Size];
    readonly Body?[] _bells = new Body?[RingPlaces.Size];
    readonly Vector3[] _under = new Vector3[RingPlaces.Size];
    readonly int[] _back = new int[RingPlaces.Size];
    readonly float[] _jobs = new float[3];
    readonly Dictionary<Body, (GiantJob job, int until)> _at = [];
    readonly HashSet<Body> _washed = [];
    GiantSlams _slams;
    int _next, _wave, _round, _turn;
    uint _dice;
    /// <summary>Something began that everybody must see now.</summary>
    public bool News;

    public Giant(Fight fight, Vector3 middle, uint seed)
    {
        (_fight, _middle, _dice) = (fight, middle, seed | 1u);
        Body = fight.AddCreature(middle, 0f, 1000, new Stone());
        (Body.Shape, Body.Kind, Body.Worth, Body.Unpaid, Body.Untouchable) = (BodyShape.Giant, BodyKind.Giant, LootSource.Boss, true, true);
        for (int i = 0; i < _rings.Length; i++)
        {
            _rings[i] = Around(i * 120f, 13f, 0f);
            _under[i] = Around(60f + i * 120f, 15f, 3f + 2.2f * i);
        }
    }

    float Dice() { _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5; return (_dice & 0xFFFFFF) / (float)0x1000000; }

    /// <summary>Open ground about there, with so much room above it.</summary>
    Vector3 Around(float bearing, float far, float room)
    {
        for (int i = 0; i < 36; i++)
            if (EventGround.Ground(_fight.Solids, _middle, bearing + (i % 2 == 0 ? 1 : -1) * i / 2 * 12f % 60f, far - i / 6, out var at) && (room == 0f || !_fight.Solids.Ray(at + Vector3.UnitY, Vector3.UnitY, room + 1f, out _))) return at;
        return _middle + Maths.Turn(bearing, new Vector3(0f, 0f, FeetRadius + 1f));
    }

    /// <summary>Itself and its bells, for whoever shows them.</summary>
    public void All(List<Body> to) { to.Add(Body); foreach (var bell in _bells) if (bell != null) to.Add(bell); }
    public bool Owns(Body b) { if (b == Body) return true; foreach (var bell in _bells) if (bell == b) return true; return false; }

    /// <summary>A stage begins: it stands behind its shell, or kneels with its heart open.</summary>
    public void Stage(bool open, int tick)
    {
        Open = open;
        Body.Untouchable = !open;
        Body.Shape = open ? BodyShape.Kneeling : BodyShape.Giant;
        Body.Spot = open ? Heart : default;
        Array.Clear(_jobs);
        _slams = default;
        _wave = 0;
        _next = tick + (open ? 240 : 150);
        if (!open) _round++;
        for (int i = 0; i < _bells.Length; i++) { Take(i); _back[i] = tick; }
        News = true;
    }

    void Take(int i) { if (_bells[i] is { } b) _fight.Remove(b); _bells[i] = null; }
    public void Leave() { for (int i = 0; i < _bells.Length; i++) Take(i); _slams = default; _wave = 0; Body.Untouchable = true; News = true; }
    public void Gone() { Leave(); _fight.Remove(Body); }

    // ---------------------------------------------------------------- the jobs

    /// <summary>A share of a job was done. What a job has too much does not help the others: they wait for hands of their own.</summary>
    public void Did(OpenEvent e, Body by, long who, GiantJob job, int tick)
    {
        float share = job switch { GiantJob.Chains => 1f / HoldSeconds, GiantJob.Bells => 1f / Bells, _ => 1f / Embers };
        ref float done = ref _jobs[(int)job - 1];
        float more = Math.Clamp(e.Needed / 3f - done, 0f, share);
        done += more;
        _at[by] = (job, tick + 5 * Hz);
        if (job == GiantJob.Chains) e.Helped(who, Help.Stand, 1f, more, tick); else e.Helped(who, Help.Deed, 1f, more, tick);
    }

    public bool Finished(OpenEvent e, GiantJob job) => _jobs[(int)job - 1] >= e.Needed / 3f - 1e-4f;

    /// <summary>A bell or the heart was hit. True when it was a bell that broke.</summary>
    public bool Hurt(OpenEvent e, Body by, Body who, long person, int amount, int tick)
    {
        if (who == Body) { if (Open) e.Helped(person, Help.Damage, amount, amount, tick); return false; }
        e.Helped(person, Help.Damage, amount, 0f, tick);
        if (!who.Dead) return false;
        Did(e, by, person, GiantJob.Bells, tick);
        return true;
    }

    // ---------------------------------------------------------------- a tick

    /// <param name="people">Everybody who takes part, with their number.</param>
    public void Step(OpenEvent e, List<(Body body, long who)> people, int helpers, int tick)
    {
        if (!Open)
        {
            // more helpers came and the work grew: what was done stays done
            float sum = _jobs[0] + _jobs[1] + _jobs[2];
            if (sum > 0f && e.Done > sum + 1e-3f) for (int i = 0; i < 3; i++) _jobs[i] *= e.Done / sum;
            if (tick % Hz == 0) Chains(e, people, tick);
            for (int i = 0; i < _bells.Length; i++)
            {
                if (_bells[i] is { Dead: true }) { Take(i); _back[i] = tick + 2 * Hz; }
                if (_bells[i] != null || tick < _back[i] || Finished(e, GiantJob.Bells)) continue;
                var bell = _bells[i] = _fight.AddCreature(_under[i] + Vector3.UnitY * (3f + 2.2f * ((i + _turn++) % 3)), 0f, BellHealth, new Stone());
                (bell.Shape, bell.Kind, bell.Worth, bell.Unpaid, bell.Level) = (BodyShape.Bell, BodyKind.Bell, LootSource.Boss, true, Body.Level);
            }
        }
        Body.WindingUp = false;
        for (int i = 0; i < GiantSlams.Size; i++)
        {
            ref var s = ref _slams[i];
            if (s.Lands == 0) continue;
            Body.WindingUp |= tick < s.Lands;
            if (tick == s.Lands) _fight.Area(Body, new AreaHit { Who = Body.Id, Centre = s.At + Vector3.UnitY * 0.5f, End = s.At + Vector3.UnitY * 1.5f, Radius = SlamRadius - 0.4f, Damage = SlamDamage, Melee = true, Knockback = 5f, Launch = 5f }, false);
            if (tick > s.Lands + 20) s = default;
        }
        if (_wave != 0) Wave(people, tick);
        if (tick < _next || people.Count == 0) return;
        bool wave = _round > 0 && Dice() < 0.4f && _wave == 0 && !Open;
        if (wave) (_wave, _next) = (tick + WaveTicks, tick + WaveTicks + 130 - 20 * Math.Min(_round, 3));
        else { Slam(people, helpers, tick); _next = tick + SlamTicks + (Open ? 150 : 110 - 20 * Math.Min(_round, 3)); }
        News = true;
    }

    void Chains(OpenEvent e, List<(Body body, long who)> people, int tick)
    {
        foreach (var ring in _rings)
        {
            int hands = 0;
            foreach (var (b, who) in people)
                if (hands < HandsAChain && !b.Dead && Vector3.DistanceSquared(b.Feet, ring) < RingRadius * RingRadius) { hands++; if (!Finished(e, GiantJob.Chains)) Did(e, b, who, GiantJob.Chains, tick); }
        }
    }

    /// <summary>Whoever holds a chain first, then anybody near; one more place for every eight who help.</summary>
    void Slam(List<(Body body, long who)> people, int helpers, int tick)
    {
        int want = Math.Min(GiantSlams.Size, 1 + helpers / 8), first = (int)(Dice() * people.Count), n = 0;
        for (int pass = 0; pass < 2; pass++)
            for (int k = 0; k < people.Count && n < want; k++)
            {
                var b = people[(first + k) % people.Count].body;
                bool holds = _at.TryGetValue(b, out var at) && at.job == GiantJob.Chains && tick < at.until;
                if (b.Dead || Vector3.Distance(b.Feet, _middle) > Reach || holds != (pass == 0)) continue;
                var to = b.Feet;
                if (_fight.Solids.Ray(to + Vector3.UnitY * 0.5f, -Vector3.UnitY, 12f, out var floor)) to = floor.Point;
                bool beside = false;
                for (int i = 0; i < n; i++) beside |= Vector3.DistanceSquared(_slams[i].At, to) < SlamRadius * SlamRadius;
                if (beside) continue;
                _slams[n++] = new() { At = to, Lands = tick + SlamTicks };
                if (n == 1 && !Open) Body.Yaw = MathF.Atan2(to.X - _middle.X, to.Z - _middle.Z) * Maths.ToDegrees;
            }
    }

    void Wave(List<(Body body, long who)> people, int tick)
    {
        Body.WindingUp |= tick < _wave;
        if (tick == _wave) _washed.Clear();
        if (tick < _wave) return;
        float far = WaveFrom + WaveSpeed * (tick - _wave) / Hz;
        if (far > WaveTo) { _wave = 0; return; }
        foreach (var (b, _) in people)
        {
            if (b.Dead || !b.Seat.State.Motor.Grounded) continue;
            float d = Vector3.Distance(b.Feet with { Y = 0f }, _middle with { Y = 0f });
            if (d > far || d < far - 1.2f || !_washed.Add(b)) continue;
            var way = d > 0.1f ? (b.Feet - _middle) with { Y = 0f } / d : Vector3.UnitZ;
            _fight.Settle(Body, b, WaveDamage, new HitInfo { Region = HitRegion.Legs, At = b.Feet, Way = way });
            b.Shove(way * 3f + Vector3.UnitY * 5f);
        }
    }

    public GiantNews Tell(OpenEvent e, Body to, int tick)
    {
        var n = new GiantNews { Body = Body.Id, Open = Open, Slams = _slams, Wave = _wave };
        for (int i = 0; i < 3; i++) (n.Rings[i], n.Done[i]) = (_rings[i], (byte)(100f * Math.Clamp(_jobs[i] * 3f / e.Needed, 0f, 1f)));
        foreach (var (b, (job, until)) in _at) if (tick < until) { ref byte p = ref n.Hands[(int)job - 1]; if (p < 255) p++; if (b == to) n.Mine = job; }
        return n;
    }
}
