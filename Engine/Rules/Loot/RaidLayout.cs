using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using Sapien.Net;
using Sapien.World;
using Sapien.Zone;

namespace Sapien.Loot
{
    /// <summary>Something of an extraction dungeon that E works on. Which one of its kind is said by <see cref="Index"/>.</summary>
    public struct RaidThing
    {
        public InteractKind Kind;
        public int Index;
        public Vector3 At;
        public float Yaw, Radius;
    }

    /// <summary>One way out, and what makes it unlike the others.</summary>
    public sealed class RaidExit
    {
        public string Name = "";
        public Vector3 At;
        public float Yaw;
        /// <summary>Seconds to stay here before it lets the player out; with a sworn stranger's help (0 = no difference).</summary>
        public float Seconds = 6f, TogetherSeconds;
        /// <summary>Only for players who came in at this end.</summary>
        public RaidSide Side;
        /// <summary>Rings a bell when somebody starts to leave, heard so far (metres).</summary>
        public float HeardWithin;
        /// <summary>Too narrow for a pack; with one on, E sends one find ahead instead.</summary>
        public bool NoPack;
        /// <summary>Works only while the machine runs.</summary>
        public bool NeedsLever;
        /// <summary>Works only at these times of the run, in seconds. Empty = always.</summary>
        public (float from, float stays)[] Windows = Array.Empty<(float, float)>();
        public int Fare;
        public float Chance = 1f;

        public ExitOdds Odds => new(Side, !NoPack && !NeedsLever && Windows.Length == 0 && Fare == 0, Chance);

        public bool InTime(float run)
        {
            if (Windows.Length == 0) return true;
            foreach (var (from, stays) in Windows) if (run >= from && run < from + stays) return true;
            return false;
        }
    }

    /// <summary>
    /// An extraction dungeon as its level file describes it: rooms, ways in and out, everything to search or to use. The same on the
    /// server and in every player's game, and it never changes; what does is in <see cref="RaidScene"/>.
    /// A thing's place in its list is what it is called in what is sent.
    /// </summary>
    public sealed class RaidLayout
    {
        public sealed class Room
        {
            public string Name = "";
            public (Vector3 lo, Vector3 hi)[] Boxes = Array.Empty<(Vector3, Vector3)>();
            public int Arrangements = 1;
            /// <summary>Where a task puts its thing, and the way it faces.</summary>
            public Vector4 Spot;
        }

        public sealed class Container
        {
            public RaidSpot Spot;
            /// <summary>Where it stands in each arrangement of its room, from the first: x, y, z and the way it faces.</summary>
            public Vector4[] Poses = Array.Empty<Vector4>();
            public string Prompt = "";
        }

        public struct Lamp
        {
            public Vector3 At;
            public float Reach;
            /// <summary>Its cord, or -1: nobody can put it out.</summary>
            public int Cord;
            /// <summary>Hangs in one arrangement of its room only (0 = in all).</summary>
            public int Room, Number;
        }

        public enum Stuff : byte { Wood, Clay, Iron }

        /// <summary>A crate, a pot, a pew: it stands in one arrangement of its room (0 = in all) until somebody breaks it.</summary>
        public struct Breakable
        {
            public Vector3 Low, High;
            public int Room, Number;
            public Stuff Of;
            /// <summary>Staves and hoops, not boards.</summary>
            public bool Barrel;
            /// <summary>May hold something.</summary>
            public bool Holds;
            public readonly Vector3 Middle => (Low + High) / 2f;
            public readonly float Tough => Of == Stuff.Wood ? 30f : 8f;
        }

        public struct Startle { public RaidAlarm What; public Vector3 At; public float Reach, Rest; }
        public struct Door { public ushort Key; public string Name; public Vector3 At, Low, High; }

        /// <summary>Reach the server allows over a thing's radius, and at a Locker or with a giver.</summary>
        public const float Slack = 1.25f, LockerSlack = 3f, GiverSlack = 4f;
        public const int MostCords = 64;

        public string Name = "";
        public Vector3 Low, High;
        /// <summary>Seconds until the tide (0 = never), in which others may follow the first one in, and the machine runs.</summary>
        public float Seconds, JoinSeconds, LeverSeconds = 150f;
        public int MostPlayers;
        public Room[] Rooms = Array.Empty<Room>();
        public Container[] Containers = Array.Empty<Container>();
        public RaidExit[] Exits = Array.Empty<RaidExit>();
        public (Vector3 at, float yaw, RaidSide side)[] WaysIn = Array.Empty<(Vector3, float, RaidSide)>();
        public Door[] Doors = Array.Empty<Door>();
        public Lamp[] Lamps = Array.Empty<Lamp>();
        public (Vector3 at, float yaw)[] Cords = Array.Empty<(Vector3, float)>();
        public Startle[] Startles = Array.Empty<Startle>();
        /// <summary>In the order of the level's file, so that a number means the same on every machine.</summary>
        public Breakable[] Breakables = Array.Empty<Breakable>();
        public bool Stands(in Breakable b, int seed) => b.Number == 0 || ArrangementOf(seed, b.Room) == b.Number;
        public Vector3? Lever;

