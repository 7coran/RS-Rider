using Sapien.Mobs;
using Vec = System.Numerics.Vector3;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DungeonCore.Tests")]

namespace Sapien.Dungeon
{
    /// <summary>What a creature is about, as others can see it (replicated; animation and voices follow it).</summary>
    public enum FoeMood : byte
    {
        /// <summary>Goes about its day: walks, searches, talks, stands watch.</summary>
        Calm = 0,
        /// <summary>Lies still until woken.</summary>
        Asleep = 1,
        /// <summary>Heard or half saw something: stops and looks.</summary>
        Wary = 2,
        /// <summary>Goes to see what it was.</summary>
        Investigating = 3,
        Fighting = 4,
        /// <summary>Lost its enemy and searches.</summary>
        Hunting = 5,
        /// <summary>Gets out of sight, binds its wounds or runs to its friends.</summary>
        Withdrawing = 6,
        /// <summary>Follows somebody unseen.</summary>
        Stalking = 7,
        Dead = 8,
    }

    /// <summary>What it does where it stands while calm.</summary>
    public enum FoePastime : byte { None = 0, Looking = 1, Searching = 2, Talking = 3, Watching = 4 }

    public enum Bark : byte
    {
        None = 0, Mutter = 1, Chat = 2, WhatWasThat = 3, Contact = 4, Flanking = 5, Hurt = 6, LostThem = 7, AllClear = 8, Help = 9, Whistle = 10, ManDown = 11,
        /// <summary>The dead wake.</summary>
        Rise = 12,
        /// <summary>The Warden's bell.</summary>
        Toll = 13,
        /// <summary>Out of shots: the moment to go for them.</summary>
        Reloading = 14,
        /// <summary>Lets everybody know that a fire flask is on its way.</summary>
        Flask = 15,
        /// <summary>Shots strike close by.</summary>
        Pinned = 16,
    }

    /// <summary>A place in a fight's round of cover, look, shoot, move.</summary>
    internal enum Tactic : byte { None = 0, ToCover = 1, Down = 2, Peek = 3, Flank = 4, Rush = 5, Hide = 6, Strike = 7, Fade = 8, Follow = 9, Search = 10, Bandage = 11, Look = 12 }

    /// <summary>One creature. <see cref="FoeWorld"/> thinks for it; the owner reads position, facing and wishes, and reports health.</summary>
    public sealed class Foe
    {
        internal Foe(int id, FoeTraits traits, int players) { Id = id; Traits = traits; Aware = new float[players]; }

        public readonly int Id;
        public readonly FoeTraits Traits;
        /// <summary>Whatever the owner shows it with.</summary>
        public object Body;
        public Squad Squad;

        // ---- body
        public Vec Pos;
        /// <summary>Degrees, clockwise from north.</summary>
        public float Yaw;
        /// <summary>0..1, set by the owner before each step.</summary>
        public float Health = 1f;
        public bool Dead;
        /// <summary>How many of its turns (<see cref="FoeTraits.Turns"/>) it is past. Never goes back.</summary>
        public int Stage { get; internal set; }
        /// <summary>What it can do now.</summary>
        public MobProfile Profile => Stage > 0 && Stage <= Traits.Later.Length ? Traits.Later[Stage - 1] : Traits.Profile;
        /// <summary>It hears nothing before this tick.</summary>
        internal int DeafUntil;
        public float Speed;
        /// <summary>On a ladder, climbing or falling: cannot fight.</summary>
        public bool OnLink => LinkEnd > 0f;
        public MobBrainState Brain;

        // ---- what others see
        public FoeMood Mood;
        public FoePastime Pastime;
        public Bark Bark;
        public int BarkTick;
        /// <summary>Share of health it has just bound up; the owner heals it and sets this back to 0.</summary>
        public float Mended;

        // ---- wishes
        /// <summary>Player (index) it fights, or -1.</summary>
        public int Target = -1;
        public bool SeesTarget;
        /// <summary>May start an attack now.</summary>
        public bool MayStrike;

        internal readonly float[] Aware;
        internal readonly DungeonPath Path = new DungeonPath();
        internal bool Going;
        internal Vec Goal, LookAt;
        internal bool Looks;
        internal float Pace;
        internal int PathTick, NoWay;
        internal Vec LinkFrom, LinkTo;
        internal float LinkT, LinkEnd;
        internal StepKind LinkHow;

