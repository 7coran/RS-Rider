using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Combat;
using Sapien.Loot;
using Sapien.Player;
using Sapien.Twists;

namespace Sapien.Courses
{
    /// <summary>
    /// All races of a place, on the server. Players lay out gates where they stand, run through any start to race, and are timed from the
    /// server's own positions. Nobody needs a menu: the first gate starts the clock, going back through it starts again.
    /// </summary>
    public sealed partial class RaceGround
    {
        public const int MostCourses = 500, MostByOne = 5;
        const float SignsWithin = 120f, StartWithin = 40f;
        /// <summary>A run is handed on to somebody this near.</summary>
        public const float Hand = 3.5f;
        public const int MostHands = 8;
        const int LookEvery = 30, GhostEvery = 45, ShownTicks = 480;

        sealed class Best { public Ghost Ghost; public int[] Splits; }
        sealed class Racer
        {
            public Body Body; public long Who; public Vector3 Was; public CourseRun Run; public CourseBoard On;
            public readonly List<Gate> Draft = new(); public readonly List<CourseBoard> Near = new();
            public readonly Ghost.Recorder Tape = new(); public readonly List<int> Splits = new();
            public Best Against; public int GhostFrom = -1; 
            /// <summary>All who have carried it, once it was handed on.</summary>
            public List<long> Hands;
        }

        readonly List<CourseBoard> _boards = new();
        readonly Dictionary<(int course, long who), Best> _best = new();
        readonly List<Racer> _racers = new();
        int _lastId;

        /// <summary>What a place is called, for naming a course laid out there.</summary>
        public Func<Vector3, string> NameOf = _ => "Race";
        /// <summary>Somebody finished: who, the course, the time, the place taken (0 = no better than before).</summary>
        public Action<Body, Course, int, int> Finished;
        /// <summary>A course, a time or a ghost is new: worth saving.</summary>
        public int Version { get; private set; }
        public IReadOnlyList<CourseBoard> Boards => _boards;

        /// <param name="who">Who it is beyond this visit; times are kept under it.</param>
        public void Join(Body body, long who)
        {
            body.Doings ??= new DoingsBook();
            _racers.Add(new Racer { Body = body, Who = who, Was = body.Feet });
        }
        public void Leave(Body body) => _racers.RemoveAll(r => r.Body == body);

        /// <summary>Adds a course as it was saved, or one of the place's own (maker 0) with a time to beat.</summary>
        public CourseBoard Add(Course course, IEnumerable<CourseTime> times = null)
        {
            if (course.Check() != CourseFault.None || _boards.Count >= MostCourses) return null;
            if (course.Id == 0) course.Id = ++_lastId; else if (MyNumber(course.Id)) _lastId = Math.Max(_lastId, course.Id);
            var board = new CourseBoard(course) { Home = _which };
            _boards.Add(board);
            if (times != null) foreach (var t in times) board.Restore(t);
            ToAll(Word.Board, w => Put(w, board));
            Version++;
            return board;
        }

        public Ghost GhostOf(int course, long who) => _best.GetValueOrDefault((course, who))?.Ghost;
        public int[] SplitsOf(int course, long who) => _best.GetValueOrDefault((course, who))?.Splits;
        public void Keep(int course, long who, Ghost ghost, int[] splits) => _best[(course, who)] = new Best { Ghost = ghost, Splits = splits };

        /// <summary>Once a tick, after the players have moved.</summary>
        public void Step(int tick, Twist rules)
        {
            StepAbroad(tick);
            foreach (var r in _racers)
            {
                ref var input = ref r.Body.Seat.Input;
                if (RaceEdit.Is(input.EditIndex)) Ask(r, input.EditIndex, input.EditValue, tick, rules);
                var to = r.Body.Feet;
                if ((tick + r.Body.Id) % LookEvery == 0) Look(r, to, rules, tick);
                Move(r, r.Was, to, tick, rules);
                r.Was = to;
                if (r.Run.Running) Pass(r, tick, rules);
            }
        }

        // ---------------------------------------------------------------- handing on

