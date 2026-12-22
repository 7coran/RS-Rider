using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Sapien.Events;

namespace Sapien.Courses
{
    /// <summary>A short text that travels inside plain numbers. Letters and signs of plain English only; anything else becomes a question mark.</summary>
    [InlineArray(Size)]
    public struct ShortText
    {
        public const int Size = 48;
        byte _first;
        public static ShortText Of(string words)
        {
            var t = new ShortText();
            for (int i = 0; i < Math.Min(Size, words?.Length ?? 0); i++) t[i] = words[i] is >= ' ' and <= '~' ? (byte)words[i] : (byte)'?';
            return t;
        }
        public readonly bool Is(in ShortText o) => ((ReadOnlySpan<byte>)this).SequenceEqual(o);
        public override readonly string ToString()
        {
            Span<char> c = stackalloc char[Size];
            int n = 0;
            while (n < Size && this[n] != 0) { c[n] = (char)this[n]; n++; }
            return new string(c[..n]);
        }
    }

    [InlineArray(Course.MostGates)] public struct GateList { Gate _first; }

    /// <summary>The start of a course close by.</summary>
    public struct CourseSign
    {
        /// <summary>0 = nothing here.</summary>
        public int Id;
        public Gate Start;
        /// <summary>Thousandths of a second; 0 = nobody, or not you.</summary>
        public int Best, Mine, Relay;
        public short Place, Of;
        public short Gates, Laps;
        public bool ByMe, Counts;
        public ShortText Name;
    }
    [InlineArray(Size)] public struct CourseSigns { public const int Size = 6; CourseSign _first; }

    /// <summary>The next few seconds of a ghost, sent ahead of time.</summary>
    public struct GhostPiece
    {
        public const int Steps = 105;       // seven seconds
        [InlineArray(Steps * 3)] public struct Moves { short _first; }

        /// <summary>The recorder's place number <see cref="From"/> and how many follow it; 0 = no ghost.</summary>
        public int From, Count;
        public Vector3 First;
        public Moves Way;

        /// <summary>Where it was so long after its start; false when this piece does not reach there.</summary>
        public readonly bool At(float seconds, out Vector3 place)
        {
            place = First;
            if (Count == 0) return false;
            float t = seconds * 60f / Ghost.Every - From;
            if (t < 0f || t > Count + 60f) return false;
            t = MathF.Min(t, Count);
            int whole = Math.Min((int)t, Count - 1);
            for (int i = 0; i < whole; i++) place += new Vector3(Way[i * 3], Way[i * 3 + 1], Way[i * 3 + 2]) * Ghost.Unit;
            place += new Vector3(Way[whole * 3], Way[whole * 3 + 1], Way[whole * 3 + 2]) * Ghost.Unit * (t - whole);
            return true;
        }
    }

    /// <summary>A player's own run and what came of the last one.</summary>
    public struct RunNews
    {
        public int Passed, StartTick;
        public float StartPart;
        /// <summary>At the last gate: the time, and how much later than the one raced against (0 = nobody). Thousandths of a second.</summary>
        public int Split, Behind;
        public RunEvent Last;
        public int LastTick;
        /// <summary>The last finish: time, how much better than before (0 = the first), and the place taken (0 = none).</summary>
        public int Time, Better;
        public short Place;
        /// <summary>The ghost belongs to the one just ahead, not to one's own best.</summary>
        public bool Rival;
        /// <summary>How many have run it, and whether somebody is near enough to take it over.</summary>
        public byte Hands;
        public bool CanHand;
    }

    [InlineArray(Size)] public struct ThingPlaces { public const int Size = 5; Vector3 _first; }
    [InlineArray(ThingPlaces.Size)] public struct ThingTicks { int _first; }

    [InlineArray(3)] public struct BoxPlaces { Vector3 _first; }

    /// <summary>What opens a giant's shell.</summary>
    public enum GiantJob : byte { None, Chains, Bells, Embers }
    /// <summary>It will hit the ground here at that tick; 0 = nothing.</summary>
    public struct GiantSlam { public Vector3 At; public int Lands; }
    [InlineArray(Size)] public struct GiantSlams { public const int Size = 4; GiantSlam _first; }
    [InlineArray(Size)] public struct RingPlaces { public const int Size = 3; Vector3 _first; }
    [InlineArray(4)] public struct FourBytes { byte _first; }

