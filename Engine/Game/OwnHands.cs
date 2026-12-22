using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Engine;
using Sapien.FirstPerson;
using Sapien.Player;

namespace Sapien.Game;

/// <summary>This player's hands and weapon once the camera is at the eyes. Reads the player's state and never changes it.</summary>
sealed class OwnHands
{
    /// <summary>How far the camera has glided to the eyes when the body goes and the hands come.</summary>
    public const float From = 0.6f;

    readonly HandsView _view;
    float _cast, _yaw, _pitch;
    int _shots, _set = -1;
    bool _drawn, _loads, _grenade;

    public OwnHands(HandsView view, GameSounds? sound)
    {
        _view = view;
        if (sound != null) view.Rig.Sounded = sound.Hands;
    }

    /// <summary>There is something to show; without it the hands of the body itself are all there is.</summary>
    public bool Shown => _view.Rig.Holding != Held.Nothing;
    /// <summary>Where this player's shots seem to start.</summary>
    public Vector3 Muzzle => _view.Muzzle;

    static Held For(WeaponKind kind) => kind switch
    {
        WeaponKind.Rifle => Held.Rifle, WeaponKind.Bellringer => Held.Prize, WeaponKind.Pistol => Held.Pistol,
        _ => WeaponCatalog.Family(kind) == WeaponFamily.Bow ? Held.Bow : Held.Nothing,
    };

    /// <summary>A round left the gun.</summary>
    public void Shot() => _shots++;

    /// <param name="tick">The moment shown: whole ticks and the part of the next one.</param>
    /// <param name="race">Whose arms these are.</param>
    /// <param name="aside">The bag is open and shows the body: nothing is held up.</param>
    public void Frame(OwnPlayer me, PlayerCamera camera, Controls controls, double tick, in Eye eye, Renderer renderer, float dt, PlayRace race, bool aside)
    {
        ref var s = ref me.State;
        int set = s.Skills.DrawnSet;
        var kind = me.Kit.Loadout.MainWeapon(set);
        _view.Rig.Orc = race == PlayRace.RedOrc;              // his colour is painted on, so the grey ones keep the gloves
        var held = camera.FirstPerson > From && me.Health > 0 && !aside ? For(kind) : Held.Nothing;
        var rig = _view.Rig;
        if (held != rig.Holding || held != Held.Nothing && set != _set)
        {
            if (held == Held.Nothing) rig.PutAway(); else rig.Take(held);
            (_set, _drawn, _cast, _yaw, _pitch) = (set, false, 0f, camera.Yaw, camera.Pitch);
        }

        var flat = new Vector3(s.Motor.Velocity.X, 0f, s.Motor.Velocity.Z);
        float run = MathF.Max(0.1f, me.Kit.Motor.runSpeed);
        var f = new ViewFrame
        {
            Dt = dt, LookYaw = Maths.AngleBetween(_yaw, camera.Yaw), LookPitch = camera.Pitch - _pitch, Aim = camera.AimBlend, ReloadTime = -1f,
            Strafe = Vector3.Dot(flat, eye.Right) / run, Speed = flat.Length() / run, VerticalSpeed = s.Motor.Velocity.Y, Grounded = s.Motor.Grounded, Sprinting = s.Motor.Sprinting, Sliding = s.Motor.IsSliding((int)tick), TriggerHeld = controls.Now.Fire,
        };
        (_yaw, _pitch) = (camera.Yaw, camera.Pitch);
        var b = new BowFrame();
        bool look = controls.Now.Reload && !_loads;
        _loads = controls.Now.Reload;

        if (held == Held.Bow)
        {
            bool drawing = Draws(in s, me.Kit.Loadout.WeaponFor(set, Hand.Main), tick, out b.Pull, out b.Sky, out bool gone, out bool throws);
            b.Drawing = drawing;
            b.Loosed = _drawn && !drawing && gone;        // a draw that is called off lets the string down
            _drawn = drawing;
            b.Cast = _cast = Maths.MoveTowards(_cast, throws ? 1f : 0f, dt / 0.10f);
            if (look && !drawing) rig.Inspect();
        }
        else if (GunRules.Spec(kind) is { } gun && held != Held.Nothing)
        {
            float into = MathF.Max(-1f, (float)GunRules.Into(in s.Gun, gun, tick) / 60f);
            int rounds = GunRules.Rounds(in s.Gun, gun, set);
            (f.Shots, f.Dry, f.ReloadTime, f.ReloadEmpty) = (_shots, rounds == 0, MathF.Max(into, -1f), s.Gun.EmptyReload);
            if (into >= 0f) f.Aim = 0f;
            f.Grenade = Holds(in s.Skills.Main, tick, out bool thrown) | Holds(in s.Skills.Off, tick, out bool other);
            f.Kept = _grenade && !f.Grenade && !(thrown || other);
            _grenade = f.Grenade;
            f.Cast = _cast = Maths.MoveTowards(_cast, Casts(in s.Skills.Main, tick) || Casts(in s.Skills.Off, tick) ? 1f : 0f, dt / 0.13f);
            // nothing to load: the same key looks the gun over
            if (look && into < 0f && rounds >= gun.Magazine && camera.AimBlend <= 0f) rig.Inspect();
        }
        _shots = 0;
        _view.Step(in f, in b, in eye, renderer);
    }

    /// <summary>A grenade is held up, its pin out; <paramref name="thrown"/>: it has just left.</summary>
    static bool Holds(in HandTrack t, double tick, out bool thrown)
    {
        bool grenade = t.Busy && t.Ability == SkillIds.FragGrenade;
        thrown = grenade && tick >= t.Active;
        return grenade && !thrown;
    }

    static bool Casts(in HandTrack t, double tick) => t.Busy && t.Ability is not (SkillIds.Attack or SkillIds.FragGrenade) && tick < t.Recovery;

    /// <summary>Is an arrow being drawn, and how far.</summary>
    /// <param name="gone">The arrow of this draw has left.</param>
    /// <param name="throws">The right hand does something else: a flask, a trap, a ward.</param>
    static bool Draws(in PlayerState s, WeaponKind weapon, double tick, out float pull, out bool sky, out bool gone, out bool throws)
    {
        (pull, sky, gone, throws) = (0f, false, false, false);
        for (int h = 0; h < 2; h++)
        {
            var t = s.Skills.GetTrack((Hand)h);
            if (!t.Busy) continue;
            if (t.Ability is SkillIds.HailstormFlask or SkillIds.SnareTrap or SkillIds.DeflectingVolley) { throws |= tick < t.Recovery; continue; }
            sky = t.Ability == SkillIds.RainOfArrows;
            if (tick >= t.Active) { gone = true; continue; }
            pull = Ease.Smooth(Ease.Clamp01((float)(tick - t.Start) / Math.Max(1, t.Active - t.Start)));
            return true;
        }
        // Vault Shot draws in the air
        double since = tick - s.MoveTick;
        if (s.MoveSkill == SkillIds.VaultShot && since is >= 0 and < 30)
        {
            if (since >= 18) gone = true; else { pull = (float)since / 18f; return true; }
        }
        return false;
    }
}
