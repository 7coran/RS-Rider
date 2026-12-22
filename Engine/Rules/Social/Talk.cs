using System;
using System.Text;

namespace Sapien.Social
{
    /// <summary>Who hears it. Stable order: it travels.</summary>
    public enum Channel : byte
    {
        /// <summary>Whoever stands near.</summary>
        Say,
        /// <summary>A good way off.</summary>
        Yell,
        Party, Guild,
        /// <summary>Everybody in this part of the world; not inside a dungeon.</summary>
        Zone,
        /// <summary>One person, by name. <see cref="Sent"/>: what this player whispered, said back to them.</summary>
        Whisper, Sent,
    }

    /// <summary>What the server says to one player about what they or their party did. Stable order: it travels.</summary>
    public enum Told : byte
    {
        None,
        NobodyThere, TooFar, Yourself, InDungeon, AlreadyTogether, HasParty, PartyFull, NotLeader, NoParty, Busy, AskedThem,
        SaidNo, NoAnswer, CameIn, Went, SentOut, YouWereSentOut, NewLeader, LineLost, LineBack, PartyOver,
        TooFast, SameAgain, NotHere, NoGuild,
        CameOnline, WentOffline, Befriended, Unfriended, Ignored, Unignored, ListFull, OnListAlready, OneMoment,
        GuildFounded, BadGuildName, GuildNameTaken, HasGuild, GuildFull, NotYourRank, CameIntoGuild, LeftGuild, SentFromGuild, YouLeftGuild, NewRank,
        TooFewBuilders, NothingToRaise, HouseFinished, RaisingBegins, NoRaising, GiveMoreFirst, HouseGrew, LeaderNotGone,
        WelcomeToGuild, NotInGuild, HouseTooSmall, AtTheHouse, WeekDone, NothingWaits, NothingThere, LockerFull, OwnLockerFull, EnoughToday,
        TripGathers, TripDone, TripTooFew, DepthsTaken, TripBack, TripTurnedBack,
    }

    /// <summary>The rules of talking: how far words carry, how long they are, how often one may.</summary>
    public static class TalkRules
    {
        public const int MostLetters = 200;
        public const float SayReach = 25f, YellReach = 110f;
        /// <summary>Lines one may say at once, and seconds until the next one is there again.</summary>
        public const float AtOnce = 6f, Every = 1.5f;
        /// <summary>The part of the world hears less of one person.</summary>
        public const float ZoneCost = 2.5f;
        /// <summary>Seconds in which the same words to the same people do not pass again.</summary>
        public const int SameWithin = 20;

        /// <summary>The words as they are passed on: no line breaks or control letters, single spaces, a sensible length. "" = nothing to say.</summary>
        public static string Clean(string words)
        {
            var to = new StringBuilder(Math.Min(words.Length, MostLetters));
            int marks = 0;
            for (int i = 0; i < words.Length && to.Length < MostLetters; i++)
            {
                char c = words[i];
                var kind = char.GetUnicodeCategory(c);
                if (char.IsWhiteSpace(c)) { if (to.Length > 0 && to[to.Length - 1] != ' ') to.Append(' '); continue; }
                if (kind is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.PrivateUse) continue;
                // piles of marks on one letter would run over the lines above
                marks = kind is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.EnclosingMark ? marks + 1 : 0;
                if (marks > 2) continue;
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= words.Length || !char.IsLowSurrogate(words[i + 1]) || to.Length + 2 > MostLetters) continue;
                    to.Append(c).Append(words[++i]);
                }
                else if (!char.IsLowSurrogate(c)) to.Append(c);
            }
            return to.ToString().TrimEnd();
        }

        /// <summary>What the player reads. {0} is a name.</summary>
        public static string Words(Told what) => what switch
        {
            Told.NobodyThere => "Nobody called {0} is here", Told.TooFar => "{0} is too far away", Told.Yourself => "That is you", Told.InDungeon => "Not inside a dungeon",
            Told.AlreadyTogether => "{0} is in your party already", Told.HasParty => "{0} has a party already", Told.PartyFull => "The party is full", Told.NotLeader => "Only the leader can do that",
            Told.NoParty => "You are in no party", Told.Busy => "{0} is thinking about another invitation", Told.AskedThem => "You invited {0}",
            Told.SaidNo => "{0} said no", Told.NoAnswer => "{0} did not answer", Told.CameIn => "{0} joined the party", Told.Went => "{0} left the party", Told.SentOut => "{0} was sent out of the party",
            Told.YouWereSentOut => "You were sent out of the party", Told.NewLeader => "{0} leads the party now", Told.LineLost => "{0} lost the connection", Told.LineBack => "{0} is back", Told.PartyOver => "The party is over",
            Told.TooFast => "Slow down a little", Told.SameAgain => "You just said that", Told.NotHere => "Nobody can hear that from here", Told.NoGuild => "You are in no guild",
            Told.CameOnline => "{0} is here now", Told.WentOffline => "{0} has gone", Told.Befriended => "{0} is on your list of friends", Told.Unfriended => "{0} is off your list of friends",
            Told.Ignored => "You hear nothing more of {0}", Told.Unignored => "You hear {0} again", Told.ListFull => "That list is full", Told.OnListAlready => "{0} is on that list already", Told.OneMoment => "One moment",
            Told.GuildFounded => "{0} is founded", Told.BadGuildName => "A guild's name has 3 to 24 letters, and nothing rude", Told.GuildNameTaken => "There is a guild called {0} already", Told.HasGuild => "{0} is in a guild already", Told.GuildFull => "The guild is full",
            Told.NotYourRank => "Your rank does not allow that", Told.CameIntoGuild => "{0} joined the guild", Told.LeftGuild => "{0} left the guild", Told.SentFromGuild => "{0} was sent out of the guild", Told.YouLeftGuild => "You are no longer in {0}", Told.NewRank => "{0} has a new rank",
            Told.TooFewBuilders => "Too few members have been building lately", Told.NothingToRaise => "Nothing waits in the yard", Told.HouseFinished => "The house is finished", Told.RaisingBegins => "{0} calls everybody to the raising",
            Told.NoRaising => "No raising is under way", Told.GiveMoreFirst => "Only who gave a full share in two of the last weeks can work here", Told.HouseGrew => "The guild house is a {0} now", Told.LeaderNotGone => "The leader has been building lately",
            Told.WelcomeToGuild => "You belong to {0} now", Told.NotInGuild => "Nobody of that name is in the guild", Told.HouseTooSmall => "The guild house is not tall enough for that", Told.AtTheHouse => "Only at a guild house",
            Told.WeekDone => "{0}: the guild's work of the week is done. Your reward waits at the house", Told.NothingWaits => "Nothing waits for you at the house", Told.NothingThere => "It is not there any more",
            Told.LockerFull => "The guild's Locker is full", Told.OwnLockerFull => "Something from the guild waits until your Locker has room", Told.EnoughToday => "You have taken enough from the guild's Locker for today",
            Told.TripGathers => "{0} gathers people for the expedition", Told.TripDone => "This week's expedition has been down", Told.TripTooFew => "An expedition takes eighteen people, five in every crew", Told.DepthsTaken => "Another guild is down there",
            Told.TripBack => "The expedition is back. Two chests for each of you wait at the house", Told.TripTurnedBack => "The expedition turned back. It may try again",
            _ => "",
        };
    }
}