    /// <summary>The giant of an event: how far its shell is open, where help is short and what it is about to do.</summary>
    public struct GiantNews
    {
        /// <summary>Its number; 0 = no giant.</summary>
        public int Body;
        /// <summary>It kneels, and its heart can be hurt.</summary>
        public bool Open;
        /// <summary>What one did last.</summary>
        public GiantJob Mine;
        /// <summary>By job, chains first: 0 to 100 done, and how many are at it.</summary>
        public FourBytes Done, Hands;
        public RingPlaces Rings;
        public GiantSlams Slams;
        /// <summary>The tick a wave leaves its feet along the ground; 0 = none.</summary>
        public int Wave;
    }

    /// <summary>An open event close by. <see cref="Id"/> 0 = none.</summary>
    public struct EventNews
    {
        public int Id;
        public Vector3 Middle;
        public float Radius;
        public GoalKind Goal;
        public EventState State;
        public Medal Medal;
        public byte Stage, Stages;
        /// <summary>0 to 200.</summary>
        public byte Progress;
        public bool Inside;
        public short People;
        /// <summary>The tick this stage runs out, or, when it is over, the tick it ended.</summary>
        public int Ends;
        public ShortText Name, Words;
        /// <summary>The number of the strong creature this stage is about; 0 = none.</summary>
        public int Strong;
        /// <summary>Things to carry lie here.</summary>
        public ThingPlaces ThingsAt;
        public byte Things;
        /// <summary>One has one on the shoulder.</summary>
        public bool Carries;
        /// <summary>Fires: each burns until this tick.</summary>
        public ThingTicks Burns;
        /// <summary>Whose the ribbon is, by the body's number (0 = it lies at the first thing's place), and how many seconds one has had it oneself. A hot box the same: its end is the second thing's place, and Held is how hot one's own hands are, of 20, or of a strongbox how many more falls a fragile one takes.</summary>
        public int Holder;
        public byte Held;
        /// <summary>A barge: where it is going, and what holds it up (raiders near, or nobody with it).</summary>
        public float Yaw;
        public byte Raiders;
        public bool Lies;
        public GiantNews Giant;
        /// <summary>What is brought is a strongbox, and on which terms.</summary>
        public bool Strongbox;
        public BoxTerms Terms;
        /// <summary>Strongboxes that wait here for somebody to take one, how many, where to and how far. 0 = none.</summary>
        public BoxPlaces Offers;
        public byte Offered;
        public short OfferMetres;
        public ShortText OfferTo;
    }

    public enum DoingFault : byte { None, Name, TooFewGates, TooManyGates, GateSize, TooClose, TooFar, Laps, Numbers, TooMany, NotYours }

    /// <summary>What a player is told of races and events, in plain numbers so that it travels as it is. Changes only when something happens.</summary>
    public struct Doings
    {
        public byte Ack;
        /// <summary>What was wrong with the last request.</summary>
        public DoingFault Fault;
        /// <summary>The gates below are the player's own unfinished course.</summary>
        public bool Laying;
        public byte GateCount, Laps;
        public int Course;
        public GateList Gates;
        public RunNews Run;
        public CourseSigns Near;
        public GhostPiece Ghost;
        public EventNews Event;
        public Loot.OreNews Ore;
        public ErrandNews Errands;
        public TrailNews Trails;
        public GalleryNews Gallery;
        public Guild.DepthsNews Depths;
    }

    /// <summary>On a player's body, server only: what to tell them, and a number that goes up when it changed.</summary>
    public sealed class DoingsBook { public Doings News; public int Version = 1; }

    /// <summary>Requests, in the input's edit fields like those for items (<see cref="Loot.ItemRequests"/>).</summary>
    public static class RaceEdit
    {
        public const byte First = 240, Gate = 240, Back = 241, Finish = 242, Stop = 243, Remove = 244, Last = 244;
        public static bool Is(byte index) => index is >= First and <= Last;
    }
}
