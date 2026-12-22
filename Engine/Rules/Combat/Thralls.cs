using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Player;
using Sapien.Skills;

namespace Sapien.Combat
{
    /// <summary>What a body is, for whoever draws it. Numbers travel over the network: only append.</summary>
    public enum BodyKind : byte { Person, Hound, Risen, Colossus, Giant, Bell, Rock }

    /// <summary>The numbers of a summoner's thralls. Damage is before levels and gear, like every skill's.</summary>
    public static class ThrallRules
    {
        public readonly struct Kin
        {
            /// <summary>Metres and metres a second; the bite counts from middle to middle, on the flat.</summary>
            public readonly float Damage, Reach, Speed, Every, Splash, Size;
            public readonly int Health;
            public Kin(int health, float damage, float reach, float speed, float every, float splash, float size) => (Health, Damage, Reach, Speed, Every, Splash, Size) = (health, damage, reach, speed, every, splash, size);
        }

        static readonly Kin Hound = new(60, 9f, 1.7f, 9.5f, 0.9f, 0f, 0.6f), Risen = new(45, 7f, 1.6f, 6.5f, 1.1f, 0f, 1f), Colossus = new(200, 26f, 3.4f, 6.5f, 1.5f, 3.2f, 2.1f);
        public static ref readonly Kin Of(BodyKind k) { if (k == BodyKind.Colossus) return ref Colossus; if (k == BodyKind.Risen) return ref Risen; return ref Hound; }

        /// <summary>At most so many for one summoner: the oldest goes.</summary>
        public const int Most = 6;
        public const float Follow = 3f, Lost = 28f, Forget = 8f, Leash = 45f;
        public const float SicSeconds = 5f, SicRadius = 6f;
        public const float DetonateDamage = 40f, DetonateRadius = 4f;
        public const float ColossusSeconds = 12f, ColossusPerThrall = 0.35f;
        public const float WallSeconds = 6f, WallAhead = 3f, WallGap = 0.9f;
        public const float StoneSeconds = 10f;
        public const float HarvestRadius = 20f, HarvestSeconds = 10f;
        public const byte Crows = 6, CrowsPerHit = 2;
        public const float PossessSeconds = 8f, PossessLeash = 70f;
        public const float StairStep = 1.5f;
        /// <summary>Metres a Bone Stair lifts: every thrall adds its own length.</summary>
        public static float StairHeight(int thralls) => 0.2f + StairStep * Math.Clamp(thralls, 1, Most);
        /// <summary>Whoever comes back through the Phylactery has this share of their health.</summary>
        public const float RisenShare = 0.5f;
        /// <summary>Armory: how far they shoot, and what a shot does against a bite. Mirror Thralls: what a copy does against the skill.</summary>
        public const float ArmoryReach = 18f, ArmoryShare = 0.8f, MirrorShare = 0.3f;
    }

    /// <summary>
    /// What a summoner calls up: who follows whom, whom they hunt, and the skills that spend them. Thralls are bodies on their summoner's side and
    /// party; everything they do counts as the summoner's. They never start a fight: they hunt what their summoner hit, or who hurt their summoner.
    /// Their hits carry the skill number 0, which no hit of a player's own has.
    /// </summary>
    public sealed class Thralls
    {
        const float Hz = 60f, Dt = 1f / 60f;

        public sealed class Thrall : IMind
        {
            public Body Body, Owner, Target;
            public BodyKind Kind;
            public float Strength = 1f;
            public Vector3 Velocity;
            public bool Grounded = true;
            /// <summary>Ticks: it ends; it is stone, holds its place in the wall, or rushes a point until then; it may strike again.</summary>
            public int Ends, StoneUntil, WallUntil, RushUntil, NextStrike;
            public int Place;
            /// <summary>The Phylactery: its summoner rises from it.</summary>
            public bool Bound;
            /// <summary>It is under its summoner's feet (Bone Stair); its summoner is in its body, and this is theirs (Possess).</summary>
            public bool Stacked, Husk;
            /// <summary>How the two were before: size, and health of the one that is a beast now.</summary>
            internal BodyShape Own;
            internal Vector3 To;
            internal int Now, Held, SlowUntil, Gone, Side, Round;
            internal float Slowed = 1f;

