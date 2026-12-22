using System.Collections.Generic;
using System.Numerics;
using Sapien.Abilities;
using Sapien.Net;
using Sapien.Player;
using Sapien.Skills;
using WeakSpot = Sapien.Mobs.WeakSpot;

namespace Sapien.Combat
{
    public enum Side : byte { Neutral, Players, Monsters, Props }

    /// <summary>The volumes shots are tested against, in metres above the feet of a standing person.</summary>
    public struct BodyShape
    {
        public float Head, HeadRadius, TorsoLow, TorsoHigh, TorsoRadius, LegsLow, LegsHigh, LegsRadius;
        public static readonly BodyShape Person = new() { Head = 1.63f, HeadRadius = 0.14f, TorsoLow = 0.98f, TorsoHigh = 1.38f, TorsoRadius = 0.22f, LegsLow = 0.15f, LegsHigh = 0.85f, LegsRadius = 0.2f };
        /// <summary>A giant on its feet, and on its knees, the only way it can be hurt; a bell that hangs, measured from its rim (Server/Net/Giant.cs).</summary>
        public static readonly BodyShape Giant = new() { Head = 8.6f, HeadRadius = 0.8f, TorsoLow = 4.8f, TorsoHigh = 7f, TorsoRadius = 1.5f, LegsLow = 0.9f, LegsHigh = 3.8f, LegsRadius = 0.9f };
        public static readonly BodyShape Kneeling = new() { Head = 5.2f, HeadRadius = 0.8f, TorsoLow = 2f, TorsoHigh = 3.8f, TorsoRadius = 1.5f, LegsLow = 0.8f, LegsHigh = 1.2f, LegsRadius = 0.8f };
        public static readonly BodyShape Bell = new() { Head = 0.7f, HeadRadius = 0.45f, TorsoLow = 0f, TorsoHigh = 0.3f, TorsoRadius = 0.7f, LegsLow = -0.1f, LegsHigh = 0f, LegsRadius = 0.7f };
        /// <summary>A rock that is worked for ore (Rules/Loot/Ore.cs).</summary>
        public static readonly BodyShape Rock = new() { Head = 1.25f, HeadRadius = 0.45f, TorsoLow = 0.75f, TorsoHigh = 0.95f, TorsoRadius = 0.85f, LegsLow = 0.35f, LegsHigh = 0.4f, LegsRadius = 0.85f };
        /// <summary>In the saddle: the rider sits higher, and what is hit below is the horse.</summary>
        public const float Saddle = 0.62f;
        public static readonly BodyShape Rider = new() { Head = 1.63f + Saddle, HeadRadius = 0.14f, TorsoLow = 0.98f + Saddle, TorsoHigh = 1.38f + Saddle, TorsoRadius = 0.22f, LegsLow = 0.5f, LegsHigh = 1.15f, LegsRadius = 0.42f };
        /// <summary>For whoever only sees it: what a shot at it meets.</summary>
        public static ref readonly BodyShape Of(BodyKind kind) { if (kind == BodyKind.Giant) return ref Kneeling; if (kind == BodyKind.Bell) return ref Bell; if (kind == BodyKind.Rock) return ref Rock; return ref Person; }
    }

    /// <summary>What a creature does when it is held, thrown or its wind-up is broken. Players have their motor for that.</summary>
    public interface IMind
    {
        void Slow(float fraction, float seconds);
        void Pin(float seconds);
        void Shove(Vector3 velocity);
        void Break(int points);
        /// <summary>It loses sight of whom it was after.</summary>
        void Blind(float seconds) { }
        /// <summary>Its volumes now, for a creature whose pose says where they are. False: they follow from <see cref="Body.Shape"/>.</summary>
        bool Stands(ref HitboxFrame volumes, int tick) => false;
    }

    /// <summary>Anybody and anything the server lets shots and skills hit: a player, a creature, a prop.</summary>
    public sealed class Body
    {
        /// <summary>Its number in <see cref="Fight"/>, also what a player's input names as target; never 0.</summary>
        public readonly int Id;
        public readonly Side Side;
        /// <summary>Players of the same party do not hurt each other. 0 = nobody's.</summary>
        public int Party;
        /// <summary>A player's state, input and rules; null for everything else.</summary>
        public readonly Seat Seat;
        public IMind Mind;
        /// <summary>Another server decides about this one, and this is a copy that follows it (<see cref="IAbroad"/>); null = ours.</summary>
        public IAbroad Abroad;
        public BodyShape Shape = BodyShape.Person;
        /// <summary>Before this tick a weak spot hit with a gun gives no mana again (Twist.GunAndSkill).</summary>
        internal int NextAimPay;
        /// <summary>What it is, for whoever draws it.</summary>
        public BodyKind Kind;
        /// <summary>Creatures of a dungeon or a street: half their width and their height, for whoever walks into them; 0 = as <see cref="Kind"/> says.</summary>
        public float Wide, Tall;

