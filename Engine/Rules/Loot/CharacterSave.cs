using System;
using System.Buffers.Binary;

namespace Sapien.Loot
{
    /// <summary>
    /// What a character keeps between sessions, and its form on disk: a header, sections of [tag, length, data] and a
    /// checksum. A section that isn't known is skipped and one that is missing leaves its part empty, so files from
    /// a little earlier or later still load. Item bits are written as they are; <see cref="Item"/> may only grow upwards.
    /// </summary>
    public sealed partial class CharacterSave
    {
        public const ushort Version = 1;
        /// <summary>More than the fullest character takes: 8 KB, and the longest section there can be for the home.</summary>
        public const int MaxBytes = 8192 + 3 + ushort.MaxValue;
        const uint Magic = 0x43504153; // "SAPC"
        const int Header = 12;

        enum Part : byte { Numbers = 1, Skills, Gear, Bag, Kit, Pack, Pouch, Locker, Tasks, Street, Learnt = 20, OldPerson = 30, Place, Run, Quests, Person, Home = 40, Returns, Lamps, Trails, Galleries }

        public int Xp, RankPoints, Marks;
        /// <summary>Runs until a broken truce is forgotten, the boatman's book and the bet taken from it, seconds until the smugglers take them along again.</summary>
        public int OathDebt, BookSeed, Wager, CrewRest;
        /// <summary>Orders for the undercroft, the price on one's head, a score to settle.</summary>
        public OrderBook Orders; public int Price, PriceRuns; public Score Score;
        /// <summary>Lamps lit on the city's roofs.</summary>
        public ulong Lamps;
        /// <summary>See <see cref="Belongings.TrailsDone"/>.</summary>
        public uint TrailsDone;
        public byte Trail, TrailStep;
        /// <summary>See <see cref="Belongings.Galleries"/>.</summary>
        public uint Galleries;
        public TaskLog Tasks;
        public Wallet Wallet;
        public LookSet Worn;
        /// <summary>Keys, combos and passives, in the order of the loadout. Weapons come from the gear.</summary>
        public readonly ushort[] Skills = new ushort[24 + 24 + 4];
        public readonly Item[] Gear = new Item[16], Bag = new Item[128];
        public readonly Item[] Kit = new Item[16], Pack = new Item[48], Pouch = new Item[16], Locker = new Item[128];
        /// <summary>Locker rows from the house, for insured kit that comes back. Not in the file: the home is.</summary>
        public int HouseRows;
        /// <summary>The player's home as <c>HouseAccount</c> writes it: a few hundred bytes, nothing to read here.</summary>
        public byte[] Home = Array.Empty<byte>();

        public bool HasItems => Any(Gear) || Any(Bag) || Any(Locker);

        static bool Any(Item[] items)
        {
            foreach (Item it in items) if (!it.IsEmpty) return true;
            return false;
        }

        public static void Take<T>(in T from, Item[] to) where T : struct, IItemSlots
        {
            for (int i = 0; i < to.Length; i++) to[i] = i < from.Length ? from.Get(i) : default;
        }

        public static void Give<T>(Item[] from, ref T to) where T : struct, IItemSlots
        {
            for (int i = 0; i < to.Length; i++) to.Set(i, i < from.Length ? from[i] : default);
        }

        /// <summary>
        /// Leaving the game inside an extraction dungeon counts as dying: only the pouch and half the run's points are
        /// kept, and insured kit goes to the Locker, less the third that is ruined. What <see cref="RaidRules.Die"/> leaves on the floor is the caller's business.
        /// </summary>
        public void LoseRun(int runPoints)
        {
            int insured = 0;
            foreach (var row in new[] { Kit, Pack })
                foreach (Item it in row)
                {
                    if (!it.Insured || insured++ % 3 == 2) continue;
                    Keep(it);
                }
            TaskRules.EndRun(ref Tasks, default);
            Array.Clear(Kit, 0, Kit.Length);
            Array.Clear(Pack, 0, Pack.Length);
            for (int i = RaidRules.PouchSlots; i < Pouch.Length; i++) Pouch[i] = default;
            Wager = 0;
            BookSeed++;
            RankPoints += (int)Math.Round(runPoints * (double)RaidRules.KeptOnDeath);
        }