            public void Slow(float fraction, float seconds) => (Slowed, SlowUntil) = (1f - fraction, Now + (int)(seconds * Hz));
            public void Pin(float seconds) => Held = Now + (int)(seconds * Hz);
            public void Shove(Vector3 v) { if (Now >= StoneUntil) { Velocity += v; Grounded = false; } }
            public void Break(int points) { }
        }

        /// <summary>What a summoner did last.</summary>
        sealed class Summoner { public Body Quarry; public int QuarryTick; public ushort LastSkill; public readonly List<Thrall> Own = new(); }

        readonly Fight _fight;
        readonly Dictionary<Body, Summoner> _of = new();
        readonly List<Thrall> _all = new();
        readonly List<Body> _left = new();
        public IReadOnlyList<Thrall> All => _all;

        internal Thralls(Fight fight) { _fight = fight; }

        Summoner Of(Body owner) { if (!_of.TryGetValue(owner, out var s)) _of[owner] = s = new Summoner(); return s; }
        public int Count(Body owner) => _of.TryGetValue(owner, out var s) ? s.Own.Count : 0;

        static bool Has(Body owner, ushort passive) => owner.Seat.Kit.Loadout.HasPassive(passive);

        // ---------------------------------------------------------------- coming and going

        public Thrall Raise(Body owner, BodyKind kind, Vector3 at, float seconds, float strength = 1f)
        {
            var s = Of(owner);
            if (s.Own.Count >= ThrallRules.Most) Dismiss(Oldest(s));
            ref readonly var kin = ref ThrallRules.Of(kind);
            var t = new Thrall { Owner = owner, Kind = kind, Strength = strength, Ends = _fight.Tick + (int)(seconds * Hz), Now = _fight.Tick, NextStrike = _fight.Tick + 20 };
            t.Body = _fight.AddCreature(_fight.Floor(at), owner.Yaw, (int)(kin.Health * strength), t, Side.Players);
            (t.Body.Party, t.Body.Kind, t.Body.Shape) = (owner.Party, kind, Shape(kind));
            t.Body.Yaw = owner.Seat.State.Motor.ViewYaw;
            _all.Add(t);
            s.Own.Add(t);
            Number(s);
            return t;
        }

        /// <summary>One thrall on its way to another server with its summoner.</summary>
        public struct Travels
        {
            public BodyKind Kind;
            public bool Grounded, Bound;
            public float Strength, Slowed;
            public Vector3 Velocity, To;
            public int Target, Ends, StoneUntil, WallUntil, RushUntil, NextStrike, Place, Held, SlowUntil, Side, Round, Quarry, QuarryTick, LastSkill;
        }

        /// <summary>The thralls of somebody who goes to another server, theirs no longer to move here. Their bodies stay in the fight: they are the other server's from now on.</summary>
        public void Leave(Body owner, List<(Body body, Travels how)> into)
        {
            into.Clear();
            if (!_of.Remove(owner, out var s)) return;
            foreach (var t in s.Own)
            {
                into.Add((t.Body, new Travels
                {
                    Kind = t.Kind, Grounded = t.Grounded, Bound = t.Bound, Strength = t.Strength, Slowed = t.Slowed, Velocity = t.Velocity, To = t.To, Target = t.Target?.Id ?? 0, Ends = t.Ends, StoneUntil = t.StoneUntil, WallUntil = t.WallUntil,
                    RushUntil = t.RushUntil, NextStrike = t.NextStrike, Place = t.Place, Held = t.Held, SlowUntil = t.SlowUntil, Side = t.Side, Round = t.Round, Quarry = s.Quarry?.Id ?? 0, QuarryTick = s.QuarryTick, LastSkill = s.LastSkill,
                }));
                _all.Remove(t);
            }
        }

