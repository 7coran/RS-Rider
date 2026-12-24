namespace Rider.Rules;

/// <summary>Which of the three a sword arm learns. With a bow or a staff only the defensive one matters: half of what is learned goes to Defence.</summary>
/// <summary>What fighting teaches. Balanced, where everybody starts, always teaches what is furthest behind, so nobody has to know about it.</summary>
public enum Stance : byte { Accurate, Aggressive, Defensive, Balanced }

/// <summary>Everything one rider has. Saved whole by <see cref="Save"/>.</summary>
public sealed class Hero
{
    public string Name = "Rider";
    /// <summary>Tells riders of the same name apart, and one rider on two computers together. Given with the first save.</summary>
    public string Id = "";
    public readonly double[] Points = new double[Levels.Count];
    public readonly SortedDictionary<string, int> Bag = [], Bank = [];
    public readonly List<Gear> Owned = [];
    /// <summary>What is worn of each style, and the bike's three parts under style 0.</summary>
    public readonly Gear?[,] Worn = new Gear?[3, 6];
    public Style Style;
    public Stance Stance = Stance.Balanced;
    /// <summary>The one of the three that a stance comes to in a fight of this style. Armour may lag a little.</summary>
    public Stance Learns(Style style)
    {
        if (Stance != Stance.Balanced) return Stance;
        int d = this[Skill.Defence] + 2;
        // whoever has nothing left to learn with their arms learns to take it, or the last two levels of Defence would never come
        if (d < Levels.Most + 2 && (style == Style.Melee ? Math.Min(this[Skill.Attack], this[Skill.Strength]) : this[Of(style)]) == Levels.Most) return Stance.Defensive;
        return style != Style.Melee ? d < this[Of(style)] ? Stance.Defensive : Stance.Accurate
            : d < Math.Min(this[Skill.Attack], this[Skill.Strength]) ? Stance.Defensive : this[Skill.Attack] <= this[Skill.Strength] ? Stance.Accurate : Stance.Aggressive;
    }
    public int Seals;
    public readonly SortedDictionary<string, int> Killed = [];
    /// <summary>Quest and step; finished ones stand at -1.</summary>
    public readonly SortedDictionary<string, int> Quests = [];
    public readonly SortedDictionary<string, int> Counts = [];
    public readonly SortedSet<string> Marks = [];
    public string? Contract; public int ContractLeft;
    public double Metres, Climbed, Seconds;
    public string At = "";
    /// <summary>Seconds of warmth left from a fire, and of what a potion does and how much (a share on top of Attack and Defence).</summary>
    public double Warm, BoostLeft; public float Boost;
    /// <summary>Prayer points left, what is being prayed for (<see cref="Prayers"/>), and the riding second of the last free way home.</summary>
    public float PrayerLeft = 1; public readonly SortedSet<string> Praying = []; public double HomeAt;
    /// <summary>The clue scroll that is being followed.</summary>
    public Scroll? Scroll;
    /// <summary>What was bought on the Exchange in these four hours, and which four hours they are.</summary>
    public readonly SortedDictionary<string, int> Bought = []; public int BoughtIn;
    /// <summary>What grows where, by the patch's name.</summary>
    public readonly SortedDictionary<string, Plot> Patches = [];
    /// <summary>The house: grades by room, and how many loads lie in the grade that is being built.</summary>
    public readonly SortedDictionary<string, int> Home = [], Laid = [];
    /// <summary>Everything of the collection log that was ever theirs, by its entry.</summary>
    public readonly SortedSet<string> Got = [];
    /// <summary>Errands of the diaries: how far, or -1 for done.</summary>
    public readonly SortedDictionary<string, int> Diary = [];
    /// <summary>Lamps not rubbed yet, by kind.</summary>
    public readonly int[] Lamps = new int[4];
    /// <summary>What finished diaries give. Worked out by <see cref="Diaries.Give"/>, never saved.</summary>
    public readonly float[] Boons = new float[Enum.GetValues<Boon>().Length];
    /// <summary>The title they chose; without one it is the log's latest.</summary>
    public string? Called;
    /// <summary>What is shown off, by its place (cape, hat, bell, flag, pet).</summary>
    public readonly SortedDictionary<string, string> Shown = [];

    public const double WarmMost = 1800, BoostLasts = 600;
    public const float Prayed = 0.15f;
    public static double Warms(int firemaking) => 0.04 + firemaking * 0.0008;

    public Hero()
    {
        Points[(int)Skill.Hitpoints] = Levels.Total(10);
        foreach (var s in Enum.GetValues<Style>()) Give(new(Slot.Weapon, 0, s));
        Give(new(Slot.Frame, 0)); Give(new(Slot.Wheels, 0)); Give(new(Slot.Drivetrain, 0));
        Add(Bag, "food0", 5);
    }

