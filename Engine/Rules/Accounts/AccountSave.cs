using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Sapien.Abilities;
using Sapien.Player;

namespace Sapien.Accounts
{
    /// <summary>What belongs to the account and not to one character: the list of its characters, as a screen to choose from needs it, the bank, friends and ignored people.</summary>
    public sealed class AccountSave
    {
        const byte Form = 5;
        /// <summary>Most characters at once, and most deleted ones that are kept to be brought back.</summary>
        public const int Most = 10, MostDeleted = 10;
        /// <summary>Seconds a deleted character can be brought back, and seconds between two new names.</summary>
        public const long Kept = 30 * 86400, NameStays = 7 * 86400;
        /// <summary>Letters of a place that are kept.</summary>
        const int MostWhere = 40;

        public sealed class Entry
        {
            public byte Place;
            /// <summary>Never given twice in an account: a new character in the place of a deleted one is somebody else.</summary>
            public byte Number;
            public Newborn Who;
            public int Level = 1;
            /// <summary>What people call the place they were last at; "" = never played.</summary>
            public string Where = "";
            /// <summary>Unix seconds: last in the world, deleted and renamed; 0 = never.</summary>
            public long Played, Deleted, Renamed;
        }

        public readonly List<Entry> Characters = new List<Entry>();
        /// <summary>Things and cores for all of its characters.</summary>
        public readonly Loot.Bank Bank = new Loot.Bank();
        /// <summary>What came for them while they were away, and their deals at the auction hall.</summary>
        public readonly Market.Mailbox Mailbox = new Market.Mailbox();
        public readonly Guild.Membership Guild = new Guild.Membership();
        public readonly Contacts Contacts = new Contacts();
        byte _last;

        /// <summary>Whoever is in this place and not deleted.</summary>
        public Entry At(byte place) => Characters.Find(c => c.Place == place && c.Deleted == 0);
        public Entry Of(byte number) => Characters.Find(c => c.Number == number);
        public int Living => Characters.FindAll(c => c.Deleted == 0).Count;

        /// <summary>The first place nobody has; null when the account is full.</summary>
        public byte? Free()
        {
            if (Living >= Most) return null;
            for (byte p = 0; ; p++) if (At(p) == null) return p;
        }

        /// <summary>The number the next new character gets; 0 when the account has had too many.</summary>
        public byte Next => _last == byte.MaxValue ? (byte)0 : (byte)(_last + 1);

        /// <summary>Null when the account has had too many.</summary>
        public Entry Add(byte place, in Newborn who)
        {
            if (Next == 0 || At(place) != null || Living >= Most) return null;
            var e = new Entry { Place = place, Number = ++_last, Who = who };
            Characters.Add(e);
            return e;
        }

        public static RecordKey KeyOf(long account, Entry e) => RecordKey.Character(account << 8 | e.Number);

        public int Write(byte[] to)
        {
            using var m = new MemoryStream(to);
            using var w = new BinaryWriter(m, Encoding.UTF8);
            w.Write(Form);
            w.Write(_last);
            w.Write((byte)Characters.Count);
            Span<byte> figure = stackalloc byte[Figure.Size];
            foreach (Entry e in Characters)
            {
                w.Write(e.Place); w.Write(e.Number); w.Write((byte)e.Who.Class); w.Write((short)e.Level);
                e.Who.Figure.Write(figure);
                w.Write(figure);
                w.Write(e.Who.Name);
                w.Write(e.Where.Length > MostWhere ? e.Where.Substring(0, MostWhere) : e.Where);
                w.Write(e.Played); w.Write(e.Deleted); w.Write(e.Renamed);
            }
            Bank.Write(w);
            Contacts.Write(w);
            Mailbox.Write(w);
            w.Write(Guild.House);
            w.Write((ushort)Guild.Own.Length);
            w.Write(Guild.Own);
            return (int)m.Position;
        }

        /// <summary>False when it is damaged or newer than this server: then it must not be written over.</summary>
        public static bool Read(byte[] from, out AccountSave save)
        {
            save = new AccountSave();
            if (from == null) return true;
            try
            {
                using var r = new BinaryReader(new MemoryStream(from), Encoding.UTF8);
                byte form = r.ReadByte();
                if (form is < 1 or > Form) return false;
                save._last = r.ReadByte();
                for (int n = r.ReadByte(); n > 0; n--)
                {
                    var e = new Entry { Place = r.ReadByte(), Number = r.ReadByte() };
                    e.Who.Class = (SkillClass)r.ReadByte();
                    e.Level = r.ReadInt16();
                    e.Who.Figure = Figure.Read(r.ReadBytes(form == 1 ? Figure.OldSize : Figure.Size));
                    e.Who.Name = r.ReadString();
                    if (form > 1) (e.Where, e.Played, e.Deleted, e.Renamed) = (r.ReadString(), r.ReadInt64(), r.ReadInt64(), r.ReadInt64());
                    save.Characters.Add(e);
                }
                if (form > 2) { save.Bank.Read(r); save.Contacts.Read(r); }
                if (form > 3) save.Mailbox.Read(r);
                if (form > 4) save.Guild.Load(r.ReadInt64(), r.ReadBytes(r.ReadUInt16()));
                return true;
            }
            catch (Exception e) when (e is EndOfStreamException or IndexOutOfRangeException or IOException or ArgumentException or FormatException) { return false; }
        }
    }
}