        /// <summary>And here they are, in bodies that stood here as copies.</summary>
        public void Arrive(Body owner, Body body, in Travels how)
        {
            var s = Of(owner);
            (s.Quarry, s.QuarryTick, s.LastSkill) = (_fight.Find(how.Quarry), how.QuarryTick, (ushort)how.LastSkill);
            var t = new Thrall
            {
                Body = body, Owner = owner, Kind = how.Kind, Grounded = how.Grounded, Bound = how.Bound, Strength = how.Strength, Slowed = how.Slowed, Velocity = how.Velocity, To = how.To, Target = _fight.Find(how.Target), Ends = how.Ends, StoneUntil = how.StoneUntil,
                WallUntil = how.WallUntil, RushUntil = how.RushUntil, NextStrike = how.NextStrike, Place = how.Place, Held = how.Held, SlowUntil = how.SlowUntil, Side = how.Side, Round = how.Round, Now = _fight.Tick,
            };
            body.Mind = t;
            _all.Add(t);
            s.Own.Add(t);
        }

        static Thrall Oldest(Summoner s) { var o = s.Own[0]; foreach (var t in s.Own) if (t.Ends < o.Ends && !t.Bound) o = t; return o; }

        static BodyShape Shape(BodyKind kind)
        {
            if (kind == BodyKind.Hound) return new BodyShape { Head = 0.85f, HeadRadius = 0.18f, TorsoLow = 0.55f, TorsoHigh = 0.7f, TorsoRadius = 0.36f, LegsLow = 0.15f, LegsHigh = 0.4f, LegsRadius = 0.25f };
            var p = BodyShape.Person;
            float k = ThrallRules.Of(kind).Size;
            return new BodyShape { Head = p.Head * k, HeadRadius = p.HeadRadius * k, TorsoLow = p.TorsoLow * k, TorsoHigh = p.TorsoHigh * k, TorsoRadius = p.TorsoRadius * k * 1.2f, LegsLow = p.LegsLow * k, LegsHigh = p.LegsHigh * k, LegsRadius = p.LegsRadius * k * 1.2f };
        }

        void Dismiss(Thrall t)
        {
            if (t.Gone != 0) return;
            if (t.Husk)
            {
                Wake(t.Owner);
                if (t.Owner.Seat.Kit.Dead || t.Owner.Health <= 0) t.Owner.Health = 0;
            }
            t.Gone = _fight.Tick;
            t.Body.Health = 0;
            var s = Of(t.Owner);
            // the last of them carried its summoner
            if (t.Stacked && t.Body.Health <= 0 && !s.Own.Exists(o => o != t && o.Stacked)) Forces.KnockOff(ref t.Owner.Seat.State.Motor, _fight.Tick);
            s.Own.Remove(t);
            Number(s);
        }

        static void Number(Summoner s) { for (int i = 0; i < s.Own.Count; i++) s.Own[i].Place = i; }

        /// <summary>The one a summoner points at, else the nearest to that point.</summary>
        Thrall Nearest(Body owner, Vector3 to, bool bound = true)
        {
            Thrall best = null;
            float least = float.MaxValue;
            if (_of.TryGetValue(owner, out var s))
                foreach (var t in s.Own)
                    if ((bound || !t.Bound) && Vector3.DistanceSquared(t.Body.Centre, to) is var d && d < least) (least, best) = (d, t);
            return best;
        }

        // ---------------------------------------------------------------- what skills do with them

        internal void Summon(Body owner, string kind, int count, float seconds, Vector3 at)
        {
            if (kind != "Hound") return;
            var right = Maths.Turn(owner.Seat.State.Motor.ViewYaw, Vector3.UnitX);
            for (int i = 0; i < count; i++) Raise(owner, BodyKind.Hound, at + right * ((i - (count - 1) * 0.5f) * 1.4f), seconds);
        }

        /// <summary>Sic: all of them to a point, and at whoever is there.</summary>
        internal void Rush(Body owner, Vector3 to)
        {
            if (!_of.TryGetValue(owner, out var s)) return;
            foreach (var t in s.Own) (t.To, t.RushUntil, t.WallUntil, t.Target) = (to, _fight.Tick + (int)(ThrallRules.SicSeconds * Hz), 0, null);
        }

