using System;

namespace Sapien.City
{
    /// <summary>One stop of somebody's day: at this hour they set out for that spot.</summary>
    public struct Stop { public float Hour; public int Spot; }

    /// <summary>
    /// What somebody does on a day, from who they are and the number of the day. A day runs from 4 in the morning to the next 4, when all but
    /// the watch are in bed. Every seventh day is a holiday: church in the morning, nobody works but traders, taverns and the watch.
    /// </summary>
    public static class DayPlan
    {
        public const float Begins = 4f;
        public const int Most = 11;
        /// <summary>Hours between two stops at the least: enough to walk the longest way there is between two of somebody's spots.</summary>
        public const float Least = 1.5f;
        /// <summary>The longest such way, in metres.</summary>
        public const float Farthest = 430f;

        public static bool Holiday(int day) => day % 7 == 6;

        /// <summary>A number from 0 to 1 that is always the same for the same question.</summary>
        public static float Dice(uint seed, int day, int what)
        {
            uint h = seed * 0x9E3779B1u ^ (uint)day * 0x85EBCA77u ^ (uint)what * 0xC2B2AE3Du;
            h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
            return (h >> 8) * (1f / 16777216f);
        }

        /// <summary>Fills in the stops of a day, earliest first, and returns how many.</summary>
        public static int Of(in Resident p, in Spot work, int day, Span<Stop> into)
        {
            var d = new Draft { Into = into, Home = p.Home, Rest = p.Rest, Rises = 6.5f + 1.5f * Dice(p.Seed, day, 17) };
            uint seed = p.Seed;
            float Roll(int what) => Dice(seed, day, what);
            float Habit(int what) => Dice(seed, -1, what); // the same every day
            bool holiday = Holiday(day), guard = p.Role == Role.Guard;
            int Today(int spot, int days) => guard || days == 0 || days == 1 + (day & 1) ? spot : -1;
            int tavern = Today(p.Tavern, p.Watch & 3), market = Today(p.Market, p.Watch >> 2 & 3);

            if (guard)
            {
                // three watches of eight hours; a free evening before or after
                float on = p.Watch, off = on + 8;
                if (off > Begins + 24) { d.Add(Begins, p.Work); d.Add(off - 24, p.Home); d.Add(16.5f + Roll(1), tavern); d.Add(19f + Roll(2) * 0.5f, p.Home); d.Add(on - 0.4f, p.Work); } // the night watch
                else { d.Add(on - 0.4f, p.Work); if (off < 18) d.Add(off, tavern); d.Add(off + 2 + Roll(1) * 2, p.Home); }
                return d.Done();
            }

            bool working = p.Work >= 0 && (!holiday || work.Kind is SpotKind.Stall or SpotKind.Tavern or SpotKind.Church);
            if (working)
            {
                float from = work.From, to = work.To, length = to - from;
                if (Habit(1) < 0.15f && from > 6.9f) d.Add(from - 2f + Roll(1) * 0.4f, p.Church);
                d.Add(from - 0.7f + Roll(2) * 0.7f, p.Work);
                if (length > 7)
                {
                    float noon = from < 11 ? 11.5f + Habit(2) * 1.5f + Roll(3) * 0.4f : from + length / 2;
                    if (Roll(4) < 0.6f) { d.Add(noon, Roll(5) < 0.5f ? tavern : market); d.Add(noon + Least + Roll(6) * 0.2f, p.Work); }
                }
                float over = to + Roll(7) * 0.7f;
                if (over < 21)
                {
                    if (Roll(8) < 0.35f) d.Add(over, market);
                    else if (Roll(9) < 0.4f) d.Add(over, p.Stroll);
                    if (Roll(10) < 0.45f && p.Role != Role.Cleric) d.Add(MathF.Max(over + Least, 18.5f + Roll(11) * 1.5f), tavern);
                    d.Add(MathF.Max(over + Least, 20.5f + Roll(12) * 2.5f), p.Home);
                }
                else d.Add(over, p.Home);
                return d.Done();
            }

            // everybody else, and everybody on a holiday
            bool child = p.Role == Role.Child, old = p.Role == Role.Elder;
            if (holiday && Roll(1) < 0.55f) d.Add(8.5f + Roll(2) * 0.8f, p.Church);
            else if (!child && Roll(3) < 0.75f)
            {
                float leave = 7f + Roll(2) * 2.5f;
                d.Add(leave, market);
                if (Roll(15) < 0.6f) d.Add(leave + Least + Roll(16), p.Stroll);
            }
            else if (child && !holiday) d.Add(8f + Roll(2) * 0.4f, p.Church); // lessons
            if (Roll(4) < 0.6f) d.Add(11f + Roll(5) * 2.5f, p.Home);
            float free = holiday || child || old || p.Role is Role.Noble or Role.Beggar ? 0.9f : 0.45f;
            if (Roll(6) < free) d.Add(13.5f + Roll(7) * 1.5f, p.Stroll);
            if (Roll(8) < free * 0.6f) d.Add(15.6f + Roll(9) * 1.5f, Roll(10) < 0.5f ? market : p.Stroll);
            if (child || old) d.Add(18f + Roll(11) * 1.5f, p.Home);
            else
            {
                d.Add(17.5f + Roll(11), p.Home);
                if (Roll(12) < (holiday ? 0.6f : 0.25f)) { d.Add(19.2f + Roll(13), tavern); d.Add(21.5f + Roll(14) * 2.5f, p.Home); }
            }
            return d.Done();
        }

        /// <summary>Drops stops that come too soon after the last, that lead nowhere or to where one already is. Going home always counts.</summary>
        ref struct Draft
        {
            /// <summary>From this hour on whoever comes home goes to bed.</summary>
            const float Bedtime = 21.5f;
            public Span<Stop> Into; public int Count, Home, Rest; public float Rises;
            public void Add(float hour, int spot)
            {
                if (spot == Home && Rest >= 0 && hour > 9f && hour < Bedtime) spot = Rest;
                if (spot < 0 || Count > 0 && Into[Count - 1].Spot == spot) return;
                if (Count > 0 && hour < Into[Count - 1].Hour + Least)
                {
                    if (spot != Home && spot != Rest) return;
                    hour = Into[Count - 1].Hour + Least;
                }
                if (Count == Into.Length) Count--;
                Into[Count++] = new Stop { Hour = MathF.Max(hour, Begins), Spot = spot };
            }
            /// <summary>Out of bed in the morning even with nowhere to go, from the fireside to bed at night; how many stops there are.</summary>
            public int Done()
            {
                if (Rest < 0) return Count;
                if ((Count == 0 || Into[0].Hour >= Rises + Least && Into[0].Spot != Rest) && Count < Into.Length)
                {
                    Into[..Count].CopyTo(Into[1..]);
                    Into[0] = new Stop { Hour = Rises, Spot = Rest };
                    Count++;
                }
                if (Count > 0 && Into[Count - 1].Spot == Rest) Add(MathF.Max(Bedtime, Into[Count - 1].Hour + Least), Home);
                return Count;
            }
        }
    }
}
