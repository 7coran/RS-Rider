using System;
using System.IO;
using System.Text;
using Sapien.Loot;

namespace Sapien.Guild
{
    /// <summary>
    /// A house on disk, in the manner of <see cref="CharacterSave"/>: a header, sections of [tag, length, data] and a checksum.
    /// Unknown sections are skipped, and records may grow at their end. Damaged files are refused, never half read.
    /// </summary>
    public static class HouseSave
    {
        public const ushort Version = 1;
        const uint Magic = 0x48504153; // "SAPH"
        const int Header = 12;

        enum Part : byte { Numbers = 1, Builders, Locker, Notes, Contract, Chronicle, Raising }

        public static byte[] Write(House h)
        {
            var file = new MemoryStream();
            var w = new BinaryWriter(file, Encoding.UTF8);
            w.Write(Magic);
            w.Write(Version);
            w.Write((ushort)0);
            w.Write(0); // the length, once it is known
            Section(w, Part.Numbers, s =>
            {
                s.Write(h.Id); s.Write(h.Home); s.Write(h.Address); s.Write(h.Laid); s.Write(h.Yard); s.Write(h.Week); s.Write(h.InWeek);
                s.Write(h.Name);
            });
            Section(w, Part.Builders, s =>
            {
                foreach (Builder b in h.Builders)
                    Record(s, r =>
                    {
                        r.Write(b.Account); r.Write((byte)b.Role); r.Write(b.Left); r.Write(b.Given); r.Write(b.Week); r.Write(b.InWeek); r.Write(b.Full);
                        r.Write(b.TakeDay); r.Write(b.Taken); r.Write(b.Name ?? ""); r.Write(b.Through);
                    });
            });
            Section(w, Part.Locker, s =>
            {
                for (int i = 0; i < SharedLocker.Slots; i++)
                    if (!h.Locker[i].IsEmpty) { s.Write((byte)i); s.Write(h.Locker[i].Bits); }
            });
            Section(w, Part.Notes, s =>
            {
                foreach (LockerNote n in h.Locker.Notes) { s.Write(n.Account); s.Write(n.At); s.Write(n.Item.Bits); s.Write(n.Out); }
            });
            Section(w, Part.Contract, s =>
            {
                var c = h.Contract;
                s.Write(c.Week); s.Write(c.People); s.Write((sbyte)c.Taken); s.Write(c.Paid);
                foreach (var p in c.Parts) { s.Write((byte)p.Deed); s.Write(p.Needs); s.Write(p.Done); }
                s.Write(c.Members.Count);
                foreach (var (who, m) in c.Members) { s.Write(who); s.Write((byte)m.vote); foreach (int n in m.did) s.Write(n); }
                foreach (var (who, n) in c.Owed) { s.Write(who); s.Write((byte)n); }
            });
            Section(w, Part.Chronicle, s => { foreach (var l in h.Chronicle.Lines) Record(s, r => { r.Write(l.Week); r.Write((byte)l.What); r.Write(l.Number); r.Write(l.Name); }); });
            Section(w, Part.Raising, s => { s.Write(h.TripWeek); s.Write(h.RaisingEnds); s.Write(h.RaisingBy); foreach (ulong a in h.Hands) s.Write(a); });
            w.Seek(8, SeekOrigin.Begin);
            w.Write((int)file.Length + 4);
            w.Seek(0, SeekOrigin.End);
            w.Write(Sum(file.GetBuffer().AsSpan(0, (int)file.Length)));
            return file.ToArray();
        }

        static void Section(BinaryWriter w, Part part, Action<BinaryWriter> write)
        {
            w.Write((byte)part);
            Record(w, write);
        }

        static void Record(BinaryWriter w, Action<BinaryWriter> write)
        {
            var part = new MemoryStream();
            write(new BinaryWriter(part, Encoding.UTF8));
            w.Write((int)part.Length);
            w.Write(part.GetBuffer(), 0, (int)part.Length);
        }

