using System;
using System.Numerics;

namespace Sapien.City
{
    public enum Mood : byte { Calm, Flees, Cowers, Watches }

    /// <summary>A fight, a blast, a scream: whoever is near runs or cowers, and the watch comes. The server sends these few numbers; everybody works out the rest alike.</summary>
    public struct Alarm { public int Tick; public Vector3 At; public float Reach; }

    /// <summary>Somebody at one moment. <see cref="Pace"/> is metres a second, 0 when standing; the clip follows from it and <see cref="Doing"/>.</summary>
    public struct Folk
    {
        public Vector3 At;
        /// <summary>Degrees clockwise from north.</summary>
        public float Yaw, Pace;
        /// <summary>Behind a door: neither seen nor met.</summary>
        public bool Hidden;
        /// <summary>What the spot they are at is for; Stroll on the way.</summary>
        public SpotKind Doing;
        /// <summary>The spot they are at, counted in the city's data; -1 on the way.</summary>
        public int Spot;
        /// <summary>At work there, rather than visiting.</summary>
        public bool Working;
        public Mood Mood;
    }

    /// <summary>
    /// Where everybody in the city is at a tick. It follows from the clock and the city's file alone, so the server and every player see the
    /// same people without a word sent. Ask for any person at any time and in any order; different people may be asked for on different
    /// threads. Asking for the same person again is cheap: their way is kept until they arrive.
    /// </summary>
    public sealed class CityLife
    {
        public readonly CityData Data;

        /// <summary>From one stop to the next, and the stay there.</summary>
        internal sealed class Leg
        {
            /// <summary>They set out at Leaves, are there at Arrives, and move on at Ends.</summary>
            public int Leaves, Arrives, Ends, Spot;
            public Vector3[] Corner;
            /// <summary>Metres walked until each corner.</summary>
            public float[] Far;
        }

        /// <summary>Out of their day because of an alarm: away or towards it, a while there, and back to where they would be by then.</summary>
        internal sealed class Upset
        {
            public int From, Stands, Returns, Ends;
            public Leg Out, Home;
            public Mood Mood;
            /// <summary>Where they looked when it began, and what they watch.</summary>
            public Folk Before; public Vector3 Danger;
        }

        readonly Leg[] _legs;
        readonly System.Collections.Generic.List<Upset>[] _upset;

        public CityLife(CityData data) { Data = data; _legs = new Leg[data.People.Length]; _upset = new System.Collections.Generic.List<Upset>[_legs.Length]; }

        public int Count => _legs.Length;

        /// <summary>1.05 to 1.8 metres a second: the old are slow, children quick. Slower than this and they would come too late (DayPlan.Farthest).</summary>
        public float Pace(int person)
        {
            ref var p = ref Data.People[person];
            float pace = 1.1f + DayPlan.Dice(p.Seed, -1, 50) * 0.5f;
            return p.Role == Role.Elder ? 1.05f + (pace - 1.1f) * 0.2f : p.Role == Role.Child ? pace * 1.15f : pace;
        }

        public Folk Where(int person, int tick)
        {
            if (_upset[person] is { } all)
                for (int i = all.Count - 1; i >= 0; i--) // the latest counts
                    if (tick >= all[i].From) { if (tick < all[i].Ends) return During(all[i], tick); break; }
            return Usual(person, tick);
        }

        static Folk During(Upset u, int tick)
        {
            if (tick < u.Out.Leaves) return u.Before; // a moment of fright
            Folk f;
            if (tick < u.Stands) f = Walk(u.Out, tick);
            else if (tick < u.Returns || u.Home == null) { f = u.Before; f.At = u.Out.Corner[^1]; f.Yaw = Facing(u.Danger - f.At); f.Pace = 0; }
            else return Walk(u.Home, tick);
            f.Hidden = false; f.Mood = u.Mood == Mood.Flees && tick >= u.Stands ? Mood.Cowers : u.Mood;
            return f;
        }

        /// <summary>
        /// Tell every copy about the same alarms in the same order. Alarms may come late: nobody's past changes who was not there. Returns how
        /// many people it reached. Working out a hundred ways takes some milliseconds; where a frame has none to spare, let another copy do it:
        /// <see cref="Near"/> here, <see cref="Plan"/> there on another thread, <see cref="Take"/> here.
        /// </summary>
        public int Disturb(in Alarm a) => Take(Plan(a, Near(a)));

