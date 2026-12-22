using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Twists;

namespace Sapien.Courses
{
    /// <summary>An upright frame to run through. Either way counts: the order of the gates decides the direction.</summary>
    public struct Gate
    {
        /// <summary>The middle of its foot.</summary>
        public Vector3 Foot;
        /// <summary>Degrees; the way through it.</summary>
        public float Yaw;
        public float HalfWidth, Height;

        /// <summary>Does this piece of a path go through, and how far along it (0 to 1)?</summary>
        public readonly bool Crossed(in Vector3 from, in Vector3 to, out float along)
        {
            along = 0f;
            Vector3 a = Maths.Turn(-Yaw, from - Foot), b = Maths.Turn(-Yaw, to - Foot);
            // on the plane counts with the side it came from, so that one passage is one crossing
            if (a.Z < 0f == b.Z < 0f) return false;
            along = a.Z / (a.Z - b.Z);
            var at = Vector3.Lerp(a, b, along);
            return MathF.Abs(at.X) <= HalfWidth && at.Y >= -0.5f && at.Y <= Height;
        }
    }

    public enum CourseFault : byte { None, Name, TooFewGates, TooManyGates, GateSize, TooClose, TooFar, Laps, Numbers }

    /// <summary>
    /// A race somebody laid out: gates in order, the first starts the clock. With laps the first gate also ends each lap;
    /// without, the last gate is the finish. A finished course is never changed, or its times would mean nothing: an edit is a new course.
    /// </summary>
    public sealed class Course
    {
        public const int LeastGates = 2, MostGates = 64, MostLaps = 10, LongestName = 32;
        public const float LeastGap = 4f, MostGap = 250f, LeastHalf = 1f, MostHalf = 12f, LeastHeight = 2f, MostHeight = 20f;

        public int Id;
        public long Maker;
        public string Name = "";
        /// <summary>0 = from the first gate to the last.</summary>
        public int Laps;
        public Gate[] Gates = Array.Empty<Gate>();
        /// <summary>The movement rules it was made under. Times count only while the server plays by the same ones.</summary>
        public Twist Rules;

        public int Crossings => Laps > 0 ? Laps * Gates.Length + 1 : Gates.Length;
        public ref readonly Gate GateAt(int crossing) => ref Gates[crossing % Gates.Length];

        /// <summary>The rules that change how anybody moves; the others make no difference to a time.</summary>
        public const Twist MoveRules = (Twist)0xFFFF;
        public bool CountsUnder(Twist now) => (now & MoveRules) == (Rules & MoveRules);

        /// <summary>What is wrong with it, for whoever is laying it out. The server asks again: it came from a player.</summary>
        public CourseFault Check()
        {
            if (string.IsNullOrWhiteSpace(Name) || Name.Length > LongestName) return CourseFault.Name;
            foreach (char c in Name) if (char.IsControl(c)) return CourseFault.Name;
            if (Gates == null || Gates.Length < LeastGates) return CourseFault.TooFewGates;
            if (Gates.Length > MostGates) return CourseFault.TooManyGates;
            if (Laps < 0 || Laps > MostLaps) return CourseFault.Laps;
            for (int i = 0; i < Gates.Length; i++)
            {
                ref readonly var g = ref Gates[i];
                if (!float.IsFinite(g.Foot.X + g.Foot.Y + g.Foot.Z + g.Yaw + g.HalfWidth + g.Height)) return CourseFault.Numbers;
                if (g.HalfWidth < LeastHalf || g.HalfWidth > MostHalf || g.Height < LeastHeight || g.Height > MostHeight) return CourseFault.GateSize;
                if (i == Gates.Length - 1 && Laps == 0) break;
                float gap = Vector3.Distance(g.Foot, Gates[(i + 1) % Gates.Length].Foot);
                if (gap < LeastGap) return CourseFault.TooClose;
                if (gap > MostGap) return CourseFault.TooFar;
            }
            return CourseFault.None;
        }
    }

    public enum RunEvent : byte { None, Started, Gate, Finished, Lost, HandedOn }

    /// <summary>Somebody on a course. Server only; all zero = not running. Times are thousandths of a second.</summary>
    public struct CourseRun
    {
        public int Course;
        /// <summary>Gates passed so far; 0 = waiting to start.</summary>
        public int Passed;
        public int StartTick, LastTick;
        /// <summary>How far into <see cref="StartTick"/> the first gate was crossed.</summary>
        public float StartPart;
        /// <summary>Time at the last gate, for the split shown there.</summary>
        public int Split;
        /// <summary>How many have run it so far; more than one makes it a relay.</summary>
        public int Hands;

        public readonly bool Running => Passed > 0;
        public readonly int Time(int tick) => Running ? Thousandths(tick - StartTick - StartPart) : 0;
        internal static int Thousandths(double ticks) => (int)Math.Round(ticks * 1000.0 / 60.0);
    }

    public static class Races
    {
        /// <summary>No movement takes anybody further than this in one tick: put somewhere, not run.</summary>
        public const float MostStep = 1.5f;
        /// <summary>Without a gate for this long the run is over.</summary>
        public const int PatienceTicks = 60 * 60;