        // ---- in front of it
        public Vector3 Gate, Locker, Outside;
        public float OutsideYaw;
        public Vector3[] Givers = Array.Empty<Vector3>();

        // ---------------------------------------------------------------- from a level

        /// <param name="origin">Where the dungeon's own zero lies in the world.</param>
        public static RaidLayout From(IReadOnlyList<Place> places, Vector3 origin)
        {
            var l = new RaidLayout();
            List<Room> rooms = new(); List<Container> containers = new(); List<RaidExit> exits = new(); List<(Vector3, float, RaidSide)> ways = new();
            List<Door> doors = new(); List<Lamp> lamps = new(); List<(Vector3, float)> cords = new(); List<Startle> startles = new();
            var cordOf = new Dictionary<string, int>();
            JsonElement raid = default;
            foreach (var p in places)
            {
                if (p.Kind == "raid") (l.Name, raid) = (p.Name, p.Data ?? default);
                if (p.Kind == "cord") { cordOf[p.Building] = cords.Count; cords.Add((p.At + origin, p.Yaw)); }
                if (p.Kind != "room") continue;
                float[] b = Row(p.Data, "boxes");
                var r = new Room { Name = p.Name, Boxes = new (Vector3, Vector3)[b.Length / 6], Arrangements = Math.Max(1, (int)Number(p.Data, "arrangements", 1f)) };
                for (int i = 0; i < r.Boxes.Length; i++) r.Boxes[i] = (new Vector3(b[i * 6], b[i * 6 + 1], b[i * 6 + 2]) + origin, new Vector3(b[i * 6 + 3], b[i * 6 + 4], b[i * 6 + 5]) + origin);
                rooms.Add(r);
            }
            if (raid.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("The level has no place of kind raid");
            int RoomOf(string name) => rooms.FindIndex(r => r.Name == name);
            RaidSide SideOf(Place p) => Word(p.Data, "side") switch { "sea" => RaidSide.Sea, "church" => RaidSide.Church, _ => RaidSide.Any };
            float[] boat = Row(raid, "boat"), lo = Row(raid, "lo"), hi = Row(raid, "hi");
            (l.Seconds, l.JoinSeconds, l.LeverSeconds, l.MostPlayers) = (Number(raid, "seconds", 0f), Number(raid, "join", 0f), Number(raid, "winch", 150f), (int)Number(raid, "players", 0f));
            (l.Low, l.High) = (new Vector3(lo[0], lo[1], lo[2]) - new Vector3(2f) + origin, new Vector3(hi[0], hi[1], hi[2]) + new Vector3(2f) + origin);

            foreach (var p in places)
            {
                var at = p.At + origin;
                switch (p.Kind)
                {
                    case "loot":
                        float[] moved = Row(p.Data, "moved");
                        var poses = new Vector4[1 + moved.Length / 4];
                        poses[0] = new Vector4(at, p.Yaw);
                        for (int i = 1; i < poses.Length; i++) poses[i] = new Vector4(new Vector3(moved[i * 4 - 4], moved[i * 4 - 3], moved[i * 4 - 2]) + origin, moved[i * 4 - 1]);
                        containers.Add(new Container
                        {
                            Poses = poses, Prompt = Word(p.Data, "prompt"),
                            Spot = new RaidSpot(Enum.Parse<RaidSource>(Word(p.Data, "what")), Enum.Parse<RaidPlace>(Word(p.Data, "place")), (int)Number(p.Data, "floor", 0f), Yes(p.Data, "locked"), Number(p.Data, "chance", 1f), RoomOf(p.Building)),
                        });
                        break;
                    case "spawn": ways.Add((at + Vector3.UnitY * 0.1f, p.Yaw, SideOf(p))); break;
                    case "exit":
                        string how = Word(p.Data, "kind");
                        bool lift = how == "lift", hoist = how == "hoist", ship = how == "boat";
                        var e = new RaidExit
                        {
                            Name = p.Name, At = at, Yaw = p.Yaw, Side = SideOf(p), Chance = Number(p.Data, "chance", 1f), Seconds = lift || hoist ? 20f : ship ? 10f : 6f,
                            HeardWithin = lift || hoist ? 90f : 0f, NoPack = how == "bare", TogetherSeconds = hoist ? 7f : 0f, NeedsLever = lift, Fare = ship ? 60 : 0,
                        };
                        if (ship)
                        {
                            e.Windows = new (float, float)[boat.Length / 2];
                            for (int i = 0; i < e.Windows.Length; i++) e.Windows[i] = (boat[i * 2], boat[i * 2 + 1]);
                        }
                        exits.Add(e);
                        break;
                    case "lever": l.Lever = at; break;
                    case "startle":
                        // hangs from the ceiling, but whoever passes on the floor sets it off
                        float[] floor = Row(p.Data, "floor");
                        startles.Add(new Startle { What = Enum.Parse<RaidAlarm>(Word(p.Data, "what")), At = floor.Length == 3 ? new Vector3(floor[0], floor[1], floor[2]) + origin : at, Reach = p.Radius, Rest = 45f });
                        break;
                    case "task":
                        if (RoomOf(p.Building) is >= 0 and var room) rooms[room].Spot = new Vector4(at, p.Yaw);
                        break;
                    case "door":
                        float[] low = Row(p.Data, "lo"), high = Row(p.Data, "hi");
                        doors.Add(new Door { Name = p.Name, Key = ItemCatalog.KeyId((int)Number(p.Data, "key", 0f)), At = at, Low = new Vector3(low[0], low[1], low[2]) + origin, High = new Vector3(high[0], high[1], high[2]) + origin });
                        break;
                    case "lamp":
                        int number = p.When.Length > 0 ? int.Parse(p.When.AsSpan(p.When.LastIndexOf(':') + 1)) : 0;
                        lamps.Add(new Lamp { At = at, Reach = p.Radius, Cord = !Yes(p.Data, "fixed") && cordOf.TryGetValue(p.Building, out int cord) ? cord : -1, Room = RoomOf(p.Building), Number = number });
                        break;
                }
            }
            if (containers.Count > RaidHoard.MaxContainers || exits.Count > RaidRoll.MostExits || doors.Count > 31 || cords.Count > MostCords) throw new InvalidOperationException("More in the dungeon than its rules can count");
            (l.Rooms, l.Containers, l.Exits, l.WaysIn, l.Doors, l.Lamps, l.Cords, l.Startles) = (rooms.ToArray(), containers.ToArray(), exits.ToArray(), ways.ToArray(), doors.ToArray(), lamps.ToArray(), cords.ToArray(), startles.ToArray());
            return l;
        }

        static bool Has(JsonElement? data, string name, out JsonElement e) { e = default; return data is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty(name, out e); }
        static string Word(JsonElement? data, string name) => Has(data, name, out var e) ? e.GetString() ?? "" : "";
        static float Number(JsonElement? data, string name, float other) => Has(data, name, out var e) ? e.GetSingle() : other;
        static bool Yes(JsonElement? data, string name) => Has(data, name, out var e) && e.GetBoolean();
        static float[] Row(JsonElement? data, string name)
        {
            if (!Has(data, name, out var e)) return Array.Empty<float>();
            var row = new float[e.GetArrayLength()];
            for (int i = 0; i < row.Length; i++) row[i] = e[i].GetSingle();
            return row;
        }

        // ---------------------------------------------------------------- where things are

        public bool Contains(Vector3 p) => p.X >= Low.X && p.Y >= Low.Y && p.Z >= Low.Z && p.X <= High.X && p.Y <= High.Y && p.Z <= High.Z;

        /// <summary>Place of the room at a point in <see cref="Rooms"/>, or -1 between rooms.</summary>
        public int RoomAt(Vector3 at)
        {
            at.Y += 0.5f; // feet stand on the box's lower face
            for (int i = 0; i < Rooms.Length; i++)
                foreach (var (lo, hi) in Rooms[i].Boxes)
                    if (at.X >= lo.X && at.Y >= lo.Y && at.Z >= lo.Z && at.X <= hi.X && at.Y <= hi.Y && at.Z <= hi.Z) return i;
            return -1;
        }

        public string RoomName(int room) => (uint)room < (uint)Rooms.Length ? Rooms[room].Name : null;
        /// <summary>Which arrangement a room has in the run with this seed, from 1.</summary>
        public int ArrangementOf(int seed, int room) => room < 0 ? 1 : RaidRoll.Arrangement(seed, room, Rooms[room].Arrangements);

        /// <summary>Where a container stands in the run with this seed: a place, and the way it faces.</summary>
        public Vector4 Stands(int container, int seed)
        {
            var c = Containers[container];
            int n = c.Poses.Length > 1 ? ArrangementOf(seed, c.Spot.Room) : 1;
            return c.Poses[n <= c.Poses.Length ? n - 1 : 0];
        }

        public bool IsThere(int container, int seed)
        {
            ref readonly var s = ref Containers[container].Spot;
            return RaidSpot.IsThere(seed, container, s.Chance, s.Room);
        }

        /// <summary>Where a line of a task is done, or null.</summary>
        public Vector4? TaskSpot(int spot)
        {
            if (!TaskCatalog.FromSpot(spot, out var t, out int g) || !t.Goals[g].HasSpot) return null;
            foreach (var r in Rooms) if (r.Name == t.Goals[g].Where) return r.Spot;
            return null;
        }

        public static Vector3 V(Vector4 v) => new(v.X, v.Y, v.Z);
    }
}