        internal void Use(Body owner, ushort skill, Vector3 at, Vector3 way)
        {
            int now = _fight.Tick;
            var s = Of(owner);
            // whoever is in a beast's body has the others at their call, but that body is not theirs to spend
            if (skill != SkillIds.Possess && skill != SkillIds.CarrionWings && Possessed(owner) != null) Wake(owner);
            switch (skill)
            {
                case SkillIds.Detonate:
                    // rather not the one the summoner's own life hangs on
                    if ((Nearest(owner, at, false) ?? Nearest(owner, at)) is not { } bomb) return;
                    float size = bomb.Kind == BodyKind.Colossus ? 1.6f : 1f;
                    var middle = bomb.Body.Centre;
                    Dismiss(bomb);
                    _fight.Area(owner, new AreaHit
                    {
                        Skill = skill, Centre = middle, End = middle, Radius = ThrallRules.DetonateRadius * size, Damage = ThrallRules.DetonateDamage * bomb.Strength * size * size, Knockback = 6f, Launch = 3f,
                    }, false);
                    break;
                case SkillIds.Colossus:
                    if (s.Own.Count == 0) return;
                    float strength = 0f;
                    bool bound = false;
                    var where = Nearest(owner, owner.Feet).Body.Place;
                    while (s.Own.Count > 0) { var t = s.Own[^1]; (strength, bound) = (strength + ThrallRules.ColossusPerThrall * t.Strength, bound | t.Bound); Dismiss(t); }
                    Raise(owner, BodyKind.Colossus, where, ThrallRules.ColossusSeconds, 0.65f + strength).Bound = bound;
                    break;
                case SkillIds.ShieldWall:
                    foreach (var t in s.Own) (t.WallUntil, t.RushUntil, t.Target) = (now + (int)(ThrallRules.WallSeconds * Hz), 0, null);
                    break;
                case SkillIds.PetrifyThrall:
                    if (Nearest(owner, at) is not { } stone) return;
                    stone.StoneUntil = now + (int)(ThrallRules.StoneSeconds * Hz);
                    stone.Ends = Math.Max(stone.Ends, stone.StoneUntil);
                    stone.Body.Untouchable = true;
                    stone.Velocity = default;
                    break;
                case SkillIds.Phylactery:
                    if (Nearest(owner, at) is not { } vessel) return;
                    foreach (var t in s.Own) t.Bound = t == vessel;
                    break;
                case SkillIds.CarrionWings: owner.Arts.Crows = ThrallRules.Crows; break;
                case SkillIds.BoneStair: foreach (var t in s.Own) (t.Stacked, t.WallUntil, t.RushUntil, t.Target) = (true, 0, 0, null); break;
                case SkillIds.Possess:
                    if (Possessed(owner) != null) { Wake(owner); return; }
                    if (Nearest(owner, at) is { } beast) Enter(owner, beast);
                    break;
                case SkillIds.Feed:
                    if ((Nearest(owner, at, false) ?? Nearest(owner, at)) is not { } food) return;
                    Dismiss(food);
                    // without cooldowns to reset, the last skill costs nothing instead
                    if (SkillTable.Get(s.LastSkill) is { } last)
                    {
                        AbilitySimulation.ResetCooldown(ref owner.Seat.State.Skills, in owner.Seat.Kit.Loadout, s.LastSkill);
                        Fight.AddMana(owner.Seat, last.Info.ManaCost);
                    }
                    break;
            }
        }

        /// <summary>The one whose body its summoner is in, or null.</summary>
        public Thrall Possessed(Body owner) { if (_of.TryGetValue(owner, out var s)) foreach (var t in s.Own) if (t.Husk) return t; return null; }

        /// <summary>
        /// The two change places: the player stands where the beast was, with its health, size and speed; what is left at the player's place has
        /// theirs, and kneels. So everything that finds and hurts players and beasts goes on as always.
        /// </summary>
        void Enter(Body owner, Thrall t)
        {
            ref var p = ref owner.Seat.State;
            var (his, its) = (p.Position, t.Body.Place);
            (t.Husk, t.Own, t.Stacked, t.StoneUntil, t.WallUntil, t.RushUntil, t.Target) = (true, t.Body.Shape, false, 0, 0, 0, null);
            t.Ends = Math.Max(t.Ends, _fight.Tick + (int)(ThrallRules.PossessSeconds * Hz) + 5);
            t.Body.Untouchable = false;
            (owner.Health, owner.MaxHealth, t.Body.Health, t.Body.MaxHealth) = (t.Body.Health, t.Body.MaxHealth, owner.Health, owner.MaxHealth);
            (owner.Shape, t.Body.Shape) = (t.Own, BodyShape.Person);
            (t.Body.Place, t.Body.Yaw, t.Velocity, t.Grounded) = (his, p.Motor.FacingYaw, default, false);
            Forces.Move(ref p, its + Vector3.UnitY * 0.05f, false);
            Forces.Mode(ref p.Motor, MotorMode.Beast, default, new Vector3((float)t.Kind, ThrallRules.Of(t.Kind).Speed * 1.1f, 0f), 1f, _fight.Tick + (int)(ThrallRules.PossessSeconds * Hz));
        }