        void Keep(Item it)
        {
            it.Insured = false;
            var slots = new Row { Items = Locker };
            RaidPack.Add(ref slots, RaidDesk.LockerGrid(RaidRules.Rank(RankPoints), HouseRows), it);
        }

        struct Row : IItemSlots
        {
            public Item[] Items;
            public readonly int Length => Items.Length;
            public readonly Item Get(int i) => Items[i];
            public void Set(int i, Item it) => Items[i] = it;
        }

        // ------------------------------------------------------------------ writing

        /// <summary>Write into a buffer of at least <see cref="MaxBytes"/>. Returns the length.</summary>
        public int Write(byte[] to)
        {
            int at = Header;
            int p = Open(to, ref at, Part.Numbers);
            I32(to, ref at, Xp);
            I32(to, ref at, RankPoints);
            foreach (int n in stackalloc int[] { Wallet.Common, Wallet.Uncommon, Wallet.Rare, Wallet.Epic, Wallet.Legendary, Wallet.Cores }) U16(to, ref at, (ushort)n);
            Shut(to, at, p);
            p = Open(to, ref at, Part.Skills);
            foreach (ushort s in Skills) U16(to, ref at, s);
            Shut(to, at, p);
            p = Open(to, ref at, Part.Learnt);
            foreach (ulong v in stackalloc ulong[] { Wallet.Patterns, Wallet.Looks, Worn.Bits }) { BinaryPrimitives.WriteUInt64LittleEndian(to.AsSpan(at), v); at += 8; }
            Shut(to, at, p);
            Items(to, ref at, Part.Gear, Gear);
            Items(to, ref at, Part.Bag, Bag);
            Items(to, ref at, Part.Kit, Kit);
            Items(to, ref at, Part.Pack, Pack);
            Items(to, ref at, Part.Pouch, Pouch);
            Items(to, ref at, Part.Locker, Locker);
            p = Open(to, ref at, Part.Tasks);
            I32(to, ref at, Marks);
            foreach (ulong n in stackalloc ulong[] { Tasks.Status, Tasks.P0, Tasks.P1, Tasks.P2, Tasks.P3, Tasks.P4, Tasks.P5, Tasks.P6, Tasks.P7 })
            {
                BinaryPrimitives.WriteUInt64LittleEndian(to.AsSpan(at), n);
                at += 8;
            }
            Shut(to, at, p);
            p = Open(to, ref at, Part.Street);
            foreach (int n in stackalloc int[] { OathDebt, BookSeed, Wager, CrewRest }) I32(to, ref at, n);
            Shut(to, at, p);
            WriteWho(to, ref at);
            p = Open(to, ref at, Part.Returns);
            foreach (int n in stackalloc int[] { Orders.Seed, Orders.Day, Orders.Waiting, Orders.Pick, Orders.Finished, Price, PriceRuns, Score.Owed, Score.Left }) I32(to, ref at, n);
            BinaryPrimitives.WriteInt64LittleEndian(to.AsSpan(at), Score.Foe);
            at += 8;
            ((ReadOnlySpan<byte>)Score.Name).CopyTo(to.AsSpan(at));
            at += Courses.ShortText.Size;
            Shut(to, at, p);
            p = Open(to, ref at, Part.Lamps);
            BinaryPrimitives.WriteUInt64LittleEndian(to.AsSpan(at), Lamps);
            at += 8;
            Shut(to, at, p);
            p = Open(to, ref at, Part.Trails);
            I32(to, ref at, (int)TrailsDone);
            (to[at], to[at + 1]) = (Trail, TrailStep);
            at += 2;
            Shut(to, at, p);
            p = Open(to, ref at, Part.Galleries);
            I32(to, ref at, (int)Galleries);
            Shut(to, at, p);
            p = Open(to, ref at, Part.Home);
            Home.CopyTo(to, at);
            at += Home.Length;
            Shut(to, at, p);
            BinaryPrimitives.WriteUInt32LittleEndian(to, Magic);
            BinaryPrimitives.WriteUInt16LittleEndian(to.AsSpan(4), Version);
            BinaryPrimitives.WriteUInt16LittleEndian(to.AsSpan(6), 0);
            BinaryPrimitives.WriteInt32LittleEndian(to.AsSpan(8), at + 4);
            BinaryPrimitives.WriteUInt32LittleEndian(to.AsSpan(at), Sum(to.AsSpan(0, at)));
            return at + 4;
        }

