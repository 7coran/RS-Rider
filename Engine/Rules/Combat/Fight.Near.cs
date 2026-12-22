using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.Intrinsics;
using Sapien.Net;
using Sapien.Player;

namespace Sapien.Combat
{
    /// <summary>
    /// Who could be hit at all: around everybody a ball that holds every place they stood in within the rewind, kept side by side in
    /// memory and tested eight at a time. In a fight of two thousand a shot looks closely at the few on its way and at nobody else.
    /// Gives bodies in the order of <see cref="Bodies"/>, so nothing changes about who is hit.
    /// </summary>
    public sealed partial class Fight
    {
        const int Trail = MaxRewindTicks + 2;
        /// <summary>For the tests: look at everybody closely, to see that nothing is missed.</summary>
        internal static bool LookAtAll;

        /// <summary>Places with a reach, side by side in memory.</summary>
        internal sealed class Balls
        {
            public float[] X = new float[64], Y = new float[64], Z = new float[64], R = new float[64];
            public int Count;
            /// <summary>Always a multiple of eight.</summary>
            public void Room(int n)
            {
                if (X.Length >= n) return;
                int room = (n * 2 + 7) & ~7;
                Array.Resize(ref X, room); Array.Resize(ref Y, room); Array.Resize(ref Z, room); Array.Resize(ref R, room);
            }
            public void Set(int i, Vector3 at, float r) => (X[i], Y[i], Z[i], R[i]) = (at.X, at.Y, at.Z, r);
        }

        /// <summary>Everybody, in the order of <see cref="Bodies"/>.</summary>
        readonly Balls _around = new();
        Body[] _near = Array.Empty<Body>(), _wasId = Array.Empty<Body>();
        float[] _reach = Array.Empty<float>(), _slim = Array.Empty<float>();
        /// <summary>Whoever has a body one cannot walk through, by number: whose, half their width (0 = none) and their height.</summary>
        (Side side, int party, float wide, float tall)[] _solid = Array.Empty<(Side, int, float, float)>();
        readonly Vector3[][] _trail = new Vector3[Trail][];

        /// <summary>Gives everybody their volumes of this tick, and says around where they are.</summary>
        void Gather()
        {
            int n = Bodies.Count, ids = _byId.Count;
            if (_near.Length < n) _near = new Body[Math.Max(64, n * 2)];
            _around.Room(n);
            if (_reach.Length < ids)
            {
                int room = Math.Max(64, ids * 2);
                Array.Resize(ref _reach, room);
                Array.Resize(ref _slim, room);
                Array.Resize(ref _solid, room);
                Array.Resize(ref _wasId, room);
                for (int i = 0; i < Trail; i++) Array.Resize(ref _trail[i], room);
            }
            Each(n, _standing ??= Around);
            Array.Clear(_near, n, _near.Length - n);
            _around.Count = n;
        }
        Action<int> _standing;

        void Around(int i)
        {
            var b = Bodies[i];
            int id = b.Id, now = Tick % Trail;
            if (!b.Dead && b.Abroad == null) b.Stand(Tick);
            var feet = b.Feet;
            if (_wasId[id] != b)
            {
                _wasId[id] = b;
                _reach[id] = _slim[id] = 0f;
                foreach (var t in _trail) t[id] = feet;
            }
            _trail[now][id] = feet;
            _solid[id] = Solid(b);
            Vector3 low = feet, high = feet;
            foreach (var t in _trail) { var p = t[id]; low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
            // volumes of earlier ticks count too: it only grows
            float reach = _reach[id] = MathF.Max(_reach[id], Reach(b));
            _slim[id] = MathF.Max(_slim[id], Slim(b));
            var middle = (low + high) * 0.5f;
            _near[i] = b;
            _around.Set(i, middle + Vector3.UnitY, (high - low).Length() * 0.5f + reach);
        }

        /// <summary>How far its volumes go from a point one metre above its feet, and a hand more.</summary>
        static float Reach(Body b)
        {
            ref var s = ref b.Shape;
            float far = MathF.Max(MathF.Max(MathF.Abs(s.Head - 1f) + s.HeadRadius, MathF.Max(MathF.Abs(s.TorsoHigh - 1f), MathF.Abs(s.TorsoLow - 1f)) + s.TorsoRadius), MathF.Max(MathF.Abs(s.LegsLow - 1f), MathF.Abs(s.LegsHigh - 1f)) + s.LegsRadius);
            // on a slide everything comes down towards the feet
            far = MathF.Max(far, 1f + MathF.Max(s.HeadRadius, MathF.Max(s.TorsoRadius, s.LegsRadius)));
            if (b.Spot.Exists) far = MathF.Max(far, 1f + MathF.Abs(b.SpotLift) + (MathF.Max(b.Spot.A.Length(), b.Spot.B.Length()) + b.Spot.Radius) * b.SpotScale);
            return far + 0.1f;
        }

        /// <summary>How far its volumes go sideways from the line straight up from its feet, and a hand more.</summary>
        static float Slim(Body b)
        {
            ref var s = ref b.Shape;
            float far = MathF.Max(s.HeadRadius, MathF.Max(s.TorsoRadius, s.LegsRadius));
            if (b.Spot.Exists) far = MathF.Max(far, (MathF.Max(Flat(b.Spot.A), Flat(b.Spot.B)) + b.Spot.Radius) * b.SpotScale);
            return far + 0.1f;
        }
        static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);

