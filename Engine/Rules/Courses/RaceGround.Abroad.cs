using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Combat;
using Sapien.Player;

namespace Sapien.Courses
{
    // A world on several servers: a race goes on over a border, clock, ghost and all.
    //
    // A course belongs to the server where it was laid out, which keeps its times. The others are told of it, and those whose land its start is on or
    // near show it like one of their own. Whoever runs carries the course along, so any server can time them; a finish is told to the server that keeps the times.
    public sealed partial class RaceGround
    {
        /// <summary>What a letter from here begins with, at the least: below are the crowd's.</summary>
        public const byte FirstWord = 128;
        enum Word : byte { Board = FirstWord, Time, Relay, Gone, Sum, TellAll, All, Finish, Placed, Home, Remove, WantGhost, GhostIs, HandOn, Taken }
        const int Everyone = 255, NextDoor = 254, SumEvery = 120;

        int _which, _row = 1, _said;
        /// <summary>Another one whenever this server starts anew.</summary>
        readonly long _life = BitConverter.ToInt64(Guid.NewGuid().ToByteArray());
        Action<int, byte[]> _send;
        /// <summary>Courses other servers keep whose start can be seen from here.</summary>
        readonly List<CourseBoard> _others = new();
        (long life, int said)[] _known = Array.Empty<(long, int)>();
        /// <summary>Metres from a place to this server's land; 0 on it.</summary>
        Func<Vector3, float> _off = _ => 0f;
        int _lastTick;

        /// <summary>One of several servers side by side. Before anybody comes in.</summary>
        public void Beside(int which, int of, Action<int, byte[]> send, Func<Vector3, float> off)
        {
            (_which, _row, _send, _off, _known) = (which, of, send, off, new (long, int)[of]);
            _lastId = FirstId;
            foreach (var b in _boards) { b.Course.Id = ++_lastId; b.Home = which; }
        }
        int FirstId => _which * (int.MaxValue / _row);
        bool MyNumber(int id) => id > FirstId && id - FirstId < int.MaxValue / _row;

        /// <summary>The nearest one to somebody of those who stand on a neighbour's land and are only seen here.</summary>
        public Func<Body, Body> Abroad;

        /// <summary>
        /// To somebody on the other side of a border. Whether they can take it is known there. Until it is known that they did, the one who hands it on runs on, so that no run is lost with a word;
        /// should the line break just then, both run it.
        /// </summary>
        void HandOver(Racer r, Body to, int tick) => To(NextDoor, Word.HandOn, w =>
        {
            w.Write(to.Id); w.Write(r.Who); w.Write((byte)r.Body.Side);
            Put(w, in r.Run); Put(w, r.On.Course); w.Write(r.On.Home);
            Put<long>(w, r.Hands ?? new List<long> { r.Who });
        });

        public IReadOnlyList<CourseBoard> Others => _others;
        CourseBoard Find(int id) { foreach (var b in _boards) if (b.Course.Id == id) return b; foreach (var b in _others) if (b.Course.Id == id) return b; return null; }
        CourseBoard Own(int id) { foreach (var b in _boards) if (b.Course.Id == id) return b; return null; }
        Racer Runner(long who) { foreach (var r in _racers) if (r.Who == who) return r; return null; }

        void To(int server, Word word, Action<BinaryWriter> what)
        {
            if (_send == null || server == _which) return;
            using var to = new MemoryStream();
            using var w = new BinaryWriter(to);
            w.Write((byte)word);
            what(w);
            w.Flush();
            _send(server, to.ToArray());
        }
        /// <summary>News of the courses kept here, numbered, so that whoever missed one finds out.</summary>
        void ToAll(Word word, Action<BinaryWriter> what) { if (_send != null) To(Everyone, word, w => { w.Write(++_said); what(w); }); }