    /// <summary>A number out of <see cref="Unlocks"/> at this rider's level.</summary>
    public float Gift(Skill s, Gift g) => Unlocks.At(s, g, this[s]);
    public float Has(Boon b) => Boons[(int)b];
    /// <summary>What perks of a kind come to (<see cref="Perks"/>), all of them or one skill's.</summary>
    public float Perk(Does d, Skill? of = null) => Perks.Sum(this, d, of);
    /// <summary>Seconds of fresh legs left, and how much faster they are. Not saved: they are gone after a night's sleep.</summary>
    public double Fresh; public float FreshBy;
    public int Grade(string room) => Home.GetValueOrDefault(room);
    /// <summary>How much likelier everything rare is: the log's rank, heads on the wall, a diary. 1 for nobody special.</summary>
    public float Luck => 1 + Log.RankOf(this) * Log.LuckEach + Rules.Home.Heads(Grade("trophies")) + Has(Boon.Luck) + Perk(Does.Luck);
    /// <summary>How often a piece uses nothing up, and how often two come at once.</summary>
    public float Saves(Skill s) => Gift(s, Rules.Gift.Save) is > 0 and var g ? g + Rules.Home.Tools(Grade("workshop")) + Has(Boon.Save) : 0;
    public float Seconds2(Skill s) => Gift(s, Rules.Gift.Second) is > 0 and var g ? g + Has(Boon.Second) : 0;
    /// <summary>What this rider packs to eat: twelve bites, and more from a kitchen of their own.</summary>
    public int Bites => Adventure.Bites + Rules.Home.Bites(Grade("kitchen")) + (int)Has(Boon.Bites) + (int)Perk(Does.Bites);
    public string Title => Called ?? (Log.RankOf(this) is > 0 and var r ? Log.Ranks[r - 1].Title : "");

    public int this[Skill s] => Levels.Of(Points[(int)s]);
    public int Total { get { int t = 0; for (int i = 0; i < Levels.Count; i++) t += Levels.Of(Points[i]); return t; } }
    public static Skill Of(Style s) => s switch { Style.Melee => Skill.Strength, Style.Ranged => Skill.Ranged, _ => Skill.Magic };
    /// <summary>The skill that a weapon of this style asks for.</summary>
    public static Skill Gate(Style s) => s == Style.Melee ? Skill.Attack : Of(s);
    /// <summary>How good somebody is at a style: a sword needs an eye as much as an arm.</summary>
    public float Fights(Style s) => s == Style.Melee ? (this[Skill.Attack] + this[Skill.Strength]) / 2f : this[Of(s)];
    /// <summary>Their best style's level: what sort of foe is one for them.</summary>
    public float Best => MathF.Max(Fights(Style.Melee), MathF.Max(this[Skill.Ranged], this[Skill.Magic]));
    /// <summary>RuneScape's combat level, 3 to 126.</summary>
    public int Combat => (int)(0.25 * (this[Skill.Defence] + this[Skill.Hitpoints] + this[Skill.Prayer] / 2)
        + 0.325 * Math.Max(this[Skill.Attack] + this[Skill.Strength], Math.Max(this[Skill.Ranged] * 3 / 2, this[Skill.Magic] * 3 / 2)));

    /// <summary>As much of one thing as fits into a pile; whoever rides for years on end gets there with coins, and then the rest rolls into the gutter.</summary>
    public const int Pile = 1_000_000_000;
    public static void Add(SortedDictionary<string, int> to, string item, int n)
    {
        int now = (int)Math.Min(Pile, (long)to.GetValueOrDefault(item) + n);
        if (now < 0) throw new InvalidOperationException($"{item}: {now}");
        if (now == 0) to.Remove(item); else to[item] = now;
    }
    public int Has(string item) => Bag.GetValueOrDefault(item) + Bank.GetValueOrDefault(item);
    /// <summary>Takes from the bag first, then the bank.</summary>
    public bool Take(string item, int n)
    {
        if (Has(item) < n) return false;
        int bag = Math.Min(n, Bag.GetValueOrDefault(item));
        if (bag > 0) Add(Bag, item, -bag);
        if (n > bag) Add(Bank, item, bag - n);
        return true;
    }
    public float Load { get { float w = 0; foreach (var (i, n) in Bag) w += Items.Of(i).Weight * n; return w; } }
    public int Loot { get { int v = 0; foreach (var (i, n) in Bag) if (Items.Of(i).Kind == Kind.Loot) v += Items.Of(i).Value * n; return v; } }

