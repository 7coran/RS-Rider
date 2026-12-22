using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Motion;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;
using Act = Sapien.Motion.Act;
using Held = Sapien.Motion.Held;
using Phase = Sapien.Motion.Phase;

namespace Sapien.Game;

/// <summary>
/// What a person on the screen is doing, in the words of Engine/Motion: read from this player's own state, or from what the server says of others.
/// One for each person, because two things have to be remembered: how often he was hit, and when he last fired.
/// </summary>
sealed class PersonState
{
    int _id = -1, _health, _hits, _rounds;
    double _fired = -1e9, _loading = -1e9;
    bool _loads;

    /// <summary>Where the last blow came from, told by whoever hears of it; the figure needs it with the health it cost.</summary>
    public Vector3 HitFrom;

    /// <summary>Seconds a backflip takes.</summary>
    const float FlipSeconds = 0.55f;
    /// <summary>Metres a raider's leap goes up, and since when it is in the air.</summary>
    const float LeapHeight = 1.25f;
    bool _flew; double _flying;
    /// <summary>Ticks a shot's kick takes to settle.</summary>
    const float KickTicks = 12f;

    void Meet(int id, int health, int rounds)
    {
        if (id != _id) (_id, _health, _hits, _rounds, _fired, _met, _trick, HitFrom, _loads) = (id, health, 0, rounds, -1e9, false, Trick.None, default, false);
        if (health < _health) _hits++;
        _health = health;
    }

    /// <summary>This player at <paramref name="part"/> of the way to the next tick.</summary>
    public State Of(OwnPlayer me, float part)
    {
        Meet(me.Id, me.Health, 0);
        ref var m = ref me.State.Motor;
        ref var k = ref me.State.Skills;
        float now = me.Tick + part;
        var (main, off) = (me.Kit.Loadout.MainWeapon(k.DrawnSet), me.Kit.Loadout.OffWeapon(k.DrawnSet));
        var s = new State
        {
            At = me.Feet, Velocity = m.Velocity, Yaw = me.Facing, Pitch = m.ViewPitch, Wall = new(m.WallNormal.X, 0f, m.WallNormal.Y), Anchor = m.AnchorA,
            Main = Of(main), Off = Of(off), Prize = main == WeaponKind.Bellringer, Jumps = m.JumpsUsed, Hits = _hits, HitFrom = HitFrom, Health = me.Health / (float)Math.Max(1, me.MaxHealth), RunSpeed = me.Kit.Motor.runSpeed, SprintSpeed = me.Kit.Motor.sprintSpeed,
            MainHand = Of(in k.Main, main, false, now), OffHand = k.Off.Ability == k.Main.Ability && k.Off.Start == k.Main.Start ? default : Of(in k.Off, off, true, now),
        };
        s.Is = Flags(m.Grounded, m.OnWall, m.IsDashing(me.Tick), m.IsSliding(me.Tick), m.Aiming, me.Health <= 0, m.Mode, me.State.Twist.Pose);
        if (s.MainHand.Act == Act.None && Gun(main)) s.MainHand = Shot(now - me.State.Gun.LastShot, main);
        else if (s.OffHand.Act == Act.None && !Gun(main) && Gun(off)) s.OffHand = Shot(now - me.State.Gun.LastShot, off);
        if (PlayerSim.GunOf(in me.Kit.Loadout, k.DrawnSet, out _, out _) is { } gun && GunRules.Into(in me.State.Gun, gun, now) is >= 0.0 and var into) s.Reload = Through((float)into, GunRules.Length(in me.State.Gun, gun));
        Free(ref s, main, now);
        Flip(ref s, me.State.MoveSkill, now - me.State.MoveTick);
        if (m.Mode == MotorMode.Ride) (s.At, s.Velocity) = (s.At + Vector3.UnitY * BodyShape.Saddle, default);
        Notice(ref s, now, m.JumpsUsed, m.Mode != MotorMode.Normal);
        return s;
    }