        /// <summary>Back into their own body, and the beast is itself again where it got to.</summary>
        void Wake(Body owner)
        {
            if (Possessed(owner) is not { } t) return;
            ref var p = ref owner.Seat.State;
            var (his, its) = (t.Body.Place, p.Position);
            t.Husk = false;
            (owner.Health, owner.MaxHealth, t.Body.Health, t.Body.MaxHealth) = (t.Body.Health, t.Body.MaxHealth, owner.Health, owner.MaxHealth);
            (owner.Shape, t.Body.Shape) = (BodyShape.Person, t.Own);
            if (p.Motor.Mode == MotorMode.Beast) p.Motor.Mode = MotorMode.Normal;
            // carried off to somewhere else altogether: they stay there
            if (Vector3.Distance(his, its) > ThrallRules.PossessLeash * 1.5f) { t.Body.Place = its; return; }
            t.Body.Place = its;
            Forces.Move(ref p, his + Vector3.UnitY * 0.05f, false);
        }

        /// <summary>A summoner used a skill.</summary>
        internal void Used(Body owner, ushort skill)
        {
            if (skill is SkillIds.Feed or SkillIds.Attack or SkillIds.Dash) return;
            if (_of.TryGetValue(owner, out var s)) s.LastSkill = skill;
        }

        /// <summary>Mirror Thralls: a shot of the summoner's leaves from every thrall too, at what the thrall hunts or the same way.</summary>
        internal void Mirror(Body owner, in ShotLaunch shot)
        {
            if (shot.Skill is 0 or SkillIds.Attack || shot.Damage <= 0f || !_of.TryGetValue(owner, out var s) || s.Own.Count == 0 || !Has(owner, SkillIds.MirrorThralls)) return;
            foreach (var t in s.Own.ToArray())
            {
                if (t.StoneUntil > _fight.Tick) continue;
                float speed = shot.Velocity.Length();
                var from = t.Body.Centre;
                var way = t.Target is { Dead: false } q ? Maths.Unit(q.Centre - from) : shot.Velocity / MathF.Max(speed, 0.01f);
                _fight.Launch(owner, shot with { Skill = 0, From = from, Velocity = way * speed, Damage = shot.Damage * ThrallRules.MirrorShare, Impact = ImpactAction.None, KegDamage = 0f, Locked = false });
            }
        }

        internal void Mirror(Body owner, in AreaHit hit)
        {
            if (hit.Skill is 0 or SkillIds.Attack || hit.Damage <= 0f || !_of.TryGetValue(owner, out var s) || s.Own.Count == 0 || !Has(owner, SkillIds.MirrorThralls)) return;
            var reach = hit.End - hit.Centre;
            foreach (var t in s.Own.ToArray())
                if (t.StoneUntil <= _fight.Tick)
                    _fight.Area(owner, hit with { Skill = 0, Centre = t.Body.Centre, End = t.Body.Centre + reach, Damage = hit.Damage * ThrallRules.MirrorShare, Heal = 0f, Deflects = false, Locked = false }, false);
        }

        // ---------------------------------------------------------------- hits on and by their summoner