    /// <summary>How many single things stay with whoever falls in the Wilderness.</summary>
    public int Keeps => 3 + (int)Has(Boon.Keeps) + (int)Prayers.Of(this, Helps.Keeps);
    /// <summary>Beaten in the Wilderness: the three most valuable single things stay in the bag, all else in it is gone. What it was worth comes back.</summary>
    public int Fall()
    {
        long gone = 0; int stay = Keeps;
        foreach (var (i, n) in Bag.OrderByDescending(b => Items.Of(b.Key).Value).ToArray())
        {
            int keeps = Math.Min(stay, n); stay -= keeps;
            if (n > keeps) { Add(Bag, i, keeps - n); gone += (long)Items.Of(i).Value * (n - keeps); }
        }
        return (int)Math.Min(gone, int.MaxValue);
    }

    int Part(Slot s) => Worn[0, (int)s]?.Tier ?? 0;
    /// <summary>
    /// Kilograms that fit on the bike: ten to begin with and about thirty for a champion, as real bags hold. Every one of them is felt on a hill,
    /// so nobody is offered more than somebody with 80 watts can get over a bridge.
    /// </summary>
    public float Room => 10 + 1.5f * Part(Slot.Frame) + Gift(Skill.Agility, Rules.Gift.Carry) + Gift(Skill.Strength, Rules.Gift.Carry) + Rules.Home.Kilos(Grade("shed")) + Has(Boon.Room) + Perk(Does.Room);
    /// <summary>How much faster the wheels roll in the game's world than the legs alone would make them.</summary>
    public float Roll => 1 + 0.03f * Part(Slot.Wheels) + Gift(Skill.Agility, Rules.Gift.Roll) + Perk(Does.Roll) + (Fresh > 0 ? FreshBy : 0);
    /// <summary>What the bags feel like on a hill, kilograms.</summary>
    public float Felt => MathF.Min(Load, Room) * (1 - Perk(Does.Light));
    /// <summary>How much sooner a pattern sits.</summary>
    public float Smooth => 1 + 0.06f * Part(Slot.Drivetrain);

    public bool MayWear(in Gear g) => Seals >= Tiers.Seals(g.Tier) && (g.Slot switch
    {
        Slot.Weapon => this[Gate(g.Style)], Slot.Body or Slot.Helm => this[Skill.Defence], _ => this[Skill.Agility],
    }) >= Tiers.All[g.Tier].Level;

    /// <summary>Into the wardrobe, and on if it is better than what is worn.</summary>
    public bool Give(in Gear g)
    {
        if (!Owned.Contains(g)) Owned.Add(g);
        return Wear(g);
    }
    public bool Wear(in Gear g)
    {
        int style = g.Slot >= Slot.Frame ? 0 : (int)g.Style;
        if (!MayWear(g) || Worn[style, (int)g.Slot] is { } now && now.Power >= g.Power) return false;
        Worn[style, (int)g.Slot] = g;
        return true;
    }
    public void WearBest() { foreach (var g in Owned) Wear(g); }

    float Boosted => BoostLeft > 0 ? 1 + Boost : 1;
    public float Attack => (Fights(Style) + (Worn[(int)Style, (int)Slot.Weapon]?.Power ?? 0)) * Boosted * (1 + (Style == Style.Melee ? (Prayers.Of(this, Helps.Attack) + Prayers.Of(this, Helps.Strength)) / 2 : Prayers.Of(this, Style == Style.Ranged ? Helps.Ranged : Helps.Magic)));
    public float Defence => (this[Skill.Defence] + ((Worn[(int)Style, (int)Slot.Body]?.Power ?? 1) * 0.6f + (Worn[(int)Style, (int)Slot.Helm]?.Power ?? 1) * 0.4f)) * Boosted * (1 + Prayers.Of(this, Helps.Defence));
    /// <summary>What warm legs add to health, a share of it. Better at fires, better warmed.</summary>
    public float Warmth => (Warm > 0 ? (float)Warms(this[Skill.Firemaking]) + Perk(Does.Warm) : 0) + Perk(Does.Health);
    /// <summary>The best potion there is, in the bag or the bank.</summary>
    public string? Potion { get { for (int t = 7; t >= 0; t--) if (Has("potion" + t) > 0) return "potion" + t; return null; } }
    /// <param name="kept">A sip that leaves the bottle full.</param>
    public bool Drink(bool kept = false)
    {
        if (Potion is not { } p) return false;
        if (!kept) Take(p, 1);
        (Boost, BoostLeft) = (0.03f + 0.003f * Tiers.For(Items.Of(p).Level), BoostLasts - 600 + Perk(Does.Lasts) + Gift(Skill.Hitpoints, Rules.Gift.Lasts) + Gift(Skill.Herblore, Rules.Gift.Lasts));
        return true;
    }

