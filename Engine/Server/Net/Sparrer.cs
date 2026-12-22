using System.Numerics;
using Sapien.Combat;
using Sapien.Events;
using Sapien.Mobs;
using Sapien.Skills;

namespace Sapien.Online;

/// <summary>
/// A plain creature that fights back, until real ones walk about outside dungeons: comes for whoever is near or hurts it, stops, winds up in
/// plain sight, and strikes in front of itself or leaps to where its enemy stood. Decides with <see cref="MobBrain"/>.
/// </summary>
public sealed class Sparrer : Walker
{
    /// <summary>Metres in front of it that a blow reaches, and around it where a leap comes down.</summary>
    public const float BlowReach = 2.6f, BlowWide = 0.9f, LeapWide = 2.2f;
    /// <summary>Seconds a leap is in the air.</summary>
    public const float LeapSeconds = 0.35f;
    const float WalkSpeed = 1.8f, RunSpeed = 6.2f;
    /// <param name="notices">Metres from which it comes for somebody.</param>
    /// <param name="follows">How far from its home it goes for that.</param>
    public static MobProfile Profile(float notices, float follows, float wanders) => new()
    {
        AggroRadius = notices, LeashRadius = follows, WanderRadius = wanders, StaggerTicks = 90,
        Attacks =
        [
            new() { Shape = AttackShape.Leap, MinRange = 5f, Range = 10f, WindupTicks = 48, RecoverTicks = 50, CooldownTicks = 420, Hits = 1 },
            new() { Shape = AttackShape.Melee, Range = 2.3f, WindupTicks = 42, RecoverTicks = 36, CooldownTicks = 80, Hits = 1 },
        ],
    };
    static readonly MobProfile Usual = Profile(12f, 40f, 5f);
    readonly MobProfile Way;

    readonly Fight _fight;
    MobBrainState _brain;
    Vector3 _aim, _leap;
    int _hurts, _points, _pointsUntil, _landsAt, _blindUntil;
    readonly float _damage;
    /// <summary>Not at all while this is off: it only stands there.</summary>
    public bool Fights = true;

    public Sparrer(Fight fight, Vector3 home, int health, float damage, uint seed, MobProfile? way = null) : base(fight, home, health, 6f)
    {
        Way = way ?? Usual;
        (_fight, _damage) = (fight, damage);
        _brain = MobBrain.Create(seed, 0);
    }

    /// <summary>Whom it looks like.</summary>
    public RaiderLook Look;
    /// <summary>It runs instead of fighting: where to.</summary>
    public Thief? Runs;
    /// <summary>It gathers itself for a leap; it is in the air.</summary>
    public bool Coils => Body.WindingUp && Leaps;
    public bool Flies => _landsAt != 0;
    /// <summary>For <see cref="Worn.Dress"/>: all the others have to know to draw it.</summary>
    public int Shows => (int)Look | (Coils ? 16 : 0) | (Flies ? 32 : 0);
    public static (RaiderLook look, bool coils, bool flies) Read(int seen) => ((RaiderLook)(seen & 15), (seen & 16) != 0, (seen & 32) != 0);

    /// <summary>It fights no more, and once down stays down.</summary>
    public void Leave() { Fights = false; Stays = Left = true; Body.WindingUp = false; }
    public bool Left { get; private set; }

    public MobState State => _brain.State;
    /// <summary>It is about to strike: where, how wide, and when.</summary>
    public (Vector3 at, float wide, int lands) Danger => (Aimed, Leaps ? LeapWide : BlowWide, _brain.StateEnd);
    bool Leaps => Way.Attacks[_brain.Attack].Shape == AttackShape.Leap;
    Vector3 Aimed => Leaps ? _aim : Body.Place + Maths.Turn(Body.Yaw, new Vector3(0f, 0f, BlowReach / 2f));

    /// <summary>Points against its wind-up, as every creature counts them: a second's worth.</summary>
    public override void Break(int points)
    {
        if (Now > _pointsUntil) _points = 0;
        (_points, _pointsUntil) = (_points + points, Now + 60);
    }
    public override void Blind(float seconds) => _blindUntil = Now + (int)(seconds * Hz);
    protected override void Rose() { _brain = MobBrain.Create(_brain.Rng, Now); _hurts = Body.Hurts; _landsAt = 0; }

