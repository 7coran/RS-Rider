using System;

// Pure C#: nothing under Senses/Core may reference UnityEngine. Tested by Tests/MapCore.
namespace Sapien.Senses
{
    /// <summary>What a mark on the map, the compass or the world stands for.</summary>
    public enum SenseKind : byte
    {
        None,
        /// <summary>A footstep somebody heard: roughly here, a moment ago.</summary>
        Step,
        /// <summary>A shot or a blast somebody heard: roughly here.</summary>
        Shot,
        /// <summary>An enemy a party member called out, where they are.</summary>
        Called,
        /// <summary>The same, once nobody sees them any more: where they were last.</summary>
        LastSeen,
        /// <summary>A place on somebody's trail. Level: 3 = fresh, 0 = nearly gone.</summary>
        Scent,
        /// <summary>A container. Level: the best rarity in it.</summary>
        Loot,
        /// <summary>The nearest key: only which way (X = compass sixteenth) and how far (Level, <see cref="SenseRules.Band"/>).</summary>
        Key,
        /// <summary>A sound on the compass: only which way (X = compass sixteenth). Level 1 = a shot.</summary>
        Sound,
        Snare,
        /// <summary>Somebody else's Watching Eye.</summary>
        Eye,
        /// <summary>A place a party member marked on the map. Level: the floor.</summary>
        Pin,
    }

    /// <summary>What somebody is told when they are being sensed.</summary>
    public enum SenseWarning : byte { None, Marked, Hunted, Humming }

    /// <summary>How near the thing Dowse points at is.</summary>
    public enum DowseBand : byte { Far, Warm, Near }

    /// <summary>One thing a player has learned, as sent to that player alone. Places are quarter metres.</summary>
    public struct SenseMark : IEquatable<SenseMark>
    {
        public short X, Y, Z;
        public byte Kind, Level;
        /// <summary>Whom or what it is about, so that newer news replaces older. Means nothing to the client.</summary>
        public ushort About;
        public int Start, End;

        public readonly SenseKind What => (SenseKind)Kind;
        public readonly bool Alive(int tick) => Kind != 0 && tick < End;
        /// <summary>Only a direction, no place.</summary>
        public readonly bool IsBearing => What is SenseKind.Key or SenseKind.Sound;
        public readonly float Px => X * 0.25f;
        public readonly float Py => Y * 0.25f;
        public readonly float Pz => Z * 0.25f;
        public static short Pack(float metres) => (short)Math.Clamp((int)MathF.Round(metres * 4f), short.MinValue, short.MaxValue);

        /// <summary>As sent: two words, the length of its life in 16 bits (at most 18 minutes).</summary>
        public readonly void Pack(out ulong a, out ulong b)
        {
            a = (ushort)X | (ulong)(ushort)Y << 16 | (ulong)(ushort)Z << 32 | (ulong)Kind << 48 | (ulong)Level << 56;
            b = About | (ulong)(ushort)Math.Clamp(End - Start, 0, ushort.MaxValue) << 16 | (ulong)(uint)Start << 32;
        }

        public static SenseMark Unpack(ulong a, ulong b) => new()
        {
            X = (short)a, Y = (short)(a >> 16), Z = (short)(a >> 32), Kind = (byte)(a >> 48), Level = (byte)(a >> 56),
            About = (ushort)b, Start = (int)(b >> 32), End = (int)(b >> 32) + (ushort)(b >> 16),
        };

        public readonly bool Equals(SenseMark o) =>
            X == o.X && Y == o.Y && Z == o.Z && Kind == o.Kind && Level == o.Level && About == o.About && Start == o.Start && End == o.End;
    }

    /// <summary>
    /// The numbers and decisions of the tracking abilities (skills 7xx). Each one tells its user something for
    /// mana, for a moment, and leaves the other side a way to notice it or to slip it. The server runs these
    /// rules and sends only their result: what a player has not earned never reaches their machine this way.
    /// </summary>
    public static class SenseRules
    {
        public const int TickRate = 60;
        public static int Ticks(float seconds) => (int)MathF.Round(seconds * TickRate);

        // Call Out: aim at an enemy you see; the party sees them until sight is lost.
        public const float CallReach = 120f, CallSeconds = 6f, LastSeenSeconds = 4f;

        // Hark: stand still and listen.
        public const float HarkSeconds = 4f, HarkReach = 35f, HarkMoving = 12f, HarkMarkSeconds = 1.6f, QuietSpeed = Sapien.Loot.RaidLight.QuietSpeed, RunSpeed = 8f, Stride = 2.3f;

        // Bloodhound: pick up a trail near your feet and see it.
        public const float HoundSeconds = 5f, HoundPick = 12f, HoundShow = 45f, HoundWarn = 30f;

        // Watching Eye.
        public const float EyeSeconds = 20f, EyeReach = 14f, EyeCrush = 1.2f, EyeBreaks = 0.8f, EyeMarkSeconds = 0.5f;

        // Veil.
        public const float VeilSeconds = 10f;

        // Wary Eyes.
        public const float WaryReach = 10f;

        // Glimmer.
        public const float GlimmerReach = 25f, GlimmerSeconds = 8f, GlimmerHeard = 30f;

        // Dowse.
        public const float DowseReach = 60f, DowseSeconds = 4f, DowseWarm = 30f, DowseNear = 12f;

        // Sound Map (232): bearings only.
        public const float SoundMapReach = 30f, SoundMapSeconds = 1.2f;