        static int Open(byte[] to, ref int at, Part part)
        {
            to[at] = (byte)part;
            at += 3;
            return at;
        }

        static void Shut(byte[] to, int at, int start) => BinaryPrimitives.WriteUInt16LittleEndian(to.AsSpan(start - 2), (ushort)(at - start));
        static void I32(byte[] to, ref int at, int v) { BinaryPrimitives.WriteInt32LittleEndian(to.AsSpan(at), v); at += 4; }
        static void U16(byte[] to, ref int at, ushort v) { BinaryPrimitives.WriteUInt16LittleEndian(to.AsSpan(at), v); at += 2; }

        static void Items(byte[] to, ref int at, Part part, Item[] items)
        {
            int p = Open(to, ref at, part);
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].IsEmpty) continue;
                to[at++] = (byte)i;
                BinaryPrimitives.WriteUInt64LittleEndian(to.AsSpan(at), items[i].Bits);
                at += 8;
            }
            Shut(to, at, p);
        }

        // ------------------------------------------------------------------ reading

        public enum ReadResult : byte { Ok, Damaged, Newer }

        /// <summary>Read a file's bytes. Things this version of the game doesn't know are left out.</summary>
        public static ReadResult Read(ReadOnlySpan<byte> from, out CharacterSave save)
        {
            save = null;
            if (from.Length < Header + 4 || BinaryPrimitives.ReadUInt32LittleEndian(from) != Magic) return ReadResult.Damaged;
            int length = BinaryPrimitives.ReadInt32LittleEndian(from.Slice(8));
            if (length != from.Length || BinaryPrimitives.ReadUInt32LittleEndian(from.Slice(length - 4)) != Sum(from.Slice(0, length - 4))) return ReadResult.Damaged;
            if (BinaryPrimitives.ReadUInt16LittleEndian(from.Slice(4)) > Version) return ReadResult.Newer;

            var s = new CharacterSave();
            int at = Header, end = length - 4;
            while (at + 3 <= end)
            {
                var part = (Part)from[at];
                int size = BinaryPrimitives.ReadUInt16LittleEndian(from.Slice(at + 1));
                at += 3;
                if (at + size > end) return ReadResult.Damaged;
                ReadOnlySpan<byte> data = from.Slice(at, size);
                at += size;
                switch (part)
                {
                    case Part.Numbers:
                        if (size < 20) return ReadResult.Damaged;
                        s.Xp = Math.Max(0, BinaryPrimitives.ReadInt32LittleEndian(data));
                        s.RankPoints = Math.Max(0, BinaryPrimitives.ReadInt32LittleEndian(data.Slice(4)));
                        s.Wallet.Common = U16(data, 8); s.Wallet.Uncommon = U16(data, 10); s.Wallet.Rare = U16(data, 12);
                        s.Wallet.Epic = U16(data, 14); s.Wallet.Legendary = U16(data, 16); s.Wallet.Cores = U16(data, 18);
                        break;
                    case Part.Skills:
                        for (int i = 0; i < s.Skills.Length && i * 2 + 2 <= size; i++) s.Skills[i] = U16(data, i * 2);
                        break;
                    case Part.Learnt:
                        if (size < 24) return ReadResult.Damaged;
                        s.Wallet.Patterns = BinaryPrimitives.ReadUInt64LittleEndian(data) & TraitCatalog.All;
                        s.Wallet.Looks = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(8));
                        s.Worn.Bits = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(16));
                        break;
                    case Part.Gear: Items(data, s.Gear); break;
                    case Part.Bag: Items(data, s.Bag); break;
                    case Part.Kit: Items(data, s.Kit); break;
                    case Part.Pack: Items(data, s.Pack); break;
                    case Part.Pouch: Items(data, s.Pouch); break;
                    case Part.Locker: Items(data, s.Locker); break;
                    case Part.Street:
                        if (size < 16) return ReadResult.Damaged;
                        s.OathDebt = Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(data), 0, Truces.Runs);
                        s.BookSeed = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(4));
                        s.Wager = Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(data.Slice(8)), 0, Wagers.Offers);
                        s.CrewRest = Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(data.Slice(12)), 0, (int)CrewRules.Rest);
                        break;
                    case Part.Tasks:
                        if (size < 76) return ReadResult.Damaged;
                        s.Marks = Math.Max(0, BinaryPrimitives.ReadInt32LittleEndian(data));
                        s.Tasks = new TaskLog { Status = U64(data, 0), P0 = U64(data, 1), P1 = U64(data, 2), P2 = U64(data, 3), P3 = U64(data, 4), P4 = U64(data, 5), P5 = U64(data, 6), P6 = U64(data, 7), P7 = U64(data, 8) };
                        break;
                    case Part.OldPerson: case Part.Person: case Part.Place: case Part.Run: case Part.Quests:
                        if (!s.ReadWho(part, data)) return ReadResult.Damaged;
                        break;
                    case Part.Returns:
                        if (size < 44 + Courses.ShortText.Size) return ReadResult.Damaged;
                        int Whole(ReadOnlySpan<byte> d, int i, int most) => Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(d.Slice(4 * i)), 0, most);
                        s.Orders = new OrderBook { Seed = BinaryPrimitives.ReadInt32LittleEndian(data), Day = Whole(data, 1, int.MaxValue), Waiting = (byte)Whole(data, 2, Loot.Orders.MostWaiting), Pick = (byte)Whole(data, 3, Loot.Orders.Offers - 1), Finished = Whole(data, 4, int.MaxValue) };
                        (s.Price, s.PriceRuns) = (Whole(data, 5, int.MaxValue), Whole(data, 6, BloodPrice.Runs));
                        s.Score = new Score { Owed = Whole(data, 7, Score.Most), Left = (byte)Whole(data, 8, Score.Runs), Foe = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(36)) };
                        data.Slice(44, Courses.ShortText.Size).CopyTo(s.Score.Name);
                        break;
                    case Part.Lamps:
                        if (size < 8) return ReadResult.Damaged;
                        s.Lamps = BinaryPrimitives.ReadUInt64LittleEndian(data);
                        break;
                    case Part.Trails:
                        if (size < 6) return ReadResult.Damaged;
                        (s.TrailsDone, s.Trail, s.TrailStep) = (BinaryPrimitives.ReadUInt32LittleEndian(data), data[4], data[5]);
                        break;
                    case Part.Galleries:
                        if (size < 4) return ReadResult.Damaged;
                        s.Galleries = BinaryPrimitives.ReadUInt32LittleEndian(data);
                        break;
                    case Part.Home: s.Home = data.ToArray(); break;
                }
            }
            save = s;
            return ReadResult.Ok;
        }

        static ulong U64(ReadOnlySpan<byte> tasks, int n) => BinaryPrimitives.ReadUInt64LittleEndian(tasks.Slice(4 + 8 * n));
        static ushort U16(ReadOnlySpan<byte> from, int at) => BinaryPrimitives.ReadUInt16LittleEndian(from.Slice(at));

        static void Items(ReadOnlySpan<byte> data, Item[] to)
        {
            for (int at = 0; at + 9 <= data.Length; at += 9)
            {
                var it = new Item(BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(at + 1)));
                if (data[at] < to.Length && ItemCatalog.Get(it).Id == it.Def) to[data[at]] = it;
            }
        }

        /// <summary>FNV-1a: tells a file cut short or scrambled, nothing more.</summary>
        static uint Sum(ReadOnlySpan<byte> bytes)
        {
            uint h = 2166136261;
            foreach (byte b in bytes) h = (h ^ b) * 16777619;
            return h;
        }
    }
}