    protected override Vector3 Want()
    {
        if (Runs != null) return Left ? default : Runs.Step(this, Now);
        var at = Body.Place;
        Body prey = _brain.TargetId != 0 ? _fight.Find(_brain.TargetId) : null!, near = null!;
        bool sees = Fights && Now >= _blindUntil;
        if (prey is { Dead: true } or { Untouchable: true } || !sees) prey = null!;
        float nearest = Way.AggroRadius;
        if (sees && Now % 6 == Body.Id % 6)
            foreach (var b in _fight.Bodies)
                if (b.Seat != null && !b.Dead && !b.Twist.Down && Vector3.Distance(b.Feet, at) is var d && d < nearest && _fight.Clear(at + Vector3.UnitY * 1.5f, b.Centre)) (near, nearest) = (b, d);
        Body from = null!;
        if (sees && Body.Hurts != _hurts && Body.HurtBy is { Count: > 0 } by && by[^1] is { Seat: not null, Dead: false } last) from = last;
        _hurts = Body.Hurts;

        var went = Body.Place - new Vector3(_brain.WanderX, Body.Place.Y, _brain.WanderZ);
        float Far(Body b) => b == null ? 0f : Vector3.Distance(b.Feet, at);
        var think = MobBrain.Step(ref _brain, Way, new MobSenses
        {
            Tick = Now, X = at.X, Z = at.Z, HomeX = Home.X, HomeZ = Home.Z, HealthFraction = Body.Health / (float)Body.MaxHealth, Dead = false,
            TargetValid = prey != null, TargetDistance = Far(prey), CandidateId = near?.Id ?? 0, CandidateDistance = Far(near),
            AttackerId = from?.Id ?? 0, AttackerDistance = Far(from), ReachedMoveGoal = went.LengthSquared() < 0.25f, Broken = Leaps && _points >= BreakRules.Normal,
            Pinned = Held, HoldFire = !Grounded,
        });
        Body.WindingUp = _brain.State == MobState.Windup;
        if (think.Has(MobEvents.ReachedHome)) Body.Health = Body.MaxHealth;
        if (think.Has(MobEvents.Broken)) _points = 0;
        prey = _brain.TargetId != 0 ? _fight.Find(_brain.TargetId) : null!;
        if (think.Has(MobEvents.AttackStarted) && prey != null) { _aim = prey.Feet; Face(_aim); }
        if (think.Has(MobEvents.Strike))
        {
            if (!Leaps) Blow(Body.Place + Vector3.UnitY, Body.Place + Vector3.UnitY + Maths.Turn(Body.Yaw, new Vector3(0f, 0f, BlowReach - BlowWide)), BlowWide, 4f);
            else (_leap, _landsAt) = ((_aim - at) with { Y = 0f } / LeapSeconds, Now + (int)(LeapSeconds * Hz));
        }
        if (_landsAt != 0)
        {
            if (Now < _landsAt) return _leap;
            _landsAt = 0;
            Blow(at + Vector3.UnitY * 0.6f, at + Vector3.UnitY * 0.6f, LeapWide, 7f);
        }
        if (think.FaceTarget && prey != null) Face(prey.Feet);
        var to = think.Move switch
        {
            MobMove.Target when prey != null => prey.Feet, MobMove.Home => Home, MobMove.Wander => new(think.WanderX, at.Y, think.WanderZ), _ => at,
        } - at;
        to.Y = 0f;
        float length = to.Length();
        return length < 0.2f ? default : to / length * (think.Run ? RunSpeed : WalkSpeed);
    }

    void Face(Vector3 to) => Body.Yaw = MathF.Atan2(to.X - Body.Place.X, to.Z - Body.Place.Z) * Maths.ToDegrees;

    void Blow(Vector3 from, Vector3 to, float wide, float push) =>
        _fight.Area(Body, new AreaHit { Who = Body.Id, Centre = from, End = to, Radius = wide, Damage = _damage, Melee = true, Knockback = push, Launch = push * 0.4f }, false);
}