        /// <summary>Whom an alarm reaches.</summary>
        public System.Collections.Generic.List<int> Near(in Alarm a)
        {
            var near = new System.Collections.Generic.List<int>();
            for (int i = 0; i < Count; i++)
            {
                var f = Where(i, a.Tick);
                if (!f.Hidden && Vector3.Distance(f.At, a.At) <= a.Reach * (Data.People[i].Role == Role.Guard ? 2.5f : 1f)) near.Add(i);
            }
            return near;
        }

        /// <summary>What they do about it. Changes nothing here.</summary>
        public Upsets Plan(in Alarm a, System.Collections.Generic.List<int> near)
        {
            var plans = new Upsets();
            foreach (int i in near)
                if (Frighten(i, a, Where(i, a.Tick), Data.People[i].Role == Role.Guard) is { } u) plans.All.Add((i, u));
            return plans;
        }

        public int Take(Upsets plans)
        {
            foreach (var (i, u) in plans.All) (_upset[i] ??= new System.Collections.Generic.List<Upset>()).Add(u);
            return plans.All.Count;
        }

        /// <summary>What an alarm makes people do; the same object may be taken by several copies.</summary>
        public sealed class Upsets { internal readonly System.Collections.Generic.List<(int person, Upset plan)> All = new(); }

        /// <summary>Drops alarms that were over before a tick; nobody may ask about earlier ones any more.</summary>
        public void Forget(int before)
        {
            for (int i = 0; i < _upset.Length; i++)
                if (_upset[i] is { } l) { l.RemoveAll(u => u.Ends < before); if (l.Count == 0) _upset[i] = null; }
        }

        Upset Frighten(int person, in Alarm a, in Folk f, bool watch)
        {
            uint seed = Data.People[person].Seed;
            int began = a.Tick;
            float Roll(int what) => DayPlan.Dice(seed, began, what);
            int near = Data.Ways.Near(f.At);
            if (near < 0) return null;
            var u = new Upset { From = a.Tick, Before = f, Danger = a.At };
            u.Before.Pace = 0;
            int start = a.Tick + (int)((0.15f + 0.7f * Roll(70)) * CityClock.TicksPerSecond);
            int[] way; float pace;
            if (watch)
            {
                // up to a few steps from it, side by side
                u.Mood = Mood.Watches; pace = 4.2f;
                int to = Data.Ways.Near(a.At);
                way = to < 0 ? null : Data.Ways.Find(near, to, a.Reach * 5f);
                if (way == null) return null;
                if (way.Length > 1) way = way[..^1];
            }
            else if (Roll(71) < 0.15f) { u.Mood = Mood.Cowers; way = new[] { near }; pace = 0; }
            else { u.Mood = Mood.Flees; pace = 3.6f + 1.6f * Roll(72); way = Data.Ways.Away(near, a.At, 40 + 50 * Roll(73)); }

            u.Out = new Leg { Leaves = start, Spot = -1 };
            if (u.Mood == Mood.Cowers) { u.Out.Corner = new[] { f.At, f.At }; u.Out.Far = new float[2]; u.Out.Arrives = start + 1; }
            else Along(person, way, f.At, null, u.Out, pace);
            u.Stands = u.Out.Arrives;
            u.Returns = Math.Max(u.Stands, a.Tick + (int)((watch ? 60 : 30 + 40 * Roll(74)) * CityClock.TicksPerSecond));

            // back to wherever they would be by then
            var at = u.Out.Corner[^1];
            int here = u.Mood == Mood.Cowers ? near : way[^1], when = u.Returns;
            for (int tries = 0; tries < 6; tries++)
            {
                Usual(person, when);
                var day = _legs[person];
                var home = Toward(person, here, day.Spot, u.Returns, int.MaxValue, Pace(person) * 1.15f, out int meets);
                if (home == null) break;
                var leg = new Leg { Leaves = u.Returns, Spot = day.Spot };
                Along(person, home, at, day.Spot, leg, Pace(person) * 1.15f, meets);
                if (leg.Arrives >= day.Ends) { when = leg.Arrives; continue; } // they have moved on by then: follow them there
                if (leg.Arrives < day.Arrives)
                {
                    // no need to hurry: the others are still on their way
                    leg.Arrives = day.Arrives; leg.Corner[^1] = Doorstep(person, day.Spot, leg.Arrives); Measure(leg);
                }
                u.Home = leg; u.Ends = leg.Arrives;
                return u;
            }
            u.Returns = u.Ends = u.Stands + CityClock.TicksPerHour; // no way back: they stay a while, then their day takes them again
            return u;
        }

        Folk Usual(int person, int tick)
        {
            var leg = _legs[person];
            if (leg == null || tick < leg.Leaves || tick >= leg.Ends) _legs[person] = leg = Find(person, tick);
            return tick < leg.Arrives ? Walk(leg, tick) : Stay(person, leg.Spot, tick);
        }

