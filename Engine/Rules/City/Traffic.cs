using System;
using System.Numerics;

namespace Sapien.City
{
    /// <summary>A boat at one moment.</summary>
    public struct Ride
    {
        public Vector3 At;
        public float Yaw, Speed;
        /// <summary>Out of the city, or not on its way today.</summary>
        public bool Away;
    }

    /// <summary>
    /// Boats that go to and fro along a way, or round it, by the clock alone: they gather way, slow down before a landing, lie there a while and
    /// turn. Like the people they are the same for everybody and nothing is sent.
    /// </summary>
    public sealed class Traffic
    {
        /// <summary>Metres a second gained each second, and seconds at a landing (at least).</summary>
        const float Gather = 0.25f, Lie = 40f;

        sealed class Line
        {
            public Mover Of;
            public float[] Far;
            /// <summary>The landings in the order they are called at, there and back, as metres along the way; the way back counts on from its end.</summary>
            public float[] Calls;
            public bool Loop;
            /// <summary>Seconds at each landing, for all of it, and when each call is left.</summary>
            public float Lies, Round; public float[] Leaves;
        }

        readonly Line[] _lines;
        readonly (int line, int copy)[] _boats;
        public int Count => _boats.Length;
        public Mover Of(int boat) => _lines[_boats[boat].line].Of;

        public Traffic(CityData data)
        {
            _lines = new Line[data.Movers.Length];
            var boats = new System.Collections.Generic.List<(int, int)>();
            for (int i = 0; i < _lines.Length; i++)
            {
                var m = data.Movers[i];
                var l = _lines[i] = new Line { Of = m, Far = new float[m.Points.Length], Loop = m.Loop };
                for (int k = 1; k < l.Far.Length; k++) l.Far[k] = l.Far[k - 1] + Vector3.Distance(m.Points[k - 1], m.Points[k]);
                float all = l.Far[^1];
                var stops = Stops(m, l.Far);
                int n = stops.Length;
                if (m.Loop) { l.Calls = new float[n + 1]; for (int k = 0; k < n; k++) l.Calls[k] = l.Far[stops[k]]; l.Calls[n] = l.Calls[0] + all; }
                else
                {
                    l.Calls = new float[2 * n - 1];
                    for (int k = 0; k < n; k++) l.Calls[k] = l.Far[stops[k]];
                    for (int k = 1; k < n; k++) l.Calls[n - 1 + k] = 2 * all - l.Far[stops[n - 1 - k]];
                }
                l.Leaves = new float[l.Calls.Length - 1];
                float moving = 0;
                for (int k = 0; k < l.Leaves.Length; k++) moving += Takes(l.Calls[k + 1] - l.Calls[k], m.Speed);
                l.Lies = Lie;
                // whoever goes day and night waits a little longer, so that a day holds whole rounds
                float day = CityClock.TicksPerDay / (float)CityClock.TicksPerSecond;
                if (m.To - m.From >= 24) l.Lies = (day / MathF.Max(1, MathF.Floor(day / (moving + Lie * l.Leaves.Length))) - moving) / l.Leaves.Length;
                for (int k = 0; k < l.Leaves.Length; k++) { l.Leaves[k] = l.Round + l.Lies; l.Round += l.Lies + Takes(l.Calls[k + 1] - l.Calls[k], m.Speed); }
                for (int k = 0; k < m.Count; k++) boats.Add((i, k));
            }
            _boats = boats.ToArray();
        }

        /// <summary>Its stops without those it is at already: a round that turns within a street's width names both ends of the turn.</summary>
        static int[] Stops(Mover m, float[] far)
        {
            var kept = new System.Collections.Generic.List<int>();
            foreach (int s in m.Stops) if (kept.Count == 0 || far[s] - far[kept[^1]] > 4f) kept.Add(s);
            if (m.Loop && kept.Count > 1 && far[^1] - far[kept[^1]] + far[kept[0]] < 4f) kept.RemoveAt(kept.Count - 1);
            return kept.ToArray();
        }

        static float Takes(float far, float speed)
        {
            float ramp = speed * speed / Gather; // both ends together
            return far >= ramp ? far / speed + speed / Gather : 2f * MathF.Sqrt(far / Gather);
        }

        static float Gone(float far, float speed, float t, out float now)
        {
            float all = Takes(far, speed), top = MathF.Min(speed, all / 2f * Gather), ramp = top / Gather;
            if (t < ramp) { now = Gather * t; return now * t / 2f; }
            if (t > all - ramp) { float left = all - t; now = Gather * left; return far - now * left / 2f; }
            now = top;
            return top * ramp / 2f + top * (t - ramp);
        }