        void Pass(Racer r, int tick, Twist rules)
        {
            if (!r.Run.Running) return;
            bool asks = r.Body.Seat.Input.Interact.IsSet;
            if (!asks && (tick + r.Body.Id) % 10 != 0) return;
            var next = rules.Has(Twist.Relay) && !r.Body.Dead ? Taker(r) : null;
            ref var run = ref r.Body.Doings.News.Run;
            var abroad = next == null && _send != null && Abroad != null && rules.Has(Twist.Relay) && !r.Body.Dead ? Abroad(r.Body) : null;
            if (abroad != null && !(abroad.Side == r.Body.Side && Vector3.Distance(abroad.Feet, r.Body.Feet) < Hand)) abroad = null;
            bool can = next != null || abroad != null;
            if (run.CanHand != can) { run.CanHand = can; r.Body.Doings.Version++; }
            if (!asks || !can) return;
            if (next == null) { HandOver(r, abroad, tick); return; }
            var hands = r.Hands ?? new List<long> { r.Who };
            Carry(next, r.On, in r.Run, hands, tick);
            Handed(r, tick, hands.Count);
        }

        /// <summary>The run is theirs from here on.</summary>
        static void Carry(Racer next, CourseBoard on, in CourseRun so, List<long> hands, int tick)
        {
            if (!hands.Contains(next.Who)) hands.Add(next.Who);
            (next.On, next.Run, next.Hands, next.Against) = (on, so, hands, null);
            (next.Run.LastTick, next.Run.Hands) = (tick, hands.Count);
            next.Splits.Clear(); next.Tape.Stop();
            ref var news = ref next.Body.Doings.News;
            Show(ref news, next.On.Course);
            news.Ghost = default;
            // the gate just passed, without its split: there is nothing to compare it with
            news.Run = new RunNews { Last = next.Run.Passed > 1 ? RunEvent.Gate : RunEvent.Started, LastTick = tick, Passed = next.Run.Passed, StartTick = next.Run.StartTick, StartPart = next.Run.StartPart, Hands = (byte)next.Run.Hands };
            next.Body.Doings.Version++;
        }

        /// <summary>Somebody else has their run now.</summary>
        static void Handed(Racer r, int tick, int hands)
        {
            r.Tape.Stop();
            (r.On, r.Run, r.Hands, r.Against) = (null, default, null, null);
            r.Body.Doings.News.Ghost = default;
            r.Body.Doings.News.Run = new RunNews { Last = RunEvent.HandedOn, LastTick = tick, Hands = (byte)hands };
            r.Body.Doings.Version++;
        }

        Racer Taker(Racer r)
        {
            Racer best = null; float near = Hand;
            foreach (var o in _racers)
                if (o != r && MayTake(o, r.Body.Side, r.Hands)
                    && Vector3.Distance(o.Body.Feet, r.Body.Feet) is var d && d < near) (best, near) = (o, d);
            return best;
        }
        static bool MayTake(Racer o, Side side, List<long> hands) =>
            !o.Run.Running && o.Draft.Count == 0 && !o.Body.Dead && o.Body.Side == side && (hands == null || hands.Count < MostHands || hands.Contains(o.Who));

        /// <summary>A relay came home, to a course kept here: everybody who carried it hears so.</summary>
        void Home(CourseBoard board, long last, int time, List<long> hands, Twist rules)
        {
            int before = board.Relay.Thousandths;
            bool best = board.EnterRelay(last, time, rules);
            if (best) { Version++; ToAll(Word.Relay, w => { w.Write(board.Course.Id); Put(w, board.Relay); }); }
            int better = best && before > 0 ? before - time : 0;
            CameHome(hands, time, best, better);
            if (hands.Exists(h => Runner(h) == null)) To(Everyone, Word.Home, w => { w.Write(time); w.Write(best); w.Write(better); Put<long>(w, hands); });
        }

        void CameHome(List<long> hands, int time, bool best, int better)
        {
            foreach (long who in hands)
            {
                if (Runner(who) is not { } o || o.Run.Running) continue;
                ref var run = ref o.Body.Doings.News.Run;
                (run.Last, run.LastTick, run.Passed, run.Time, run.Place, run.Better, run.Hands, run.CanHand) = (RunEvent.Finished, _lastTick, 0, time, (short)(best ? 1 : 0), better, (byte)hands.Count, false);
                o.Body.Doings.Version++;
            }
        }

        // ---------------------------------------------------------------- running

