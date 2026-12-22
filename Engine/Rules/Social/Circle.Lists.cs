using System;
using System.Collections.Generic;
using Sapien.Guild;

namespace Sapien.Social
{
    /// <summary>A line of the list of friends.</summary>
    public sealed class FriendLine
    {
        public string Name = "", Note = "";
        public bool Here;
        /// <summary>Playing, but not on this server.</summary>
        public bool Elsewhere;
        /// <summary>While they are here: the character they play, its class and level, where they are.</summary>
        public string As = "", Where = "";
        public int Class, Level;
    }

    /// <summary>The player's guild and its house, as last told. Efforts are in seconds of play, <see cref="HouseRules.Share"/> to a share.</summary>
    public struct GuildNews
    {
        /// <summary>"" = no guild.</summary>
        public string Name;
        public HouseRole Mine;
        /// <summary>As built; in use while enough people keep it; what of that this player may use.</summary>
        public int Tier, Working, ForMe;
        public int Laid, Yard, ThisWeek, Members;
        /// <summary>Members who have been building lately, seconds left of a raising, hands that are done, this player's strokes.</summary>
        public int Builders, Raising, Hands, Strokes;
        public int Next, Given, GivenThisWeek;
    }

    public sealed class GuildLine
    {
        public string Name = "";
        public HouseRole Role;
        /// <summary>Shares given in all, percent of this week's, full weeks of the last five; level while they are here, else 0.</summary>
        public int Shares, Week, FullWeeks, Level, Class;
    }

    // Friends, whoever is not heard, and the guild.
    public sealed partial class Circle
    {
        public readonly List<FriendLine> Friends = new(), Ignored = new();
        public GuildNews Guild = new() { Name = "" };
        public readonly List<GuildLine> Folk = new();
        /// <summary>Goes up when any of these lists was told anew.</summary>
        public int ListVersion { get; private set; }
        const int Rows = 8, FolkRows = 12;

        /// <summary>Asks for a list from its beginning; the rest of its pages follow by themselves.</summary>
        public void Turn(Page page) => Turn(page, 0);
        void Turn(Page page, int at) { var w = new LetterWriter(_page, About.Turn); w.Byte((int)page); w.Byte(at); Write(w.Done); }

        void ReadList(ref LetterReader r, List<FriendLine> into, bool friends)
        {
            int page = r.Byte(), all = r.Byte(), i = page * Rows;
            if (r.Bad || i > into.Count) return;
            for (; r.More && i < all; i++)
            {
                var f = new FriendLine { Name = r.Words() };
                if (friends)
                {
                    f.Note = r.Words();
                    int there = r.Byte();
                    (f.Here, f.Elsewhere) = (there == 1, there == 2);
                    if (f.Here) (f.As, f.Class, f.Level, f.Where) = (r.Words(), r.Byte(), r.Byte(), r.Words());
                }
                if (r.Bad) break;
                if (i < into.Count) into[i] = f; else into.Add(f);
            }
            if (into.Count > all) into.RemoveRange(all, into.Count - all);
            ListVersion++;
            if (i < all && i == (page + 1) * Rows) Turn(friends ? Page.Friends : Page.Ignored, page + 1);
        }

        void ReadGuild(ref LetterReader r)
        {
            var g = new GuildNews { Name = r.Words() };
            if (g.Name != "")
                g = new()
                {
                    Name = g.Name, Mine = (HouseRole)r.Byte(), Tier = r.Byte(), Working = r.Byte(), ForMe = r.Byte(), Laid = r.Int(), Yard = r.Int(), ThisWeek = r.Int(),
                    Builders = r.Short(), Raising = r.Short(), Hands = r.Byte(), Strokes = r.Byte(), Next = r.Byte(), Given = r.Int(), GivenThisWeek = r.Int(), Members = r.Short(),
                };
            if (r.Bad || g.Tier > HouseRules.Tiers || g.Next > HouseRules.Tiers) return;
            Guild = g;
            if (g.Name == "") Folk.Clear();
            ListVersion++;
        }

        void ReadFolk(ref LetterReader r)
        {
            int page = r.Byte(), i = page * FolkRows;
            if (r.Bad || i > Folk.Count) return;
            for (; r.More && i < Guild.Members; i++)
            {
                var l = new GuildLine { Name = r.Words(), Role = (HouseRole)r.Byte(), Shares = r.Short(), Week = r.Byte(), FullWeeks = r.Byte(), Level = r.Byte(), Class = r.Byte() };
                if (r.Bad) break;
                if (i < Folk.Count) Folk[i] = l; else Folk.Add(l);
            }
            if (Folk.Count > Guild.Members) Folk.RemoveRange(Guild.Members, Folk.Count - Guild.Members);
            ListVersion++;
            if (i < Guild.Members && i == (page + 1) * FolkRows) Turn(Page.Guild, page + 1);
        }

        void Name(About about, string name) { var w = new LetterWriter(_page, about); w.Words(name); Write(w.Done); }
        public void Befriend(string name) => Name(About.Befriend, name);
        public void Unfriend(string name) => Name(About.Unfriend, name);
        public void Ignore(string name) => Name(About.Ignore, name);
        public void Unignore(string name) => Name(About.Unignore, name);
        public void NoteOn(string name, string note) { var w = new LetterWriter(_page, About.NoteOn); w.Words(name); w.Words(note); Write(w.Done); }

        public void FoundGuild(string name) => Name(About.Found, name);
        public void AskIntoGuild(int id) { var w = new LetterWriter(_page, About.AskGuild); w.Int(id); w.Words(""); Write(w.Done); }
        public void AskIntoGuild(string name) { var w = new LetterWriter(_page, About.AskGuild); w.Int(0); w.Words(name); Write(w.Done); }
        /// <summary>This player's own name to leave.</summary>
        public void SendFromGuild(string name) => Name(About.SendHome, name);
        public void SetRank(string name, HouseRole role) { var w = new LetterWriter(_page, About.Rank); w.Words(name); w.Byte((int)role); Write(w.Done); }
        public void TakeLead() => One(About.TakeLead, 0);
        public void StartRaising() => One(About.Raise, 0);
        public void WorkAtRaising() => One(About.Work, 0);
    }
}