        public Ride Where(int boat, int tick)
        {
            var (line, copy) = _boats[boat];
            var l = _lines[line]; var m = l.Of;
            double today = CityClock.Hour(tick) - m.From;
            if (today < 0) today += 24;
            double seconds = today * CityClock.TicksPerHour / CityClock.TicksPerSecond, open = (m.To - m.From) * (double)CityClock.TicksPerHour / CityClock.TicksPerSecond;
            seconds -= (double)l.Round * copy / m.Count;
            // only whole rounds: the last one is over before the day is
            double rounds = Math.Floor((open - (double)l.Round * copy / m.Count) / l.Round);
            bool off = m.To - m.From < 24 && (seconds < 0 || seconds >= rounds * l.Round);
            float t = off ? 0 : (float)(((seconds % l.Round) + l.Round) % l.Round);

            int k = 0;
            while (k + 1 < l.Leaves.Length && t >= l.Leaves[k + 1] - l.Lies) k++;
            float along = l.Calls[k], speed = 0, turned = 1;
            if (t < l.Leaves[k]) turned = Math.Clamp((t - (l.Leaves[k] - l.Lies)) / l.Lies * 1.6f - 0.3f, 0, 1);
            else along += Gone(l.Calls[k + 1] - l.Calls[k], m.Speed, t - l.Leaves[k], out speed);
            // carts drive on past a stop; boats turn round at a landing, and until then lie along the stretch they came by
            bool turns = m.Loop && m.Kind != "cart";
            var way = Way(l, Math.Clamp(along, l.Calls[k] + 0.05f, l.Calls[k + 1] - 0.05f), turns ? k : -1);
            if (turned < 1)
            {
                int last = l.Leaves.Length - 1;
                var came = turns ? Way(l, l.Calls[k == 0 ? last + 1 : k] - 0.05f, k == 0 ? last : k - 1) : Way(l, (along == 0 ? l.Loop ? l.Far[^1] : 2 * l.Far[^1] : along) - 0.05f);
                float from = MathF.Atan2(came.X, came.Z), to = MathF.Atan2(way.X, way.Z), by = to - from;
                if (by < 0) by += MathF.Tau;
                if (by > MathF.PI * 1.02f) by -= MathF.Tau;
                float s = turned * turned * (3 - 2 * turned), a = from + by * s;
                way = new Vector3(MathF.Sin(a), 0, MathF.Cos(a));
            }
            var at = Point(l, along);
            // everybody keeps to the right, so that two can pass; a round has a side of its own already
            if (!m.Loop) at += new Vector3(way.Z, 0, -way.X) * (m.Kind switch { "barge" => 5f, "cart" => 1.35f, _ => 3f });
            return new Ride { At = at, Yaw = MathF.Atan2(way.X, way.Z) * (180f / MathF.PI), Speed = speed, Away = off && (m.Kind is "barge" or "cart") };
        }

        /// <summary>The way ahead, taken over the length of a boat so that it swings round a corner.</summary>
        /// <param name="leg">Between which two calls to look, or -1 to look past them.</param>
        static Vector3 Way(Line l, float along, int leg = -1)
        {
            float all = l.Far[^1];
            float a = along - 6f, b = along + 6f;
            if (leg >= 0) (a, b) = (MathF.Max(a, l.Calls[leg]), MathF.Min(b, l.Calls[leg + 1]));
            else if (!l.Loop)
            {
                // do not look round the end: there it lies along the last stretch
                bool back = along > all;
                float lo = back ? all : 0, hi = back ? 2 * all : all;
                a = MathF.Max(a, lo); b = MathF.Min(b, hi);
            }
            var w = Point(l, b) - Point(l, a); w.Y = 0;
            float n = w.Length();
            return n > 1e-3f ? w / n : Vector3.UnitZ;
        }

        static Vector3 Point(Line l, float along)
        {
            float all = l.Far[^1];
            if (l.Loop) { along %= all; if (along < 0) along += all; }
            else { along = MathF.Abs(along) % (2 * all); if (along > all) along = 2 * all - along; }
            int i = Array.BinarySearch(l.Far, along);
            i = Math.Clamp(i < 0 ? ~i : i, 1, l.Far.Length - 1);
            float step = l.Far[i] - l.Far[i - 1];
            return Vector3.Lerp(l.Of.Points[i - 1], l.Of.Points[i], step > 0 ? (along - l.Far[i - 1]) / step : 0);
        }
    }
}
