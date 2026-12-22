using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Sapien.Guild
{
    [InlineArray(Size)] public struct ChamberBytes { public const int Size = Expedition.Crews * Expedition.Depth; byte _first; }
    [InlineArray(Expedition.Crews)] public struct CrewBytes { byte _first; }

    /// <summary>An expedition as those who take part are told of it, in plain numbers. <see cref="State"/> Gathering with no <see cref="People"/>: none.</summary>
    public struct DepthsNews
    {
        public Expedition.Stand State;
        public byte People;
        /// <summary>The crew this player is counted with, by the way they stand in.</summary>
        public byte Mine;
        public short FallsLeft;
        /// <summary>The tick the time is up, or, when it is over, the tick everybody is taken home.</summary>
        public int Ends;
        public CrewBytes Done, Crew;
        /// <summary>What each chamber asks (<see cref="Chamber"/>), crew after crew.</summary>
        public ChamberBytes Asks;

        public readonly bool Under => State != Expedition.Stand.Gathering;
        /// <summary>The way into a chamber stands open: the crew beside has come as far.</summary>
        public readonly bool In(int crew, int depth) => Under && (Done[crew] > depth || Done[crew] == depth && (depth == 0 || Done[(crew + 1) % Expedition.Crews] >= depth));
        public readonly bool Out(int crew, int depth) => Under && Done[crew] > depth;
    }

    /// <summary>
    /// Where an expedition goes: three ways side by side deep under everything, four chambers each, with a passage across after every chamber,
    /// in which people change crews. Boxes alone, until it is built. Server and player work it out for themselves.
    /// </summary>
    public static class Depths
    {
        /// <summary>Its own zero: as deep as the undercroft and far to the side of it, where nothing else is.</summary>
        public static readonly Vector3 Origin = new(3000f, -200f, 0f);
        /// <summary>Metres from one way to the next, and from one chamber to the next; half a chamber's width; the passage's depth; how high.</summary>
        public const float Aside = 80f, Along = 72f, Half = 32f, Passage = 8f, High = 20f, DoorWide = 8f, DoorHigh = 6f;
        /// <summary>What has to be carried up in a chamber to climb.</summary>
        public const float Ledge = 3.8f;

        public readonly record struct Box(Vector3 Low, Vector3 High);

        public static bool Within(in Vector3 at) => at.X > Origin.X - 500f && at.Y < Origin.Y + 60f;
        public static float X(int crew) => (crew - 1) * Aside;
        /// <summary>The middle of a chamber's floor, in the world.</summary>
        public static Vector3 Middle(int crew, int depth) => Origin + new Vector3(X(crew), 0f, depth * Along + Passage + Half);
        /// <summary>Where lamps hang: four high up in every chamber, one over every way through a passage.</summary>
        public static IEnumerable<Vector3> Lamps()
        {
            for (int c = 0; c < Expedition.Crews; c++)
                for (int d = 0; d <= Expedition.Depth; d++)
                {
                    yield return Origin + new Vector3(X(c), 7f, d * Along + Passage / 2f);
                    if (d < Expedition.Depth) for (int i = 0; i < 4; i++) yield return Middle(c, d) + new Vector3(i % 2 == 0 ? -16f : 16f, 9f, i < 2 ? -16f : 16f);
                }
        }
        /// <summary>A place in the passage before a chamber, for the n-th to stand; depth <see cref="Expedition.Depth"/> is the end.</summary>
        public static Vector3 Before(int crew, int depth, int n) => Origin + new Vector3(X(crew) + (n % 12 - 5.5f) * 2f, 0.05f, depth * Along + 2.5f + n / 12 % 3 * 1.8f);
        /// <summary>Whose way somebody is in: the nearest.</summary>
        public static int CrewAt(in Vector3 at) => Math.Clamp((int)MathF.Round((at.X - Origin.X) / Aside) + 1, 0, Expedition.Crews - 1);
        /// <summary>Which chamber somebody stands in, or -1 in a passage.</summary>
        public static int DepthAt(in Vector3 at)
        {
            float z = at.Z - Origin.Z;
            int d = (int)MathF.Floor(z / Along);
            return d >= 0 && d < Expedition.Depth && z - d * Along > Passage + 0.5f && MathF.Abs(at.X - Origin.X - X(CrewAt(at))) < Half ? d : -1;
        }

        static Box Of(float x0, float y0, float z0, float x1, float y1, float z1) => new(new(x0, y0, z0), new(x1, y1, z1));

        /// <summary>Floor, ceiling and walls with gaps for the doors, from <see cref="Origin"/>.</summary>
        public static List<Box> Stone()
        {
            const float wide = Aside + Half + 6f, end = Expedition.Depth * Along + Passage;
            var all = new List<Box>
            {
                Of(-wide, -1f, -1f, wide, 0f, end + 1f), Of(-wide, High, -1f, wide, High + 1f, end + 1f),
                Of(-wide, 0f, -1f, wide, High, 0f), Of(-wide, 0f, end, wide, High, end + 1f),
                Of(-wide - 1f, 0f, -1f, -wide, High, end + 1f), Of(wide, 0f, -1f, wide + 1f, High, end + 1f),
            };
            for (int d = 0; d < Expedition.Depth; d++)
            {
                float z0 = d * Along + Passage, z1 = (d + 1) * Along;
                foreach (float z in new[] { z0, z1 - 0.5f })
                {
                    float x = -wide;
                    for (int c = 0; c < Expedition.Crews; c++) { all.Add(Of(x, 0f, z, X(c) - DoorWide / 2f, High, z + 0.5f)); all.Add(Of(X(c) - DoorWide / 2f, DoorHigh, z, X(c) + DoorWide / 2f, High, z + 0.5f)); x = X(c) + DoorWide / 2f; }
                    all.Add(Of(x, 0f, z, wide, High, z + 0.5f));
                }
                for (int c = 0; c < Expedition.Crews; c++) { all.Add(Of(X(c) - Half - 1f, 0f, z0, X(c) - Half, High, z1)); all.Add(Of(X(c) + Half, 0f, z0, X(c) + Half + 1f, High, z1)); }
            }
            return all;
        }

        public static Box Door(int crew, int depth, bool back)
        {
            float z = back ? (depth + 1) * Along - 0.45f : depth * Along + Passage + 0.05f;
            return Of(X(crew) - DoorWide / 2f, 0f, z, X(crew) + DoorWide / 2f, DoorHigh, z + 0.4f);
        }

        /// <summary>What stands in a chamber: a ledge to carry things up to, or cover round an open middle. A giant wants all the room.</summary>
        public static List<Box> Things(int crew, int depth, Chamber asks)
        {
            var all = new List<Box>();
            if (asks == Chamber.Giant) return all;
            var m = Middle(crew, depth) - Origin;
            if (asks == Chamber.Climb) all.Add(Of(m.X - 6f, 0f, m.Z - 6f, m.X + 6f, Ledge, m.Z + 6f));
            for (int i = 0; i < 9; i++)
            {
                uint h = (uint)(crew * 97 + depth * 31 + i) * 2654435761u;
                h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
                float turn = (i + (h & 255) / 512f) * MathF.Tau / 9f, far = 14f + (h >> 8 & 255) / 255f * 11f, half = 0.8f + (h >> 16 & 255) / 255f * 1.4f, high = asks == Chamber.Climb && i % 3 == 0 ? 2.4f : 1.2f + (h >> 24) / 255f * 1.6f;
                float x = m.X + MathF.Sin(turn) * far, z = m.Z + MathF.Cos(turn) * far;
                all.Add(Of(x - half, 0f, z - half, x + half, high, z + half));
            }
            return all;
        }
    }
}
