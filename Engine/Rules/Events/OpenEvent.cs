using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Twists;

namespace Sapien.Events
{
    /// <summary>What a stage asks for. The amounts are in its own unit: creatures' health, things carried, seconds held, people freed, repairs done, shares of a giant's jobs,
    /// seconds all fires burn, seconds the ribbon is kept, metres a barge has gone or a hot box was brought.</summary>
    public enum GoalKind : byte { Slay, Carry, Hold, Rescue, Repair, Unshell, Chase, Fires, Ribbon, Convoy, Haul }

    /// <summary>How somebody helped.</summary>
    public enum Help : byte
    {
        /// <summary>Damage to the event's creatures, in health.</summary>
        Damage,
        /// <summary>Healing somebody who takes part, in health.</summary>
        Heal,
        /// <summary>Damage taken from the event's creatures by somebody who then lived on, in health.</summary>
        Taken,
        /// <summary>A thing brought, a repair, somebody freed or helped up: each counts one.</summary>
        Deed,
        /// <summary>Standing where the stage wants people to stand, in seconds.</summary>
        Stand,
    }

    public sealed class Stage
    {
        public GoalKind Goal;
        /// <summary>One strong creature is the whole of it, with as much health as the stage needs.</summary>
        public bool Strong;
        /// <summary>For one person; see <see cref="OpenEvent.Size"/> for more.</summary>
        public float Amount;
        /// <summary>The same amount however many help.</summary>
        public bool Fixed;
        public int Seconds = 300;
        /// <summary>A stage that runs out of time is lost: go on with the next (a worse day for everybody), or end the event.</summary>
        public bool EndsIfLost;
        /// <summary>A stage that runs out of time is not over: the one before it comes again, and what was done here stays done.</summary>
        public bool Again;
        public string Words = "";
    }

    /// <summary>What whoever takes a strongbox agrees to. The harder two pay better.</summary>
    public enum BoxTerms : byte { Plain, Hunted, Fragile }

    public sealed class EventPlan
    {
        public string Name = "";
        public Vector3 Middle;
        /// <summary>Who is inside takes part, without asking. Its creatures never go further than this either: towns stay quiet.</summary>
        public float Radius = 60f;
        /// <summary>The whole of it is lost after this long; 0 = only its stages have a time.</summary>
        public int Seconds;
        /// <summary>It belongs to something bigger (an expedition), which pays for it: it pays nobody and leaves the open country's turn alone.</summary>
        public bool Part;
        /// <summary>Somebody began it themselves: the open country's turn goes on beside it.</summary>
        public bool Own;
        /// <summary>What is brought is a strongbox and not a hot box: it never burns, but every blow knocks it out of its carrier's hands.</summary>
        public bool Strongbox;
        public BoxTerms Terms;
        /// <summary>It is about a giant (Server/Net/Giant.cs).</summary>
        public bool Giant;
        /// <summary>The rule it belongs to: none comes while that is off. None = always.</summary>
        public Twist Rule;
        /// <summary>It takes this many people near.</summary>
        public int Least = 1;
        /// <summary>The way a barge takes, or a hot box.</summary>
        public Vector3[] Route = Array.Empty<Vector3>();
        public Stage[] Stages = Array.Empty<Stage>();
    }

    public enum Medal : byte { None, Bronze, Silver, Gold }
    public enum EventState : byte { Running, Won, Lost }

    /// <summary>
    /// Something happening in the open that anybody can walk into and help with. No invitation and no first hit: everybody is paid for
    /// what they did, measured against a fixed mark and never against each other, so one more pair of hands is always welcome.
    ///
    /// Three old mistakes it avoids: paying whoever stands around (only spells of time with a deed in them count), paying by share of
    /// the damage (healers and carriers lose), and growing with everybody who is near (only with those who help).
    /// </summary>
    public sealed class OpenEvent
    {
        /// <summary>Time is counted in spells of ten seconds.</summary>
        public const int SpellTicks = 600;
        /// <summary>Help worth this much fills a spell. More in one spell does not count: nobody is paid three times for a better weapon.</summary>
        public const float SpellFull = 100f;
        /// <summary>What one unit of each help is worth.</summary>
        static readonly float[] Worth = { 1f, 1.5f, 0.6f, 100f, 10f };
        /// <summary>Health a person's damage is divided by: set by the creatures' level, so that the marks fit everybody.</summary>
        public float DamageScale = 1f;
        /// <summary>Spells' worth of help for each medal, and the share of the time since you came. Whichever of the two is easier.</summary>
        public const float BronzeSpells = 1f, SilverSpells = 4f, GoldSpells = 9f, SilverShare = 0.35f, GoldShare = 0.65f;
        /// <summary>For a share of the time to earn anything beyond bronze you must have been there at least this many spells.</summary>
        public const int LeastSpells = 3;
        public const int MostPeople = 400;

