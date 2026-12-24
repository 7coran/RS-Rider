using System.Globalization;
using Rider.Rules.Chess;

namespace Rider.Rules.Chess
{
    /// <summary>Something that is there to be had once at the board: a trophy, a thing to be seen in, a kind of puzzle that sits. Id is its entry in the log; where it is an item too, that comes along.</summary>
    /// <param name="Far">How far somebody is, and how far it is.</param>
    /// <param name="Taught">A minute's lesson from whoever was beaten.</param>
    public sealed record Feat(string Id, string Name, string How, Func<Hero, (int Have, int Of)> Far, Skill? Taught = null);

    /// <summary>
    /// What a rider has done at the board, and what it brings. It stands in <see cref="Hero.Counts"/>, so it is saved with them: "chess solved", "chess solved fork", "chess clean", "chess run", "chess longest",
    /// "chess won", "chess beat charlie", "chess clock", "chess clock 3", "chess best"; "chess rating" and "chess tried" are written by the board, which knows what went wrong too. Everything is had once and never
    /// again, but for a few coins a day: nobody can level here instead of riding.
    /// </summary>
    public static class ChessDeeds
    {
        /// <summary>The kinds of puzzles, the easiest first. The names stand in puzzle files, quests and saves: never change one.</summary>
        public static readonly string[] Kinds = ["mate1", "hanging", "fork", "pin", "skewer", "discovered", "sacrifice", "mate2", "promotion", "endgame", "mate3"];

        /// <summary>So many of a kind, and it sits. So many puzzles make a day's set. So many must have been tried before a rating says anything.</summary>
        public const int Sits = 10, Daily = 3, Settled = 20;
        public static int Count(Hero h, string what) => h.Counts.GetValueOrDefault("chess " + what);
        public static int Beaten(Hero h) => Players.All.Count(p => Count(h, "beat " + p.Id) > 0);
        /// <summary>The best rating so far, or 0 while it is still a guess.</summary>
        public static int Best(Hero h) => Count(h, "best");

        public static readonly Feat[] Feats = Make();
        static Feat[] Make()
        {
            (string Id, string Name, Skill Taught)[] trophies =
            [
                ("chicken", "Small brass medal", Skill.Cooking), ("charlie", "One spare pawn", Skill.Thieving), ("romeo", "Romeo's queen, never the same", Skill.Magic), ("gunthor", "Half a table", Skill.Strength),
                ("banker", "The bank's only loss, framed", Skill.Crafting), ("lawrence", "Empty flask, blessed", Skill.Prayer), ("reldo", "Book four hundred and one", Skill.Runecraft), ("duck", "A feather. No comment", Skill.Fishing),
            ];
            (string Name, string Many)[] kinds =
            [
                ("One move, no witnesses", "mates in one"), ("Finders keepers", "free pieces"), ("Two birds, one horse", "forks"), ("Nobody move", "pins"), ("After you, Your Majesty", "skewers"), ("Behind the curtain", "discovered attacks"),
                ("Generous to a fault", "sacrifices"), ("Fair warning", "mates in two"), ("The pawn's pension", "promotions"), ("Last ones at the party", "endgames"), ("A long story, badly ended", "mates in three"),
            ];
            Func<Hero, (int, int)> So(string what, int of) => h => (Math.Min(of, Count(h, what)), of);
            return
            [
                .. trophies.Select(t => new Feat("trophy_" + t.Id, t.Name, "Beat " + Mid(Players.Of(t.Id)!.Name), So("beat " + t.Id, 1), t.Taught)),
                new("bell_pawn", Items.Of("bell_pawn").Name, "Solve 25 puzzles", So("solved", 25)),
                new("flag_fallen", Items.Of("flag_fallen").Name, "Win a game with a clock", So("clock", 1)),
                new("hat_knight", Items.Of("hat_knight").Name, $"Solve {Sits} puzzles of every kind", h => (Kinds.Count(k => Count(h, "solved " + k) >= Sits), Kinds.Length)),
                new("cape_board", Items.Of("cape_board").Name, "Beat all eight", h => (Beaten(h), Players.All.Length)),
                .. Kinds.Select((k, i) => new Feat("chess " + k, kinds[i].Name, $"Solve {Sits} {kinds[i].Many}", So("solved " + k, Sits))),
            ];
        }
        /// <summary>A name in the middle of a sentence.</summary>
        static string Mid(string name) => name.StartsWith("The ") ? "the " + name[4..] : name;
        public static Feat? Of(string id) => Array.Find(Feats, f => f.Id == id);
        /// <summary>What is nearest to being had, by the share that is done.</summary>
        public static Feat? Next(Hero h) => Feats.Where(f => !h.Got.Contains(f.Id)).MaxBy(f => { var (have, of) = f.Far(h); return have / (double)of; });

