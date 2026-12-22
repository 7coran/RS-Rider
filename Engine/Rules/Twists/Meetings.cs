using System;
using System.Numerics;
using Sapien.Abilities;

namespace Sapien.Twists
{
    /// <summary>What a standing area is made of, for skills that pass through it.</summary>
    public enum Ground : byte { None, Fire, Smoke, Cold, Wind, Light, Pull }

    /// <summary>How a skill comes through it.</summary>
    public enum Way : byte { None, Shot, Strike, Leap, Burst }

    public enum Gift : byte
    {
        None,
        /// <summary>The target burns: Amount of the hit's damage again, over Ticks.</summary>
        Burn,
        /// <summary>The user's next hits burn too, for Ticks.</summary>
        EmberHands,
        /// <summary>Friends within Radius attack faster by Amount.</summary>
        Haste,
        /// <summary>The target loses sight of whom it was fighting.</summary>
        Blind,
        /// <summary>The user, or friends within Radius, cannot be seen.</summary>
        Hide,
        /// <summary>The target, or enemies within Radius, move slower by Amount.</summary>
        Slow,
        /// <summary>Whoever strikes the user is slowed by Amount.</summary>
        FrostGuard,
        /// <summary>The target is pushed away at Amount m/s.</summary>
        Shove,
        /// <summary>The target is thrown up at Amount m/s: open to a shot from afar.</summary>
        Launch,
        /// <summary>The user goes on faster by Amount m/s, the way they were going.</summary>
        Fling,
        /// <summary>Friends within Radius run faster by Amount.</summary>
        Speed,
        /// <summary>Amount of the hit's damage heals the most hurt friend within Radius.</summary>
        Mend,
        /// <summary>Slows, pins and burns fall off the user.</summary>
        Cleanse,
        /// <summary>The target, or enemies within Radius, are pulled to the area's middle at Amount m/s.</summary>
        Drag,
    }

    public struct Meeting { public Gift Gift; public float Amount, Radius; public int Ticks; }

    /// <summary>
    /// Skills that meet: a shot, blow, leap or blast through a standing area takes something of it along. Everybody already mixes
    /// skills of all six classes, so this makes one player's fire useful to another's bow without a word between them.
    /// A friend's area gives half as long again as your own.
    /// </summary>
    public static class Meetings
    {
        /// <summary>Between two gifts to the same player, so a rifle does not collect one with every round.</summary>
        public const int RestTicks = 45;
        public const float FriendsTime = 1.5f;

        public static Ground Of(ushort skill) => skill switch
        {
            SkillIds.HailstormFlask or 411 => Ground.Fire,
            SkillIds.SmokeArrow => Ground.Smoke,
            432 => Ground.Cold,
            504 => Ground.Wind,
            522 or 524 => Ground.Light,
            413 => Ground.Pull,
            _ => Ground.None,
        };

        /// <summary>How a skill goes through things, from what the catalogue says of it.</summary>
        public static Way WayOf(SkillInfo s) => s.Kind != AbilityKind.Active ? Way.None : s.Delivery switch
        {
            Delivery.Projectile or Delivery.Hitscan or Delivery.Beam => s.Channel == ActionChannel.Movement ? Way.Leap : Way.Shot,
            Delivery.Melee => Way.Strike,
            Delivery.AreaAtPoint or Delivery.Cone => Way.Burst,
            Delivery.Self or Delivery.Link => s.Channel == ActionChannel.Movement ? Way.Leap : Way.None,
            _ => Way.None,
        };

        static Meeting M(Gift g, float amount, float seconds, float radius = 0f) => new() { Gift = g, Amount = amount, Ticks = (int)(seconds * 60f), Radius = radius };

