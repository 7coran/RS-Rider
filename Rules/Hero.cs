namespace Rider.Rules;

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
    public int Seals;
    public readonly SortedDictionary<string, int> Killed = [];
    /// <summary>Quest and step; finished ones stand at -1.</summary>
    public readonly SortedDictionary<string, int> Quests = [];
    public readonly SortedDictionary<string, int> Counts = [];
    public readonly SortedSet<string> Marks = [];
    public string? Contract; public int ContractLeft;
    public double Metres, Climbed, Seconds;
    public string At = "varrock_square";

    public Hero()
    {
        Points[(int)Skill.Hitpoints] = Levels.Total(5);
        foreach (var s in Enum.GetValues<Style>()) Give(new(Slot.Weapon, 0, s));
        Give(new(Slot.Frame, 0)); Give(new(Slot.Wheels, 0)); Give(new(Slot.Drivetrain, 0));
        Add(Bag, "food0", 5);
    }

    public int this[Skill s] => Levels.Of(Points[(int)s]);
    public int Total { get { int t = 0; for (int i = 0; i < Levels.Count; i++) t += Levels.Of(Points[i]); return t; } }
    public static Skill Of(Style s) => s switch { Style.Melee => Skill.Strength, Style.Ranged => Skill.Ranged, _ => Skill.Magic };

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

    int Part(Slot s) => Worn[0, (int)s]?.Tier ?? 0;
    /// <summary>Kilograms that fit on the bike.</summary>
    public float Room => 30 + 12 * Part(Slot.Frame);
    /// <summary>How much faster the wheels roll in the game's world than the legs alone would make them.</summary>
    public float Roll => 1 + 0.03f * Part(Slot.Wheels);
    /// <summary>How much sooner a pattern sits.</summary>
    public float Smooth => 1 + 0.06f * Part(Slot.Drivetrain);

    public bool MayWear(in Gear g) => Seals >= Tiers.Seals(g.Tier) && (g.Slot switch
    {
        Slot.Weapon => this[Of(g.Style)], Slot.Body or Slot.Helm => this[Skill.Defence], _ => this[Skill.Agility],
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

    public float Attack => this[Of(Style)] + (Worn[(int)Style, (int)Slot.Weapon]?.Power ?? 0);
    public float Defence => this[Skill.Defence] + ((Worn[(int)Style, (int)Slot.Body]?.Power ?? 1) * 0.6f + (Worn[(int)Style, (int)Slot.Helm]?.Power ?? 1) * 0.4f);

    /// <summary>Points for a skill; the levels gained.</summary>
    public int Learn(Skill s, double points)
    {
        int before = this[s];
        Points[(int)s] = Math.Min(Points[(int)s] + points, Levels.Total(Levels.Most));
        int up = this[s] - before;
        if (up > 0) WearBest();
        return up;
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
