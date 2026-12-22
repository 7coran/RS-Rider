using System;

// Pure C#: nothing under Dungeon/Core may reference UnityEngine (Tests/DungeonCore runs it without Unity).
namespace Sapien.Dungeon
{
    /// <summary>
    /// A dungeon as its plan describes it, in metres (x east, y up, z north): boxes of air cut out of stone, blocks
    /// standing in them, slopes between floors, doors, and what each room is for. Written by
    /// Blender/envpipe/raid/export_unity.py; creatures read their ways, cover and hearing from it, so a changed
    /// plan needs no work here. Field names match the file.
    /// </summary>
    [Serializable]
    public sealed class DungeonPlan
    {
        [Serializable] public sealed class Room { public string name, kind, step; public int floor; public float y, high; public float[] rect; public bool hot; }
        [Serializable] public sealed class Air { public int room; public float[] lo, hi; }
        [Serializable] public sealed class Block { public string kind; public float[] lo, hi; public int place, number; }
        /// <summary>A slope from a (at height y0) to b (at y1), <see cref="wide"/> across, <see cref="high"/> of headroom.</summary>
        [Serializable] public sealed class Ramp { public float[] a, b; public float y0, y1, wide, high; }
        /// <summary>kind "door" = locked, opens for a key and stays open; "swing" = anybody opens it.</summary>
        [Serializable] public sealed class Door { public string kind; public float[] lo, hi; }
        /// <summary>A ladder: bottom and top standing places.</summary>
        [Serializable] public sealed class Ladder { public float[] a, b; }
        [Serializable] public sealed class Spot { public string room, what, name, kind; public float[] at; public float yaw; public int place, number; }
        [Serializable] public sealed class Lamp { public float[] at; public float reach; public int place, number; }
        /// <summary>A fixed round: x,z pairs on the room's floor.</summary>
        [Serializable] public sealed class Round { public string room; public float[] at, walk; public int place, number; }

        /// <summary>A stretch of a room: where nobody is shot at for running (<see cref="calm"/>), or where running is meant to be risky (<see cref="risky"/>).</summary>
        [Serializable] public sealed class Stretch { public string room; public float[] lo, hi; }

        public Room[] rooms = Array.Empty<Room>();
        public Air[] air = Array.Empty<Air>();
        public Block[] solid = Array.Empty<Block>();
        public Ramp[] ramps = Array.Empty<Ramp>();
        public Door[] gates = Array.Empty<Door>();
        public Ladder[] ladders = Array.Empty<Ladder>();
        public Spot[] loot = Array.Empty<Spot>(), ins = Array.Empty<Spot>(), exits = Array.Empty<Spot>(), levers = Array.Empty<Spot>(), guardian = Array.Empty<Spot>();
        public Lamp[] lamps = Array.Empty<Lamp>();
        public Round[] rounds = Array.Empty<Round>();
        public Stretch[] calm = Array.Empty<Stretch>(), risky = Array.Empty<Stretch>();
        public float seconds = 900f;

        public static bool In(Stretch[] all, float x, float y, float z)
        {
            foreach (var s in all) if (x >= s.lo[0] && x <= s.hi[0] && y >= s.lo[1] && y <= s.hi[1] && z >= s.lo[2] && z <= s.hi[2]) return true;
            return false;
        }

        /// <summary>How many ways a room can be furnished (0 = always the same). Whatever carries a number above 0 is there only while its room (<c>place</c>) is laid out that way.</summary>
        public int Arrangements(int room)
        {
            int most = 0;
            foreach (var b in solid) if (b.place == room && b.number > most) most = b.number;
            return most;
        }

        /// <summary>
        /// The dungeon as it is laid out in one run: <paramref name="numbers"/> has the arrangement of every room, from 1.
        /// Rooms, ways in and out and doors stay where they are; blocks, containers, lamps and rounds may differ.
        /// Null is every room as it was drawn (number 1).
        /// </summary>
        public DungeonPlan Arranged(int[] numbers)
        {
            if (numbers == null) { numbers = new int[rooms.Length]; Array.Fill(numbers, 1); }
            bool There(int place, int number) => number == 0 || place >= 0 && place < numbers.Length && numbers[place] == number;
            var p = (DungeonPlan)MemberwiseClone();
            p.solid = Array.FindAll(solid, b => There(b.place, b.number));
            p.loot = Array.FindAll(loot, s => There(s.place, s.number));
            p.guardian = Array.FindAll(guardian, s => There(s.place, s.number));
            p.lamps = Array.FindAll(lamps, l => There(l.place, l.number));
            p.rounds = Array.FindAll(rounds, r => There(r.place, r.number));
            return p;
        }

        public int RoomIndex(string name)
        {
            for (int i = 0; i < rooms.Length; i++) if (rooms[i].name == name) return i;
            return -1;
        }
    }
}
