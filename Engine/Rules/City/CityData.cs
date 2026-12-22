using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;

namespace Sapien.City
{
    /// <summary>What a spot is for. Stored in files: only ever add at the end.</summary>
    public enum SpotKind : byte
    {
        /// <summary>The door of somewhere to live, to work or to visit: whoever is there is out of sight.</summary>
        Home, Inside,
        /// <summary>Open ground to stroll or stand about on.</summary>
        Stroll,
        Stall, Crane, Barrow, Washing, Bench, Mooring, Pen, Forge, Cart, Well, Garden, Preach, Beg, Play, Perform, Eat, Fish, Guard, Lamp,
        /// <summary>A round of the watch.</summary>
        Patrol,
        /// <summary>The door of an inn or tavern, of a church, of a shop.</summary>
        Tavern, Church, Shop,
        /// <summary>A walk through the streets that people take for its own sake or on errands, each at their own point of it.</summary>
        Promenade,
        /// <summary>In a building one can walk into: the bed of whoever lives there, their own place at home by day, work, and a customer's own place.</summary>
        Bed, Hearth, Craft, Errand,
    }

    /// <summary>Somewhere people do something.</summary>
    public struct Spot
    {
        public SpotKind Kind;
        public string Name;
        /// <summary>Its point among the ways.</summary>
        public int Point;
        public Vector3 At;
        /// <summary>Which way somebody faces there, in degrees clockwise from north.</summary>
        public float Yaw;
        /// <summary>Free ground around it, in metres.</summary>
        public float Room;
        /// <summary>Its hours of work; To may pass 24.</summary>
        public float From, To;
        /// <summary>How many work here, and how many others fit.</summary>
        public byte People, Visitors;
        /// <summary>A round's points, in order, back to the first.</summary>
        public int[] Round;

        public readonly bool Hidden => Kind is SpotKind.Home or SpotKind.Inside or SpotKind.Tavern or SpotKind.Church or SpotKind.Shop;
    }

    /// <summary>Stored in files: only ever add at the end.</summary>
    public enum Role : byte { Worker, Trader, Keeper, Child, Elder, Guard, Cleric, Scholar, Noble, Beggar, Sailor }

    /// <summary>Somebody who lives in the city. Their number is their name everywhere: on the server, on every client, in notes about them.</summary>
    public struct Resident
    {
        public Role Role;
        /// <summary>Looks, pace and habits all follow from this.</summary>
        public uint Seed;
        /// <summary>Spots. Work is -1 for those without.</summary>
        public int Home, Work;
        /// <summary>Hour a watch begins. For all but guards: which days they have their seat in a tavern (bits 0 and 1) and their place in a shop (2 and 3),
        /// which they share with somebody else: 0 any day, 1 even days, 2 odd ones.</summary>
        public byte Watch;
        /// <summary>Where they are at home by day when their home is a bed one can see, or -1.</summary>
        public int Rest;
        /// <summary>Where they like to go: a market or shop, somewhere to eat or drink, somewhere to stroll, a church. -1 where there is none near.</summary>
        public int Market, Tavern, Stroll, Church;
    }

    /// <summary>What goes back and forth, or round, by itself: boats, barges, carts.</summary>
    public sealed class Mover
    {
        public string Name, Kind;
        public Vector3[] Points;
        public int[] Stops;
        public bool Loop;
        public float Speed, From, To;
        public int Count;
    }

    /// <summary>A city's people and everything they use: NAME.life.bytes, made by Tests/CityWalk ("life").</summary>
    public sealed class CityData
    {
        const int Magic = 'L' | 'I' << 8 | 'F' << 16 | 'E' << 24, Version = 2;

        public Ways Ways;
        public Spot[] Spots;
        public Resident[] People;
        public Mover[] Movers;

