using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.Twists;
using Sapien.World;

namespace Sapien.City
{
    /// <summary>
    /// The solid side of a city's carts, coaches and boats: where each stands on the street or lies on the water, and what of it one bumps into or
    /// stands on. The game draws them at the same places. The shapes follow the models of Blender/city/moving.py; whoever changes one changes both.
    /// </summary>
    public sealed class Vehicles : ClockSolids, IMovers
    {
        /// <summary>What a cart carries and a barge has on deck, by the vehicle's number.</summary>
        public const int CartLoads = 3, BargeLoads = 3;
        /// <summary>From the middle of a coach to its axles, and how far the middle lies behind its place on the way.</summary>
        public const float CoachBack = -1.25f, CoachFront = 1.45f, CoachBehind = 0.7f;
        /// <summary>From a cart's place on the way to its horse and back to its axle; the horses of a coach, from its middle.</summary>
        public const float CartHorse = 2.6f, CartAxle = -0.4f, CoachHorses = 3.2f;

        public readonly Traffic Traffic;
        readonly ISolids _still;
        readonly float _water;

        public Vehicles(CityData city, ISolids still, float water) : this(new Traffic(city), still, water) { }

        Vehicles(Traffic traffic, ISolids still, float water) : base(Shapes(), Kinds(traffic)) => (Traffic, _still, _water) = (traffic, still, water);

        static int[] Kinds(Traffic traffic)
        {
            var kinds = new int[traffic.Count];
            for (int i = 0; i < kinds.Length; i++)
            {
                var of = traffic.Of(i);
                kinds[i] = of.Kind switch { "cart" => IsCoach(of) ? 1 : 0, "boat" => 2, "barge" => 4 + i % BargeLoads, _ => 3 };
            }
            return kinds;
        }

        public static bool IsCoach(Mover of) => of.Name.StartsWith("Coach", StringComparison.Ordinal);

        // ---------------------------------------------------------------- where they are

