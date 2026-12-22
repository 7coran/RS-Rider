using System;

namespace Sapien.Combat
{
    /// <summary>One enemy the client could lock, described the way the player sees it.</summary>
    public struct LockCandidate
    {
        /// <summary>Degrees between the view direction and the enemy.</summary>
        public float Angle;
        public float Distance;
        /// <summary>It is fighting this player.</summary>
        public bool Engaged;
        public ushort Id;
    }

    /// <summary>
    /// Target lock: which enemy a key press picks, how long a lock survives, and where a locked shot is sent.
    ///
    /// A locked shot is an ordinary shot with the aiming done for you: it leaves in a straight line (or arc)
    /// toward where the target will be if it keeps moving as it has been. Nothing curves in flight, so walls
    /// and other bodies stop it and the replicated shot record stays the same. Creatures are led perfectly.
    /// Against players the lock follows <see cref="PlayerLagTicks"/> late, so a change of direction beats it.
    /// </summary>
    public static class LockRules
    {
        public const float MaxDistance = 60f;
        /// <summary>Kept a little longer than it can be taken, so a target at the edge does not flicker.</summary>
        public const float KeepDistance = 70f;
        /// <summary>The target must be within this angle of the view (sideways), or skills go to the crosshair.</summary>
        public const float FireAngle = 80f;
        /// <summary>A press only considers enemies this close to the view direction.</summary>
        public const float PickAngle = 50f;
        /// <summary>Seconds out of sight before the lock is dropped.</summary>
        public const float LostSightSeconds = 3f;
        public const int PlayerLagTicks = 15;
        /// <summary>Velocity is measured over this many ticks.</summary>
        public const int VelocityTicks = 6;
        /// <summary>Faster than this (m/s) is a teleport or a respawn, not something to lead.</summary>
        public const float MaxLeadSpeed = 40f;

        /// <summary>Lower is better. Mostly the angle; distance breaks ties; enemies already fighting you come first.</summary>
        public static float Score(in LockCandidate c) => c.Angle + c.Distance * 0.4f - (c.Engaged ? 12f : 0f);

        /// <summary>
        /// How well the crosshair is on an enemy that looks <paramref name="size"/> degrees big: 0 is dead centre,
        /// 1 its edge, beyond that only within <paramref name="slack"/> degrees (infinite = not on it). Relative to
        /// the size, so something big at the player's side never beats the distant enemy in the crosshair.
        /// </summary>
        public static float CrosshairScore(float angle, float size, float slack)
        {
            if (angle <= size) return angle / MathF.Max(size, 0.01f);
            float off = angle - size;
            return off <= slack ? 1f + off : float.PositiveInfinity;
        }

        /// <summary>
        /// The enemy the lock key picks: the best one that is not <paramref name="current"/> and was not picked
        /// since <paramref name="visited"/> was cleared, so pressing again walks through everyone in view and
        /// then starts over. Returns -1 when there is nobody else.
        /// </summary>
        public static int Next(LockCandidate[] list, int count, ushort current, ushort[] visited, ref int visitedCount)
        {
            int best = Best(list, count, current, visited, visitedCount);
            if (best < 0 && visitedCount > 0)
            {
                visitedCount = 0;
                best = Best(list, count, current, visited, 0);
            }
            if (best >= 0 && visitedCount < visited.Length) visited[visitedCount++] = list[best].Id;
            return best;
        }

        static int Best(LockCandidate[] list, int count, ushort current, ushort[] visited, int visitedCount)
        {
            int best = -1;
            float score = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (list[i].Id == current || list[i].Angle > PickAngle || list[i].Distance > MaxDistance) continue;
                if (Array.IndexOf(visited, list[i].Id, 0, visitedCount) >= 0) continue;
                float s = Score(in list[i]);
                if (s >= score) continue;
                score = s;
                best = i;
            }
            return best;
        }

        /// <summary>
        /// Who the lock passes to when the target dies: the nearest enemy that is fighting you, in any
        /// direction you could fire. Never someone new, so a lock does not pull enemies by itself.
        /// </summary>
        public static int AfterKill(LockCandidate[] list, int count, ushort dead)
        {
            int best = -1;
            for (int i = 0; i < count; i++)
            {
                if (!list[i].Engaged || list[i].Id == dead || list[i].Angle > FireAngle || list[i].Distance > MaxDistance) continue;
                if (best < 0 || list[i].Distance < list[best].Distance) best = i;
            }
            return best;
        }

        /// <summary>
        /// Seconds a shot of <paramref name="speed"/> m/s needs to meet a target at offset d moving at v
        /// (both relative to the shooter's muzzle). Falls back to the straight flight time if it cannot catch up.
        /// </summary>
        public static float LeadTime(float dx, float dy, float dz, float vx, float vy, float vz, float speed)
        {
            float dd = dx * dx + dy * dy + dz * dz;
            if (speed <= 0f || dd < 1e-6f) return 0f;
            float straight = MathF.Sqrt(dd) / speed;
            float a = vx * vx + vy * vy + vz * vz - speed * speed;
            float b = 2f * (dx * vx + dy * vy + dz * vz);
            if (a > -1e-3f) return straight; // the target outruns the shot
            float disc = b * b - 4f * a * dd;
            float t = (-b - MathF.Sqrt(MathF.Max(0f, disc))) / (2f * a);
            return t > 0f ? MathF.Min(t, straight * 3f) : straight;
        }
    }
}
