using System;
using System.Numerics;
using Sapien;

namespace NetLab
{
    /// <summary>One static box of the test zone (centre, half size, degrees: tipped by pitch, then turned by yaw).</summary>
    public struct NetLabBox { public Vector3 Centre, Half; public float Pitch, Yaw; }

    /// <summary>What a run looks like. </summary>
    public struct NetLabScene
    {
        public string Name;
        public int Players, Creatures;
        /// <summary>Players are split evenly over this many places.</summary>
        public int Places;
        /// <summary>How far players roam from their place (metres).</summary>
        public float Roam;

        /// <summary>A busy zone: groups of 20 fighting creatures and each other all over the map.</summary>
        public static NetLabScene Zone(int players) => new NetLabScene { Name = "zone", Players = players, Creatures = 300, Places = 10, Roam = 28f };
        /// <summary>The worst case: everyone in one square (city siege, world boss).</summary>
        public static NetLabScene Crowd(int players) => new NetLabScene { Name = "crowd", Players = players, Creatures = 100, Places = 1, Roam = 30f };
    }

    /// <summary>
    /// The test zone, 320 m square, made from a seed: walls, crates, towers to jump on and ramps. Plain numbers,
    /// so server and clients stand in exactly the same place.
    /// </summary>
    public static class NetLabMap
    {
        public const float Half = 160f;
        public const uint Seed = 20261222u;
        /// <summary>Another map in place of the test zone (box 0 the floor, 1 to 4 outer walls), and where its places are.</summary>
        public static System.Func<NetLabBox[]> OtherMap;
        public static System.Func<int, int, Vector3> OtherPlace;

        public static uint Next(ref uint s) { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; }
        public static float Unit(ref uint s) => (Next(ref s) & 0xFFFFFF) / 16777216f;
        public static float Range(ref uint s, float a, float b) => a + (b - a) * Unit(ref s);

        /// <summary>Centre of a place. With one place it is the middle of the map.</summary>
        public static Vector3 Place(int i, int places)
        {
            if (OtherPlace != null) return OtherPlace(i, places);
            if (places <= 1) return Vector3.Zero;
            float a = i * 6.2831853f / places, r = (i & 1) == 0 ? 115f : 65f;
            return new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r);
        }

        /// <summary>Where a player or creature starts: on the ground, clear of boxes.</summary>
        public static Vector3 Spawn(NetLabBox[] boxes, Vector3 around, float radius, uint seed)
        {
            uint s = seed * 2654435761u | 1u;
            for (int tries = 0; tries < 200; tries++)
            {
                float a = Range(ref s, 0f, 6.2831853f), r = radius * MathF.Sqrt(Unit(ref s));
                var p = around + new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r);
                bool free = Math.Abs(p.X) < Half - 3f && Math.Abs(p.Z) < Half - 3f;
                for (int i = 5; i < boxes.Length && free; i++)
                {
                    float reach = (new Vector2(boxes[i].Half.X, boxes[i].Half.Z)).Length() + 0.8f;
                    if ((new Vector2(p.X - boxes[i].Centre.X, p.Z - boxes[i].Centre.Z)).Length() < reach) free = false;
                }
                if (free) return p + new Vector3(0f, 0.05f, 0f);
            }
            return around + new Vector3(0f, 0.05f, 0f);
        }

        /// <summary>Box 0 is the floor (top at y = 0), 1 to 4 the outer walls.</summary>
        public static NetLabBox[] Build(int boxes = 600)
        {
            if (OtherMap != null) return OtherMap();
            var b = new NetLabBox[boxes + 5];
            b[0] = new NetLabBox { Centre = new Vector3(0f, -1f, 0f), Half = new Vector3(Half, 1f, Half) };
            b[1] = new NetLabBox { Centre = new Vector3(-Half, 10f, 0f), Half = new Vector3(1f, 10f, Half) };
            b[2] = new NetLabBox { Centre = new Vector3(Half, 10f, 0f), Half = new Vector3(1f, 10f, Half) };
            b[3] = new NetLabBox { Centre = new Vector3(0f, 10f, -Half), Half = new Vector3(Half, 10f, 1f) };
            b[4] = new NetLabBox { Centre = new Vector3(0f, 10f, Half), Half = new Vector3(Half, 10f, 1f) };
            uint s = Seed;
            for (int i = 5; i < b.Length; i++)
            {
                var at = new Vector3(Range(ref s, -150f, 150f), 0f, Range(ref s, -150f, 150f));
                float kind = Unit(ref s), yaw = Range(ref s, 0f, 360f);
                Vector3 h;
                float pitch = 0f;
                if (kind < 0.35f) h = new Vector3(Range(ref s, 0.4f, 1f), Range(ref s, 0.3f, 0.9f), Range(ref s, 0.4f, 1f));       // crates
                else if (kind < 0.7f) h = new Vector3(Range(ref s, 2f, 6f), Range(ref s, 1f, 2.5f), 0.25f);                        // walls
                else if (kind < 0.85f) h = new Vector3(Range(ref s, 1.5f, 4f), Range(ref s, 1.5f, 4f), Range(ref s, 1.5f, 4f));    // buildings
                else { h = new Vector3(1.6f, 0.2f, 4f); pitch = -Range(ref s, 12f, 32f); }                                        // ramps
                at.Y = pitch != 0f ? MathF.Sin(Maths.ToRadians * (-pitch)) * h.Z * 0.9f : h.Y;
                b[i] = new NetLabBox { Centre = at, Half = h, Yaw = yaw, Pitch = pitch };
            }
            return b;
        }
    }
}