    /// <summary>Points for a skill; the levels gained. The last one comes with a cape.</summary>
    public int Learn(Skill s, double points)
    {
        int before = this[s];
        Points[(int)s] = Math.Min(Points[(int)s] + points, Levels.Total(Levels.Most));
        int up = this[s] - before;
        if (up > 0) { WearBest(); if (this[s] == Levels.Most) Add(Bank, "cape_" + s, 1); }
        return up;
    }
    /// <summary>Puts a cape, hat, bell, flag or pet on show, or takes it off again.</summary>
    public bool Show(string look)
    {
        if (Items.Of(look).Kind != Kind.Look || Has(look) == 0) return false;
        string at = Items.Place(look);
        if (Shown.GetValueOrDefault(at) == look) Shown.Remove(at); else Shown[at] = look;
        return true;
    }

    public bool CanMake(in Gear g)
    {
        var (parts, skill) = Jobs.Recipe(g);
        if (Seals < Tiers.Seals(g.Tier) || this[skill] < Jobs.Makes(g)) return false;
        foreach (var (i, n) in parts) if (Has(i) < n) return false;
        return true;
    }
    public bool Make(in Gear g)
    {
        if (!CanMake(g)) return false;
        foreach (var (i, n) in Jobs.Recipe(g).In) Take(i, n);
        Give(g);
        return true;
    }

    /// <summary>Where a room's next grade stands: what it costs this rider, or nothing when it is as good as it gets.</summary>
    public Cost? Next(string room)
    {
        int g = Grade(room) + 1; if (g > Rules.Home.Of(room).Grades) return null;
        var c = Rules.Home.Cost(room, g);
        return c with { Coins = (int)(c.Coins * (1 - Gift(Skill.Construction, Rules.Gift.Cheap))) };
    }
    public bool CanBuild(string room) => !Laid.ContainsKey(room) && Next(room) is { } c && this[Skill.Construction] >= c.Level && Seals >= c.Seals && Has("bar" + c.Tier) >= c.Bars && Has("coins") >= c.Coins;
    /// <summary>Pays bars and coins for the next grade; from then on it takes only planks and pedalling (<see cref="Adventure.Build"/>).</summary>
    public bool Build(string room)
    {
        if (!CanBuild(room)) return false;
        var c = Next(room)!.Value; Take("bar" + c.Tier, c.Bars); Take("coins", c.Coins); Laid[room] = 0;
        return true;
    }
    /// <summary>One load more in a room that is being built. True when that finished the grade.</summary>
    internal bool Lay(string room)
    {
        if (++Laid[room] < Next(room)!.Value.Loads) return false;
        Laid.Remove(room); Home[room] = Grade(room) + 1;
        return true;
    }

    /// <summary>What a load of planks costs at the sawmill, next to its two logs.</summary>
    public static int SawPrice(int tier) => (int)(18 * Math.Pow(2.1, tier));
    public const int LogsEach = 2;
    /// <summary>Has logs sawn into loads. They go on the bike and nowhere else: banks don't take planks.</summary>
    public bool Saw(int tier, int n = 1)
    {
        string load = "load" + tier;
        if (n < 1 || this[Skill.Construction] < Items.Of(load).Level || Load + Items.Of(load).Weight * n > Room || Has("log" + tier) < LogsEach * n || !Take("coins", SawPrice(tier) * n)) return false;
        Take("log" + tier, LogsEach * n); Add(Bag, load, n);
        return true;
    }

    /// <summary>Writes down in the log what is owned and what was done. Cheap enough for once a second. The new entries.</summary>
    public List<string> Sweep()
    {
        List<string> fresh = [];
        void See(string id) { if (Log.Knows(id) && Got.Add(id)) fresh.Add(id); }
        foreach (var bag in new[] { Bag, Bank }) foreach (var (i, _) in bag) See(i);
        foreach (var g in Owned) See(Log.Of(g));
        foreach (var (f, _) in Killed) See("kill " + f);
        foreach (var (r, g) in Home) for (int i = 1; i <= g; i++) See($"home {r} {i}");
        return fresh;
    }

    /// <summary>Every title there is to choose from: the log's, finished diaries' and those of capes.</summary>
    public IEnumerable<string> Titles(Diaries? diaries = null)
    {
        for (int i = 0; i < Log.RankOf(this); i++) yield return Log.Ranks[i].Title;
        if (diaries != null) foreach (var c in diaries.All) if (Diaries.Done(this, c)) yield return c.Title;
        foreach (var s in Enum.GetValues<Skill>()) if (this[s] == Levels.Most) yield return $"{s}, Finished";
        foreach (string t in Chess.ChessDeeds.Titles(this)) yield return t;
    }
}