    /// <summary>Somebody else as the server showed him at tick <paramref name="shown"/>.</summary>
    public State Of(in BodyNews o, double shown, in MotorSettings speeds)
    {
        Meet(o.Id, o.Health, o.Rounds);
        if (o.Rounds != _rounds) (_rounds, _fired) = (o.Rounds, shown);
        var s = new State
        {
            At = o.Feet, Velocity = o.Velocity, Yaw = o.Yaw, Pitch = o.Pitch, Main = Of(o.Weapon), Off = Of(o.OffWeapon), Prize = o.Weapon == WeaponKind.Bellringer, Jumps = o.Jumps, Hits = _hits, HitFrom = HitFrom, Health = o.Health / (float)Math.Max(1, o.MaxHealth),
            RunSpeed = speeds.runSpeed, SprintSpeed = speeds.sprintSpeed, MainHand = Of(o.Main, o.Weapon, false, (float)(shown - o.MainStart)), OffHand = Of(o.Off, o.OffWeapon, true, (float)(shown - o.OffStart)),
        };
        s.Is = Flags(o.Grounded, o.OnWall, o.Dashing, o.Sliding, o.Aiming, o.Dead, o.Mode, o.Pose);
        // nobody is told which wall: it is on the side he does not lean to, and the view's search finds it
        s.Wall = o.Wall;
        s.Anchor = o.Feet + Vector3.UnitY * 6f + Maths.Turn(o.Yaw, Vector3.UnitZ) * 6f;
        if (s.MainHand.Act == Act.None && Gun(o.Weapon)) s.MainHand = Shot((float)(shown - _fired), o.Weapon);
        else if (s.OffHand.Act == Act.None && !Gun(o.Weapon) && Gun(o.OffWeapon)) s.OffHand = Shot((float)(shown - _fired), o.OffWeapon);
        // that somebody reloads is told, not since when: it counts from the first moment it is seen
        if (o.Reloading && !_loads) _loading = shown;
        _loads = o.Reloading;
        if (_loads && (GunRules.Spec(o.Weapon) ?? GunRules.Spec(o.OffWeapon)) is { } gun) s.Reload = Through((float)(shown - _loading), gun.ReloadTicks);
        Free(ref s, o.Weapon, shown);
        Flip(ref s, o.Move, (float)(shown - o.MoveStart));
        if (o.WideOpen) s.Is |= Is.Reeling;
        if (o.Coils) s.Is |= Is.Coiled; else if (o.WindingUp) s.Is |= Is.WindingUp;
        if (o.Flies)
        {
            // it slides along the ground for the rules, and jumps for the eye
            if (!_flew) _flying = shown;
            float along = Math.Clamp((float)(shown - _flying) / (Sapien.Online.Sparrer.LeapSeconds * 60f), 0f, 1f);
            s.Is = (s.Is | Is.WindingUp) & ~Is.Grounded;
            s.At.Y += LeapHeight * 4f * along * (1f - along);
            s.Velocity.Y = LeapHeight * 4f * (1f - 2f * along) / Sapien.Online.Sparrer.LeapSeconds;
        }
        _flew = o.Flies;
        if (o.Down) s.Is = (s.Is | Is.Downed) & ~Is.Dead;
        if (o.Mode == MotorMode.Ride) (s.At, s.Velocity) = (s.At + Vector3.UnitY * BodyShape.Saddle, default);
        Notice(ref s, shown, o.Jumps, o.Mode != MotorMode.Normal);
        return s;
    }

    static float Through(float ticks, int all) => Math.Clamp(ticks / all, 0.001f, 1f);