        static Folk Walk(Leg leg, int tick)
        {
            float time = (leg.Arrives - leg.Leaves) / (float)CityClock.TicksPerSecond, far = leg.Far[^1] * (tick - leg.Leaves) / (leg.Arrives - leg.Leaves);
            int i = Array.BinarySearch(leg.Far, far);
            i = Math.Clamp(i < 0 ? ~i : i, 1, leg.Far.Length - 1);
            Vector3 a = leg.Corner[i - 1], b = leg.Corner[i];
            float length = leg.Far[i] - leg.Far[i - 1];
            return new Folk { At = Vector3.Lerp(a, b, length > 0 ? (far - leg.Far[i - 1]) / length : 1), Yaw = Facing(b - a), Pace = leg.Far[^1] / time, Doing = SpotKind.Stroll, Spot = -1 };
        }

        static float Facing(Vector3 way) => MathF.Atan2(way.X, way.Z) * (180f / MathF.PI);

        /// <summary>What somebody does at a spot at a tick. It never depends on when they came, so one can be asked about without the other.</summary>
        Folk Stay(int person, int spot, int tick)
        {
            ref var s = ref Data.Spots[spot];
            ref var p = ref Data.People[person];
            var f = new Folk { At = s.At, Yaw = s.Yaw, Doing = s.Kind, Spot = spot, Hidden = s.Hidden, Working = spot == p.Work };
            if (s.Hidden) return f;
            if (s.Round != null) return Round(person, s, tick);
            if (s.Kind is SpotKind.Bed or SpotKind.Hearth) return f;
            float sin = MathF.Sin(s.Yaw * (MathF.PI / 180f)), cos = MathF.Cos(s.Yaw * (MathF.PI / 180f));
            if (f.Working && s.Kind != SpotKind.Stroll)
            {
                // side by side behind the stall, before the gate
                if (s.People > 1) f.At += new Vector3(cos, 0, -sin) * ((DayPlan.Dice(p.Seed, -1, 51) - 0.5f) * MathF.Min(s.Room, s.People * 0.8f));
                return f;
            }
            if (s.Kind is SpotKind.Stroll or SpotKind.Play)
            {
                // from place to place on the open ground: a while of looking or talking, then a walk
                bool play = s.Kind == SpotKind.Play;
                float pace = Pace(person) * (play ? 2.2f : 0.75f), room = Math.Clamp(s.Room - 0.5f, 0.5f, 12f);
                int turn = (play ? 14 : 45) * CityClock.TicksPerSecond;
                long since = (long)tick + turn * 1000L + (int)(DayPlan.Dice(p.Seed, -1, 52) * turn);
                int k = (int)(since / turn), into = (int)(since % turn);
                Vector3 from = Place(s.At, room, p.Seed, k), to = Place(s.At, room, p.Seed, k + 1);
                int walk = (int)(Vector3.Distance(from, to) / pace * CityClock.TicksPerSecond) + 1;
                if (into < turn - walk) { f.At = from; f.Yaw = DayPlan.Dice(p.Seed, k, 53) * 360f; }
                else { f.At = Vector3.Lerp(from, to, (into - turn + walk) / (float)walk); f.Yaw = Facing(to - from); f.Pace = pace; }
                return f;
            }
            // a place shared by taking turns from day to day is theirs alone
            if (s.People == 0 && p.Role != Role.Guard && (spot == p.Tavern && (p.Watch & 3) != 0 || spot == p.Market && p.Watch >> 2 != 0)) return f;
            // a place at a stall, a bench, a well that is a visitor's own: exactly there, two at the most and side by side
            if (s.People == 0) { f.At += new Vector3(cos, 0, -sin) * ((DayPlan.Dice(p.Seed, spot, 54) - 0.5f) * 0.6f); return f; }
            // a visitor stands in front, looking at whoever works there
            float side = (DayPlan.Dice(p.Seed, spot, 54) - 0.5f) * 2f, back = 1.4f + DayPlan.Dice(p.Seed, spot, 55) * 1.2f;
            f.At += new Vector3(sin * back + cos * side, 0, cos * back - sin * side);
            f.Yaw = Facing(s.At - f.At);
            return f;
        }

        static Vector3 Place(Vector3 middle, float room, uint seed, int k)
        {
            float turn = DayPlan.Dice(seed, k, 56) * MathF.Tau, far = MathF.Sqrt(DayPlan.Dice(seed, k, 57)) * room;
            return middle + new Vector3(MathF.Sin(turn) * far, 0, MathF.Cos(turn) * far);
        }

