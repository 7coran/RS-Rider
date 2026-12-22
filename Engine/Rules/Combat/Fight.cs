using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Net;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Combat
{
    /// <summary>How a hit found its target, which decides what it may earn (<see cref="HitRules"/>).</summary>
    public enum HitDelivery : byte { Area, Aimed, Locked }

    public struct HitInfo
    {
        public HitRegion Region;
        public HitDelivery Delivery;
        public ushort Skill;
        public Vector3 At, Way;
        /// <summary>Damage over time: keeps the caster's bonuses, builds no Rhythm.</summary>
        public bool Periodic;
        /// <summary>Does not count towards breaking a wind-up.</summary>
        public bool NoBreak;
        /// <summary>From an arm's length weapon; from something that had to fly here; left over from another kill.</summary>
        public bool Melee, Flew, Spilt;
        /// <summary>Told with the hit: a slug that stays, or slugs going off.</summary>
        public HitMarks Also;
        public readonly bool Precise => Delivery == HitDelivery.Aimed && Region == HitRegion.Weak;
    }

    public enum ShotEnd : byte { None, World, Target, Deflected, Expired }

    /// <summary>What everybody near may see of the fight, as it happens. The server passes it on; a game in one process draws it.</summary>
    public interface IFightWatcher
    {
        /// <summary>A shot is under way, or goes on in another direction. <paramref name="number"/> names it until it ends.</summary>
        void ShotLeft(int number, in ShotLaunch shot, int tick);
        void ShotEnded(int number, Vector3 at, Vector3 normal, ShotEnd how, int tick);
        /// <summary>A round from a gun: there at once.</summary>
        void Round(Body by, Vector3 to, Body hit, int tick);
        void Hurt(Body by, Body who, int amount, in HitInfo info, HitMarks marks, int tick);
        void Healed(Body by, Body who, int amount, int tick);
        void Channelled(Body by, Body from, Body to, ushort skill, int untilTick, int tick);
        /// <summary>A placed thing began, changed or ended: read it again.</summary>
        void Placed(int slot, in Placed thing, int tick);
        void Noise(Body by, Vector3 at, float carries);
        void Summon(Body by, string kind, int count, float seconds, Vector3 at);
        void Command(Body by, Vector3 to);
        void Sense(Body by, ushort skill, Vector3 at, Vector3 way);
        /// <summary>A switchable rule did something for a hit.</summary>
        void Twisted(Body by, Body who, FightMarks marks, int tick) { }
        /// <summary>Somebody dashed out of an attack at the last moment.</summary>
        void CloseCall(Body who, int tick) { }
    }

    /// <summary>How far a sound carries to creatures along open rooms, in metres.</summary>
    public static class Loudness
    {
        public const float Gunshot = 60f, Spell = 32f, Bow = 15f, Blade = 14f, Door = 26f, Search = 7f, Winch = 90f, Splintered = 24f, Shattered = 18f;
        public static float Of(WeaponFamily w) => w switch { WeaponFamily.Gun => Gunshot, WeaponFamily.Bow => Bow, WeaponFamily.Focus => Spell, _ => Blade };
    }

    /// <summary>
    /// Everything that decides a fight, on the server: who is hit, by how much, what stays standing in the world. Each tick:
    /// move every player (<see cref="Seat.Step"/>, on any threads), move the creatures, then <see cref="Step"/>.
    /// Shots are tested against where the shooter saw everybody and catch up with the present as they fly.
    /// </summary>
    public sealed partial class Fight
    {
        const float Dt = 1f / 60f;
        /// <summary>Metres a round flies.</summary>
        public const float Range = 150f;
        /// <summary>However late somebody sees the world, their hits reach no further back than this (250 ms).</summary>
        public const int MaxRewindTicks = 15;

        public readonly ISolids Solids;
        public readonly List<Body> Bodies = new();
        readonly List<Body> _byId = new() { null };
        /// <summary>Never null.</summary>
        public IFightWatcher Watcher;
        /// <summary>Levels, gear and traits: the damage of a hit once both sides count. None = as the skill says.</summary>
        public Func<Body, Body, int, HitInfo, int> Scale;
        public Func<Body, Body, float, float> ScaleHeal;
        /// <summary>A hit did damage: by whom (or null), to whom, how much.</summary>
        public Action<Body, Body, int, HitInfo> Settled;
        /// <summary>Harm that met the world, not a body: by whom, a line with a width, and how much. What stands there may break.</summary>
        public Action<Body, Vector3, Vector3, float, float> Struck;
        /// <summary>Nobody can hurt anybody here (a city).</summary>
        public bool Peace;
        public int Tick { get; private set; }
        /// <summary>Does something for each number below the first, on as many threads as the server has. For what touches one body and nothing else.</summary>
        public Action<int, Action<int>> Each = (n, one) => { for (int i = 0; i < n; i++) one(i); };
        /// <summary>Everything summoned.</summary>
        public readonly Thralls Thralls;

        public Fight(ISolids solids, IFightWatcher watcher) { Solids = solids; Watcher = watcher; Thralls = new(this); for (int i = 0; i < _placed.Length; i++) _placed[i] = new Placed(); }

        public Body Find(int id) => (uint)id < (uint)_byId.Count ? _byId[id] : null;

        Body Add(Side side, Seat seat)
        {
            int id = FirstId;
            while (id < _byId.Count && _byId[id] != null || Lent.Contains(id)) id++;
            return Add(id, side, seat);
        }

        Body Add(int id, Side side, Seat seat)
        {
            if (Find(id) != null) throw new InvalidOperationException($"there is a body {id} already");
            while (_byId.Count < id) _byId.Add(null);
            var b = new Body(id, side, seat);
            if (id == _byId.Count) _byId.Add(b); else _byId[id] = b;
            Bodies.Add(b);
            return b;
        }

        public Body AddPlayer(Vector3 at, float yaw, in PlayerKit kit, int party = 0)
        {
            var seat = new Seat(this) { Kit = kit };
            seat.Kit.Home = at; seat.Kit.HomeYaw = yaw;
            seat.State = PlayerState.At(at, yaw, in seat.Kit);
            var b = seat.Body = Add(Side.Players, seat);
            b.Party = party != 0 ? party : Alone(b);
            return b;
        }

        public Body AddCreature(Vector3 at, float yaw, int health, IMind mind, Side side = Side.Monsters)
        {
            var b = Add(side, null);
            (b.Place, b.Yaw, b.Health, b.MaxHealth, b.Mind) = (at, yaw, health, health, mind);
            return b;
        }

        /// <summary>Out of the fight. Whoever still remembers this body (who hit them last, whose shot that was) keeps only the body, not its mind and all that hangs on it.</summary>
        public void Remove(Body b)
        {
            Bodies.Remove(b);
            Forget(b);
            if (Find(b.Id) == b) _byId[b.Id] = null;
            if (b.Id < _wasId.Length && _wasId[b.Id] == b) _wasId[b.Id] = null;
            (b.Mind, b.HurtBy, b.Arts.Guard, b.Arts.Grudge) = (null, null, null, null);
        }

        /// <summary>What a player without a party goes by.</summary>
        public static int Alone(Body b) => 1000 + b.Id;
        public bool Allies(Body a, Body b) => a == b || a.Side == b.Side && (a.Side != Side.Players || a.Party == b.Party);
        public bool Enemies(Body a, Body b) => !Peace && !Allies(a, b) && b.Side != Side.Neutral;

        // ---------------------------------------------------------------- a tick

        public void Step(int tick)
        {
            Tick = tick;
            Thralls.Step(tick);
            Gather();
            FindDashers();
            for (int i = 0; i < Bodies.Count; i++)
                if (Bodies[i].Seat is { } seat && Bodies[i].Abroad == null)
                {
                    WatchMagazine(Bodies[i], seat);
                    Carry(Bodies[i], seat);
                    if (seat.Events.Loaded) Toll(Bodies[i], seat);
                    if (seat.Events.Shot) Fire(Bodies[i], seat);
                }
            for (int i = 0; i < _shots.Length; i++) if (_shots[i].Active) Fly(_shots[i]);
            StepArts();
            StepPlaced();
            StepChannels();
            StepBurns();
            StepDowned();
            StepWakes();
            StepLifts();
            StepShoved();
        }

        void Carry(Body by, Seat seat)
        {
            for (int i = 0; i < seat.Events.Skills.Count; i++)
            {
                var e = seat.Events.Skills[i];
                if (e.Type != AbilityEventType.Delivered || SkillTable.Get(e.AbilityId) is not { } skill) continue;
                bool moves = skill.Info.Channel == ActionChannel.Movement;
                if (moves) Rhythm.Hold(ref by.Rhythm, Tick);
                Thralls.Used(by, e.AbilityId);
                Imbue(by, skill.Info);
                Watcher.Noise(by, by.Feet, moves ? Loudness.Blade : Loudness.Of(WeaponCatalog.Family(seat.Kit.Loadout.WeaponFor(seat.State.Skills.DrawnSet, e.Hand))));
            }
            foreach (var order in seat.Orders)
            {
                int k = order.Index;
                switch (order.What)
                {
                    case Seat.Act.Shoot: Launch(by, seat.Shots[k]); Thralls.Mirror(by, seat.Shots[k]); break;
                    case Seat.Act.Hit: Area(by, seat.Hits[k], true); Thralls.Mirror(by, seat.Hits[k]); break;
                    case Seat.Act.Place: Place(by, seat.Places[k]); break;
                    case Seat.Act.Rain: Rain(by, seat.Rains[k]); break;
                    case Seat.Act.Channel: Strike(by, seat.Strikes[k]); break;
                    case Seat.Act.Status: Status(by, seat.Words[k].Status, seat.Words[k].Count); break;
                    case Seat.Act.Summon: Thralls.Summon(by, seat.Words[k].Kind, seat.Words[k].Count, seat.Words[k].Seconds, seat.Words[k].At); Watcher.Summon(by, seat.Words[k].Kind, seat.Words[k].Count, seat.Words[k].Seconds, seat.Words[k].At); break;
                    case Seat.Act.Command: Thralls.Rush(by, seat.Words[k].At); Watcher.Command(by, seat.Words[k].At); break;
                    case Seat.Act.Special:
                        var word = seat.Words[k];
                        if (SkillTable.Get(word.Skill).Info.Class == SkillClass.Summoner) Thralls.Use(by, word.Skill, word.At, word.Way); else Art(by, word.Skill, word.At, word.Way);
                        break;
                    case Seat.Act.Sense: Watcher.Sense(by, seat.Words[k].Skill, seat.Words[k].At, seat.Words[k].Way); break;
                }
            }
            seat.Clear();
        }

        // ---------------------------------------------------------------- who is where

        /// <summary>The moment a shooter saw, never the future and never further back than <see cref="MaxRewindTicks"/>.</summary>
        void Seen(Body by, out int tick, out float fraction)
        {
            (tick, fraction) = by.Seat != null ? ((int)by.Seat.Input.InterpolationTick, by.Seat.Input.InterpolationFraction) : (Tick, 1f);
            if (!(fraction > 0f && fraction <= 1f)) fraction = 1f;
            if (tick <= 0 || tick > Tick) (tick, fraction) = (Tick, 1f);
            if (tick - 1 + fraction < Tick - MaxRewindTicks) (tick, fraction) = (Tick - MaxRewindTicks, 1f);
        }

        Body Sweep(Body by, Shot flying, Vector3 from, Vector3 way, float radius, int tick, float fraction, ref float far, out HitRegion region)
        {
            Body first = null;
            region = HitRegion.None;
            var near = new Along(this, from, way, far, radius);
            while (near.Next())
            {
                var b = near.Now;
                if (b == by || b.Dead) continue;
                if (flying != null)
                {
                    if (flying.Already(b)) continue;
                    if (Enemies(by, b) ? flying.L.Damage <= 0f : flying.L.Heal <= 0f) continue;
                }
                if (!OnLine(b, tick, fraction, from, way, far, radius) || !b.Past.Sample(tick, fraction, out var f)) continue;
                float t = f.Sweep(from, way, radius, far, out var r);
                if (t < 0f || t >= far) continue;
                (far, first, region) = (t, b, r);
                near.Far = far;
            }
            return first;
        }

        internal float FirstBody(Body by, Vector3 from, Vector3 way, float far)
        {
            Seen(by, out int tick, out float fraction);
            Sweep(by, null, from, way, 0f, tick, fraction, ref far, out _);
            return far;
        }

        /// <summary>Nothing solid between two points.</summary>
        public bool Clear(Vector3 a, Vector3 b)
        {
            var d = b - a;
            float far = d.Length();
            return far < 1e-3f || !Solids.Ray(a, d / far, far, out _);
        }

        static Vector3 Middle(in HitboxFrame f) => (f.Torso.A + f.Torso.B) * 0.5f;

        internal bool TryLock(Body by, int target, Vector3 eye, Vector3 aim, float maxAngle, out LockAim aimed)
        {
            aimed = default;
            var b = Find(target);
            if (b == null || b.Dead || !Enemies(by, b) || b.Seat != null && b.Seat.State.Skills.IsStealthed(Tick)) return false;
            Seen(by, out int tick, out float fraction);
            Vector3 now = b.Centre, at = now, velocity = Vector3.Zero;
            bool player = b.Seat != null;
            int lag = player ? LockRules.PlayerLagTicks : 0;
            if (b.Past.Sample(tick, fraction, out var shown))
            {
                now = at = Middle(in shown);
                if (b.Past.Sample(tick - lag, fraction, out var then)) at = Middle(in then);
                if (b.Past.Sample(tick - lag - LockRules.VelocityTicks, fraction, out var before))
                {
                    velocity = (at - Middle(in before)) / (LockRules.VelocityTicks * Dt);
                    if (velocity.LengthSquared() > LockRules.MaxLeadSpeed * LockRules.MaxLeadSpeed) velocity = Vector3.Zero; // put somewhere, not running
                }
            }
            if (player) { at.Y = now.Y; velocity.Y = 0f; } // jumps are not straight lines: lead only sideways
            var to = now - eye;
            if (to.LengthSquared() > LockRules.KeepDistance * LockRules.KeepDistance) return false;
            var flat = new Vector3(to.X, 0f, to.Z);
            var ahead = Maths.Unit(new Vector3(aim.X, 0f, aim.Z));
            if (maxAngle < 180f && flat.LengthSquared() > 1f && Vector3.Dot(Maths.Unit(flat), ahead) < MathF.Cos(maxAngle * Maths.ToRadians)) return false;
            if (!Clear(eye, now)) return false;
            aimed = new LockAim { Active = true, Target = b.Id, Position = at, Velocity = velocity, Lag = lag * Dt };
            return true;
        }

        // ---------------------------------------------------------------- the one place where damage is settled

        /// <summary>One hit on one body. Every weapon, skill, trap and creature comes through here. Gives the damage done.</summary>
        public int Settle(Body by, Body who, float damage, in HitInfo info)
        {
            if (who == by || who.Dead || who.Untouchable) return 0;
            // whoever has them decides; what it comes to is known there a moment later
            if (who.Abroad != null) { who.Abroad.Hurt(by, who, damage, in info); return (int)MathF.Round(damage); }
            if (Stopped(by, who, damage, in info)) return 0;
            bool player = by?.Seat != null, toPlayer = who.Seat != null, peak = false;
            int amount = (int)MathF.Round(player ? damage * ArtBonus(by, in info) : damage);
            var facts = player && Twists != Twist.None ? Facts(by, who, in info) : default;
            if (player && info.Skill != 0)
            {
                bool locked = info.Delivery == HitDelivery.Locked;
                float rhythm = Rhythm.Bonus(in by.Rhythm, Tick);
                if (Twists != Twist.None) rhythm = MathF.Max(rhythm, FightTwists.Bonus(in by.Twist, in who.Twist, in facts, Twists));
                amount = (int)MathF.Round(amount * HitRules.Multiplier(info.Precise, locked, toPlayer, rhythm));
                if (toPlayer && HitRules.IsPowder(info.Skill)) amount = (int)MathF.Round(amount * HitRules.PowderToPlayers);
                peak = !info.Periodic && HitRules.IsPeak(info.Precise, locked, rhythm);
            }
            if (Scale != null && !info.Spilt) amount = Scale(by, who, amount, info);
            if (amount <= 0) return 0;
            amount = Guarded(who, amount);
            if (amount <= 0) { who.Hurts++; return 0; }
            if (toPlayer && amount >= who.Health && Thralls.Spares(who)) { who.Hurts++; return 0; }
            FightResult won = default;
            if (Twists != Twist.None)
            {
                if (toPlayer && who.Twist.Down) { FightTwists.Hurt(ref who.Twist, amount, who.MaxHealth, Tick, Twists); who.Hurts++; return 0; }
                if (toPlayer && amount >= who.Health && FightTwists.GoDown(ref who.Twist, Tick, Twists)) { amount = Math.Max(1, who.Health - 1); who.Health = amount + 1; }
                if (player) Earn(by, who, ref facts, amount, out won);
            }
            amount = Math.Min(amount, who.Health);
            who.Health -= amount;
            who.LastHurt = Tick;
            who.Hurts++;

            var marks = (info.Precise ? HitMarks.Precise : 0) | (peak ? HitMarks.Peak : 0) | (who.Dead ? HitMarks.Kill : 0) | info.Also;
            if (player)
            {
                if (!info.Periodic || who.Dead) Reward(by, info.Periodic ? (ushort)0 : info.Skill, marks);
                if (toPlayer) Forces.KnockOff(ref who.Seat.State.Motor, Tick);
                if (peak && !info.NoBreak) who.Mind?.Break(BreakRules.PeakPoints);
                if (!info.Periodic) After(by, who);
            }
            Watcher.Hurt(by, who, amount, in info, marks, Tick);
            Settled?.Invoke(by, who, amount, info);
            Thralls.Hurt(by, who, info.Skill == 0);
            ArtsAfter(by, who, amount, in info);
            if (Twists != Twist.None)
            {
                if (toPlayer && who.Dead) (who.Twist, who.Rounds) = (default, default);
                else if (toPlayer) FightTwists.Hurt(ref who.Twist, amount, who.MaxHealth, Tick, Twists);
                if ((won.Marks & ~FightMarks.Kill) != 0) Watcher.Twisted(by, who, won.Marks, Tick);
                if (player) Prime(by, who, in info);
                if (won.Spill >= 1f) SpillOver(by, who, won.Spill, in info);
            }
            return amount;
        }

        void Reward(Body by, ushort skill, HitMarks marks)
        {
            if (skill != 0) Rhythm.Land(ref by.Rhythm, skill, Tick);
            const HitMarks finish = HitMarks.Kill | HitMarks.Peak;
            if ((marks & finish) == finish && by.Seat.Kit.Loadout.HasPassive(SkillIds.KillConfirm))
            {
                AddMana(by.Seat, GunnerRules.KillConfirmMana);
                GunRules.Load(ref by.Seat.State.Gun, by.Seat.State.Skills.DrawnSet);
            }
            // several hits on one tick reach the owner as one: keep the best of their marks
            if (by.LandedTick == Tick) marks |= (HitMarks)(by.Landed & 0xFF);
            by.LandedTick = Tick;
            by.Landed = (by.Landed & ~0xFF) + 0x100 | (int)marks;
        }

        /// <summary>Tracker's Eye shows the struck to the party; hits keep Hailstorm going while a wall stands.</summary>
        void After(Body by, Body who)
        {
            ref var s = ref by.Seat.State.Skills;
            if (by.Seat.Kit.Loadout.HasPassive(SkillIds.TrackersEye)) Reveal(who, by.Party);
            if (s.HasteStacks > 0 && PartyWallStands(by)) AbilitySimulation.RefreshHaste(ref s, Tick + AbilityTime.ToTicks(HasteSeconds));
        }

        void Reveal(Body who, int party)
        {
            int until = Tick + AbilityTime.ToTicks(RevealSeconds);
            if (until > who.RevealedUntil || party != who.RevealParty) who.RevealedUntil = until;
            who.RevealParty = party;
        }

        public static void AddMana(Seat seat, float points) => AbilitySimulation.AddMana(ref seat.State.Skills, in seat.Kit.Loadout, Mana.FromPoints(points));

        public void Heal(Body by, Body who, float amount)
        {
            if (who.Dead || amount <= 0f) return;
            int whole = (int)MathF.Round(ScaleHeal?.Invoke(by, who, amount) ?? amount), n = Math.Min(who.MaxHealth - who.Health, whole);
            Healed(by, who, Math.Max(n, 0), whole - Math.Max(n, 0));
            if (n <= 0) return;
            who.Health += n;
            Watcher.Healed(by, who, n, Tick);
        }

        // ---------------------------------------------------------------- guns

        void Fire(Body by, Seat seat)
        {
            ref var e = ref seat.Events;
            Vector3 from = e.ShotFrom, way = e.ShotWay;
            var round = TakeRound(by, seat);
            Seen(by, out int tick, out float fraction);
            float far = Range;
            if (Stops.Ray(from, way, Range, out var wall)) far = wall.Far;
            var hit = Sweep(by, null, from, way, 0f, tick, fraction, ref far, out var region);
            var end = from + way * far;
            // seen over the shoulder, the shot must also be clear from the gun to where it lands
            bool eyes = seat.Input.IsHeld(Buttons.Shooter) && Vector3.DistanceSquared(from, by.Feet + Vector3.UnitY * 1.68f) < 0.8f * 0.8f;
            var muzzle = by.Feet + Vector3.UnitY * PlayerSim.HandHeight;
            var to = end - muzzle;
            float reach = to.Length();
            if (!eyes && reach > 0.05f && Stops.Ray(muzzle, to / reach, reach - 0.05f, out wall)) (hit, end) = (null, wall.Point);
            if (CoverStops(by, from, end, e.ShotDamage, out var at)) (hit, end) = (null, at);
            if (DomeStops(by, from, end, out at)) (hit, end) = (null, at);
            if (LightKegs(from, end, 0.05f, 1, out at)) (hit, end) = (null, at);
            if (ShotDown(by, from, end, Tick - tick + 1f - fraction, out at)) (hit, end) = (null, at);
            Watcher.Noise(by, by.Feet, Loudness.Gunshot);
            Watcher.Round(by, end, hit, Tick);
            if (hit == null) Struck?.Invoke(by, end, end, 0.08f, e.ShotDamage);
            if (_dashers.Count > 0) Passed(by, hit, from, way, Vector3.Distance(from, end), 0f);
            if (hit == null || !Enemies(by, hit)) return;
            var info = new HitInfo { Region = region, Skill = SkillIds.Attack, At = end, Way = way, Delivery = e.ShotLocked ? HitDelivery.Locked : HitDelivery.Aimed, NoBreak = Tick < by.NextBreak };
            bool stays = PlayerSim.GunOf(in seat.Kit.Loadout, seat.State.Skills.DrawnSet, out _, out _) is { Toll: > 0f };
            if (stays) info.Also = HitMarks.Slug;
            if (info.Precise && !info.NoBreak) by.NextBreak = Tick + GunRules.BreakTicks;
            if (Settle(by, hit, hit.Seat != null ? MathF.Round(e.ShotDamage * HitRules.PowderToPlayers) : e.ShotDamage, in info) > 0)
            {
                if (stays && !hit.Dead) Stick(by, hit, in info);
                if (info.Precise) AimPays(by);
                if (hit.Abroad == null)
                {
                    SetOff(by, hit);
                    if (round != MagazineKind.Plain) RoundHits(by, hit, round);
                }
            }
        }

        // ---------------------------------------------------------------- shots in the air

        sealed class Shot
        {
            public bool Active, Leapt, Slowed;
            public int PortalRest;
            public Body By;
            public ShotLaunch L;
            public Vector3 At, Velocity;
            public int Number, Left, Dies, SeenTick, Bounces, Chain, HitCount;
            public float SeenFraction, Times;
            public Meeting Taken;
            public readonly Body[] Hit = new Body[8];
            public bool Already(Body b) { for (int i = 0; i < HitCount; i++) if (Hit[i] == b) return true; return false; }
            /// <summary>A grenade goes off on its fuse or against an enemy, and the blast is all it does.</summary>
            public bool Fused => L.Style == ShotStyle.Frag;
        }

        Shot[] _shots = Array.Empty<Shot>();
        int _nextShot;

        public void Launch(Body by, in ShotLaunch launch)
        {
            Shot s = null;
            foreach (var one in _shots) if (!one.Active) { s = one; break; }
            if (s == null)
            {
                int had = _shots.Length;
                Array.Resize(ref _shots, Math.Max(64, had * 2));
                for (int i = had; i < _shots.Length; i++) _shots[i] = new Shot();
                s = _shots[had];
            }
            (s.Active, s.Leapt, s.By, s.L, s.At, s.Velocity) = (true, false, by, launch, launch.From, launch.Velocity);
            (s.Left, s.Dies, s.Bounces, s.Chain, s.Times) = (Tick, Tick + Math.Max(1, AbilityTime.ToTicks(launch.Seconds)), launch.Bounces, launch.ChainJumps, 1f);
            Array.Clear(s.Hit); s.HitCount = 0;
            s.Taken = default;
            (s.Slowed, s.PortalRest) = (false, 0);
            Seen(by, out s.SeenTick, out s.SeenFraction);
            Tell(s);
        }

        void Tell(Shot s)
        {
            s.Number = FirstShot + ++_nextShot;
            var now = s.L with { From = s.At, Velocity = s.Velocity };
            Watcher.ShotLeft(s.Number, in now, Tick);
        }

        void Fly(Shot s)
        {
            if (Tick >= s.Dies) { End(s, s.At, Vector3.UnitY, ShotEnd.Expired); return; }
            if (Of(PlacedKind.Field).Count > 0) Bend(s);
            s.Velocity.Y -= s.L.Gravity * Dt;
            var step = s.Velocity * Dt;
            float far = step.Length();
            if (far < 1e-5f) return;
            var way = step / far;
            bool wall = Stops.Cast(s.At, s.At, s.L.Radius, way, far, out var w);
            float reach = wall ? w.Far : far;

            // people as the shooter saw them, catching up with the present as the shot flies
            int seen = s.SeenTick + (Tick - s.Left);
            float fraction = s.SeenFraction;
            if (seen >= Tick) (seen, fraction) = (Tick, 1f);
            var hit = Sweep(s.By, s, s.At, way, s.L.Radius, seen, fraction, ref reach, out var region);
            if (s.L.Damage > 0f)
            {
                var end = s.At + way * reach;
                Through(s, s.At, end);
                if (_dashers.Count > 0) Passed(s.By, hit, s.At, way, reach, s.L.Radius);
                if (CoverStops(s.By, s.At, end, s.L.Damage * s.Times, out var stop)) { End(s, stop, -way, ShotEnd.Deflected); return; }
                if (DomeStops(s.By, s.At, end, out stop)) { End(s, stop, -way, ShotEnd.Deflected); return; }
                if (!s.Fused && LightKegs(s.At, end, s.L.Radius, 1, out stop)) { End(s, stop, -way, ShotEnd.Target); return; }
            }
            if (hit != null) { Meet(s, hit, region, s.At + way * reach, way); return; }
            if (!wall) { s.At += step; return; }

            var at = s.At + way * w.Far;
            if (s.L.Damage > 0f && !s.Fused) Struck?.Invoke(s.By, at, at, s.L.Radius + 0.08f, s.L.Damage * s.Times);
            if (s.Bounces > 0)
            {
                s.Bounces--;
                s.Times += s.L.DamageGrowth;
                bool orb = s.L.Style is ShotStyle.Orb or ShotStyle.Frag;
                if (!orb) Watcher.ShotEnded(s.Number, at, w.Normal, ShotEnd.World, Tick);
                s.At = at + w.Normal * (s.L.Radius + 0.02f);
                s.Velocity = Vector3.Reflect(s.Velocity, w.Normal) * (orb ? GunnerRules.FragBounce : 1f);
                if (!orb) Tell(s);
            }
            else if (s.Fused) { s.At = at + w.Normal * (s.L.Radius + 0.02f); s.Velocity = Vector3.Zero; } // lies there until the fuse is out
            else End(s, at, w.Normal, ShotEnd.World);
        }

        void Meet(Shot s, Body who, HitRegion region, Vector3 at, Vector3 way)
        {
            if (s.HitCount < s.Hit.Length) s.Hit[s.HitCount++] = who;
            bool ally = !Enemies(s.By, who);
            if (ally) Heal(s.By, who, s.L.Heal);
            else if (s.Fused) { End(s, at, -way, ShotEnd.Expired); return; }
            else
            {
                Settle(s.By, who, s.L.Damage * s.Times, new HitInfo
                {
                    Region = region, Skill = s.L.Skill, At = at, Way = way, Delivery = s.L.Locked ? HitDelivery.Locked : s.Leapt ? HitDelivery.Area : HitDelivery.Aimed,
                    Flew = !s.Leapt,
                });
                Give(s, who);
                ArtTouches(s, who);
                if (s.L.PinSeconds > 0f && Solids.Ray(at, way, s.L.PinDepth + 0.6f, out _)) who.Pin(s.L.PinSeconds, Tick);
                else if (s.L.SlowSeconds > 0f) who.Slow(s.L.SlowFraction, s.L.SlowSeconds, Tick);
                if (s.L.BlastRadius > 0f) Blast(s, at);
            }
            if (!ally && s.Chain > 0 && Nearest(s.By, at, s.L.ChainRadius, s) is { } next)
            {
                s.Chain--;
                s.Leapt = true;
                Watcher.ShotEnded(s.Number, at, -way, ShotEnd.Target, Tick);
                var to = Maths.Unit(next.Centre - at);
                s.At = at + to * 0.3f;
                s.Velocity = to * MathF.Max(20f, s.Velocity.Length());
                s.L.Gravity = 0f;
                s.Dies = Math.Max(s.Dies, Tick + AbilityTime.ToTicks(1.5f));
                Tell(s);
                return;
            }
            End(s, at, -way, ShotEnd.Target);
        }

        Body Nearest(Body by, Vector3 from, float radius, Shot not)
        {
            Body best = null;
            float d2 = radius * radius;
            var near = new Along(this, from, Vector3.Zero, 0f, radius);
            while (near.Next())
            {
                var b = near.Now;
                if (b == by || b.Dead || not.Already(b) || !Enemies(by, b)) continue;
                float d = Vector3.DistanceSquared(b.Centre, from);
                if (d >= d2 || !Clear(from, b.Centre)) continue;
                (d2, best) = (d, b);
            }
            return best;
        }

        void Blast(Shot s, Vector3 at)
        {
            Area(s.By, new AreaHit
            {
                Skill = s.L.Skill, Locked = s.L.Locked, Centre = at, End = at, Radius = s.L.BlastRadius, Damage = s.L.Damage * s.Times * (s.Fused ? 1f : 0.6f),
                Heal = s.L.Heal, Knockback = 4f, Launch = 2f,
            }, true);
            if (s.Fused) Throw(s.By, at, s.L.BlastRadius, OwnBlastThrow);
        }

        void End(Shot s, Vector3 at, Vector3 normal, ShotEnd how)
        {
            s.Active = false;
            Watcher.ShotEnded(s.Number, at, normal, how, Tick);
            if (how is ShotEnd.Expired or ShotEnd.World && s.L.BlastRadius > 0f) Blast(s, at);
            if (how != ShotEnd.Deflected) ArtEnds(s, at, normal);
            var l = s.L;
            void Leave(PlacedKind kind, Vector3 a, Vector3 b, float seconds) => Place(s.By, new PlaceRequest { Skill = l.Skill, Kind = kind, Weapon = l.Weapon, A = a, B = b, Seconds = seconds });
            switch (l.Impact)
            {
                case ImpactAction.Smoke: Leave(PlacedKind.Smoke, at, new(4.5f, 0f, 0f), 8f); break;
                case ImpactAction.Zipline: if (how is ShotEnd.World or ShotEnd.Target) Leave(PlacedKind.Zipline, l.RopeFrom, at + normal * 0.15f, 20f); break;
                case ImpactAction.HailstormWall: Leave(PlacedKind.HailstormWall, Ground(at), new(3.2f, 3.6f, MathF.Atan2(s.Velocity.X, s.Velocity.Z) * Maths.ToDegrees), 30f); break;
                case ImpactAction.Keg: if (how != ShotEnd.Expired) Leave(PlacedKind.Keg, Ground(at + normal * 0.3f), new(GunnerRules.KegRadius, 0f, l.KegDamage), GunnerRules.KegSeconds); break;
                case ImpactAction.Trap: Leave(PlacedKind.SnareTrap, Ground(at), default, 60f); break;
            }
            // Retrieval: a missed shot stays where it landed
            if (how == ShotEnd.World && l.Impact == ImpactAction.None && l.Style is not (ShotStyle.Orb or ShotStyle.Frag or ShotStyle.Flask) && s.By.Seat?.Kit.Loadout.HasPassive(SkillIds.Retrieval) == true)
                Leave(PlacedKind.Pickup, at, Maths.Unit(s.Velocity), 15f);
        }

        internal Vector3 Floor(Vector3 p) => Ground(p + Vector3.UnitY);
        Vector3 Ground(Vector3 p) => Solids.Ray(p + Vector3.UnitY * 0.5f, -Vector3.UnitY, 8f, out var hit) ? hit.Point : p;

        /// <summary>Knocks down every shot of another side near a point.</summary>
        void Deflect(Body by, Vector3 at, float radius)
        {
            foreach (var s in _shots)
                if (s.Active && s.L.Deflectable && !Allies(by, s.By) && Vector3.DistanceSquared(s.At, at) <= radius * radius)
                    End(s, s.At, -Maths.Unit(s.Velocity), ShotEnd.Deflected);
        }

        // ---------------------------------------------------------------- areas

        readonly List<(Body who, HitRegion region, Vector3 at)> _under = new();

        void Under(Body by, Vector3 a, Vector3 b, float radius, bool asSeen)
        {
            _under.Clear();
            int tick = Tick;
            float fraction = 1f;
            if (asSeen) Seen(by, out tick, out fraction);
            var area = new HitCapsule(a, b, radius);
            var way = b - a;
            float far = way.Length();
            var near = new Along(this, a, far > 1e-4f ? way / far : Vector3.Zero, far, radius);
            while (near.Next())
            {
                var who = near.Now;
                if (who == by || who.Dead || !OnLine(who, tick, fraction, a, near.Way, far, radius) || !who.Past.Sample(tick, fraction, out var f)) continue;
                for (var r = HitRegion.Head; r <= HitRegion.Legs; r++)
                {
                    var c = f.Get(r);
                    if (!CapsuleMath.CapsulesOverlap(in area, in c)) continue;
                    _under.Add((who, r, CapsuleMath.ClosestPointOnSegment((c.A + c.B) * 0.5f, a, b)));
                    break;
                }
            }
        }

        /// <param name="asSeen">Test people where the caster saw them. Things that go off by themselves do not.</param>
        public void Area(Body by, in AreaHit hit, bool asSeen)
        {
            if (hit.Damage > 0f) { LightKegs(hit.Centre, hit.End, hit.Radius, GunnerRules.KegChainTicks, out _); Struck?.Invoke(by, hit.Centre, hit.End, hit.Radius, hit.Damage); }
            if (hit.Deflects) Deflect(by, (hit.Centre + hit.End) * 0.5f, (hit.End - hit.Centre).Length() * 0.5f + hit.Radius);
            Under(by, hit.Centre, hit.End, hit.Radius, asSeen);
            if (_dashers.Count > 0) Passed(by, in hit);
            foreach (var (who, region, at) in _under.ToArray()) // hits may set off others
            {
                if (!Enemies(by, who)) { if (Allies(by, who)) Heal(by, who, hit.Heal); continue; }
                if (hit.Damage <= 0f) continue;
                var away = who.Feet - hit.Centre; away.Y = 0f;
                away = Maths.Unit(away);
                Settle(by, who, hit.Damage, new HitInfo { Region = region, Skill = hit.Skill, At = at, Way = away, Delivery = hit.Locked ? HitDelivery.Locked : HitDelivery.Area, Melee = hit.Melee });
                var push = away * hit.Knockback + Vector3.UnitY * hit.Launch;
                if (push.LengthSquared() > 0.01f) { who.Shove(push); Shoved(by, who, away, hit.Knockback); }
                if (hit.SlowSeconds > 0f) who.Slow(hit.SlowFraction, hit.SlowSeconds, Tick);
            }
        }

        void Rain(Body by, in RainRequest r)
        {
            Place(by, new PlaceRequest { Skill = r.Skill, Kind = PlacedKind.Rain, Weapon = r.Weapon, A = r.Centre, B = new(r.Radius, r.Shots, 0f), Seconds = 1.2f });
            Under(by, r.Centre + Vector3.UnitY * 10f, r.Centre - Vector3.UnitY * 2f, r.Radius, true);
            foreach (var (who, region, at) in _under.ToArray())
                if (Enemies(by, who))
                    Settle(by, who, r.DamagePerShot * Math.Max(1, r.ShotsPerTarget), new HitInfo { Region = region, Skill = r.Skill, At = at, Way = -Vector3.UnitY, Delivery = r.Locked ? HitDelivery.Locked : HitDelivery.Area });
            LightKegs(r.Centre, r.Centre, r.Radius, GunnerRules.KegChainTicks, out _);
            Struck?.Invoke(by, r.Centre, r.Centre, r.Radius, r.DamagePerShot);
        }
    }
}