        /// <summary>Creatures and props: where it stands now. Players' come from their seat.</summary>
        public Vector3 Place;
        public float Yaw;
        public WeakSpot Spot;
        /// <summary>Size of the model against the one the spot was measured on, and how high it hovers.</summary>
        public float SpotScale = 1f, SpotLift;

        public int Health = 100, MaxHealth = 100, LastHurt, Hurts;
        /// <summary>Players: their items and level. Null = the numbers of skills count as they are.</summary>
        public Loot.Belongings Goods;
        /// <summary>What a player is told of races and events (server only).</summary>
        public Courses.DoingsBook Doings;
        /// <summary>What a player's tracking skills and their party's have found (server only).</summary>
        public Senses.SenseBook Senses;
        /// <summary>Creatures: the level they are at home at, how much they leave, whether an attack is on its way, and who hurt them since they were whole.</summary>
        public int Level = 1;
        public Loot.LootSource Worth;
        /// <summary>Its death pays nobody: what it belongs to does (an open event).</summary>
        public bool Unpaid;
        public bool WindingUp;
        public List<Body> HurtBy;
        /// <summary>No damage at all (creatures on their way home).</summary>
        public bool Untouchable;
        public bool Dead => Health <= 0;
        /// <summary>Outlined through walls for one party until this tick.</summary>
        public int RevealedUntil, RevealParty;
        public RhythmState Rhythm;
        public ArtState Arts;
        /// <summary>What the switchable fight rules remember. The owner's health bar shows <c>Lost</c>, everybody sees <c>WideOpen</c>.</summary>
        public Twists.FightTwistState Twist;
        /// <summary>Primed by a skill, and what the magazine in the gun does.</summary>
        public Twists.RoundState Rounds;
        /// <summary>Players: the tick they left the ground (0 = standing) and the highest their feet have been since.</summary>
        internal int AirSince;
        internal float AirTop;
        /// <summary>Hits landed, in the upper bits, and what was special about the last (<see cref="HitMarks"/>, low byte).</summary>
        public int Landed;
        /// <summary>This player's slugs that sit in somebody, the oldest first; null until the first.</summary>
        internal System.Collections.Generic.List<Slug> Slugs;
        internal int LandedTick, NextBreak, NextWallStack;

        public readonly HitboxHistory Past = new HitboxHistory();

        internal Body(int id, Side side, Seat seat) { Id = id; Side = side; Seat = seat; }

        public Vector3 Feet => Seat != null ? Seat.State.Position : Place;
        public Vector3 Centre => Feet + Vector3.UnitY * ((Shape.TorsoLow + Shape.TorsoHigh) * 0.5f);

        /// <summary>Its volumes at a place, for a tick. A client calls this with what it draws.</summary>
        public static HitboxFrame Volumes(in BodyShape b, Vector3 feet, Vector3 look, bool sliding, int tick)
        {
            float tall = sliding ? GunnerRules.SlideHeight : 1f;
            Vector3 Up(float h) => feet + Vector3.UnitY * h;
            var f = new HitboxFrame
            {
                Tick = tick, ViewDir = look,
                Head = new HitCapsule(Up(b.Head * tall), Up(b.Head * tall), b.HeadRadius),
                Torso = new HitCapsule(Up(b.TorsoLow * tall), Up(b.TorsoHigh * tall), b.TorsoRadius),
                Legs = new HitCapsule(Up(b.LegsLow), Up(b.LegsHigh * tall), b.LegsRadius),
            };
            f.Weak = f.Head;
            return f;
        }

        internal void Stand(int tick)
        {
            HitboxFrame f;
            if (Seat != null)
            {
                ref var m = ref Seat.State.Motor;
                if (m.Mode == MotorMode.Ride) Shape = BodyShape.Rider; else if (Shape.LegsHigh == BodyShape.Rider.LegsHigh) Shape = BodyShape.Person;
                f = Volumes(in Shape, Seat.State.Position, Maths.Look(m.ViewYaw, m.ViewPitch), m.IsSliding(tick), tick);
                if (m.Grounded) AirSince = 0;
                else if (AirSince == 0) (AirSince, AirTop) = (tick, Seat.State.Position.Y);
                else AirTop = System.MathF.Max(AirTop, Seat.State.Position.Y);
            }
            else
            {
                f = Volumes(in Shape, Place, Maths.Look(Yaw, 0f), false, tick);
                if (Mind != null && Mind.Stands(ref f, tick)) { Past.Record(in f); return; }
                if (Side == Side.Monsters) f.Weak = default;
                if (Spot.Exists)
                {
                    Vector3 At(Vector3 v) => Place + Maths.Turn(Yaw, v * SpotScale + Vector3.UnitY * SpotLift);
                    f.Weak = new HitCapsule(At(Spot.A), At(Spot.B), Spot.Radius * SpotScale);
                    f.WeakFacing = Maths.Turn(Yaw, Spot.Facing);
                    f.WeakMinCos = Spot.MinCos;
                    f.WeakId = Spot.Id;
                }
            }
            Past.Record(in f);
        }

        // ---- being held and thrown: by others, on the server