        internal int NextThink, Until, LookUntil, MoodTick, TalkTick;
        internal Tactic Tactic;
        internal int Cover = -1, Peeks, Strikes, SeenTick;
        internal Vec PeekAt, SearchAt;
        internal float Nervous; // 1 = just had trouble, falls over a minute and a half
        /// <summary>0..1: how much the shots that just missed it weigh on it. Keeps its head down, spoils its aim, gone in about two seconds.</summary>
        public float Pressed { get; internal set; }
        /// <summary>Shots left before it has to reload, and until when it does (0 = it doesn't).</summary>
        public int Rounds { get; internal set; }
        public int ReloadEnds { get; internal set; }
        /// <summary>Down behind its cover or under fire: a smaller mark.</summary>
        public bool Ducks { get; internal set; }
        /// <summary>Fire flasks left, and one it throws now: the owner takes it and sets this back to false.</summary>
        public int Flasks { get; internal set; }
        public bool Throws;
        public Vec ThrowAt;
        /// <summary>Getting up until this tick, after lying in wait: it can be hit already, and does nothing yet.</summary>
        public int UpAt;
        internal int NextFlask, CoverTick;
        internal int Bandages, HurtTick = -100000;
        internal int Place = -1;
        internal Foe Mate; // talks with
        internal bool Post; // keeps a lookout's post
        internal int Dormant; // asleep again if nothing found

        // ---- a noise it noticed since its last thought
        internal float NoiseStrength, ShotStrength;
        internal Vec NoiseAt;
        internal int NoiseFrom = -1;
        // ---- news from others
        internal int NewsTick;
        internal Vec NewsAt;
        internal int NewsWho = -1;

        // ---- stuck watch
        internal Vec WatchPos;
        internal int WatchTick;
        /// <summary>Times it wanted to move and did not get anywhere; times it had to be put back on the floor.</summary>
        public int Stuck, Rescued;
        internal int StuckRow;

        /// <summary>Strikes made so far, for tests.</summary>
        public int Shots;
        /// <summary>For logs.</summary>
        public string TacticName => Tactic.ToString();
        internal int GroupSize => Squad != null ? Squad.Alive : 1;
    }

    /// <summary>What a group knows about one player.</summary>
    public struct Trace
    {
        public Vec Pos, Vel;
        public int Tick;
        /// <summary>Seen, not just heard.</summary>
        public bool Sure;
        /// <summary>Where they have kept to, and since when, as far as the group can tell.</summary>
        public Vec SatAt;
        public int Sat;
    }

    /// <summary>Creatures that belong together: a camp, a round, a guard. They share what they shout to each other, nothing else.</summary>
    public sealed class Squad
    {
        public int Id;
        public Faction Faction;
        public readonly System.Collections.Generic.List<Foe> Members = new System.Collections.Generic.List<Foe>(6);
        /// <summary>Where it belongs, and how far from there it roams.</summary>
        public Vec Home;
        public float Roams;
        /// <summary>Shots nearer than this, along the ways, call the whole group there. Further off one of them goes to see, as for any noise.</summary>
        public float Answers = 30f;
        /// <summary>A fixed round, place after place (null = goes where it likes within its ground).</summary>
        public Vec[] Round;
        public int Leg;
        /// <summary>Rounds finished, for tests.</summary>
        public int Laps;

        internal Vec Spot;
        internal int SpotPlace = -1, Until;
        internal readonly Trace[] Traces;
        internal Foe Flanker;
        internal int FlankUntil;
        internal readonly Vec[] Searched = new Vec[12];
        internal int SearchedCount;
        internal readonly int[] Recent = new int[8];
        internal int RecentAt;

        public Squad(int players) { Traces = new Trace[players]; for (int i = 0; i < players; i++) Traces[i].Tick = -1000000; for (int i = 0; i < Recent.Length; i++) Recent[i] = -1; }

        public int Alive { get { int n = 0; foreach (var m in Members) if (!m.Dead) n++; return n; } }
        public Foe Leader { get { foreach (var m in Members) if (!m.Dead) return m; return null; } }
    }
}
