using System;
using System.Collections.Generic;
using System.Numerics;

namespace Sapien.Twists
{
    /// <summary>Where water is. Asked every tick for everybody in the air, so it has to be cheap.</summary>
    public interface IWaters
    {
        /// <summary>The height of the water's surface above or below this spot, if there is water.</summary>
        bool Top(float x, float z, out float top);
    }

    /// <summary>
    /// Things that travel by the clock alone and are solid: carts, boats. Where they are follows from the tick, so a tick that is played again
    /// meets them where it met them first.
    /// </summary>
    public interface IMovers
    {
        /// <summary>The still world and what is near these feet on a tick. Only good until the same thread's next question.</summary>
        ISolids With(ISolids still, Vector3 feet, int tick);
        /// <summary>The same with all of them, for shots over any distance.</summary>
        ISolids All(ISolids still, int tick);
        /// <summary>Did somebody who stood here on a tick stand on one of them, and how far does it take them until the next?</summary>
        bool Under(ISolids still, Vector3 feet, int tick, out Vector3 moved);
    }

    /// <summary>
    /// What the movement rules need to know of a level beyond its solids: rails and water. Built once when the level loads and
    /// never changed, so any number of threads may ask. The order of the rails is part of the level: a rider's state names one by
    /// its number.
    /// </summary>
    public sealed class MoveScene
    {
        public static readonly MoveScene Empty = new(Array.Empty<Vector3[]>());
        const float Cell = 8f;

        struct Rail { public Vector3[] Points; public float[] Along; public float Length; }
        readonly struct Piece { public readonly int Rail, Part; public Piece(int rail, int part) { Rail = rail; Part = part; } }

        readonly Rail[] _rails;
        readonly Dictionary<long, Piece[]> _cells = new();
        public readonly IWaters Waters;
        /// <summary>What travels here and can be stood on, or null.</summary>
        public IMovers Movers { get; init; }

        /// <param name="rails">Lines to ride, each two points or more, at the height of the feet.</param>
        public MoveScene(IReadOnlyList<Vector3[]> rails, IWaters waters = null)
        {
            Waters = waters;
            if (rails.Count >= MoveTwistState.NoRail) throw new ArgumentException("Too many rails: " + rails.Count);
            _rails = new Rail[rails.Count];
            var cells = new Dictionary<long, List<Piece>>();
            for (int r = 0; r < rails.Count; r++)
            {
                var p = rails[r];
                if (p.Length < 2) throw new ArgumentException("A rail needs two points.");
                var along = new float[p.Length];
                for (int i = 1; i < p.Length; i++)
                {
                    float piece = Vector3.Distance(p[i - 1], p[i]);
                    if (!(piece > 0.01f)) throw new ArgumentException("Rail " + r + " has two points in one place.");
                    along[i] = along[i - 1] + piece;
                    // every cell the piece's box touches, one catch radius wider
                    Vector3 low = Vector3.Min(p[i - 1], p[i]) - new Vector3(MoveTwists.RailCatch), high = Vector3.Max(p[i - 1], p[i]) + new Vector3(MoveTwists.RailCatch);
                    for (int x = Floor(low.X); x <= Floor(high.X); x++)
                        for (int z = Floor(low.Z); z <= Floor(high.Z); z++)
                        {
                            if (!cells.TryGetValue(Key(x, z), out var list)) cells[Key(x, z)] = list = new();
                            list.Add(new Piece(r, i - 1));
                        }
                }
                _rails[r] = new Rail { Points = p, Along = along, Length = along[^1] };
            }
            foreach (var c in cells) _cells[c.Key] = c.Value.ToArray();
        }

        static int Floor(float v) => (int)MathF.Floor(v / Cell);
        static long Key(int x, int z) => (long)x << 32 | (uint)z;

        public int Rails => _rails.Length;
        public float Length(int rail) => _rails[rail].Length;

        /// <summary>The place and direction at <paramref name="along"/> metres from a rail's first point.</summary>
        public void At(int rail, float along, out Vector3 place, out Vector3 way)
        {
            ref readonly var r = ref _rails[rail];
            int i = 1;
            while (i < r.Points.Length - 1 && along > r.Along[i]) i++;
            Vector3 a = r.Points[i - 1], b = r.Points[i];
            float length = r.Along[i] - r.Along[i - 1];
            way = (b - a) / length;
            place = a + way * Maths.Clamp(along - r.Along[i - 1], 0f, length);
        }

        /// <summary>The nearest rail to somebody's feet, within reach sideways and just above or below.</summary>
        public bool Near(Vector3 feet, out int rail, out float along)
        {
            rail = -1; along = 0f;
            if (_rails.Length == 0 || !_cells.TryGetValue(Key(Floor(feet.X), Floor(feet.Z)), out var pieces)) return false;
            float best = MoveTwists.RailCatch * MoveTwists.RailCatch;
            foreach (var piece in pieces)
            {
                ref readonly var r = ref _rails[piece.Rail];
                Vector3 a = r.Points[piece.Part], ab = r.Points[piece.Part + 1] - a;
                float t = Maths.Clamp01(Vector3.Dot(feet - a, ab) / ab.LengthSquared());
                float off = (a + ab * t - feet).LengthSquared();
                if (off >= best) continue;
                best = off; rail = piece.Rail; along = r.Along[piece.Part] + t * (r.Along[piece.Part + 1] - r.Along[piece.Part]);
            }
            return rail >= 0;
        }
    }
}