        internal void Hurt(Body by, Body who, bool byThrall)
        {
            if (by?.Seat != null && !byThrall && _of.TryGetValue(by, out var s) && s.Own.Count > 0) (s.Quarry, s.QuarryTick) = (who, _fight.Tick);
            else if (who.Seat != null && by != null && _of.TryGetValue(who, out s) && s.Own.Count > 0 && (s.Quarry == null || s.Quarry.Dead || _fight.Tick - s.QuarryTick > ThrallRules.Forget * Hz)) (s.Quarry, s.QuarryTick) = (by, _fight.Tick);
            // their own body died while they were away
            if (who.Dead && who.Mind is Thrall { Husk: true } husk)
            {
                Wake(husk.Owner);
                husk.Owner.Health = 1;
                _fight.Settle(by, husk.Owner, 1000f, new HitInfo { Region = HitRegion.Torso, At = husk.Owner.Centre, Way = -Vector3.UnitY, Delivery = HitDelivery.Area, NoBreak = true, Periodic = true });
                return;
            }
            if (!who.Dead || who.Side == Side.Props) return;
            // Harvest: whoever dies near a summoner rises for them. Not what already rose once.
            if (who.Kind != BodyKind.Person || who.Seat != null && who.Seat.Kit.Dead) return;
            foreach (var b in _fight.Bodies)
                if (b.Seat != null && !b.Dead && _fight.Enemies(b, who) && Has(b, SkillIds.Harvest) && Vector3.DistanceSquared(b.Feet, who.Feet) < ThrallRules.HarvestRadius * ThrallRules.HarvestRadius)
                {
                    _rising.Add((b, who.Feet));
                    break;
                }
        }

        readonly List<(Body owner, Vector3 at)> _rising = new();

