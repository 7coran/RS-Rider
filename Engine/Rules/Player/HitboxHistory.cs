using System;
using System.Numerics;

namespace Sapien.Combat
{
    public enum HitRegion : byte
    {
        None = 0,
        Head = 1,
        Torso = 2,
        Legs = 3,
        /// <summary>The spot that takes the most damage: a player's head, something else on each creature (WeakSpots).</summary>
        Weak = 4,
    }

    /// <summary>One character's hit volumes at the end of one server tick.</summary>
    public struct HitboxFrame
    {
        public int Tick;
        public HitCapsule Head;
        public HitCapsule Torso;
        public HitCapsule Legs;
        /// <summary>The weak spot, inside or on the body. Radius 0 = none.</summary>
        public HitCapsule Weak;
        /// <summary>The way the weak spot faces, zero when open from every side, and how directly (cosine) a shot must come from there.</summary>
        public Vector3 WeakFacing;
        public float WeakMinCos;
        /// <summary>Which of the character's weak spots it is (they change with what it is doing).</summary>
        public byte WeakId;
        /// <summary>Where the character was looking (unit vector), for backstab / facing checks.</summary>
        public Vector3 ViewDir;

        public HitCapsule Get(HitRegion region) => region switch
        {
            HitRegion.Head => Head,
            HitRegion.Torso => Torso,
            HitRegion.Weak => Weak,
            _ => Legs,
        };

        /// <summary>How far into a body a shot still finds the weak spot (metres past where it went in).</summary>
        const float WeakReach = 6f;

        public bool WeakOpenTo(Vector3 dir) =>
            Weak.Radius > 0f && (WeakFacing.LengthSquared() < 0.01f || -Vector3.Dot(dir, WeakFacing) >= WeakMinCos);

        /// <summary>
        /// A sphere swept along a ray against this body: distance to where it meets the skin, or -1.
        /// It is a weak spot hit when the line goes through the weak spot from a side it is open to, even if
        /// the body capsules (rounder than the model) are met first.
        /// </summary>
        public float Sweep(Vector3 origin, Vector3 dir, float radius, float range, out HitRegion region)
        {
            region = HitRegion.None;
            float best = -1f;
            for (var r = HitRegion.Head; r <= HitRegion.Legs; r++)
            {
                float t = CapsuleMath.SphereSweep(origin, dir, radius, range, Get(r));
                if (t < 0f || (best >= 0f && t >= best)) continue;
                best = t;
                region = r;
            }
            if (Weak.Radius <= 0f) return best;
            float w = CapsuleMath.SphereSweep(origin, dir, radius, best >= 0f ? best + WeakReach : range, Weak);
            if (w < 0f) return best;
            if (WeakOpenTo(dir)) region = HitRegion.Weak;
            else if (best < 0f) region = HitRegion.Torso; // flesh all the same
            return best < 0f ? w : Math.Min(best, w);
        }

        public static HitboxFrame Lerp(in HitboxFrame a, in HitboxFrame b, float t) => new HitboxFrame
        {
            Tick = t < 1f ? a.Tick : b.Tick,
            Head = HitCapsule.Lerp(a.Head, b.Head, t),
            Torso = HitCapsule.Lerp(a.Torso, b.Torso, t),
            Legs = HitCapsule.Lerp(a.Legs, b.Legs, t),
            // A different weak spot opening is a switch, not a movement.
            Weak = a.WeakId == b.WeakId ? HitCapsule.Lerp(a.Weak, b.Weak, t) : b.Weak,
            WeakFacing = b.WeakFacing,
            WeakMinCos = b.WeakMinCos,
            WeakId = b.WeakId,
            ViewDir = Maths.Unit(Maths.Mix(a.ViewDir, b.ViewDir, t), b.ViewDir),
        };
    }

    /// <summary>
    /// Server-side ring buffer of a character's hitboxes, one frame per tick (default 60 = 1 s at 60 Hz).
    /// Lag compensation asks it for the pose a client saw: <c>Sample(tick, fraction)</c> blends the frames
    /// either side of the client's interpolation time exactly as Netcode's interpolation did. No allocations
    /// after construction.
    /// </summary>
    public sealed class HitboxHistory
    {
        public const int DefaultCapacity = 60;

        readonly HitboxFrame[] _frames;
        int _newestTick = int.MinValue;

        public HitboxHistory(int capacity = DefaultCapacity)
        {
            _frames = new HitboxFrame[capacity];
            for (int i = 0; i < capacity; i++) _frames[i].Tick = int.MinValue;
        }

        public int Capacity => _frames.Length;
        public int NewestTick => _newestTick;
        public bool IsEmpty => _newestTick == int.MinValue;

        int Slot(int tick) => (int)((uint)tick % (uint)_frames.Length);

        /// <summary>Store the frame for <c>frame.Tick</c>. Re-recording a tick overwrites it.</summary>
        public void Record(in HitboxFrame frame)
        {
            _frames[Slot(frame.Tick)] = frame;
            if (frame.Tick > _newestTick || IsEmpty) _newestTick = frame.Tick;
        }

        public bool TryGet(int tick, out HitboxFrame frame)
        {
            frame = _frames[Slot(tick)];
            return frame.Tick == tick;
        }

        /// <summary>Newest recorded tick at or before <paramref name="tick"/> (within capacity), if any.</summary>
        bool TryGetAtOrBefore(int tick, out HitboxFrame frame)
        {
            for (int i = 0; i < _frames.Length; i++)
                if (TryGet(tick - i, out frame)) return true;
            frame = default;
            return false;
        }

        /// <summary>
        /// The pose at time <c>tick - 1 + fraction</c> (Netcode's interpolation convention: fraction in (0, 1],
        /// 1 = exactly <paramref name="tick"/>). Times newer than the newest record clamp to it; missing ticks
        /// fall back to the nearest older record.
        /// </summary>
        public bool Sample(int tick, float fraction, out HitboxFrame frame)
        {
            frame = default;
            if (IsEmpty) return false;
            fraction = Maths.Clamp(fraction, 0f, 1f);
            if (tick > _newestTick)
            {
                tick = _newestTick;
                fraction = 1f;
            }
            if (!TryGetAtOrBefore(tick, out var to)) return false;
            if (to.Tick != tick || fraction >= 1f)
            {
                frame = to;
                return true;
            }
            if (!TryGet(tick - 1, out var from))
            {
                frame = to;
                return true;
            }
            frame = HitboxFrame.Lerp(from, to, fraction);
            return true;
        }

        /// <summary>View direction of the character at <paramref name="tick"/> (or the nearest older record).</summary>
        public Vector3 GetViewDirection(int tick)
        {
            return TryGetAtOrBefore(Math.Min(tick, _newestTick), out var f) ? f.ViewDir : new Vector3(0f, 0f, 1f);
        }
    }
}