    /// <summary>
    /// The moments nobody is told of, seen from the movement itself, so that they look the same for everybody: a jump out of a dash, a push off a
    /// ledge, a roll that kept a hard fall's speed, a kick off a head, a throw by a blast, a wound-up blow landing.
    /// </summary>
    void Notice(ref State s, double tick, int jumps, bool ropes)
    {
        bool air = (s.Is & (Is.Grounded | Is.OnWall | Is.Hanging | Is.Climbing)) == 0 && !ropes, wasAir = (_was & (Is.Grounded | Is.OnWall | Is.Hanging | Is.Climbing)) == 0;
        float flat = new Vector2(s.Velocity.X, s.Velocity.Z).Length(), jolt = (s.Velocity - _velocity).Length();
        if ((s.Is & Is.Dashing) != 0) _dashed = tick;
        if (_met && tick > _tick)
        {
            bool skill = tick - _dashed < 3 || (s.Is & (Is.Flipping | Is.Grappling | Is.Riding)) != 0 || ropes;
            if ((_was & Is.WindingUp) != 0 && (s.Is & Is.WindingUp) == 0) Start(Trick.Strike);
            else if ((_was & Is.Climbing) != 0 && air && s.Velocity.Y > 3f) Start(Trick.LedgeKick);
            else if (air && !wasAir && s.Velocity.Y > 2f && tick - _dashed < 14 && flat > 8f) Start(Trick.DashJump);
            else if (_velocity.Y < -11f && s.Velocity.Y > -1f && flat > 6f) Start(Trick.Roll);
            else if (air && wasAir && !skill && jumps == _jumps && _velocity.Y < -1.5f && s.Velocity.Y > 3f) Start(Trick.Bounce);
            else if (air && !skill && jumps == _jumps && jolt > 8f && s.Velocity.Y > 2f) Start(Trick.Blasted);
            // landed: nothing of the air is left
            if (!air && _trick is Trick.DashJump or Trick.LedgeKick or Trick.Bounce or Trick.Blasted) _trick = Trick.None;
        }
        if (!_met || tick > _tick) (_met, _tick, _was, _velocity, _jumps) = (true, tick, s.Is, s.Velocity, jumps);
        (s.Trick, s.TrickAge) = (_trick, (float)((tick - _began) / 60.0));
        void Start(Trick t) => (_trick, _began) = (t, tick);
    }
    bool _met; double _tick, _dashed = -1e9, _began; Is _was; Vector3 _velocity; int _jumps; Trick _trick;

    static Is Flags(bool grounded, bool wall, bool dashes, bool slides, bool aims, bool dead, MotorMode mode, TwistPose pose)
    {
        Is s = 0;
        if (grounded) s |= Is.Grounded;
        if (wall) s |= Is.OnWall;
        if (dashes) s |= Is.Dashing;
        if (slides) s |= Is.Sliding | Is.Grounded;
        s |= pose switch { TwistPose.Climbing => Is.Climbing, TwistPose.OnRail => Is.OnRail | Is.Grounded, TwistPose.Skimming => Is.Skimming | Is.Grounded, _ => 0 };
        if (aims) s |= Is.Aiming;
        if (dead) s |= Is.Dead;
        return s | mode switch { MotorMode.Grapple => Is.Grappling, MotorMode.Zip => Is.Riding, MotorMode.Hang => Is.Hanging, MotorMode.Rise or MotorMode.Beast => Is.Grounded, MotorMode.Ride => Is.Astride | Is.Grounded, MotorMode.Glide => Is.Hanging, _ => 0 };
    }

    static bool Gun(WeaponKind w) => WeaponCatalog.Family(w) == WeaponFamily.Gun;

    /// <summary>With a gun in both hands the free one throws and places things, while the other keeps hold of it.</summary>
    void Free(ref State s, WeaponKind weapon, double now)
    {
        if (s.MainHand.Act is Act.Throw or Act.Lob or Act.Point && Gun(weapon) && s.Off == Held.Nothing) (s.MainHand, s.OffHand) = (default, s.MainHand with { BothHands = false });
        // how long somebody holds on to a grenade is up to him, and nobody is told when it leaves: it is when he stops
        ref var hand = ref s.Off == Held.Nothing && s.OffHand.Act == Act.Throw ? ref s.OffHand : ref s.MainHand;
        bool holds = hand.Act == Act.Throw && hand.Phase != Phase.Recovery;
        if (hand.Act == Act.Throw && !holds) _threw = -1e9; else if (holds) (_threw, _threwFree) = (now, s.Off == Held.Nothing && s.OffHand.Act == Act.Throw);
        else if (now - _threw is >= 0.0 and < ThrowTicks)
        {
            var through = new Doing { Act = Act.Throw, Phase = Phase.Recovery, T = (float)((now - _threw) / ThrowTicks) };
            if (_threwFree) s.OffHand = through; else if (s.MainHand.Act == Act.None) s.MainHand = through;
        }
    }

    double _threw = -1e9; bool _threwFree;
    const double ThrowTicks = 36.0;

    static Doing Shot(float ticks, WeaponKind w) => ticks is < 0f or >= KickTicks ? default : new() { Act = Act.Fire, Phase = Phase.Recovery, T = ticks / KickTicks, BothHands = WeaponCatalog.IsTwoHanded(w) };