        sealed class Person { public long Who; public int Came, Spell; public float Now, Done; public int LastHelp; }

        public readonly EventPlan Plan;
        public EventState State { get; private set; }
        public int StageAt { get; private set; }
        public int StagesWon { get; private set; }
        public float Done { get; private set; }
        public float Needed { get; private set; }
        public int StageEnds { get; private set; }
        readonly Dictionary<long, Person> _people = new();
        const int SettleTicks = 600;
        readonly float[] _kept;
        int _began, _ends = int.MaxValue;

        public OpenEvent(EventPlan plan, int tick)
        {
            if (plan.Stages.Length == 0) throw new ArgumentException("An event needs a stage.");
            foreach (var s in plan.Stages) if (!(s.Amount > 0f) || s.Seconds <= 0) throw new ArgumentException("A stage needs an amount and a time.");
            Plan = plan;
            _kept = new float[plan.Stages.Length];
            if (plan.Seconds > 0) _ends = tick + plan.Seconds * 60;
            Begin(0, tick);
        }

        public Stage Now => Plan.Stages[Math.Min(StageAt, Plan.Stages.Length - 1)];
        public float Progress => Needed > 0f ? Math.Min(1f, Done / Needed) : 1f;
        public bool Inside(in Vector3 at) => MathF.Abs(at.Y - Plan.Middle.Y) < 80f && Vector3.DistanceSquared(at with { Y = 0f }, Plan.Middle with { Y = 0f }) <= Plan.Radius * Plan.Radius;

        /// <summary>How much more there is to do for this many helpers: less than their number, so each friend who comes makes it easier.</summary>
        public static float Size(int helpers) => MathF.Pow(Math.Max(1, helpers), 0.85f);

        /// <summary>Those who helped within the last half minute.</summary>
        public int Helpers(int tick)
        {
            int n = 0;
            foreach (var p in _people.Values) if (tick - p.LastHelp < 1800) n++;
            return n;
        }

        float Wanted(int tick) => Now.Fixed ? Now.Amount : Now.Amount * Size(Helpers(tick));

        void Begin(int stage, int tick)
        {
            StageAt = stage;
            if (stage >= Plan.Stages.Length) { State = StagesWon > 0 ? EventState.Won : EventState.Lost; return; }
            _began = tick;
            Needed = Wanted(tick);
            Done = _kept[stage] * Needed;
            StageEnds = Math.Min(_ends, tick + Now.Seconds * 60);
        }

        /// <summary>
        /// Somebody helped. <paramref name="toGoal"/>: how much of it moves the stage, in the stage's unit (a healer's help moves nothing
        /// and is paid all the same).
        /// </summary>
        public void Helped(long who, Help help, float amount, float toGoal, int tick)
        {
            if (State != EventState.Running || !(amount > 0f) || !float.IsFinite(amount) || !float.IsFinite(toGoal)) return;
            if (!_people.TryGetValue(who, out var p))
            {
                if (_people.Count < MostPeople) _people[who] = p = new Person { Who = who, Came = tick, Spell = tick / SpellTicks, LastHelp = tick };
            }
            if (p != null)
            {
                Close(p, tick);
                float scale = help <= Help.Taken ? DamageScale : 1f;
                p.Now = MathF.Min(SpellFull, p.Now + amount / scale * Worth[(int)help]);
                p.LastHelp = tick;
            }
            Done += MathF.Max(0f, toGoal);
        }

        /// <summary>The stage has moved by itself, by nobody's deed.</summary>
        public void Moved(float by) { if (State == EventState.Running && by > 0f) Done += by; }

        /// <summary>Books what was done in the spell that has passed.</summary>
        static void Close(Person p, int tick)
        {
            int spell = tick / SpellTicks;
            if (spell == p.Spell) return;
            p.Done += p.Now / SpellFull;
            (p.Now, p.Spell) = (0f, spell);
        }

        /// <summary>Called off: nobody is paid.</summary>
        public void Stop() { if (State == EventState.Running) (State, _off) = (EventState.Lost, true); }
        bool _off;

        /// <summary>Lost, whatever time was left. Told by the next <see cref="Step"/>.</summary>
        public void Lose() { if (State == EventState.Running) (State, _off) = (EventState.Lost, true); }