        /// <summary>Titles for a best rating, and one for having beaten everybody.</summary>
        public static readonly Rank[] Ranks = [new(1000, "Knows How the Horse Goes"), new(1200, "Menace of the Park Bench"), new(1400, "Saw That Coming"), new(1600, "Banned From the Cafe"), new(1800, "Plays Reldo for Money"), new(2000, "Grandmaster, Self-Certified")];
        public const string All = "Out-Quacked the Duck";
        public static IEnumerable<string> Titles(Hero h)
        {
            foreach (var r in Ranks) if (Best(h) >= r.Count) yield return r.Title;
            if (Beaten(h) == Players.All.Length) yield return All;
        }

        /// <summary>What the day's set pays: about as much as a minute or two of honest theft.</summary>
        public static int Pays(Hero h) => (int)(50 * Math.Pow(2, Tiers.For((int)h.Best)));
        /// <summary>How many of the day's puzzles are done, and whether they are paid.</summary>
        public static (int Done, bool Paid) Today(Hero h, int day) => Count(h, "day") == day ? (Math.Min(Daily, Count(h, "today")), Count(h, "today") >= Daily) : (0, false);
    }
}

namespace Rider.Rules
{
    public sealed partial class Adventure
    {
        /// <summary>Which day it is, for the set of the day.</summary>
        public Func<int> Day = () => DateOnly.FromDateTime(DateTime.Now).DayNumber;
        /// <summary>The board stands beside the ride and tells its news between two steps, where the next step would wipe it away. So it waits here for that step.</summary>
        readonly List<Event> _board = [];
        void Board(Action tells)
        {
            int at = News.Count; tells();
            _board.AddRange(News.Skip(at)); News.RemoveRange(at, News.Count - at);
        }

        /// <summary>A puzzle was solved. Clean: at the first try and without help. The rating was changed by the board already.</summary>
        public void ChessSolved(string kind, int rating, bool clean) => Board(() =>
        {
            Tell(Aim.Solve, kind); Tell(Aim.Solve, "any");
            Counts("solved"); Counts("solved " + kind); Did(Deed.Solve, kind);
            if (clean) { Counts("clean"); int run = Counts("run"); if (run > ChessDeeds.Count(Hero, "longest")) Hero.Counts["chess longest"] = run; } else Hero.Counts.Remove("chess run");
            if (ChessDeeds.Count(Hero, "tried") >= ChessDeeds.Settled && ChessDeeds.Count(Hero, "rating") is var now && now > ChessDeeds.Best(Hero))
            {
                int was = ChessDeeds.Best(Hero); Hero.Counts["chess best"] = now;
                foreach (var r in ChessDeeds.Ranks) if (was < r.Count && now >= r.Count) News.Add(new(What.Titled, r.Title, r.Count, Worth: true));
            }
            Today(); Feats();
        });

        /// <summary>A whole game was won against one of <see cref="Players"/>. Minutes is what the clock began with, 0 without a clock.</summary>
        public void ChessBeat(string player, int minutes) => Board(() =>
        {
            Tell(Aim.Beat, player); Tell(Aim.Beat, "any");
            bool all = ChessDeeds.Beaten(Hero) == Players.All.Length;
            Counts("won"); Counts("beat " + player); Did(Deed.Beat, player);
            if (minutes > 0) { Counts("clock"); Counts("clock " + minutes.ToString(CultureInfo.InvariantCulture)); Did(Deed.Timed, minutes.ToString(CultureInfo.InvariantCulture)); }
            Feats();
            if (!all && ChessDeeds.Beaten(Hero) == Players.All.Length) News.Add(new(What.Titled, ChessDeeds.All, 0, Worth: true));
        });

        int Counts(string what) { Hero.Add(Hero.Counts, "chess " + what, 1); return ChessDeeds.Count(Hero, what); }

        /// <summary>Three puzzles a day pay a little, whichever they are and however long they took. Whose clock went wrong is paid again as soon as it goes right.</summary>
        void Today()
        {
            int day = Day(), last = ChessDeeds.Count(Hero, "day");
            if (day < last && last - day < 2) return;
            if (day != last) (Hero.Counts["chess day"], Hero.Counts["chess today"]) = (day, 0);
            if (Counts("today") != ChessDeeds.Daily) return;
            int coins = ChessDeeds.Pays(Hero); Hero.Add(Hero.Bank, "coins", coins); Counts("days"); News.Add(new(What.Daily, "coins", coins)); Did(Deed.Daily, "any");
        }

        /// <summary>Whatever is reached by now and was never had before.</summary>
        void Feats()
        {
            foreach (var f in ChessDeeds.Feats)
            {
                if (Hero.Got.Contains(f.Id) || f.Far(Hero) is var (have, of) && have < of) continue;
                Hero.Got.Add(f.Id); if (Items.All.ContainsKey(f.Id)) Hero.Add(Hero.Bank, f.Id, 1);
                News.Add(new(What.Feat, f.Id, Log.Done(Hero, Log.Chess).Have, Worth: true));
                // a minute's worth, as a lamp gives it: the same for everybody, however hard they made it for themselves
                if (f.Taught is { } s) { Gain(s, Levels.Rate(Hero[s])); Say((int)s); }
            }
        }
    }
}
