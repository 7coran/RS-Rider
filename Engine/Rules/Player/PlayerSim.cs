using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Player
{
    /// <summary>
    /// Everything about a player that one tick changes and the next needs. The owner predicts it, the server decides it, both with
    /// <see cref="PlayerSim.Step"/>. Plain numbers only; every timer is the tick it ends on.
    /// </summary>
    public struct PlayerState
    {
        /// <summary>The feet.</summary>
        public Vector3 Position;
        public MotorState Motor;
        /// <summary>Climbing, rails, water: the switchable movement rules.</summary>
        public MoveTwistState Twist;
        public AbilityState Skills;
        public GunState Gun;
        /// <summary>The last movement skill and when (for the animation).</summary>
        public int MoveTick;
        public ushort MoveSkill;
        /// <summary>When each hand's action was delivered, for skills that act on release.</summary>
        public int MainDelivered, OffDelivered;
        /// <summary>Buttons held on the tick before, to find presses.</summary>
        public uint HeldBefore;

        public static PlayerState At(Vector3 place, float yaw, in PlayerKit kit)
        {
            var p = new PlayerState { Position = MotorSimulation.Quantize(place), Motor = MotorState.Initial, Gun = GunRules.Fresh };
            p.Motor.FacingYaw = p.Motor.ViewYaw = yaw;
            AbilitySimulation.ResetForLoadout(ref p.Skills, in kit.Loadout);
            p.Skills.Mana = kit.Loadout.ManaMax;
            return p;
        }

        /// <summary>The same to the last bit? Both must have come from <see cref="At"/> or a copy.</summary>
        public static bool Same(in PlayerState a, in PlayerState b) =>
            MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in a, 1)).SequenceEqual(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in b, 1)));
    }

    /// <summary>What a tick reads and never changes: the server decides it, the owner is told.</summary>
    public struct PlayerKit
    {
        public MotorSettings Motor;
        public AbilityLoadout Loadout;
        public Vector3 Home;
        public float HomeYaw;
        /// <summary>The switchable rules in force (<see cref="TwistCatalog"/>).</summary>
        public Twist Twists;
        public byte Minions;
        public bool Dead;
        /// <summary>No key does anything for now.</summary>
        public bool Held;
        /// <summary>Players of any other party are in this one's way (<see cref="Bystanders"/>); 0 = none are: only in an extraction dungeon do strangers block each other, or somebody could stand in a shop's door.</summary>
        public int Party;
    }

    /// <summary>What happened on a tick, for sounds, pictures and the server's hits.</summary>
    public struct PlayerEvents
    {
        public MotorEvents Motor;
        public TwistEvents Twist;
        public AbilityEvents Skills;
        /// <summary>A round left the gun: from where, which way, at the locked target or not, and what it does to a body.</summary>
        public bool Shot, ShotLocked;
        public Vector3 ShotFrom, ShotWay;
        public int ShotDamage;
        /// <summary>Active Reload: 1 the moment was caught, 2 it was missed.</summary>
        public byte Caught;
        /// <summary>The rounds of a reload went in on this tick: the bolt goes home.</summary>
        public bool Loaded;
    }

    /// <summary>One tick of a player: skills, then movement, then the gun. The same call on the server, on the owner's machine and on every replay.</summary>
    public static class PlayerSim
    {
        public const float Dt = 1f / 60f;
        public const float HeadHeight = 1.6f, HandHeight = 1.4f, HandAside = 0.28f, AimFar = 400f;
        /// <summary>The camera may be at most this far from the head, or the head is used.</summary>
        public const float CameraReach = 11f;

        /// <param name="world">Where skills act. <see cref="NoSkillWorld"/> on replays.</param>
        /// <param name="firstTime">False when this tick was simulated before: only what moves the caster runs again.</param>
        /// <param name="scene">The level's rails and water, if it has any.</param>
        /// <param name="near">Who is in the way, as this player saw them when they gave the input.</param>
        public static void Step(ref PlayerState p, PlayerInput input, in PlayerKit kit, int who, int tick, ISolids solids, ISkillWorld world,
            bool firstTime, ref PlayerEvents ev, MoveScene scene = null, in Bystanders near = default)
        {
            input.Sanitize(kit.Motor.minPitch, kit.Motor.maxPitch);
            if (kit.Dead || kit.Held)
            {
                input.MoveX = input.MoveY = 0;
                input.Held = input.Hotbar = 0;
                input.Jump = input.Dash = input.Fire = default;
            }
            if (!firstTime && !world.Decides) world = NoSkillWorld.Instance;

            var still = solids;
            Skills(ref p, in input, in kit, who, tick, solids, world, firstTime, ref ev);
            if (Stands(in p.Skills, in kit.Loadout, SkillIds.IronStance)) Forces.Slow(ref p.Motor, 0.5f, 0.1f, tick);
            if (!kit.Dead) near.Hold(ref p.Motor, p.Position, tick, Dt);

            // A cart or boat takes along whoever stands on it. Their velocity is what they do on board: its own is added when they leave the deck, taken off when they land.
            var movers = scene?.Movers;
            bool stood = p.Motor.Grounded, aboard = false;
            Vector3 carried = default;
            if (movers != null)
            {
                aboard = stood && movers.Under(solids, p.Position, tick - 1, out carried);
                if (aboard) p.Position = Aboard(p.Position + carried, tick);
                solids = movers.With(solids, p.Position, tick);
            }
            ev.Twist = MoveTwists.Step(ref p.Twist, ref p.Motor, ref p.Position, in input, in kit.Motor, tick, Dt, solids, scene ?? MoveScene.Empty, kit.Twists, out var moved);
            if (aboard && !p.Motor.Grounded) p.Motor.Velocity += new Vector3(carried.X, 0f, carried.Z) / Dt;
            else if (movers != null && !stood && p.Motor.Grounded && movers.Under(still, p.Position, tick, out carried)) p.Motor.Velocity -= new Vector3(carried.X, 0f, carried.Z) / Dt;
            ev.Motor = moved;
            if (moved.FellOutOfWorld)
            {
                p.Position = MotorSimulation.Quantize(kit.Home);
                p.Motor = MotorState.Initial;
                p.Twist = default;
                p.Motor.FacingYaw = p.Motor.ViewYaw = kit.HomeYaw;
            }

            if (!kit.Dead) Trigger(ref p, in input, in kit, who, tick, world, ref ev);
            p.HeldBefore = input.Held;
        }

        /// <summary>
        /// To whole millimetres like every place, but up or down by lot, the same lot for everybody on a tick. A boat that turns takes a body along by
        /// less than half a millimetre a tick: always rounded to the nearest, the body would stay behind and creep across the deck.
        /// </summary>
        static Vector3 Aboard(Vector3 at, int tick)
        {
            uint lot = (uint)tick * 2654435761u;
            const float Part = 1f / (1024f * MotorSimulation.PositionQuantization);
            return MotorSimulation.Quantize(at + new Vector3((lot >> 22) - 511.5f, 0f, (lot >> 12 & 1023u) - 511.5f) * Part);
        }

        /// <summary>Is this skill, one that is switched on and off, on?</summary>
        public static bool Stands(in AbilityState s, in AbilityLoadout l, ushort toggle)
        {
            if (s.ToggleMask == 0) return false;
            for (int i = 0; i < AbilityLoadout.SlotCount; i++) if (l.AbilityOnSlot(i) == toggle && AbilitySimulation.IsToggleOn(in s, i)) return true;
            return false;
        }

        // ---------------------------------------------------------------- skills

        static void Skills(ref PlayerState p, in PlayerInput input, in PlayerKit kit, int who, int tick, ISolids solids, ISkillWorld world, bool firstTime, ref PlayerEvents ev)
        {
            AimRay(in p, in input, out var eye, out var aim);
            var ai = new AbilityInput { Held = input.Hotbar, SwapPressed = input.IsHeld(Buttons.Swap) && (p.HeldBefore & Buttons.Swap) == 0 };
            if (!p.Motor.Grounded) ai.Conditions |= CasterConditions.Airborne;
            if (kit.Minions > 0) ai.Conditions |= CasterConditions.HasMinion;
            if (kit.Dead) ai.Conditions |= CasterConditions.Incapacitated;
            // nobody to channel at: the key does nothing, and losing them ends a held beam
            if (ai.Held != 0 && input.Target == 0) ai.Held &= ~ChanneledKeys(in kit.Loadout);

            ref var events = ref ev.Skills;
            events.Clear();
            AbilitySimulation.Step(ref p.Skills, in kit.Loadout, in ai, tick, SkillTable.Specs, ref events);
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                var skill = e.AbilityId != 0 ? SkillTable.Get(e.AbilityId) : null;
                if (skill == null) continue;
                ref int delivered = ref e.Hand == Hand.Off ? ref p.OffDelivered : ref p.MainDelivered;
                if (e.Type == AbilityEventType.Delivered)
                {
                    delivered = tick;
                    if (skill.Id > SkillIds.Attack && kit.Twists.Has(Twist.GunAndSkill)) GunRules.Feed(ref p.Gun, in kit.Loadout);
                    if (skill.Info.Channel == ActionChannel.Movement) { p.MoveSkill = skill.Id; p.MoveTick = tick; }
                    if (!skill.OnRelease) Deliver(ref p, in input, in kit, skill, e.Hand, 0, who, tick, eye, aim, solids, world, firstTime);
                }
                else if (e.Type == AbilityEventType.Released && skill.OnRelease)
                    Deliver(ref p, in input, in kit, skill, e.Hand, tick - delivered, who, tick, eye, aim, solids, world, firstTime);
            }
        }

        static void Deliver(ref PlayerState p, in PlayerInput input, in PlayerKit kit, SkillEntry skill, Hand hand, int heldTicks, int who, int tick,
            Vector3 eye, Vector3 aim, ISolids solids, ISkillWorld world, bool firstTime)
        {
            if (skill.Effects.Length == 0) return;
            var use = new SkillUse
            {
                World = world, Solids = solids, Me = ref p, Who = who, Tick = tick, Skill = skill, Hand = hand, HeldTicks = heldTicks,
                Weapon = kit.Loadout.WeaponFor(p.Skills.DrawnSet, hand), Loadout = ref kit.Loadout, Minions = kit.Minions,
                Potency = TierRules.Potency(skill.Info.RequiredLevel, kit.Loadout.Level),
                From = p.Position + Vector3.UnitY * HandHeight + Maths.Turn(p.Motor.FacingYaw, new Vector3(hand == Hand.Off ? -HandAside : HandAside, 0f, 0f)),
                Aim = aim, Point = eye + aim * AimFar, Normal = Vector3.UnitY,
            };
            float far = AimFar;
            if (solids.Ray(eye, aim, AimFar, out var hit)) { far = hit.Far; use.Point = hit.Point; use.Normal = hit.Normal; use.OnSomething = true; }
            // Shots leave the hand beside the camera's line: aim onto the body under the crosshair, or they pass a small one by.
            float body = world.FirstBody(who, eye, aim, far);
            if (body < far) { use.Point = eye + aim * body; use.Normal = -aim; use.OnSomething = true; }
            if (input.Target != 0 && (skill.Channeled || skill.Id == SkillIds.Attack && FollowsLock(in input)))
                world.TryLock(who, input.Target, p.Position + Vector3.UnitY * HeadHeight, aim, skill.Channeled ? 180f : LockRules.FireAngle, out use.Lock);

            foreach (var effect in skill.Effects)
                if (firstTime || effect.Predicted) effect.Do(in use);
        }

        static bool FollowsLock(in PlayerInput input) => StyleRules.GoesToTarget(false, true, input.IsHeld(Buttons.Shooter), input.IsHeld(Buttons.Aim));

        static uint ChanneledKeys(in AbilityLoadout l)
        {
            uint keys = 0;
            for (int i = 0; i < AbilityLoadout.SlotCount; i++)
                if (SkillTable.Get(l.AbilityOnSlot(i)) is { Channeled: true }) keys |= 1u << i;
            return keys;
        }

        /// <summary>The camera's line from the input: it must start near the head, and the part behind the player is skipped.</summary>
        public static void AimRay(in PlayerState p, in PlayerInput input, out Vector3 from, out Vector3 way)
        {
            way = Maths.Look(input.Yaw, input.Pitch);
            var head = p.Position + Vector3.UnitY * HeadHeight;
            from = input.AimOrigin;
            if (Vector3.DistanceSquared(from, head) > CameraReach * CameraReach) from = head;
            float behind = Vector3.Dot(head - from, way);
            if (behind > 0f) from += way * behind;
        }

        // ---------------------------------------------------------------- the gun

        /// <summary>Recoil Surf: metres a second a shot in the air pushes its shooter back.</summary>
        const float RecoilSurf = 1.3f;

        /// <summary>
        /// The gun a weapon set fires, or null: the one in the right hand, or with Twin Grip the one beside a blade in the left,
        /// which then has the aim button for its trigger.
        /// </summary>
        public static GunSpec GunOf(in AbilityLoadout l, int set, out WeaponKind kind, out bool left)
        {
            kind = l.MainWeapon(set);
            left = false;
            var gun = GunRules.Spec(kind);
            if (gun != null || !WeaponCatalog.IsMelee(kind) || !l.HasPassive(SkillIds.TwinGrip)) return gun;
            var other = l.OffWeapon(set);
            if (GunRules.Spec(other) is not { } second) return null;
            (kind, left) = (other, true);
            return second;
        }

        static void Trigger(ref PlayerState p, in PlayerInput input, in PlayerKit kit, int who, int tick, ISkillWorld world, ref PlayerEvents ev)
        {
            var gun = GunOf(in kit.Loadout, p.Skills.DrawnSet, out var kind, out bool left);
            uint pressed = input.Held & ~p.HeldBefore;
            byte tried = p.Gun.Tried;
            int used = p.Gun.Used(p.Skills.DrawnSet);
            bool loads = p.Gun.ReloadEnd != 0 && p.Gun.Set == p.Skills.DrawnSet;
            bool shooter = input.IsHeld(Buttons.Shooter);
            float spread = gun != null ? GunRules.Spread(in p.Gun, gun, tick, shooter) : 0f;
            bool fires = GunRules.Step(ref p.Gun, gun, p.Skills.DrawnSet, new GunInput
            {
                Held = input.IsHeld(left ? Buttons.Aim : Buttons.Fire), Pressed = left ? (pressed & Buttons.Aim) != 0 : input.Fire.IsSet,
                Reload = input.IsHeld(Buttons.Reload), Aim = !left && input.IsHeld(Buttons.Aim), Shooter = shooter,
                Busy = left ? p.Skills.Off.Busy : p.Skills.Main.Busy && p.Skills.Main.Ability != SkillIds.Attack,
                Catch = (pressed & Buttons.Reload) != 0 && kit.Loadout.HasPassive(SkillIds.ActiveReload),
                LoadsAway = kit.Loadout.HasPassive(SkillIds.QuickHands),
                Haste = 1f + AbilitySimulation.HastePercentPerStack * p.Skills.HasteStacks / 100f,
            }, tick);
            if (p.Gun.Tried != tried) ev.Caught = p.Gun.Tried;
            ev.Loaded = loads && p.Gun.Used(p.Skills.DrawnSet) < used;
            if (!fires) return;
            ev.Shot = true;
            ev.ShotDamage = (int)MathF.Round(WeaponCatalog.Get(kind).Damage * gun.DamageShare * TierRules.Potency(1, kit.Loadout.Level));
            AimRay(in p, in input, out ev.ShotFrom, out ev.ShotWay);
            if (!p.Motor.Grounded && kit.Loadout.HasPassive(SkillIds.RecoilSurf)) Forces.Add(ref p.Motor, ev.ShotWay * -RecoilSurf);
            var head = p.Position + Vector3.UnitY * HeadHeight;
            if (input.Target != 0 && (left ? !shooter : FollowsLock(in input)) && world.TryLock(who, input.Target, head, ev.ShotWay, LockRules.FireAngle, out var aimed))
            {
                ev.ShotLocked = true;
                ev.ShotFrom = head;
                ev.ShotWay = Maths.Unit(aimed.After(0f) - head);
            }
            else if (spread > 0.01f)
            {
                GunRules.Stray(spread, tick, who, out float up, out float right);
                ev.ShotWay = Stray(ev.ShotWay, up, right);
            }
        }

        /// <summary>A way turned by some degrees up and to the right of itself.</summary>
        public static Vector3 Stray(Vector3 way, float up, float right)
        {
            var side = Maths.Unit(new Vector3(way.Z, 0f, -way.X), Vector3.UnitX);
            var over = Vector3.Cross(way, side);
            var d = Maths.Look(right, -up);
            return Maths.Unit(side * d.X + over * d.Y + way * d.Z);
        }
    }
}
