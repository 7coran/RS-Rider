namespace Rider.Rules;

/// <summary>Which of the three a sword arm learns. With a bow or a staff only the defensive one matters: half of what is learned goes to Defence.</summary>
public enum Stance : byte { Accurate, Aggressive, Defensive }

/// <summary>Everything one rider has. Saved whole by <see cref="Save"/>.</summary>
public sealed class Hero
{
    public string Name = "Rider";
    public readonly double[] Points = new double[Levels.Count];
    public readonly SortedDictionary<string, int> Bag = [], Bank = [];
    public readonly List<Gear> Owned = [];
    /// <summary>What is worn of each style, and the bike's three parts under style 0.</summary>
    public readonly Gear?[,] Worn = new Gear?[3, 6];
    public Style Style;
    public Stance Stance;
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
    /// <summary>The clue scroll that is being followed.</summary>
    public Scroll? Scroll;
    /// <summary>What was bought on the Exchange in these four hours, and which four hours they are.</summary>
    public readonly SortedDictionary<string, int> Bought = []; public int BoughtIn;
    /// <summary>What is shown off, by its place (cape, hat, bell, flag).</summary>
    public readonly SortedDictionary<string, string> Shown = [];

    public const double WarmMost = 1800, WarmEach = 90, BoostLasts = 600;

    public Hero()
    {
        Points[(int)Skill.Hitpoints] = Levels.Total(10);
        foreach (var s in Enum.GetValues<Style>()) Give(new(Slot.Weapon, 0, s));
        Give(new(Slot.Frame, 0)); Give(new(Slot.Wheels, 0)); Give(new(Slot.Drivetrain, 0));
        Add(Bag, "food0", 5);
    }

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

    public static void Add(SortedDictionary<string, int> to, string item, int n)
    {
        int now = to.GetValueOrDefault(item) + n;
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

    /// <summary>Beaten in the Wilderness: the three most valuable single things stay in the bag, all else in it is gone. What it was worth comes back.</summary>
    public int Fall()
    {
        long gone = 0; int stay = 3;
        foreach (var (i, n) in Bag.OrderByDescending(b => Items.Of(b.Key).Value).ToArray())
        {
            int keeps = Math.Min(stay, n); stay -= keeps;
            if (n > keeps) { Add(Bag, i, keeps - n); gone += (long)Items.Of(i).Value * (n - keeps); }
        }
        return (int)Math.Min(gone, int.MaxValue);
    }

    int Part(Slot s) => Worn[0, (int)s]?.Tier ?? 0;
    /// <summary>Kilograms that fit on the bike.</summary>
    public float Room => 30 + 12 * Part(Slot.Frame);
    /// <summary>How much faster the wheels roll in the game's world than the legs alone would make them.</summary>
    public float Roll => 1 + 0.03f * Part(Slot.Wheels);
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
    public float Attack => (Fights(Style) + (Worn[(int)Style, (int)Slot.Weapon]?.Power ?? 0)) * Boosted;
    public float Defence => (this[Skill.Defence] + ((Worn[(int)Style, (int)Slot.Body]?.Power ?? 1) * 0.6f + (Worn[(int)Style, (int)Slot.Helm]?.Power ?? 1) * 0.4f)) * Boosted;
    /// <summary>What warm legs add to health, a share of it. Better at fires, better warmed.</summary>
    public float Warmth => Warm > 0 ? 0.04f + this[Skill.Firemaking] * 0.0008f : 0;
    /// <summary>The best potion there is, in the bag or the bank.</summary>
    public string? Potion { get { for (int t = 7; t >= 0; t--) if (Has("potion" + t) > 0) return "potion" + t; return null; } }
    public bool Drink()
    {
        if (Potion is not { } p) return false;
        Take(p, 1);
        (Boost, BoostLeft) = (0.03f + 0.003f * Tiers.For(Items.Of(p).Level), BoostLasts);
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
    /// <summary>Puts a cape, hat, bell or flag on show, or takes it off again.</summary>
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
        if (Seals < Tiers.Seals(g.Tier) || this[skill] < Tiers.All[g.Tier].Level) return false;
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
}
