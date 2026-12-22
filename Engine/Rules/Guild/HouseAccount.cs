using System;
using System.IO;
using System.Text;
using Sapien.Loot;

namespace Sapien.Guild
{
    /// <summary>
    /// One account's own side of houses: the week's share and their home. Play goes to the guild house first, if there is one, and what that
    /// can't use to the home (<c>GuildHall</c> sees to it). A guild house belongs to all its members and is kept on its own (<see cref="HouseSave"/>).
    /// </summary>
    public sealed class HouseAccount
    {
        public readonly ulong Id;
        public ShareMeter Week;
        public House Home { get; private set; }

        public HouseAccount(ulong id, long now)
        {
            Id = id;
            Home = House.ForPlayer(id, id, "Home", now);
        }

        /// <summary>Effort laid in the home.</summary>
        public void AtHome(int effort, long now) => Home.Give(Id, effort, now);

        public HousePerks Perks(long now) => Home.Perks(Id, now);

        /// <summary>Effort earned in the week <paramref name="now"/> falls in.</summary>
        public int EarnedThisWeek(long now) => Week.Week == HouseRules.Week(now) ? Week.Earned : 0;

        // ------------------------------------------------------------------ saving

        const byte Form = 1;

        public byte[] Write()
        {
            var to = new MemoryStream();
            var w = new BinaryWriter(to, Encoding.UTF8);
            w.Write(Form);
            w.Write(Week.Week); w.Write(Week.Earned); w.Write(Week.FromRaids); w.Write(Week.Room); w.Write(Week.At);
            w.Write(HouseSave.Write(Home));
            return to.ToArray();
        }

        /// <summary>Read what <see cref="Write"/> wrote. Anything but Ok leaves the bytes to the caller to keep.</summary>
        public static CharacterSave.ReadResult Read(byte[] from, ulong id, long now, out HouseAccount account)
        {
            const int week = 1 + 4 * 4 + 8;
            account = null;
            if (from.Length < week) return CharacterSave.ReadResult.Damaged;
            if (from[0] > Form) return CharacterSave.ReadResult.Newer;
            CharacterSave.ReadResult r = HouseSave.Read(from.AsSpan(week).ToArray(), out House home);
            if (r != CharacterSave.ReadResult.Ok) return r;
            if (!home.Home || home.Member(id) == null) return CharacterSave.ReadResult.Damaged;
            var read = new BinaryReader(new MemoryStream(from, 1, week - 1));
            account = new HouseAccount(id, now)
            {
                Home = home,
                Week = new ShareMeter { Week = read.ReadInt32(), Earned = read.ReadInt32(), FromRaids = read.ReadInt32(), Room = read.ReadInt32(), At = read.ReadInt64() },
            };
            return CharacterSave.ReadResult.Ok;
        }
    }
}