        /// <summary>Seen from above, did it stand on the line at that moment? Asked before its volumes, which are far apart in memory.</summary>
        bool OnLine(Body b, int tick, float fraction, Vector3 from, Vector3 way, float far, float radius)
        {
            if (tick > Tick) (tick, fraction) = (Tick, 1f);
            if (LookAtAll || Tick - tick >= Trail - 1) return true;
            var at = Vector3.Lerp(_trail[(tick + Trail - 1) % Trail][b.Id], _trail[tick % Trail][b.Id], fraction) - from;
            float flat = way.X * way.X + way.Z * way.Z, along = flat < 1e-6f ? 0f : Math.Clamp((at.X * way.X + at.Z * way.Z) / flat, 0f, far), wide = _slim[b.Id] + radius;
            float x = at.X - way.X * along, z = at.Z - way.Z * along;
            return x * x + z * z <= wide * wide;
        }

        (Side, int, float, float) Solid(Body b)
        {
            if (b.Dead || b.Twist.Down || b.Side is not (Side.Players or Side.Monsters) || b.Seat != null && b.Seat.State.Skills.IsStealthed(Tick)) return default;
            var (wide, tall) = b.Wide > 0f ? (b.Wide, b.Tall) : Bystanders.Build(b.Kind);
            return (b.Side, b.Party, wide, tall);
        }

        /// <summary>Who is in a player's way: creatures, and in a dungeon players of another party, where they stood when the player gave this input.</summary>
        /// <param name="at">The player's feet.</param>
        public void Beside(Body who, in PlayerInput input, Vector3 at, ref Bystanders near)
        {
            near.Clear();
            var (tick, part) = Bystanders.Moment(in input);
            if (tick <= 0 || tick > Tick) (tick, part) = (Tick, 255);
            if (tick < Tick - MaxRewindTicks) (tick, part) = (Tick - MaxRewindTicks, 255);
            int strangers = who.Seat.Party;
            var all = new Along(this, at, default, 0f, Bystanders.Around);
            while (all.Next())
            {
                var b = all.Now;
                if (b == who || _solid.Length <= b.Id) continue;
                var (side, party, wide, tall) = _solid[b.Id];
                if (wide <= 0f || side == Side.Players && (strangers == 0 || party == strangers)) continue;
                near.Add(b.Id, _trail[(tick + Trail - 1) % Trail][b.Id], _trail[tick % Trail][b.Id], part, wide, tall, at);
            }
        }

        void Forget(Body b) { int i = Array.IndexOf(_near, b, 0, _around.Count); if (i >= 0) (_near[i], _around.R[i]) = (null, float.NegativeInfinity); }

        /// <summary>Walks everybody near a line, or near a point when it has no length.</summary>
        ref struct Along
        {
            readonly Fight _f;
            Line _line;
            public Body Now;
            /// <summary>Shorten it once something is hit.</summary>
            public float Far { set => _line.Far = value; }
            public readonly Vector3 Way => _line.Way;
            public Along(Fight f, Vector3 from, Vector3 way, float far, float wide) { (_f, _line, Now) = (f, new Line(f._around, from, way, far, wide), null); }
            public bool Next()
            {
                while (_line.Next()) if ((Now = _f._near[_line.Now]) != null) return true;
                return false;
            }
        }

        /// <summary>Walks the numbers of all balls that a line of some width touches, lowest first.</summary>
        internal struct Line
        {
            readonly Balls _balls;
            readonly Vector3 _from;
            public readonly Vector3 Way;
            readonly float _wide;
            public float Far;
            int _at;
            uint _hits;
            public int Now;

            public Line(Balls balls, Vector3 from, Vector3 way, float far, float wide) { (_balls, _from, Way, Far, _wide, _at, _hits, Now) = (balls, from, way, far, LookAtAll ? 1e6f : wide, 0, 0, 0); }

            public bool Next()
            {
                while (_hits == 0)
                {
                    if (_at >= _balls.Count) return false;
                    Eight();
                }
                Now = _at - 8 + BitOperations.TrailingZeroCount(_hits);
                _hits &= _hits - 1;
                return true;
            }

            void Eight()
            {
                nuint i = (nuint)_at;
                _at += 8;
                var dx = Vector256.LoadUnsafe(ref _balls.X[0], i) - Vector256.Create(_from.X);
                var dy = Vector256.LoadUnsafe(ref _balls.Y[0], i) - Vector256.Create(_from.Y);
                var dz = Vector256.LoadUnsafe(ref _balls.Z[0], i) - Vector256.Create(_from.Z);
                var wide = Vector256.LoadUnsafe(ref _balls.R[0], i) + Vector256.Create(_wide);
                var along = dx * Vector256.Create(Way.X) + dy * Vector256.Create(Way.Y) + dz * Vector256.Create(Way.Z);
                // the nearest point of the line
                var on = Vector256.Min(Vector256.Max(along, Vector256<float>.Zero), Vector256.Create(Far));
                dx -= on * Vector256.Create(Way.X);
                dy -= on * Vector256.Create(Way.Y);
                dz -= on * Vector256.Create(Way.Z);
                _hits = Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(dx * dx + dy * dy + dz * dz, wide * wide) & Vector256.GreaterThan(wide, Vector256<float>.Zero));
                if (_at > _balls.Count) _hits &= 0xFFu >> (_at - _balls.Count);
            }
        }
    }
}