        void Move(Racer r, Vector3 from, Vector3 to, int tick, Twist rules)
        {
            var now = RunEvent.None;
            if (r.On != null) now = Races.Step(ref r.Run, r.On.Course, in from, in to, tick);
            if (now == RunEvent.None && r.Run.Passed <= 1)
                foreach (var b in r.Near)
                {
                    if (b == r.On || !b.Course.GateAt(0).Crossed(in from, in to, out _) || Vector3.DistanceSquared(from, to) > Races.MostStep * Races.MostStep) continue;
                    r.On = b;
                    Races.Enter(ref r.Run, b.Course, tick);
                    now = Races.Step(ref r.Run, b.Course, in from, in to, tick);
                    break;
                }
            r.Tape.Step(to, tick);
            if (r.Against?.Ghost != null && r.Run.Running && (tick - r.Run.StartTick) % GhostEvery == 0) Ahead(r, tick);
            if (now == RunEvent.None) return;

            ref var news = ref r.Body.Doings.News;
            ref var run = ref news.Run;
            (run.Last, run.LastTick, run.Passed, run.StartTick, run.StartPart, run.Split, run.Behind, run.Hands) = (now, tick, r.Run.Passed, r.Run.StartTick, r.Run.StartPart, r.Run.Split, 0, (byte)r.Run.Hands);
            switch (now)
            {
                case RunEvent.Started:
                    r.Tape.Start(to, tick);
                    r.Splits.Clear();
                    r.Hands = null;
                    r.Against = Against(r.On, r.Who, out run.Rival);
                    // whom to race knows only the server that keeps the times
                    if (r.On.Home != _which) To(r.On.Home, Word.WantGhost, w => { w.Write(r.On.Course.Id); w.Write(r.Who); });
                    r.GhostFrom = -1;
                    news.Ghost = default;
                    if (r.Against?.Ghost != null) Ahead(r, tick);
                    Show(ref news, r.On.Course);
                    break;
                case RunEvent.Gate or RunEvent.Finished:
                    if (r.Against?.Splits is { } theirs && r.Splits.Count < theirs.Length) run.Behind = r.Run.Split - theirs[r.Splits.Count];
                    r.Splits.Add(r.Run.Split);
                    if (now == RunEvent.Finished && r.Hands is { Count: > 1 }) FinishRelay(r, ref news, rules);
                    else if (now == RunEvent.Finished) Finish(r, ref news, to, rules);
                    break;
                case RunEvent.Lost:
                    r.Tape.Stop();
                    news.Ghost = default;
                    r.On = null;
                    r.Hands = null;
                    r.Run = default;
                    break;
            }
            r.Body.Doings.Version++;
        }

        void FinishRelay(Racer r, ref Doings news, Twist rules)
        {
            var (board, hands, time) = (r.On, r.Hands, r.Run.Split);
            news.Ghost = default;
            (r.On, r.Run, r.Hands, r.Against) = (null, default, null, null);
            r.Tape.Stop();
            if (board.Home == _which) Home(board, r.Who, time, hands, rules);
            else ToHome(board, r.Who, time, rules, null, hands);
        }

        void Finish(Racer r, ref Doings news, Vector3 at, Twist rules)
        {
            var board = r.On;
            var course = board.Course;
            var best = new Best { Ghost = r.Tape.Finish(at), Splits = r.Splits.ToArray() };
            int time = r.Run.Split, before = board.TimeOf(r.Who), place = 0;
            // kept by another server: the place comes a moment later
            if (board.Home == _which) place = Enter(board, r.Who, time, rules, best);
            else ToHome(board, r.Who, time, rules, best, new List<long>());
            (news.Run.Time, news.Run.Place, news.Run.Better) = (time, (short)place, place > 0 && before > 0 ? before - time : 0);
            news.Ghost = default;
            r.On = null;
            r.Against = null;
            r.Hands = null;
            r.Run = default;
            Finished?.Invoke(r.Body, course, time, place);
            Look(r, at, rules, 0);
        }

        void ToHome(CourseBoard board, long who, int time, Twist rules, Best best, List<long> hands) =>
            To(board.Home, Word.Finish, w => { w.Write(board.Course.Id); w.Write(who); w.Write(time); w.Write((ulong)rules); Put(w, best); Put<long>(w, hands); });

        int Enter(CourseBoard board, long who, int time, Twist rules, Best best)
        {
            int place = board.Enter(who, time, rules);
            if (place == 0) return 0;
            _best[(board.Course.Id, who)] = best;
            Version++;
            ToAll(Word.Time, w => { w.Write(board.Course.Id); Put(w, board.Times[place - 1]); });
            return place;
        }