        internal void Slow(float fraction, float seconds, int tick) { if (tick < Arts.FreeUntil) return; if (Seat != null) Forces.Slow(ref Seat.State.Motor, fraction, seconds, tick); else Mind?.Slow(fraction, seconds); }
        public void Pin(float seconds, int tick) { if (tick < Arts.FreeUntil) return; Arts.HeldUntil = System.Math.Max(Arts.HeldUntil, tick + (int)(seconds * 60f)); if (Seat != null) Forces.Pin(ref Seat.State.Motor, seconds, tick); else Mind?.Pin(seconds); }
        public void Shove(Vector3 v) { if (Arts.Iron) return; if (Seat != null) Forces.Add(ref Seat.State.Motor, v); else Mind?.Shove(v); }
    }

    /// <summary>
    /// A player on the server: state, rules of the moment and the input of this tick. It is also the world its skills act on
    /// (<see cref="ISkillWorld"/>): everything they do to others is written down here and carried out by <see cref="Fight.Step"/>
    /// afterwards, in the order of the players' numbers. So any number of threads may move players at once.
    /// </summary>
    public sealed class Seat : ISkillWorld
    {
        public PlayerState State;
        public PlayerKit Kit;
        public PlayerInput Input;
        public PlayerEvents Events;
        /// <summary>Can do nothing until then: frozen, or a critter.</summary>
        public int HeldUntil;
        public Body Body { get; internal set; }
        internal readonly Fight Fight;

        internal enum Act : byte { Shoot, Hit, Place, Rain, Channel, Status, Summon, Command, Sense, Special }
        internal struct Order { public Act What; public int Index; }
        internal struct Word { public ushort Skill; public CombatStatus Status; public string Kind; public int Count; public float Seconds; public Vector3 At, Way; }
        internal readonly List<Order> Orders = new();
        internal readonly List<ShotLaunch> Shots = new();
        internal readonly List<AreaHit> Hits = new();
        internal readonly List<PlaceRequest> Places = new();
        internal readonly List<RainRequest> Rains = new();
        internal readonly List<ChannelStrike> Strikes = new();
        internal readonly List<Word> Words = new();

        internal Seat(Fight fight) { Fight = fight; }

        /// <summary>See <see cref="PlayerKit.Party"/>.</summary>
        public int Party => !Fight.Peace && Body.Goods?.Raid is { Mine.Inside: true } ? Body.Party : 0;

        /// <summary>One tick of this player. Threads may do different players at the same time.</summary>
        public void Step(int tick, ISolids solids)
        {
            Events = default;
            Kit.Twists = Fight.Twists;
            Kit.Held = tick < HeldUntil;
            Kit.Party = Party;
            var near = new Bystanders();
            Fight.Beside(Body, in Input, State.Position, ref near);
            PlayerSim.Step(ref State, Input, in Kit, Body.Id, tick, solids, this, true, ref Events, Fight.Scene, in near);
        }

        internal void Clear() { Orders.Clear(); Shots.Clear(); Hits.Clear(); Places.Clear(); Rains.Clear(); Strikes.Clear(); Words.Clear(); }

        void Add<T>(Act what, List<T> list, in T one) { Orders.Add(new Order { What = what, Index = list.Count }); list.Add(one); }

        bool ISkillWorld.Decides => true;
        float ISkillWorld.FirstBody(int who, Vector3 from, Vector3 way, float far) => Fight.FirstBody(Body, from, way, far);
        bool ISkillWorld.TryLock(int who, ushort target, Vector3 eye, Vector3 aim, float maxAngle, out LockAim aimed) => Fight.TryLock(Body, target, eye, aim, maxAngle, out aimed);
        void ISkillWorld.Shoot(in ShotLaunch launch) => Add(Act.Shoot, Shots, in launch);
        void ISkillWorld.Hit(in AreaHit hit) => Add(Act.Hit, Hits, in hit);
        void ISkillWorld.Place(in PlaceRequest request) => Add(Act.Place, Places, in request);
        void ISkillWorld.Rain(in RainRequest request) => Add(Act.Rain, Rains, in request);
        void ISkillWorld.Channel(in ChannelStrike strike) => Add(Act.Channel, Strikes, in strike);
        void ISkillWorld.Status(int who, CombatStatus status, int ticks) => Add(Act.Status, Words, new Word { Status = status, Count = ticks });
        void ISkillWorld.Summon(int who, string kind, int count, float seconds, Vector3 at) => Add(Act.Summon, Words, new Word { Kind = kind, Count = count, Seconds = seconds, At = at });
        void ISkillWorld.Command(int who, Vector3 to) => Add(Act.Command, Words, new Word { At = to });
        void ISkillWorld.Special(int who, ushort skill, Vector3 at, Vector3 way) => Add(Act.Special, Words, new Word { Skill = skill, At = at, Way = way });
        void ISkillWorld.Sense(int who, ushort skill, in SkillUse use) => Add(Act.Sense, Words, new Word { Skill = skill, At = use.Point, Way = use.Aim });
        void ISkillWorld.Cue(string cue, Vector3 at, Vector3 way) { }
    }
}