        /// <summary>Pins on the party's maps go away by themselves.</summary>
        public const float PinSeconds = 300f;
        /// <summary>How long somebody is told that they are being sensed.</summary>
        public const float WarnSeconds = 2.5f;

        /// <summary>How far a sound of this loudness (metres it carries) reaches through floors: a metre up or down counts as three.</summary>
        public static float SoundDistance(float dx, float dy, float dz) => MathF.Sqrt(dx * dx + dz * dz + 9f * dy * dy);

        /// <summary>How far Hark hears: all of it standing or walking, little of it at a run.</summary>
        public static float HarkReachAt(float ownSpeed) =>
            HarkReach + (HarkMoving - HarkReach) * Math.Clamp((ownSpeed - QuietSpeed) / (RunSpeed - QuietSpeed), 0f, 1f);

        /// <summary>
        /// Where a sound seems to come from: the middle of a square that grows with distance (2 to 6 m). Always the same
        /// square, so listening twice does not narrow it down.
        /// </summary>
        public static float Rough(float at, float distance)
        {
            float cell = distance < 12f ? 2f : distance < 24f ? 4f : 6f;
            return (MathF.Floor(at / cell) + 0.5f) * cell;
        }

        /// <summary>Compass direction in sixteenths, 0 = north (+z), 4 = east (+x).</summary>
        public static int Sixteenth(float dx, float dz) => (int)MathF.Round(MathF.Atan2(dx, dz) * (8f / MathF.PI)) & 15;
        public static float Degrees(int sixteenth) => (sixteenth & 15) * 22.5f;

        public static DowseBand Band(float distance) => distance <= DowseNear ? DowseBand.Near : distance <= DowseWarm ? DowseBand.Warm : DowseBand.Far;
    }

    /// <summary>
    /// Where one player has been for the last minute, a point every metre and a half. Water takes the scent away, so
    /// a trail that crosses it falls into two, and only the piece that was found is shown.
    /// </summary>
    public sealed class ScentTrail
    {
        public const int Capacity = 512;
        public const float Seconds = 60f, Spacing = 1.5f;
        /// <summary>The last steps stay hidden: a trail leads to somebody, it doesn't point at them.</summary>
        public const float HiddenSeconds = 3f;

        public struct Point
        {
            public float X, Y, Z;
            public int Tick;
            /// <summary>No scent leads here from the point before.</summary>
            public bool Cut;
        }

        readonly Point[] _points = new Point[Capacity];
        int _head, _count;
        bool _wet = true;

        public int Count => _count;
        /// <summary>0 = the newest.</summary>
        public ref readonly Point this[int age] => ref _points[(_head - 1 - age + 2 * Capacity) % Capacity];

        public void Clear() { _count = 0; _wet = true; }

        /// <summary>Call often; keeps a point only when there is something new to keep.</summary>
        public void Walk(float x, float y, float z, bool wet, int tick)
        {
            while (_count > 0 && tick - this[_count - 1].Tick > SenseRules.Ticks(Seconds)) _count--;
            if (wet) { _wet = true; return; }
            if (_count > 0 && !_wet)
            {
                ref readonly Point last = ref this[0];
                float dx = x - last.X, dy = y - last.Y, dz = z - last.Z, d = dx * dx + dy * dy + dz * dz;
                if (d < Spacing * Spacing) return;
                if (d > 20f * 20f) _wet = true; // put somewhere else: no trail between
            }
            _points[_head] = new Point { X = x, Y = y, Z = z, Tick = tick, Cut = _wet };
            _head = (_head + 1) % Capacity;
            if (_count < Capacity) _count++;
            _wet = false;
        }

        /// <summary>The freshest point within reach, by age, or -1.</summary>
        public int Find(float x, float y, float z, float reach, int tick)
        {
            for (int i = 0; i < _count; i++)
            {
                ref readonly Point p = ref this[i];
                if (tick - p.Tick < SenseRules.Ticks(HiddenSeconds)) continue;
                if (tick - p.Tick > SenseRules.Ticks(Seconds)) break;
                float dx = p.X - x, dy = (p.Y - y) * 2f, dz = p.Z - z;
                if (dx * dx + dy * dy + dz * dz <= reach * reach) return i;
            }
            return -1;
        }

        /// <summary>
        /// The piece of trail around a found point: written as ages, oldest first, spread evenly over
        /// <paramref name="into"/>. Nothing beyond <paramref name="show"/> metres of the finder.
        /// </summary>
        public int Piece(int found, float x, float z, float show, int tick, Span<int> into)
        {
            if (found < 0 || into.Length == 0) return 0;
            int newest = found, oldest = found;
            while (newest > 0 && !this[newest - 1].Cut && Shown(newest - 1)) newest--;
            while (oldest + 1 < _count && !this[oldest].Cut && Shown(oldest + 1)) oldest++;
            int n = oldest - newest + 1, k = Math.Min(n, into.Length);
            for (int i = 0; i < k; i++) into[i] = oldest - (k == 1 ? 0 : i * (n - 1) / (k - 1));
            return k;

            bool Shown(int age)
            {
                ref readonly Point p = ref this[age];
                int old = tick - p.Tick;
                float dx = p.X - x, dz = p.Z - z;
                return old >= SenseRules.Ticks(HiddenSeconds) && old <= SenseRules.Ticks(Seconds) && dx * dx + dz * dz <= show * show;
            }
        }

        /// <summary>3 = the last quarter of a minute, 0 = nearly gone.</summary>
        public static byte Freshness(int age) => (byte)Math.Clamp(3 - age / SenseRules.Ticks(Seconds / 4f), 0, 3);
    }
}