    static void Flip(ref State s, ushort skill, float ticks)
    {
        if (skill != SkillIds.VaultShot || ticks < 0f || ticks >= FlipSeconds * 60f || (s.Is & Is.Grounded) != 0) return;
        s.Is |= Is.Flipping;
        s.Flip = ticks / (FlipSeconds * 60f);
    }

    static Doing Of(in HandTrack t, WeaponKind weapon, bool off, float now) =>
        t.Busy && now < t.End ? Of(Pose(t.Ability, weapon, off), WeaponCatalog.IsTwoHanded(weapon), now - t.Start, t.Active - t.Start, t.Recovery - t.Start, t.End - t.Start) : default;

    static Doing Of(ushort skill, WeaponKind weapon, bool off, float since)
    {
        if (skill == 0 || since < 0f || !SkillCatalog.TryGet(skill, out var info)) return default;
        var spec = info.ToSpec();
        bool swing = skill == SkillIds.Attack && WeaponCatalog.IsMelee(weapon);
        int active = swing ? WeaponCatalog.SwingWindupTicks : spec.WindupTicks, back = active + (swing ? WeaponCatalog.SwingActiveTicks : Math.Max(spec.ActiveTicks, spec.HoldMaxTicks)), end = back + (swing ? WeaponCatalog.SwingRecoveryTicks : spec.RecoveryTicks);
        return since >= end ? default : Of(Pose(skill, weapon, off), WeaponCatalog.IsTwoHanded(weapon), since, active, back, end);
    }

    static Doing Of(Act act, bool both, float t, float active, float back, float end)
    {
        var (phase, from, to) = t < active ? (Phase.Windup, 0f, active) : t < back ? (Phase.Active, active, back) : (Phase.Recovery, back, end);
        return new() { Act = act, Phase = phase, BothHands = both, T = to > from ? Math.Clamp((t - from) / (to - from), 0f, 1f) : 1f };
    }

    public static Held Of(WeaponKind w) => w switch
    {
        WeaponKind.Longbow => Held.Bow, WeaponKind.Pistol => Held.Pistol, WeaponKind.Rifle or WeaponKind.Bellringer => Held.Rifle, WeaponKind.Sword => Held.Blade, WeaponKind.Dagger => Held.Dagger, WeaponKind.Greatsword or WeaponKind.Hammer => Held.GreatBlade,
        WeaponKind.Staff => Held.Staff, WeaponKind.Wand => Held.Wand, _ => Held.Nothing,
    };

    /// <summary>Which pose a skill takes with a weapon: every skill works with every weapon.</summary>
    static Act Pose(ushort skill, WeaponKind weapon, bool off)
    {
        var family = WeaponCatalog.Family(weapon);
        switch (skill)
        {
            case SkillIds.HailstormFlask or SkillIds.PowderKeg: return Act.Lob;
            case SkillIds.FragGrenade: return Act.Throw;
            case SkillIds.DeployCover: return Act.Point;
            case SkillIds.SnareTrap: return Act.Point;
            case SkillIds.DeflectingVolley: return Act.Volley;
            case SkillIds.Parry: return Act.Guard;
            case SkillIds.RainOfArrows: return family == WeaponFamily.Bow ? Act.SkyShot : Act.Throw;
        }
        bool attack = skill == SkillIds.Attack;
        return family switch
        {
            WeaponFamily.Bow => Act.BowDraw, WeaponFamily.Gun => Act.Fire, WeaponFamily.Focus => Act.Cast,
            WeaponFamily.Melee => !attack ? Act.Throw : off || weapon == WeaponKind.Dagger ? Act.Stab : Act.Swing,
            _ => attack ? Act.Stab : Act.Throw,
        };
    }
}

/// <summary>The level under people's feet, for Engine/Motion. Water gives way.</summary>
sealed class Footground(ISolids solids) : IGround
{
    public bool Under(Vector3 from, float deep, out float height, out Vector3 normal)
    {
        bool found = solids.Ray(from, -Vector3.UnitY, deep, out var hit) && hit.Surface != Surface.Water;
        (height, normal) = found ? (hit.Point.Y, hit.Normal) : (0f, Vector3.UnitY);
        return found;
    }
}
