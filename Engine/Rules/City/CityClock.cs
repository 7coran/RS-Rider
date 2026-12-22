namespace Sapien.City
{
    /// <summary>The hour of the day in the city, from the simulation tick alone. Light, bells and people all ask here.</summary>
    public static class CityClock
    {
        public const int TicksPerSecond = 60;
        /// <summary>How long a day in the city takes a player.</summary>
        public const int MinutesPerDay = 120;
        public const int TicksPerDay = MinutesPerDay * 60 * TicksPerSecond, TicksPerHour = TicksPerDay / 24;
        /// <summary>The hour at tick 0.</summary>
        public const int FirstHour = 8;

        /// <summary>Ticks since the first midnight.</summary>
        static long Since(int tick) => (long)tick + FirstHour * TicksPerHour;
        /// <summary>0 to 24.</summary>
        public static float Hour(int tick) => (float)(Mod(Since(tick), TicksPerDay) / (double)TicksPerHour);
        /// <summary>Days since the start, 0 for the first; a new one begins at midnight.</summary>
        public static int Day(int tick) => (int)((Since(tick) - Mod(Since(tick), TicksPerDay)) / TicksPerDay);
        /// <summary>The tick at which an hour of a day strikes; hours beyond 24 lie in the next day.</summary>
        public static int Tick(int day, float hour) => (int)((long)day * TicksPerDay + (long)(hour * TicksPerHour) - FirstHour * TicksPerHour);

        static long Mod(long a, long b) { long m = a % b; return m < 0 ? m + b : m; }
    }
}