        public static CharacterSave.ReadResult Read(byte[] from, out House house)
        {
            house = null;
            if (from.Length < Header + 4 || BitConverter.ToUInt32(from, 0) != Magic || BitConverter.ToInt32(from, 8) != from.Length) return CharacterSave.ReadResult.Damaged;
            int end = from.Length - 4;
            if (BitConverter.ToUInt32(from, end) != Sum(from.AsSpan(0, end))) return CharacterSave.ReadResult.Damaged;
            if (BitConverter.ToUInt16(from, 4) > Version) return CharacterSave.ReadResult.Newer;
            var h = new House();
            try
            {
                var r = new BinaryReader(new MemoryStream(from, Header, end - Header), Encoding.UTF8);
                bool numbers = false;
                while (r.BaseStream.Position < r.BaseStream.Length)
                {
                    var part = (Part)r.ReadByte();
                    BinaryReader s = Record(r);
                    switch (part)
                    {
                        case Part.Numbers:
                            h.Id = s.ReadUInt64(); h.Home = s.ReadBoolean(); h.Address = s.ReadByte();
                            h.Laid = Math.Clamp(s.ReadInt32(), 0, HouseRules.Total(HouseRules.Tiers));
                            h.Yard = Math.Clamp(s.ReadInt32(), 0, HouseRules.YardShares * HouseRules.Share);
                            h.Week = s.ReadInt32(); h.InWeek = s.ReadInt32(); h.Name = s.ReadString();
                            numbers = true;
                            break;
                        case Part.Builders:
                            while (More(s))
                            {
                                BinaryReader b = Record(s);
                                var one = new Builder
                                {
                                    Account = b.ReadUInt64(), Role = (HouseRole)b.ReadByte(), Left = b.ReadBoolean(), Given = b.ReadInt32(), Week = b.ReadInt32(),
                                    InWeek = b.ReadInt32(), Full = b.ReadUInt32(), TakeDay = b.ReadInt32(), Taken = b.ReadInt32(), Name = b.ReadString(),
                                };
                                if (More(b)) one.Through = b.ReadInt64();
                                h.Builders.Add(one);
                            }
                            break;
                        case Part.Locker:
                            while (More(s))
                            {
                                int at = s.ReadByte();
                                var it = new Item(s.ReadUInt64());
                                // Things this version of the game doesn't know are left out, as in a character's file.
                                if (at < SharedLocker.Slots && ItemCatalog.Get(it).Id == it.Def) h.Locker.Load(at, it);
                            }
                            break;
                        case Part.Notes:
                            while (More(s)) h.Locker.Notes.Add(new LockerNote { Account = s.ReadUInt64(), At = s.ReadInt64(), Item = new Item(s.ReadUInt64()), Out = s.ReadBoolean() });
                            break;
                        case Part.Contract:
                            GuildWeek c = h.Contract;
                            c.Week = s.ReadInt32(); c.People = s.ReadInt32(); c.Taken = Math.Clamp((int)s.ReadSByte(), -1, GuildWeek.Offers - 1); c.Paid = s.ReadBoolean();
                            for (int i = 0; i < c.Parts.Length; i++) c.Parts[i] = new ContractPart { Deed = (WeekDeed)s.ReadByte(), Needs = s.ReadInt32(), Done = s.ReadInt32() };
                            for (int n = s.ReadInt32(); n > 0; n--)
                            {
                                ulong who = s.ReadUInt64();
                                int vote = Math.Min((int)s.ReadByte(), GuildWeek.Offers);
                                var did = new int[Guild.Contract.Parts];
                                for (int i = 0; i < did.Length; i++) did[i] = s.ReadInt32();
                                c.Members[who] = (vote, did);
                            }
                            while (More(s)) { ulong who = s.ReadUInt64(); c.Owed[who] = Math.Min((int)s.ReadByte(), GuildWeek.MostOwed); }
                            break;
                        case Part.Raising:
                            h.TripWeek = s.ReadInt32(); h.RaisingEnds = s.ReadInt64(); h.RaisingBy = s.ReadString();
                            while (More(s)) h.Hands.Add(s.ReadUInt64());
                            break;
                        case Part.Chronicle:
                            while (More(s))
                            {
                                BinaryReader l = Record(s);
                                int week = l.ReadInt32();
                                var what = (Entry)l.ReadByte();
                                int number = l.ReadInt32();
                                h.Chronicle.Lines.Add(new Line(week, what, l.ReadString(), number));
                            }
                            break;
                    }
                }
                if (!numbers) return CharacterSave.ReadResult.Damaged;
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is FormatException) { return CharacterSave.ReadResult.Damaged; }
            house = h;
            return CharacterSave.ReadResult.Ok;
        }

        static bool More(BinaryReader r) => r.BaseStream.Position < r.BaseStream.Length;

        static BinaryReader Record(BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > r.BaseStream.Length - r.BaseStream.Position) throw new EndOfStreamException();
            return new BinaryReader(new MemoryStream(r.ReadBytes(n)), Encoding.UTF8);
        }

        /// <summary>FNV-1a, as in a character's file.</summary>
        static uint Sum(ReadOnlySpan<byte> bytes)
        {
            uint h = 2166136261;
            foreach (byte b in bytes) h = (h ^ b) * 16777619;
            return h;
        }
    }
}
