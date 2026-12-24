namespace Rider.Rules;

/// <param name="How">Where it comes from, in a few words.</param>
public sealed record Entry(string Id, string Name, string How);
/// <param name="Aside">For itself: it counts for no rank and no total, so nobody has to play chess to own everything.</param>
public sealed record Page(string Name, Entry[] Entries, bool Aside = false);
/// <param name="Count">Entries needed for it.</param>
public sealed record Rank(int Count, string Title);

/// <summary>Everything there is to have had once. What was sold, eaten or lost since still counts.</summary>
public static class Log
{
    static string Kill(string foe) => "kill " + foe;
    public static string Of(in Gear g) => (g.Prize ? "cursed " : "gear ") + g.Slot + " " + g.Tier + (g.Slot >= Slot.Frame ? "" : " " + g.Style);
    static Entry It(string item, string how) => new(item, Items.Of(item).Name, how);

    public static readonly Page[] Pages = Make();
    static Page[] Make()
    {
        string Rare(Foe f) => $"{f.Name}, about one in {Drops.Of(f.Id).OneIn}";
        Entry[] Of8(string kind, Func<int, string> how) => [.. Enumerable.Range(0, 8).Select(t => It(kind + t, how(t)))];
        string Skilled(Skill s, int t) => $"{s} {Tiers.All[t].Level}";
        IEnumerable<Entry> Left(IEnumerable<Foe> foes) => foes.SelectMany(f => { var d = Drops.Of(f.Id); return new[] { new Entry(Kill(f.Id), f.Name, "Beat it once"), d.Rare != null ? It(d.Rare, Rare(f)) : new Entry(Of(d.Wear!.Value), d.Wear.Value.Name, Rare(f)) }; });
        List<Gear> gear = [], cursed = [];
        for (int t = 0; t < 8; t++)
        {
            foreach (var slot in new[] { Slot.Weapon, Slot.Body, Slot.Helm }) foreach (var style in Enum.GetValues<Style>()) { gear.Add(new(slot, t, style)); if (t > 0) cursed.Add(new(slot, t, style, true)); }
            foreach (var slot in new[] { Slot.Frame, Slot.Wheels, Slot.Drivetrain }) gear.Add(new(slot, t));
        }
        var rares = Drops.List.Where(d => d.Wear != null).Select(d => d.Wear!.Value).ToHashSet(); cursed.RemoveAll(rares.Contains);
        return
        [
            new("Bosses", [.. Left(Foes.List.Where(f => f.Boss))]),
            new("Foes", [.. Left(Foes.List.Where(f => !f.Boss))]),
            new("Clues", [.. Enumerable.Range(0, 4).Select(k => new Entry("casket " + k, new[] { "Easy", "Medium", "Hard", "Elite" }[k] + " casket", "Follow its scroll to the end")), .. Clues.Looks.SelectMany((l, k) => l.Select(i => It(i, $"{new[] { "Easy", "Medium", "Hard", "Elite" }[k]} caskets")))]),
            new("Gathering", [.. Of8("ore", t => Skilled(Skill.Mining, t)), .. Of8("log", t => Skilled(Skill.Woodcutting, t)), .. Of8("fish", t => Skilled(Skill.Fishing, t)), .. Of8("herb", t => Skilled(Skill.Herblore, t)), .. Of8("crop", t => Skilled(Skill.Farming, t)), .. Of8("hide", t => "Foes and prey")]),
            new("Making", [.. Of8("bar", t => Skilled(Skill.Smithing, t)), .. Of8("dish", t => Skilled(Skill.Cooking, t)), .. Of8("food", t => Skilled(Skill.Cooking, t)), .. Of8("pie", t => Skilled(Skill.Cooking, t)), .. Of8("potion", t => Skilled(Skill.Herblore, t)), .. Of8("rune", t => Skilled(Skill.Runecraft, t)), .. Of8("arrow", t => Skilled(Skill.Fletching, t)), .. Of8("load", t => Skilled(Skill.Construction, t))]),
            new("Prey", [.. Enumerable.Range(0, 8).Select(t => new Entry("prey " + t, Jobs.Of("hunt" + t).Name, Skilled(Skill.Hunter, t)))]),
            new("Finds", [.. Finds.List.Select(f => It(f.Id, f.Id == "find_parcel" ? "Making things" : f.Skill.ToString())), .. Finds.List.Select(f => It(f.Look, $"{f.Name}, one in {Finds.LookIn}")), .. Of8("relic", t => "The Wilderness")]),
            new("Pets", [.. Pets.List.Select(p => It(p.Id, Foes.Knows(p.Of) ? Foes.Of(p.Of).Name : p.Of))]),
            new("Capes", [.. Enum.GetValues<Skill>().Select(s => It("cape_" + s, $"{s} {Levels.Most}"))]),
            new("Favours", [.. "bell_tag flag_duck bell_crier hat_chicken flag_mop flag_pen hat_hivis cape_book hat_timothy hat_halo hat_understudy cape_complaints cape_towel cape_fur hat_apple flag_sandwich hat_egg flag_potato flag_vote bell_squeak cape_season flag_correction".Split(' ').Select(l => It(l, "Somebody's thanks"))]),
            new("Routes", [.. "bell_cow flag_lantern cape_dots cape_yellow".Split(' ').Select(l => It(l, "Medals on routes"))]),
            new("Gear", [.. gear.Select(g => new Entry(Of(g), g.Name, $"Make it, tier {g.Tier + 1}"))]),
            new("Cursed gear", [.. cursed.Select(g => new Entry(Of(g), g.Name, g.Tier == 7 ? "The last two bosses" : Foes.List.First(f => f.Seal == g.Tier).Name))]),
            new("Home", [.. Home.Rooms.SelectMany(r => Enumerable.Range(1, r.Grades).Select(g => new Entry($"home {r.Id} {g}", $"{r.Name} {g}", Home.Does(r.Id, g))))]),
            new("Shops", [.. Items.Looks.Where(l => Items.Of(l).Value > 0).Select(l => It(l, $"{Items.Of(l).Value:N0} coins")), It("hat_peg", "The bounty clerk"), It("flag_bounty", "The bounty clerk")]),
            new("Chess", [.. Rider.Rules.Chess.ChessDeeds.Feats.Select(f => new Entry(f.Id, f.Name, f.How))], true),
        ];
    }
    static readonly HashSet<string> s_known = [.. Pages.SelectMany(p => p.Entries).Select(e => e.Id)];
    public static bool Knows(string id) => s_known.Contains(id);
    /// <summary>What belongs to a page that stands aside.</summary>
    static readonly HashSet<string> s_aside = [.. Pages.Where(p => p.Aside).SelectMany(p => p.Entries).Select(e => e.Id)];
    public static readonly Page Chess = Pages.First(p => p.Name == "Chess");
    /// <summary>Everything that counts, and how much of it somebody has: what stands aside is not in it.</summary>
    public static int All => s_known.Count - s_aside.Count;
    public static int Have(Hero h) { int n = h.Got.Count; foreach (string id in s_aside) if (h.Got.Contains(id)) n--; return n; }
    static readonly Dictionary<string, Entry> s_by = Pages.SelectMany(p => p.Entries).ToDictionary(e => e.Id);
    public static Entry Of(string id) => s_by[id];

    public static (int Have, int All) Done(Hero h) => (Have(h), All);
    public static (int Have, int All) Done(Hero h, Page p) => (p.Entries.Count(e => h.Got.Contains(e.Id)), p.Entries.Length);

    /// <summary>Each brings a title, a lamp, and everything rare is a little likelier for good.</summary>
    public static readonly Rank[] Ranks =
    [
        new(10, "Hoarder"), new(25, "Has a Shoebox"), new(50, "Has a Shed"), new(75, "Knows a Guy"), new(100, "Is the Guy"), new(130, "Small Museum"), new(160, "Unlicensed Museum"), new(200, "Customs Want a Word"),
        new(240, "Archaeological Risk"), new(290, "Owns the Label Maker"), new(340, "Curator's Nightmare"), new(390, "Buried With It All"), new(All, "Owes Nobody a Spoon"),
    ];
    public const float LuckEach = 0.01f;
    /// <summary>How many ranks are reached, 0 for none.</summary>
    public static int RankOf(Hero h) => Have(h) is var n ? Ranks.Count(r => n >= r.Count) : 0;
    public static string Does(int rank) => FormattableString.Invariant($"Everything rare is {rank * LuckEach:0%} likelier");
}