        /// <summary>Whom to race: the one just ahead, or one's own best.</summary>
        Best Against(CourseBoard board, long who, out bool rival)
        {
            long ahead = board.Rival(who);
            rival = ahead != 0 && _best.ContainsKey((board.Course.Id, ahead));
            return _best.GetValueOrDefault((board.Course.Id, ahead)) ?? _best.GetValueOrDefault((board.Course.Id, who));
        }

        static void Ahead(Racer r, int tick)
        {
            int from = Math.Max(0, (tick - r.Run.StartTick) / Ghost.Every - 2);
            if (r.GhostFrom >= 0 && from < r.GhostFrom + GhostEvery / Ghost.Every || !r.Against.Ghost.Cut(from, ref r.Body.Doings.News.Ghost)) return;
            r.GhostFrom = from;
            r.Body.Doings.Version++;
        }

        static void Show(ref Doings news, Course c)
        {
            (news.Laying, news.Course, news.GateCount, news.Laps) = (false, c.Id, (byte)c.Gates.Length, (byte)c.Laps);
            for (int i = 0; i < c.Gates.Length; i++) news.Gates[i] = c.Gates[i];
        }

        // ---------------------------------------------------------------- what is close by

        void Look(Racer r, Vector3 at, Twist rules, int tick)
        {
            r.Near.Clear();
            foreach (var all in new ReadOnlySpan<List<CourseBoard>>([_boards, _others]))
                foreach (var b in all)
                    if ((b.Open || b.Course.Maker == r.Who) && Vector3.DistanceSquared(b.Course.Gates[0].Foot, at) < SignsWithin * SignsWithin) r.Near.Add(b);
            if (r.Near.Count > 1) r.Near.Sort((a, b) => Vector3.DistanceSquared(a.Course.Gates[0].Foot, at).CompareTo(Vector3.DistanceSquared(b.Course.Gates[0].Foot, at)));
            ref var news = ref r.Body.Doings.News;
            bool changed = false;
            for (int i = 0; i < CourseSigns.Size; i++)
            {
                var s = new CourseSign();
                if (i < r.Near.Count)
                {
                    var b = r.Near[i]; var c = b.Course;
                    s = new CourseSign
                    {
                        Id = c.Id, Start = c.Gates[0], Best = b.Times.Count > 0 ? b.Times[0].Thousandths : 0, Mine = b.TimeOf(r.Who), Relay = b.Relay.Thousandths, Place = (short)b.PlaceOf(r.Who), Of = (short)b.Times.Count,
                        Gates = (short)c.Gates.Length, Laps = (short)c.Laps, ByMe = c.Maker == r.Who, Counts = c.CountsUnder(rules), Name = ShortText.Of(c.Name),
                    };
                }
                ref var had = ref news.Near[i];
                if (had.Id == s.Id && had.Best == s.Best && had.Mine == s.Mine && had.Relay == s.Relay && had.Place == s.Place && had.Of == s.Of && had.Counts == s.Counts) continue;
                (had, changed) = (s, true);
            }
            // with nothing else to show: the gates of the closest start, once one is near it, so that the way can be seen before running it
            if (!news.Laying && r.On == null)
            {
                var c = r.Near.Count > 0 && Vector3.Distance(r.Near[0].Course.Gates[0].Foot, at) < StartWithin ? r.Near[0].Course : null;
                if (c != null ? news.Course != c.Id : news.Course != 0 && tick - news.Run.LastTick > ShownTicks)
                {
                    if (c != null) Show(ref news, c); else (news.Course, news.GateCount) = (0, 0);
                    changed = true;
                }
            }
            if (changed) r.Body.Doings.Version++;
        }

        // ---------------------------------------------------------------- laying out

        void Ask(Racer r, byte what, uint value, int tick, Twist rules)
        {
            ref var news = ref r.Body.Doings.News;
            byte sequence = LootEdit.Sequence(value);
            if (sequence == news.Ack) return;       // said again
            news.Ack = sequence;
            news.Fault = what switch
            {
                RaceEdit.Gate => Put(r), RaceEdit.Back => Take(r), RaceEdit.Finish => Close(r, LootEdit.A(value), rules), RaceEdit.Stop => Stop(r), RaceEdit.Remove => Remove(r.Who, Meant(r.Who, LootEdit.A(value))), _ => DoingFault.None,
            };
            if (r.On == null && (news.Laying || r.Draft.Count > 0))
            {
                (news.Laying, news.Course, news.GateCount, news.Laps) = (r.Draft.Count > 0, 0, (byte)r.Draft.Count, 0);
                for (int i = 0; i < r.Draft.Count; i++) news.Gates[i] = r.Draft[i];
            }
            r.Body.Doings.Version++;
            Look(r, r.Body.Feet, rules, tick);
        }