        /// <summary>The watch goes two abreast and in step; others take the same way at their own place, pace and in either direction.</summary>
        Folk Round(int person, in Spot s, int tick)
        {
            var at = Data.Ways.At; var round = s.Round;
            uint seed = Data.People[person].Seed;
            bool watch = s.Kind == SpotKind.Patrol, back = !watch && DayPlan.Dice(seed, -1, 60) < 0.5f;
            float all = 0, pace = watch ? 1.2f : Pace(person) * 0.8f;
            for (int i = 0; i < round.Length; i++) all += Vector3.Distance(at[round[i]], at[round[(i + 1) % round.Length]]);
            float far = (float)((tick * (double)pace / CityClock.TicksPerSecond + (watch ? 0 : DayPlan.Dice(seed, -1, 61) * all)) % all);
            if (far < 0) far += all;
            if (back) far = all - far;
            float lane = 0.15f + 0.5f * DayPlan.Dice(seed, -1, 59);
            for (int i = 0; ; i++)
            {
                int p = round[i % round.Length], q = round[(i + 1) % round.Length];
                Vector3 a = at[p], b = at[q];
                float length = Vector3.Distance(a, b);
                if (far > length && i < round.Length * 2) { far -= length; continue; }
                var way = back ? a - b : b - a;
                float side = watch ? (DayPlan.Dice(seed, -1, 58) < 0.5f ? 0.45f : -0.45f) : lane;
                // the way beside the middle is as wide as the street allows, and changes over evenly between two stretches
                Vector3 Beside(int before, int point, int after)
                {
                    var r = Right(at[point] - at[before]) + Right(at[after] - at[point]);
                    float l = r.Length(), room = MathF.Min(3f, MathF.Min(Data.Ways.RoomOf(before, point), Data.Ways.RoomOf(point, after)));
                    return l > 0.3f ? r / l * (watch ? side : side * MathF.Max(0, room - 0.3f)) * (back ? -1 : 1) : Vector3.Zero;
                }
                int n = round.Length;
                Vector3 c = a + Beside(round[(i + n - 1) % n], p, q), d = b + Beside(p, q, round[(i + 2) % n]);
                return new Folk { At = Vector3.Lerp(c, d, length > 0 ? far / length : 0), Yaw = Facing(way), Pace = pace, Doing = s.Kind, Spot = -1, Working = watch };
            }
        }

        static Vector3 Right(Vector3 way) { var r = new Vector3(way.Z, 0, -way.X); float l = r.Length(); return l > 1e-4f ? r / l : Vector3.UnitX; }

        /// <summary>The leg somebody is on at a tick.</summary>
        Leg Find(int person, int tick)
        {
            ref var p = ref Data.People[person];
            int day = CityClock.Day(tick - (int)(DayPlan.Begins * CityClock.TicksPerHour));
            Span<Stop> now = stackalloc Stop[DayPlan.Most], other = stackalloc Stop[DayPlan.Most];
            var work = p.Work >= 0 ? Data.Spots[p.Work] : default;
            int n = DayPlan.Of(p, work, day, now), k = n - 1;
            while (k >= 0 && CityClock.Tick(day, now[k].Hour) > tick) k--;

            // where they set out from and when, and when they go on
            Stop at; int from, leaves, ends;
            if (k >= 0)
            {
                at = now[k];
                leaves = CityClock.Tick(day, at.Hour);
                from = k > 0 ? now[k - 1].Spot : Last(p, work, day - 1, other);
            }
            else
            {
                int m = DayPlan.Of(p, work, day - 1, other);
                at = m > 0 ? other[m - 1] : new Stop { Spot = p.Home, Hour = DayPlan.Begins };
                leaves = CityClock.Tick(day - 1, at.Hour);
                from = m > 1 ? other[m - 2].Spot : m > 0 ? Last(p, work, day - 2, other) : p.Home;
            }
            if (k + 1 < n) ends = CityClock.Tick(day, now[k + 1].Hour);
            else ends = DayPlan.Of(p, work, day + 1, other) > 0 ? CityClock.Tick(day + 1, other[0].Hour) : CityClock.Tick(day + 2, DayPlan.Begins);

            var leg = new Leg { Leaves = leaves, Ends = ends, Spot = at.Spot };
            Lay(person, from, leg);
            return leg;
        }

        /// <summary>Where a day ends.</summary>
        static int Last(in Resident p, in Spot work, int day, Span<Stop> into) { int m = DayPlan.Of(p, work, day, into); return m > 0 ? into[m - 1].Spot : p.Home; }