        static void Put<T>(BinaryWriter w, in T v) where T : unmanaged => w.Write(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in v, 1)));
        static T Get<T>(BinaryReader r) where T : unmanaged { T v = default; r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref v, 1))); return v; }
        static void Put<T>(BinaryWriter w, IReadOnlyCollection<T> all) where T : unmanaged { w.Write(all.Count); foreach (var v in all) Put(w, in v); }
        static List<T> GetAll<T>(BinaryReader r, int most = 1 << 20) where T : unmanaged
        {
            int n = r.ReadInt32();
            if (n < 0 || n > most) throw new FormatException();
            var all = new List<T>(n);
            for (int i = 0; i < n; i++) all.Add(Get<T>(r));
            return all;
        }

        static void Put(BinaryWriter w, Course c) { w.Write(c.Id); w.Write(c.Maker); w.Write(c.Name); w.Write(c.Laps); w.Write((ulong)c.Rules); Put<Gate>(w, c.Gates); }
        static Course GetCourse(BinaryReader r) => new()
        {
            Id = r.ReadInt32(), Maker = r.ReadInt64(), Name = r.ReadString(), Laps = r.ReadInt32(), Rules = (Twists.Twist)r.ReadUInt64(), Gates = GetAll<Gate>(r, Course.MostGates).ToArray(),
        };
        static void Put(BinaryWriter w, CourseBoard b) { Put(w, b.Course); w.Write(b.Open); Put(w, b.Relay); Put<CourseTime>(w, b.Times); }
        void GetBoard(BinaryReader r, int home)
        {
            var b = new CourseBoard(GetCourse(r)) { Home = home };
            bool open = r.ReadBoolean();
            b.RestoreRelay(Get<CourseTime>(r));
            var times = GetAll<CourseTime>(r);
            if (b.Course.Check() != CourseFault.None || _off(b.Course.Gates[0].Foot) > SignsWithin) return;
            if (open) b.Restore(default);
            foreach (var t in times) b.Restore(t);
            _others.Add(b);
        }
        static void Put(BinaryWriter w, Best b)
        {
            Put<int>(w, b?.Splits ?? Array.Empty<int>());
            var ghost = b?.Ghost?.Save() ?? Array.Empty<byte>();
            w.Write(ghost.Length); w.Write(ghost);
        }
        static Best GetBest(BinaryReader r) => new() { Splits = GetAll<int>(r).ToArray(), Ghost = Ghost.Load(GetAll<byte>(r).ToArray()) };

        void StepAbroad(int tick)
        {
            _lastTick = tick;
            if (_send != null && tick % SumEvery == 0) To(Everyone, Word.Sum, w => { w.Write(_life); w.Write(_said); });
        }

        /// <summary>From another server, by its place in the row.</summary>
        public void Learn(int from, byte[] what)
        {
            if (from < 0 || from >= _known.Length || from == _which) return;
            using var r = new BinaryReader(new MemoryStream(what));
            try { Learn(from, (Word)r.ReadByte(), r); }
            catch (Exception e) when (e is EndOfStreamException or FormatException) { }
        }

        void Learn(int from, Word word, BinaryReader r)
        {
            ref var known = ref _known[from];
            if (word is Word.Board or Word.Time or Word.Relay or Word.Gone)
            {
                // one was lost before it: the next sum shows it, and all is told again
                if (r.ReadInt32() != known.said + 1) return;
                known.said++;
            }
            switch (word)
            {
                case Word.Board: GetBoard(r, from); break;
                case Word.Time: { var b = Theirs(r.ReadInt32()); var t = Get<CourseTime>(r); b?.Set(t); break; }
                case Word.Relay: { var b = Theirs(r.ReadInt32()); var t = Get<CourseTime>(r); b?.RestoreRelay(t); break; }
                case Word.Gone: { int id = r.ReadInt32(); _others.RemoveAll(b => b.Course.Id == id); Forget(id); break; }
                case Word.Sum: if ((r.ReadInt64(), r.ReadInt32()) != known) To(from, Word.TellAll, _ => { }); break;
                case Word.TellAll: To(from, Word.All, w => { w.Write(_life); w.Write(_said); w.Write(_boards.Count); foreach (var b in _boards) Put(w, b); }); break;
                case Word.All:
                {
                    known = (r.ReadInt64(), r.ReadInt32());
                    _others.RemoveAll(b => b.Home == from);
                    for (int n = r.ReadInt32(); n > 0; n--) GetBoard(r, from);
                    break;
                }
                case Word.Finish:
                {
                    var b = Own(r.ReadInt32());
                    var (who, time, rules, best, hands) = (r.ReadInt64(), r.ReadInt32(), (Twists.Twist)r.ReadUInt64(), GetBest(r), GetAll<long>(r));
                    if (b == null) break;
                    if (hands.Count > 1) { Home(b, who, time, hands, rules); break; }
                    int before = b.TimeOf(who), place = Enter(b, who, time, rules, best);
                    if (place > 0) To(from, Word.Placed, w => { w.Write(who); w.Write(time); w.Write((short)place); w.Write(before > 0 ? before - time : 0); });
                    break;
                }
                case Word.Placed:
                {
                    long who = r.ReadInt64();
                    int time = r.ReadInt32();
                    if (Runner(who) is not { } p || p.Body.Doings.News.Run is not { Last: RunEvent.Finished } last || last.Time != time) break;
                    ref var run = ref p.Body.Doings.News.Run;
                    (run.Place, run.Better) = (r.ReadInt16(), r.ReadInt32());
                    p.Body.Doings.Version++;
                    break;
                }
                case Word.Home: { var (time, best, better) = (r.ReadInt32(), r.ReadBoolean(), r.ReadInt32()); CameHome(GetAll<long>(r), time, best, better); break; }
                case Word.HandOn:
                {
                    int id = r.ReadInt32();
                    long by = r.ReadInt64();
                    var side = (Side)r.ReadByte();
                    var run = Get<CourseRun>(r);
                    var course = GetCourse(r);
                    int home = r.ReadInt32();
                    var hands = GetAll<long>(r, MostHands);
                    if (_racers.Find(o => o.Body.Id == id) is not { } next || !run.Running || hands.Count == 0 || !MayTake(next, side, hands)) break;
                    Carry(next, Find(course.Id) ?? new CourseBoard(course) { Home = home }, in run, hands, _lastTick);
                    // the one who had it may have come over a border meanwhile
                    To(Everyone, Word.Taken, w => { w.Write(by); w.Write(course.Id); w.Write(run.StartTick); w.Write((byte)hands.Count); });
                    Taken(by, course.Id, run.StartTick, hands.Count);
                    break;
                }
                case Word.Taken: Taken(r.ReadInt64(), r.ReadInt32(), r.ReadInt32(), r.ReadByte()); break;
                case Word.Remove: { int id = r.ReadInt32(); Remove(r.ReadInt64(), id); break; }
                case Word.WantGhost:
                {
                    var (id, who) = (r.ReadInt32(), r.ReadInt64());
                    if (Own(id) is not { } b) break;
                    var best = Against(b, who, out bool rival);
                    if (best != null) To(from, Word.GhostIs, w => { w.Write(id); w.Write(who); w.Write(rival); Put(w, best); });
                    break;
                }
                case Word.GhostIs:
                {
                    var (id, who, rival, best) = (r.ReadInt32(), r.ReadInt64(), r.ReadBoolean(), GetBest(r));
                    if (Runner(who) is not { } p || p.On?.Course.Id != id || !p.Run.Running || p.Hands != null) break;
                    (p.Against, p.GhostFrom, p.Body.Doings.News.Run.Rival) = (best, -1, rival);
                    p.Body.Doings.Version++;
                    if (best.Ghost != null) Ahead(p, _lastTick);
                    break;
                }
            }
        }
        /// <summary>Runs that were taken a moment ago: the one who had it may be on the way over a border, and is told when they arrive.</summary>
        readonly List<(long by, int course, int started, int hands, int tick)> _taken = new();
        void Taken(long by, int course, int started, int hands)
        {
            _taken.RemoveAll(t => _lastTick - t.tick > SumEvery);
            _taken.Add((by, course, started, hands, _lastTick));
            Drop(by, course, started, hands);
        }
        void Drop(long by, int course, int started, int hands)
        {
            if (Runner(by) is { } r && r.Run.Running && r.On?.Course.Id == course && r.Run.StartTick == started) Handed(r, _lastTick, hands);
        }
        CourseBoard Theirs(int id) { foreach (var b in _others) if (b.Course.Id == id) return b; return null; }

        // ---------------------------------------------------------------- over the border

        /// <summary>A race, a course half laid out and what they see of both, for the server they go to.</summary>
        public void Pack(Body body, BinaryWriter w)
        {
            var r = _racers.Find(o => o.Body == body);
            ref var news = ref body.Doings.News;
            Put(w, in r.Was);
            w.Write(news.Ack);
            Put(w, in news.Run);
            w.Write(news.Course);
            w.Write(news.Laps);
            Put<Gate>(w, new ArraySegment<Gate>(((ReadOnlySpan<Gate>)news.Gates)[..news.GateCount].ToArray()));
            Put<Gate>(w, r.Draft);
            w.Write(r.On != null);
            if (r.On == null) return;
            Put(w, in r.Run);
            Put(w, r.On.Course);
            w.Write(r.On.Home);
            Put<int>(w, r.Splits);
            Put<long>(w, r.Hands ?? new List<long>());
            r.Tape.Write(w);
            w.Write(r.Against != null);
            if (r.Against != null) Put(w, r.Against);
        }

        /// <summary>After <see cref="Join"/>.</summary>
        public void Unpack(Body body, BinaryReader b)
        {
            var r = _racers.Find(o => o.Body == body);
            ref var news = ref body.Doings.News;
            r.Was = Get<Vector3>(b);
            news.Ack = b.ReadByte();
            news.Run = Get<RunNews>(b);
            (news.Course, news.Laps) = (b.ReadInt32(), b.ReadByte());
            var gates = GetAll<Gate>(b, Course.MostGates);
            news.GateCount = (byte)gates.Count;
            for (int i = 0; i < gates.Count; i++) news.Gates[i] = gates[i];
            r.Draft.AddRange(GetAll<Gate>(b, Course.MostGates));
            body.Doings.Version++;
            if (b.ReadBoolean())
            {
                r.Run = Get<CourseRun>(b);
                var course = GetCourse(b);
                int home = b.ReadInt32();
                r.On = Find(course.Id) ?? new CourseBoard(course) { Home = home };
                r.Splits.AddRange(GetAll<int>(b));
                var hands = GetAll<long>(b);
                r.Hands = hands.Count > 0 ? hands : null;
                r.Tape.Read(b);
                if (b.ReadBoolean()) r.Against = GetBest(b);
                if (r.Against?.Ghost != null && r.Run.Running) Ahead(r, _lastTick);
            }
            news.Laying = r.On == null && r.Draft.Count > 0;
            foreach (var t in _taken) if (t.by == r.Who) Drop(t.by, t.course, t.started, t.hands);
        }
    }
}