        /// <summary>Where they are, across the way they move or look.</summary>
        static DoingFault Put(Racer r)
        {
            if (r.On != null) r.Body.Doings.News.Run = default;
            if (r.Draft.Count >= Course.MostGates) return DoingFault.TooManyGates;
            ref var motor = ref r.Body.Seat.State.Motor;
            float yaw = new Vector2(motor.Velocity.X, motor.Velocity.Z).LengthSquared() > 9f ? MathF.Atan2(motor.Velocity.X, motor.Velocity.Z) * Maths.ToDegrees : motor.ViewYaw;
            var gate = new Gate { Foot = r.Body.Feet, Yaw = yaw, HalfWidth = 2.5f, Height = 4.5f };
            if (r.Draft.Count > 0)
            {
                float gap = Vector3.Distance(r.Draft[^1].Foot, gate.Foot);
                if (gap < Course.LeastGap) return DoingFault.TooClose;
                if (gap > Course.MostGap) return DoingFault.TooFar;
            }
            r.On = null; r.Run = default; r.Tape.Stop();
            r.Draft.Add(gate);
            return DoingFault.None;
        }

        static DoingFault Take(Racer r) { if (r.Draft.Count > 0) r.Draft.RemoveAt(r.Draft.Count - 1); return DoingFault.None; }

        static DoingFault Stop(Racer r)
        {
            (r.On, r.Run, r.Against, r.Hands) = (null, default, null, null);
            r.Tape.Stop();
            r.Draft.Clear();
            ref var news = ref r.Body.Doings.News;
            (news.Run, news.Ghost, news.Course, news.GateCount, news.Laying) = (default, default, 0, 0, false);
            return DoingFault.None;
        }

        DoingFault Close(Racer r, int laps, Twist rules)
        {
            if (r.Draft.Count == 0) return DoingFault.TooFewGates;
            int mine = 0;
            foreach (var b in _boards) if (b.Course.Maker == r.Who) mine++;
            foreach (var b in _others) if (b.Course.Maker == r.Who) mine++;
            if (mine >= MostByOne || _boards.Count >= MostCourses) return DoingFault.TooMany;
            string place = NameOf(r.Draft[0].Foot) ?? "Race";
            int same = 1;
            foreach (var b in _boards) if (b.Course.Name.StartsWith(place, StringComparison.Ordinal)) same++;
            foreach (var b in _others) if (b.Course.Name.StartsWith(place, StringComparison.Ordinal)) same++;
            string number = same > 1 ? " " + same : "";
            if (place.Length + number.Length > Course.LongestName) place = place[..(Course.LongestName - number.Length)];
            var c = new Course { Maker = r.Who, Name = place + number, Laps = laps, Gates = r.Draft.ToArray(), Rules = rules & Course.MoveRules };
            var fault = c.Check();
            if (fault != CourseFault.None) return (DoingFault)(byte)fault;
            Add(c);
            r.Draft.Clear();
            r.Body.Doings.News.Laying = false;
            r.Body.Doings.News.Course = -1;
            return DoingFault.None;
        }

        /// <summary>A request has room for the last ten bits of a number only: which of their own courses is it?</summary>
        int Meant(long who, int part)
        {
            foreach (var all in new ReadOnlySpan<List<CourseBoard>>([_boards, _others])) foreach (var b in all) if ((b.Course.Id & 1023) == part && b.Course.Maker == who) return b.Course.Id;
            return 0;
        }

        DoingFault Remove(long who, int id)
        {
            if (Find(id) is not { } gone || gone.Course.Maker != who) return DoingFault.NotYours;
            if (gone.Home != _which) { To(gone.Home, Word.Remove, w => { w.Write(id); w.Write(who); }); return DoingFault.None; }
            _boards.Remove(gone);
            foreach (var t in gone.Times) _best.Remove((id, t.Who));
            Forget(id);
            ToAll(Word.Gone, w => w.Write(id));
            Version++;
            return DoingFault.None;
        }

        /// <summary>A course is no more: whoever runs it runs nothing.</summary>
        void Forget(int id) { foreach (var o in _racers) { o.Near.RemoveAll(b => b.Course.Id == id); if (o.On?.Course.Id == id) { Stop(o); o.Body.Doings.Version++; } } }
    }
}