        /// <summary>The gift for coming through this ground this way.</summary>
        public static Meeting Of(Ground ground, Way way) => (ground, way) switch
        {
            (Ground.Fire, Way.Shot) => M(Gift.Burn, 0.3f, 2f),
            (Ground.Fire, Way.Strike) => M(Gift.Burn, 0.4f, 2f),
            (Ground.Fire, Way.Leap) => M(Gift.EmberHands, 0.2f, 3f),
            (Ground.Fire, Way.Burst) => M(Gift.Haste, 0.1f, 6f, 6f),
            (Ground.Smoke, Way.Shot) => M(Gift.Blind, 1f, 1f),
            (Ground.Smoke, Way.Strike) => M(Gift.Blind, 1f, 1.5f),
            (Ground.Smoke, Way.Leap) => M(Gift.Hide, 1f, 2f),
            (Ground.Smoke, Way.Burst) => M(Gift.Hide, 1f, 2f, 6f),
            (Ground.Cold, Way.Shot) => M(Gift.Slow, 0.3f, 1.5f),
            (Ground.Cold, Way.Strike) => M(Gift.Slow, 0.5f, 1f),
            (Ground.Cold, Way.Leap) => M(Gift.FrostGuard, 0.4f, 4f),
            (Ground.Cold, Way.Burst) => M(Gift.Slow, 0.4f, 1.5f, 6f),
            (Ground.Wind, Way.Shot) => M(Gift.Shove, 7f, 0f),
            (Ground.Wind, Way.Strike) => M(Gift.Launch, 8f, 0f),
            (Ground.Wind, Way.Leap) => M(Gift.Fling, 4f, 0f),
            (Ground.Wind, Way.Burst) => M(Gift.Speed, 0.15f, 4f, 6f),
            (Ground.Light, Way.Shot) => M(Gift.Mend, 0.4f, 0f, 8f),
            (Ground.Light, Way.Strike) => M(Gift.Mend, 0.5f, 0f, 5f),
            (Ground.Light, Way.Leap) => M(Gift.Cleanse, 1f, 0f),
            (Ground.Light, Way.Burst) => M(Gift.Mend, 0.6f, 0f, 10f),
            (Ground.Pull, Way.Shot) => M(Gift.Drag, 6f, 0f),
            (Ground.Pull, Way.Strike) => M(Gift.Drag, 8f, 0f),
            (Ground.Pull, Way.Leap) => M(Gift.Fling, 6f, 0f),
            (Ground.Pull, Way.Burst) => M(Gift.Drag, 7f, 0f, 6f),
            _ => default,
        };

        /// <summary>One skill of a player went through one area. An empty gift: nothing, or too soon after the last.</summary>
        public static Meeting Meet(ref FightTwistState f, ushort area, bool friends, Way way, int tick, Twist on)
        {
            if (!on.Has(Twist.SkillMeeting) || tick < f.MeetRest) return default;
            var m = Of(Of(area), way);
            if (m.Gift == Gift.None) return default;
            f.MeetRest = tick + RestTicks;
            if (friends) m.Ticks = (int)(m.Ticks * FriendsTime);
            return m;
        }

        /// <summary>Does a straight piece of flight touch an upright round area?</summary>
        public static bool Crosses(in Vector3 from, in Vector3 to, in Vector3 middle, float radius, float height)
        {
            Vector3 d = to - from;
            float low = 0f, high = 1f;
            // inside its height...
            if (!Slab(from.Y - middle.Y, d.Y, 0f, height, ref low, ref high)) return false;
            // ...and inside its circle, at the same time
            float x = from.X - middle.X, z = from.Z - middle.Z;
            float a = d.X * d.X + d.Z * d.Z, b = x * d.X + z * d.Z, c = x * x + z * z - radius * radius;
            if (a < 1e-9f) return c <= 0f;
            float root = b * b - a * c;
            if (root < 0f) return false;
            root = MathF.Sqrt(root);
            return MathF.Max(low, (-b - root) / a) <= MathF.Min(high, (-b + root) / a);
        }

        static bool Slab(float at, float way, float bottom, float top, ref float low, ref float high)
        {
            if (MathF.Abs(way) < 1e-9f) return at >= bottom && at <= top;
            float a = (bottom - at) / way, b = (top - at) / way;
            low = MathF.Max(low, MathF.Min(a, b)); high = MathF.Min(high, MathF.Max(a, b));
            return low <= high;
        }
    }
}