        /// <summary>A blow that would kill: does a thrall take it? Soul Link gives any one of them, the Phylactery the bound one, from which its summoner then rises.</summary>
        internal bool Spares(Body who)
        {
            if (!_of.TryGetValue(who, out var s) || s.Own.Count == 0) return false;
            if (Possessed(who) is { } beast) { Wake(who); Dismiss(beast); return true; }
            if (Has(who, SkillIds.SoulLink) && Nearest(who, who.Feet, false) is { } one) { Dismiss(one); return true; }
            foreach (var t in s.Own)
            {
                if (!t.Bound) continue;
                who.Health = Math.Max(1, (int)(who.MaxHealth * ThrallRules.RisenShare));
                ref var m = ref who.Seat.State.Motor;
                who.Seat.State.Position = t.Body.Place + Vector3.UnitY * 0.05f;
                m.Velocity = default;
                Dismiss(t);
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- a tick

        /// <summary>Before anybody's volumes are written down for this tick.</summary>
        internal void Step(int tick)
        {
            foreach (var (owner, at) in _rising) Raise(owner, BodyKind.Risen, at, ThrallRules.HarvestSeconds);
            _rising.Clear();
            for (int i = _all.Count - 1; i >= 0; i--)
            {
                var t = _all[i];
                t.Now = tick;
                bool there = _fight.Find(t.Owner.Id) == t.Owner;
                if (t.Gone == 0 && (t.Body.Dead || tick >= t.Ends || !there || t.Owner.Dead)) Dismiss(t);
                if (t.Gone == 0) { Live(t, tick); continue; }
                // the fallen stay a moment, so that everybody hears of it
                if (tick < t.Gone + 30 && there) continue;
                _fight.Remove(t.Body);
                _all.RemoveAt(i);
            }
            foreach (var (owner, s) in _of)
            {
                if (owner.Abroad == null) owner.Seat.Kit.Minions = (byte)s.Own.Count;
                if (_fight.Find(owner.Id) != owner) _left.Add(owner);
            }
            foreach (var owner in _left) _of.Remove(owner);
            _left.Clear();
        }

        void Live(Thrall t, int tick)
        {
            var owner = t.Owner;
            var body = t.Body;
            if (t.Husk)
            {
                // held still, pushed or pinned out of the beast's body, too far from their own, or time is up
                if (owner.Seat.State.Motor.Mode == MotorMode.Beast && Vector3.Distance(body.Place, owner.Feet) < ThrallRules.PossessLeash) { Walk(t, default, in ThrallRules.Of(BodyKind.Risen)); return; }
                Wake(owner);
            }
            if (t.Stacked)
            {
                if (owner.Seat.State.Motor.Mode is MotorMode.Rise or MotorMode.Hang)
                {
                    int of = 0, place = 0;
                    foreach (var o in _of[owner].Own) if (o.Stacked) { if (o == t) place = of; of++; }
                    // one on the other, from the feet down
                    var under = owner.Feet - Vector3.UnitY * (ThrallRules.StairStep * (of - place));
                    body.Place = under;
                    (body.Yaw, t.Velocity, t.Grounded) = (owner.Yaw + place * 70f, default, true);
                    return;
                }
                (t.Stacked, t.Grounded) = (false, false);
            }
            if (tick < t.StoneUntil) return;
            body.Untouchable = false;
            ref readonly var kin = ref ThrallRules.Of(t.Kind);
            var s = _of[owner];
            bool wall = tick < t.WallUntil, rush = tick < t.RushUntil;
            float away = Vector3.Distance(body.Place, owner.Feet);
            // never lost: whoever is left behind stands beside its summoner again
            if (away > ThrallRules.Leash || away > ThrallRules.Lost && t.Target == null && !rush && owner.Seat.State.Motor.Grounded)
            {
                (body.Place, t.Velocity, t.Target, t.Grounded, t.RushUntil) = (Beside(t), default, null, true, 0);
                return;
            }

            // whom?
            if (wall) t.Target = null;
            else if (rush)
            {
                if (t.Target is not { Dead: false }) t.Target = Enemy(owner, t.To, ThrallRules.SicRadius);
            }
            else if (s.Quarry is { Dead: false } q && tick - s.QuarryTick < ThrallRules.Forget * Hz && _fight.Find(q.Id) == q && _fight.Enemies(owner, q)) t.Target = q;
            else t.Target = null;
            if (t.Target is { } gone && (gone.Dead || gone.Untouchable || _fight.Find(gone.Id) != gone)) t.Target = null;

            // where to?
            bool shoots = Has(owner, SkillIds.Armory) && t.Kind != BodyKind.Colossus;
            float reach = shoots ? ThrallRules.ArmoryReach : kin.Reach;
            Vector3 to;
            float near = 0.3f;
            if (t.Target is { } prey) (to, near) = (prey.Feet, reach * 0.8f);
            else if (wall) to = InWall(t, s.Own.Count);
            else if (rush) (to, near) = (t.To, 1f);
            else (to, near) = (Beside(t), 1.2f);
            var d = to - body.Place;
            float up = d.Y;
            d.Y = 0f;
            float flat = d.Length();
            bool sees = t.Target == null || !shoots || _fight.Clear(body.Centre, t.Target.Centre);

            if (t.Target != null && tick >= t.NextStrike && flat < reach + 0.3f && MathF.Abs(up) < (shoots ? 12f : 2.2f) && sees && tick >= t.Held)
            {
                t.NextStrike = tick + (int)(kin.Every * Hz);
                body.Yaw = MathF.Atan2(d.X, d.Z) * Maths.ToDegrees;
                Strike(t, in kin, shoots);
            }
            Vector3 want = default;
            if (flat > near || !sees)
            {
                float speed = kin.Speed * (tick < t.SlowUntil ? t.Slowed : 1f);
                // at ease it keeps its summoner's pace
                if (t.Target == null && !rush && !wall) speed = MathF.Min(speed, 2f + flat * 1.5f);
                want = d / MathF.Max(flat, 0.01f) * speed;
            }
            if (tick < t.Held) want = default;
            Walk(t, want, in kin);
        }

        /// <summary>A way round what stands before it: straight on if that is free, else the first free way to a side.</summary>
        void Walk(Thrall t, Vector3 want, in ThrallRules.Kin kin)
        {
            var body = t.Body;
            float wide = MathF.Min(0.35f * MathF.Max(1f, kin.Size * 0.7f), 0.6f), high = MathF.Max(0.9f, wide + 0.45f);
            var middle = body.Place + Vector3.UnitY * high;
            var solids = _fight.Solids;
            if (t.Grounded)
            {
                float speed = want.Length();
                if (speed > 0.01f)
                {
                    var way = want / speed;
                    if (solids.Cast(middle, middle, wide, way, 1.2f, out _))
                    {
                        // the side it chose it keeps, as long as there is a way on that side
                        if (t.Side == 0) t.Side = t.Place % 2 == 0 ? 1 : -1;
                        var free = way;
                        for (int k = 1; k <= 10; k++)
                        {
                            if (k == 6) t.Side = -t.Side;
                            var other = Maths.Turn((k - 1) % 5 * 30f * t.Side + 30f * t.Side, way);
                            if (solids.Cast(middle, middle, wide, other, 1.2f, out _)) continue;
                            free = other;
                            break;
                        }
                        (way, t.Round) = (free, 20);
                    }
                    else if (t.Round > 0 && --t.Round == 0) t.Side = 0;
                    body.Yaw = MathF.Atan2(way.X, way.Z) * Maths.ToDegrees;
                    want = way * speed;
                }
                t.Velocity = Vector3.Lerp(t.Velocity with { Y = 0f }, want, 0.2f);
            }
            else t.Velocity.Y -= 20f * Dt;
            var step = t.Velocity * Dt;
            float length = step.Length();
            if (length > 1e-5f && solids.Cast(middle, middle, wide, step / length, length, out var hit))
            {
                // along the wall
                step = step / length * MathF.Max(0f, hit.Far - 0.01f);
                t.Velocity -= hit.Normal * MathF.Min(0f, Vector3.Dot(t.Velocity, hit.Normal));
            }
            var next = body.Place + step;
            if (solids.Ray(next + Vector3.UnitY * high, -Vector3.UnitY, high + (t.Grounded ? 0.8f : 0.02f), out var floor) && (t.Grounded || t.Velocity.Y < 0f))
            {
                t.Grounded = true;
                next = floor.Point;
                t.Velocity.Y = 0f;
            }
            else t.Grounded = false;
            body.Place = next;
        }

        Vector3 Beside(Thrall t)
        {
            float a = 140f + (t.Place + 1) / 2 * (t.Place % 2 == 0 ? 38f : -38f);
            return _fight.Floor(t.Owner.Feet + Maths.Turn(t.Owner.Seat.State.Motor.ViewYaw + a, Vector3.UnitZ) * (ThrallRules.Follow * MathF.Max(1f, ThrallRules.Of(t.Kind).Size * 0.8f)));
        }

        static Vector3 InWall(Thrall t, int of)
        {
            float yaw = t.Owner.Seat.State.Motor.ViewYaw;
            return t.Owner.Feet + Maths.Turn(yaw, new Vector3((t.Place - (of - 1) * 0.5f) * ThrallRules.WallGap, 0f, ThrallRules.WallAhead));
        }

        Body Enemy(Body owner, Vector3 at, float radius)
        {
            Body best = null;
            float least = radius * radius;
            foreach (var b in _fight.Bodies)
                if (!b.Dead && !b.Untouchable && b.Side != Side.Props && _fight.Enemies(owner, b) && Vector3.DistanceSquared(b.Feet, at) is var d && d < least && _fight.Clear(at + Vector3.UnitY, b.Centre)) (least, best) = (d, b);
            return best;
        }

        void Strike(Thrall t, in ThrallRules.Kin kin, bool shoots)
        {
            Body owner = t.Owner, prey = t.Target;
            var from = t.Body.Centre;
            var way = Maths.Unit(prey.Centre - from);
            float damage = kin.Damage * t.Strength;
            if (shoots)
            {
                ref var seat = ref owner.Seat.State.Skills;
                var weapon = owner.Seat.Kit.Loadout.WeaponFor((byte)(seat.DrawnSet == 0 ? 1 : 0), Hand.Main);
                _fight.Launch(owner, new ShotLaunch { Who = owner.Id, Weapon = weapon, Style = ShotStyle.Plain, From = from, Velocity = way * 45f, Radius = 0.08f, Seconds = 1f, Damage = damage * ThrallRules.ArmoryShare });
                return;
            }
            if (kin.Splash > 0f)
            {
                var at = t.Body.Place + Maths.Turn(t.Body.Yaw, Vector3.UnitZ) * 1.8f + Vector3.UnitY;
                _fight.Area(owner, new AreaHit { Centre = at, End = at, Radius = kin.Splash, Damage = damage, Knockback = 5f, Launch = 3f }, false);
                return;
            }
            _fight.Settle(owner, prey, damage, new HitInfo { Region = HitRegion.Torso, At = prey.Centre, Way = way, Delivery = HitDelivery.Area, NoBreak = true });
        }
    }
}