        protected override bool Work(int thing, int tick, out Frame at)
        {
            var ride = Traffic.Where(thing, tick);
            var of = Traffic.Of(thing);
            at = default;
            if (ride.Away) return false;
            var way = Maths.Turn(ride.Yaw, Vector3.UnitZ);
            if (of.Kind != "cart")
            {
                // it rolls and dips a little with the swell
                double swell = tick / 60.0 + thing * 1.7;
                var ahead = Maths.Look(ride.Yaw, 1.2f * (float)Math.Sin(swell * 0.9));
                var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ahead) + Vector3.UnitY * (0.03f * (float)Math.Sin(swell * 1.3)));
                at = new(right, Vector3.Cross(ahead, right), ahead, Whole(new(ride.At.X, _water + 0.05f * (float)Math.Sin(swell * 1.1), ride.At.Z)));
                return true;
            }
            bool coach = IsCoach(of);
            var middle = ride.At - way * CoachBehind;
            Vector3 back = coach ? middle + way * CoachBack : ride.At + way * CartAxle, front = coach ? middle + way * CoachFront : ride.At + way * CartHorse;
            back.Y = Street(back);
            front.Y = Street(front);
            var on = Vector3.Normalize(front - back);
            var side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, on));
            at = new(side, Vector3.Cross(on, side), on, Whole(coach ? back - on * CoachBack : back));
            return true;
        }

        /// <summary>To whole millimetres, like players' places: else whoever stands on a deck would creep along it by what is rounded off.</summary>
        static Vector3 Whole(Vector3 v) => new(MathF.Round(v.X * 1000f) / 1000f, MathF.Round(v.Y * 1000f) / 1000f, MathF.Round(v.Z * 1000f) / 1000f);

        /// <summary>
        /// The street at a spot of the way. The way goes straight where a bridge arches, up to 3.5 m under its crown and through what holds it up:
        /// where the street isn't close to the way, a second look starts higher.
        /// </summary>
        public float Street(Vector3 at)
        {
            bool near = _still.Ray(at + Vector3.UnitY * 1.5f, -Vector3.UnitY, 3f, out var low);
            if (near && MathF.Abs(low.Point.Y - at.Y) < 0.8f) return low.Point.Y;
            return _still.Ray(at + Vector3.UnitY * 5f, -Vector3.UnitY, 5f, out var high) ? high.Point.Y : near ? low.Point.Y : at.Y;
        }

        // ---------------------------------------------------------------- what they are made of: x to the right, y up, z ahead

        static Shape[][] Shapes()
        {
            var cart = new List<Shape> { Box(-0.76f, 0.76f, 0.3f, 1.46f, -1.2f, 1.2f), Box(-0.55f, 0.55f, 1.46f, 1.72f, -1.1f, 0.7f, Surface.Cloth), Box(-0.55f, 0.55f, 0.8f, 1.1f, 1.2f, 2f) };
            Wheels(cart, 0f, 0.82f, 0.7f);
            Horse(cart, 0f, CartHorse - CartAxle);

            var coach = new List<Shape>
            {
                Box(-0.66f, 0.66f, 0.8f, 2.24f, -1.15f, 1.15f), Box(-0.6f, 0.6f, 0.35f, 0.85f, -1.5f, 1.8f), Box(-0.5f, 0.5f, 0.8f, 1.45f, 1.15f, 1.9f), Box(-0.45f, 0.45f, 0.8f, 1.15f, 1.9f, 2.3f),
                Box(-0.25f, 0.25f, 2.24f, 2.59f, -0.75f, 0.05f),
            };
            Wheels(coach, CoachBack, 0.8f, 0.62f);
            Wheels(coach, CoachFront, 0.8f, 0.45f);
            Horse(coach, -0.5f, CoachHorses);
            Horse(coach, 0.5f, CoachHorses);

            var rowing = new List<Shape>();
            Hull(rowing, 5.4f, -0.32f);

            var fishing = new List<Shape> { Box(-0.09f, 0.09f, -0.2f, 6.9f, 0.51f, 0.69f), Box(-0.5f, 0.5f, -0.2f, 0.25f, -2.8f, -1.8f, Surface.Cloth) };
            Hull(fishing, 8.2f, -0.5f);

            return Array.ConvertAll(new[] { cart, coach, rowing, fishing, Barge(0), Barge(1), Barge(2) }, s => s.ToArray());
        }

        static List<Shape> Barge(int load)
        {
            float l = load switch { 0 => 15f, 1 => 18f, _ => 13f };
            var s = new List<Shape>();
            Hull(s, l, -0.6f, false);
            s.Add(Box(-1.6f, 1.6f, 0.5f, 0.66f, l * -0.33f, l * 0.33f));
            s.Add(Box(-0.11f, 0.11f, 0f, 5.2f, l * 0.305f - 0.11f, l * 0.305f + 0.11f));                                   // the mast
            s.Add(Rod(new(0f, 4.6f, l * 0.31f), new(0f, 2.6f, l * -0.28f), 0.08f));                                       // the boom
            if (load == 0) for (int i = 0; i < 10; i++) s.Add(Box((i & 1) * 1.5f - 1.35f, (i & 1) * 1.5f - 0.15f, 0.66f, 1.66f, i / 2 * 1.7f - 4.2f, i / 2 * 1.7f - 3f));
            else if (load == 1)
                s.Add(Loft(Surface.Cloth, new[] { l * -0.3f, l * 0.3f }, z => new Vector3[] { new(-1.55f, 0.6f, z), new(-1.3f, 1.46f, z), new(-0.7f, 2.01f, z), new(0f, 2.16f, z), new(0.7f, 2.01f, z), new(1.3f, 1.46f, z), new(1.55f, 0.6f, z) }));
            else for (int i = 0; i < 8; i++) s.Add(Box(i / 4 * 1.2f - 0.95f, i / 4 * 1.2f - 0.25f, 0.66f, 1.36f, i % 4 * 1.7f - 3.38f, i % 4 * 1.7f - 2.62f, Surface.Cloth));
            return s;
        }

        /// <summary>An open boat of a length, its keel at a height: a floor low down and a side to the left and right. The same curves as the model's.</summary>
        static void Hull(List<Shape> into, float length, float keel, bool benches = true)
        {
            const int Parts = 10;
            float half = length * 0.16f, deep = length * 0.15f;
            float Round(float z) => MathF.Abs(2f * z / length);
            float Wide(float z) => half * (1f - MathF.Pow(Round(z), 2.6f)) + 0.03f;
            float Up(float z, float u) => keel + MathF.Pow(u, 1.4f) * deep * (1f + 0.5f * Round(z) * Round(z)) + (1f - u) * deep * 0.5f * MathF.Pow(Round(z), 4f);
            const float Low = 0.35f, Out = 0.561f; // the floor lies a third up the side; Out = Low ^ 0.55
            var along = new float[Parts + 1];
            for (int i = 0; i <= Parts; i++) along[i] = length * ((float)i / Parts - 0.5f);
            into.Add(Loft(Surface.Wood, along, z => new Vector3[]
            {
                new(-Wide(z) * Out, Up(z, Low), z), new(Wide(z) * Out, Up(z, Low), z), new(Wide(z) * 0.2f, Up(z, 0f) - 0.05f, z), new(-Wide(z) * 0.2f, Up(z, 0f) - 0.05f, z),
            }));
            for (int s = -1; s <= 1; s += 2)
            {
                float side = s;
                into.Add(Loft(Surface.Wood, along, z =>
                {
                    float w = Wide(z), low = Up(z, Low), rim = Up(z, 1f);
                    return new Vector3[] { new(side * w * Out * 0.9f, low - 0.02f, z), new(side * (w - 0.02f), rim, z), new(side * (w + 0.06f), rim, z), new(side * (w * Out + 0.08f), low - 0.08f, z) };
                }));
            }
            if (!benches) return;
            for (int i = -1; i <= 1; i++)
            {
                float z = i * 0.2f * length, w = (Wide(z) - 0.03f) * 0.92f;
                into.Add(Box(-w, w, keel + deep * 0.72f, keel + deep * 0.78f, z - 0.13f, z + 0.13f));
            }
        }

        static void Wheels(List<Shape> into, float z, float aside, float r)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * aside;
                into.Add(Loft(Surface.Wood, new[] { -0.05f, 0.05f }, t =>
                {
                    var ring = new Vector3[8];
                    for (int k = 0; k < 8; k++) { var (sin, cos) = MathF.SinCos((k + 0.5f) * MathF.PI / 4f); ring[k] = new(x + t, r + r * cos, z + r * sin); }
                    return ring;
                }));
            }
        }

        /// <summary>A draught horse in harness, solid down to the street so that nobody slides under it.</summary>
        static void Horse(List<Shape> into, float x, float z)
        {
            into.Add(Box(x - 0.32f, x + 0.32f, 0.1f, 1.55f, z - 1.15f, z + 0.85f, Surface.Cloth));
            into.Add(Loft(Surface.Cloth, new[] { z + 0.7f, z + 1.45f }, t =>
            {
                float up = t > z + 1f ? 0.35f : 0f;
                return new Vector3[] { new(x - 0.16f, 1.1f + up, t), new(x - 0.16f, 1.8f + up, t), new(x + 0.16f, 1.8f + up, t), new(x + 0.16f, 1.1f + up, t) };
            }));
        }

        static Shape Box(float x0, float x1, float y0, float y1, float z0, float z1, Surface of = Surface.Wood) =>
            Loft(of, new[] { z0, z1 }, z => new Vector3[] { new(x0, y0, z), new(x0, y1, z), new(x1, y1, z), new(x1, y0, z) });

        static Shape Rod(Vector3 a, Vector3 b, float r) => Loft(Surface.Wood, new[] { a.Z, b.Z }, z =>
        {
            var at = MathF.Abs(z - a.Z) < MathF.Abs(z - b.Z) ? a : b;
            return new Vector3[] { at + new Vector3(-r, -r, 0f), at + new Vector3(-r, r, 0f), at + new Vector3(r, r, 0f), at + new Vector3(r, -r, 0f) };
        });

        /// <summary>A closed skin over rings one after the other, each with as many corners; the first and last must be convex.</summary>
        static Shape Loft(Surface of, float[] along, Func<float, Vector3[]> ring)
        {
            var points = new List<Vector3>(); var corners = new List<int>();
            foreach (float t in along) points.AddRange(ring(t));
            int n = points.Count / along.Length, last = points.Count - n;
            for (int i = 0; i < last; i += n)
                for (int k = 0; k < n; k++)
                {
                    int a = i + k, b = i + (k + 1) % n;
                    corners.AddRange(new[] { a, b, b + n, a, b + n, a + n });
                }
            for (int k = 2; k < n; k++) { corners.AddRange(new[] { 0, k, k - 1 }); corners.AddRange(new[] { last, last + k - 1, last + k }); }
            var p = points.ToArray(); var c = corners.ToArray();
            // clockwise seen from outside, whichever way round the rings were given
            float volume = 0f;
            for (int i = 0; i < c.Length; i += 3) volume += Vector3.Dot(p[c[i]], Vector3.Cross(p[c[i + 1]], p[c[i + 2]]));
            if (volume < 0f) for (int i = 0; i < c.Length; i += 3) (c[i + 1], c[i + 2]) = (c[i + 2], c[i + 1]);
            return new(of, p, c);
        }
    }
}