        /// <summary>One tick. True when the stage or the event changed.</summary>
        public bool Step(int tick)
        {
            if (_off) { _off = false; return true; }
            if (State != EventState.Running) return false;
            // Helpers who came since: the rest of the work grows, what is done stays done.
            if (tick % 60 == 0)
            {
                float needed = Wanted(tick);
                if (needed > Needed)
                {
                    // In its first seconds the stage is still finding its size: a waiting crowd's first blows must not win it.
                    if (tick - _began >= SettleTicks) Done *= needed / Needed;
                    Needed = needed;
                }
            }
            if (Done >= Needed * 0.9995f && tick - _began >= 60) { StagesWon++; Begin(StageAt + 1, tick); return true; }
            if (tick < StageEnds) return false;
            if (Now.Again && StageAt > 0 && tick < _ends) { _kept[StageAt] = Progress; Begin(StageAt - 1, tick); return true; }
            if (Now.EndsIfLost || tick >= _ends) State = EventState.Lost; else Begin(StageAt + 1, tick);
            return true;
        }

        /// <summary>What somebody has earned. It depends on nobody else, and a lost event pays one medal less, not nothing.</summary>
        public Medal MedalOf(long who, int tick)
        {
            if (!_people.TryGetValue(who, out var p)) return Medal.None;
            float done = p.Done + p.Now / SpellFull;
            float spells = MathF.Max(1f, (tick - p.Came) / (float)SpellTicks);
            float share = spells >= LeastSpells ? done / spells : 0f;
            var m = done >= GoldSpells || share >= GoldShare ? Medal.Gold : done >= SilverSpells || share >= SilverShare ? Medal.Silver : done >= BronzeSpells ? Medal.Bronze : Medal.None;
            return State == EventState.Lost && m > Medal.Bronze ? m - 1 : m;
        }

        /// <summary>Everybody who is owed something, for the server to pay once at the end.</summary>
        public IEnumerable<(long who, Medal medal)> Paid(int tick)
        {
            foreach (var p in _people.Values) { var m = MedalOf(p.Who, tick); if (m != Medal.None) yield return (p.Who, m); }
        }
    }

    /// <summary>
    /// Picks where the next event starts: near people who are out and about, not where one just was, never next to another.
    /// The same situation and tick give the same pick.
    /// </summary>
    public sealed class EventClock
    {
        /// <summary>A place rests this long; two events keep this far apart (between their edges).</summary>
        public int RestTicks = 45 * 60 * 60; public float Apart = 150f, Near = 400f;
        /// <summary>One event for this many people outdoors.</summary>
        public int PeopleAnEvent = 25;
        /// <summary>The rules that are on: plans of others wait.</summary>
        public Twist Rules = (Twist)~0ul;
        readonly EventPlan[] _plans;
        readonly int[] _rests;

        public EventClock(EventPlan[] plans) { _plans = plans; _rests = new int[plans.Length]; }

        /// <summary>Which plan starts now, or -1. Ask every few seconds, with the places of everybody outdoors.</summary>
        public int Pick(ReadOnlySpan<Vector3> people, IReadOnlyList<OpenEvent> running, int tick)
        {
            int live = 0;
            foreach (var e in running) if (e.State == EventState.Running) live++;
            if (people.Length == 0 || live >= Math.Max(1, people.Length / PeopleAnEvent)) return -1;
            int best = -1; float bestScore = 0f;
            for (int i = 0; i < _plans.Length; i++)
            {
                if (tick < _rests[i] || (_plans[i].Rule & ~Rules) != 0 || Crowded(i, running)) continue;
                int near = 0;
                foreach (var p in people) if (Vector3.DistanceSquared(p, _plans[i].Middle) < Near * Near) near++;
                if (near < _plans[i].Least) continue;
                // the root: a crowd is a reason to come, not the only one
                float score = MathF.Sqrt(near) * (0.5f + Chance(tick, i));
                if (score > bestScore) (best, bestScore) = (i, score);
            }
            if (best >= 0) _rests[best] = tick + RestTicks;
            return best;
        }

        bool Crowded(int plan, IReadOnlyList<OpenEvent> running)
        {
            foreach (var e in running)
                if (e.State == EventState.Running && Vector3.Distance(e.Plan.Middle, _plans[plan].Middle) < e.Plan.Radius + _plans[plan].Radius + Apart) return true;
            return false;
        }

        static float Chance(int tick, int i)
        {
            uint h = (uint)tick * 2654435761u ^ (uint)(i + 1) * 2246822519u;
            h ^= h >> 15; h *= 3266489917u; h ^= h >> 13;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }
}