        /// <summary>Works out the way: the ways' points, each walker to the right of the middle by their own habit.</summary>
        void Lay(int person, int from, Leg leg)
        {
            ref var a = ref Data.Spots[from];
            float pace = Pace(person);
            Folk start = Stay(person, from, leg.Leaves);
            int first = a.Round != null ? Nearest(a.Round, start.At) : a.Point;
            int meets = 0;
            var way = from == leg.Spot ? null : Toward(person, first, leg.Spot, leg.Leaves, leg.Ends, pace, out meets);
            if (way == null) { leg.Arrives = leg.Leaves; return; }

            Along(person, way, Doorstep(person, from, leg.Leaves), leg.Spot, leg, pace, meets);
            if (leg.Arrives > leg.Ends) { leg.Arrives = leg.Ends; leg.Corner[^1] = Doorstep(person, leg.Spot, leg.Ends); Measure(leg); }
        }

        /// <summary>
        /// The way to a spot. A round is somewhere else by the time they come, so they join it where they will meet it, taking their time if
        /// that is later than they could be there.
        /// </summary>
        int[] Toward(int person, int here, int spot, int leaves, int ends, float pace, out int meets)
        {
            meets = 0;
            var round = Data.Spots[spot].Round;
            if (round == null) return Data.Ways.Find(here, Data.Spots[spot].Point, DayPlan.Farthest * 6f);
            meets = leaves; int[] way = null;
            for (int i = 0; i < 8; i++)
            {
                int goal = Nearest(round, Stay(person, spot, meets).At);
                if (way == null || way[^1] != goal) way = Data.Ways.Find(here, goal, DayPlan.Farthest * 6f);
                if (way == null) return null;
                int there = Math.Min(ends, leaves + (int)(Length(way) / pace * CityClock.TicksPerSecond));
                if (there <= meets) break;
                meets = there;
            }
            return way;
        }

        /// <summary>Where somebody stands at a spot, or just inside its door.</summary>
        Vector3 Doorstep(int person, int spot, int tick)
        {
            ref var s = ref Data.Spots[spot];
            if (!s.Hidden) return Stay(person, spot, tick).At;
            float yaw = s.Yaw * (MathF.PI / 180f);
            return s.At - new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)) * 1.5f;
        }

        /// <summary>Fills in a leg along the ways' points at a pace, from where they are to where they'll stand at the spot (or to the last point).</summary>
        void Along(int person, int[] way, Vector3 start, int? spot, Leg leg, float pace, int notBefore = 0)
        {
            var ways = Data.Ways;
            float lane = 0.15f + 0.5f * DayPlan.Dice(Data.People[person].Seed, -1, 59);
            int n = way.Length, last = spot == null ? n + 1 : n + 2;
            var c = new Vector3[last];
            c[0] = start;
            for (int i = 0; i < n; i++)
            {
                var at = ways.At[way[i]];
                float room = 3f;
                var ahead = Vector3.Zero;
                if (i > 0) { room = MathF.Min(room, ways.RoomOf(way[i - 1], way[i])); ahead += Right(at - ways.At[way[i - 1]]); }
                if (i < n - 1) { room = MathF.Min(room, ways.RoomOf(way[i], way[i + 1])); ahead += Right(ways.At[way[i + 1]] - at); }
                float l = ahead.Length();
                c[i + 1] = l > 0.3f ? at + ahead / l * (lane * MathF.Max(0, room - 0.3f)) : at;
            }
            if (spot is { } to) c[^1] = Data.Spots[to].At;
            float all = 0;
            for (int i = 1; i < c.Length; i++) all += Vector3.Distance(c[i - 1], c[i]);
            leg.Arrives = Math.Max(notBefore, leg.Leaves + (int)(all / pace * CityClock.TicksPerSecond) + 1);
            if (spot is { } there) c[^1] = Doorstep(person, there, leg.Arrives);
            leg.Corner = c;
            Measure(leg);
        }

        static void Measure(Leg leg)
        {
            leg.Far = new float[leg.Corner.Length];
            for (int i = 1; i < leg.Far.Length; i++) leg.Far[i] = leg.Far[i - 1] + Vector3.Distance(leg.Corner[i - 1], leg.Corner[i]);
        }

        float Length(int[] way) { float l = 0; for (int i = 1; i < way.Length; i++) l += Vector3.Distance(Data.Ways.At[way[i - 1]], Data.Ways.At[way[i]]); return l; }

        int Nearest(int[] points, Vector3 at)
        {
            int best = points[0]; float least = float.MaxValue;
            foreach (int i in points) { float d = Vector3.DistanceSquared(Data.Ways.At[i], at); if (d < least) { least = d; best = i; } }
            return best;
        }
    }
}