        public static CityData Read(string path)
        {
            using var file = File.OpenRead(path);
            using var r = new BinaryReader(new BufferedStream(new DeflateStream(file, CompressionMode.Decompress), 1 << 16));
            if (r.ReadInt32() != Magic) throw new InvalidDataException(path + " does not hold a city's people");
            int version = r.ReadInt32();
            if (version < 1 || version > Version) throw new InvalidDataException($"{path} is version {version}, this program reads {Version}: make it again");
            var d = new CityData { Ways = new Ways(r), Spots = new Spot[r.ReadInt32()] };
            for (int i = 0; i < d.Spots.Length; i++)
            {
                ref var s = ref d.Spots[i];
                s.Kind = (SpotKind)r.ReadByte(); s.Name = r.ReadString(); s.Point = r.ReadInt32(); s.At = V(r);
                s.Yaw = r.ReadSingle(); s.Room = r.ReadSingle(); s.From = r.ReadSingle(); s.To = r.ReadSingle(); s.People = r.ReadByte(); s.Visitors = r.ReadByte();
                s.Round = Numbers(r);
            }
            d.People = new Resident[r.ReadInt32()];
            for (int i = 0; i < d.People.Length; i++)
                d.People[i] = new Resident
                {
                    Role = (Role)r.ReadByte(), Seed = r.ReadUInt32(), Watch = r.ReadByte(), Home = r.ReadInt32(), Work = r.ReadInt32(),
                    Market = r.ReadInt32(), Tavern = r.ReadInt32(), Stroll = r.ReadInt32(), Church = r.ReadInt32(), Rest = version > 1 ? r.ReadInt32() : -1,
                };
            d.Movers = new Mover[r.ReadInt32()];
            for (int i = 0; i < d.Movers.Length; i++)
            {
                var m = d.Movers[i] = new Mover { Name = r.ReadString(), Kind = r.ReadString(), Loop = r.ReadBoolean(), Speed = r.ReadSingle(), From = r.ReadSingle(), To = r.ReadSingle(), Count = r.ReadInt32(), Stops = Numbers(r) };
                m.Points = new Vector3[r.ReadInt32()];
                for (int k = 0; k < m.Points.Length; k++) m.Points[k] = V(r);
            }
            return d;
        }

        public static void Write(string path, List<Vector3> at, List<(int to, float room)>[] to, IReadOnlyList<Spot> spots, IReadOnlyList<Resident> people, IReadOnlyList<Mover> movers)
        {
            using var w = new BinaryWriter(new BufferedStream(new DeflateStream(File.Create(path), CompressionLevel.SmallestSize), 1 << 16));
            w.Write(Magic); w.Write(Version);
            Ways.Write(w, at, to);
            w.Write(spots.Count);
            foreach (var s in spots)
            {
                w.Write((byte)s.Kind); w.Write(s.Name ?? ""); w.Write(s.Point); V(w, s.At);
                w.Write(s.Yaw); w.Write(s.Room); w.Write(s.From); w.Write(s.To); w.Write(s.People); w.Write(s.Visitors);
                Numbers(w, s.Round);
            }
            w.Write(people.Count);
            foreach (var p in people) { w.Write((byte)p.Role); w.Write(p.Seed); w.Write(p.Watch); w.Write(p.Home); w.Write(p.Work); w.Write(p.Market); w.Write(p.Tavern); w.Write(p.Stroll); w.Write(p.Church); w.Write(p.Rest); }
            w.Write(movers.Count);
            foreach (var m in movers)
            {
                w.Write(m.Name); w.Write(m.Kind); w.Write(m.Loop); w.Write(m.Speed); w.Write(m.From); w.Write(m.To); w.Write(m.Count); Numbers(w, m.Stops);
                w.Write(m.Points.Length);
                foreach (var p in m.Points) V(w, p);
            }
        }

        static Vector3 V(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        static void V(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        static int[] Numbers(BinaryReader r) { int n = r.ReadUInt16(); if (n == 0) return null; var a = new int[n]; for (int i = 0; i < n; i++) a[i] = r.ReadInt32(); return a; }
        static void Numbers(BinaryWriter w, int[] a) { w.Write((ushort)(a?.Length ?? 0)); if (a != null) foreach (int i in a) w.Write(i); }
    }
}
