using System;
using System.Collections.Generic;
using System.IO;

namespace Sapien.Accounts
{
    /// <summary>
    /// The people an account knows: friends, and those it does not want to hear from. A contact is the whole account, so another character of
    /// theirs is the same friend, and somebody ignored can't come back under another name. Which account that is stays on the server: a
    /// player's screen is told names and places in the list only.
    /// </summary>
    public sealed class Contacts
    {
        public const int Most = 200, MostNote = 60;

        public sealed class Contact
        {
            public long Account;
            /// <summary>The name of the character they were met as.</summary>
            public string Name = "";
            public string Note = "";
            /// <summary>Unix seconds.</summary>
            public long Since;
        }

        public readonly List<Contact> Friends = new List<Contact>(), Ignored = new List<Contact>();
        /// <summary>Goes up with every change.</summary>
        public int Version { get; private set; }

        public bool Ignores(long account) => Ignored.Exists(c => c.Account == account);
        public bool IsFriend(long account) => Friends.Exists(c => c.Account == account);

        /// <summary>Somebody becomes a friend or is ignored from now on; nobody is both. Again for the same one: only the name is new.</summary>
        /// <param name="own">The account whose list this is: nobody is their own friend.</param>
        public Verdict Add(bool ignored, long own, long account, string name, long now)
        {
            if (account <= 0) return Verdict.NotThere;
            if (account == own) return Verdict.Nonsense;
            var list = ignored ? Ignored : Friends;
            if (list.Find(c => c.Account == account) is { } there) { if (there.Name != name) { there.Name = name; Version++; } return Verdict.Ok; }
            if (list.Count >= Most) return Verdict.Full;
            (ignored ? Friends : Ignored).RemoveAll(c => c.Account == account);
            list.Add(new Contact { Account = account, Name = name, Since = now });
            Version++;
            return Verdict.Ok;
        }

        /// <param name="name">Whom the player sees in that place: if the list has changed meanwhile, nothing happens.</param>
        public Verdict Remove(bool ignored, int place, string name)
        {
            var list = ignored ? Ignored : Friends;
            if ((uint)place >= (uint)list.Count || list[place].Name != name) return Verdict.NotThere;
            list.RemoveAt(place);
            Version++;
            return Verdict.Ok;
        }

        public Verdict Note(bool ignored, int place, string name, string note)
        {
            var list = ignored ? Ignored : Friends;
            if ((uint)place >= (uint)list.Count || list[place].Name != name) return Verdict.NotThere;
            var plain = new System.Text.StringBuilder();
            foreach (char c in note) if (!char.IsControl(c) && !char.IsSurrogate(c) && plain.Length < MostNote) plain.Append(c);
            list[place].Note = plain.ToString().Trim();
            Version++;
            return Verdict.Ok;
        }

        internal void Write(BinaryWriter w)
        {
            foreach (var list in new[] { Friends, Ignored })
            {
                w.Write((byte)list.Count);
                foreach (Contact c in list) { w.Write(c.Account); w.Write(c.Name); w.Write(c.Note); w.Write(c.Since); }
            }
        }

        internal void Read(BinaryReader r)
        {
            foreach (var list in new[] { Friends, Ignored })
                for (int n = r.ReadByte(); n > 0; n--) list.Add(new Contact { Account = r.ReadInt64(), Name = r.ReadString(), Note = r.ReadString(), Since = r.ReadInt64() });
        }
    }
}