        public static void Enter(ref CourseRun run, Course course, int tick) => run = new CourseRun { Course = course.Id, LastTick = tick, Hands = 1 };

        /// <summary>One tick: from where the feet were to where they are. Never misses a gate for speed, and times within a tick.</summary>
        public static RunEvent Step(ref CourseRun run, Course course, in Vector3 from, in Vector3 to, int tick)
        {
            if (run.Course == 0 || run.Course != course.Id) return RunEvent.None;
            if (run.Running && (Vector3.DistanceSquared(from, to) > MostStep * MostStep || tick - run.LastTick > PatienceTicks))
            {
                Enter(ref run, course, tick);
                return RunEvent.Lost;
            }
            // Back through the start before the second gate: a new try, no key needed.
            if (run.Passed <= 1 && course.GateAt(0).Crossed(in from, in to, out float along))
            {
                (run.Passed, run.StartTick, run.StartPart, run.LastTick, run.Split, run.Hands) = (1, tick - 1, along, tick, 0, 1);
                return RunEvent.Started;
            }
            if (!run.Running || !course.GateAt(run.Passed).Crossed(in from, in to, out along)) return RunEvent.None;
            run.Split = CourseRun.Thousandths((double)(tick - 1 - run.StartTick) + along - run.StartPart);
            run.LastTick = tick;
            if (++run.Passed < course.Crossings) return RunEvent.Gate;
            run.Passed = 0;
            return RunEvent.Finished;
        }
    }

    /// <summary>One person's best on a course.</summary>
    public struct CourseTime { public long Who; public int Thousandths; public Twist Rules; }

    /// <summary>
    /// The times of one course, best first, one a person. A new course stays with its maker until the maker has finished it once:
    /// so every course others see can be run to the end.
    /// </summary>
    public sealed class CourseBoard
    {
        readonly List<CourseTime> _times = new();
        public readonly Course Course;
        /// <summary>The server that keeps it, by its place in the row.</summary>
        public int Home { get; internal set; }
        public bool Open { get; private set; }
        public IReadOnlyList<CourseTime> Times => _times;

        public CourseBoard(Course course) { Course = course; }

        /// <summary>The best time of several who handed it on, and who brought it home; 0 = none yet. Kept apart: fresh legs at every gate are another race.</summary>
        public CourseTime Relay { get; private set; }
        public bool EnterRelay(long last, int thousandths, Twist now)
        {
            if (!Open || thousandths <= 0 || !Course.CountsUnder(now) || Relay.Thousandths > 0 && Relay.Thousandths <= thousandths) return false;
            Relay = new CourseTime { Who = last, Thousandths = thousandths, Rules = now };
            return true;
        }
        public void RestoreRelay(CourseTime t) => Relay = t;

        /// <summary>Gives the place taken (1 = first), or 0 when it was no better than before or does not count.</summary>
        public int Enter(long who, int thousandths, Twist now)
        {
            if (thousandths <= 0 || !Course.CountsUnder(now)) return 0;
            if (!Open) { if (who != Course.Maker) return 0; Open = true; }
            for (int i = 0; i < _times.Count; i++)
                if (_times[i].Who == who) { if (_times[i].Thousandths <= thousandths) return 0; _times.RemoveAt(i); break; }
            int low = 0, high = _times.Count;
            while (low < high) { int mid = (low + high) / 2; if (_times[mid].Thousandths <= thousandths) low = mid + 1; else high = mid; } // same time: who was first stays ahead
            _times.Insert(low, new CourseTime { Who = who, Thousandths = thousandths, Rules = now });
            return low + 1;
        }

        /// <summary>A time as it was saved. The first one opens the course, whoever made it.</summary>
        public void Restore(CourseTime t)
        {
            Open = true;
            if (t.Thousandths <= 0) return;
            int i = _times.FindIndex(o => o.Thousandths > t.Thousandths);
            _times.Insert(i < 0 ? _times.Count : i, t);
        }

        /// <summary>Somebody's new time, as the server that keeps this course has entered it.</summary>
        internal void Set(CourseTime t) { _times.RemoveAll(o => o.Who == t.Who); int i = _times.FindIndex(o => o.Thousandths > t.Thousandths); _times.Insert(i < 0 ? _times.Count : i, t); Open = true; }

        /// <summary>0 = none yet.</summary>
        public int TimeOf(long who) { foreach (var t in _times) if (t.Who == who) return t.Thousandths; return 0; }
        public int PlaceOf(long who) { for (int i = 0; i < _times.Count; i++) if (_times[i].Who == who) return i + 1; return 0; }

        /// <summary>Whom to race next: the one just ahead, never a champion ten seconds away. Nobody = 0.</summary>
        public long Rival(long who) { int p = PlaceOf(who); return p == 1 ? 0 : p > 1 ? _times[p - 2].Who : _times.Count > 0 ? _times[^1].Who : 0; }
    }
}
