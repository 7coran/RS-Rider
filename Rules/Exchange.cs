namespace Rider.Rules;

/// <summary>
/// The Grand Exchange: anything that can be gathered or made, at fixed prices with a spread, so that coins save a trip and never an evening. It sells nobody
/// what they could not get by themselves, only so much in every four hours of play, and nothing of the last metal.
/// </summary>
public static class Exchange
{
    public const double Hours = 4;
    public const float Sells = 0.8f, Buys = 1.2f;
    /// <summary>Whoever made it wants paying as well.</summary>
    public const float Wage = 2f;

    public static bool Trades(Item i) => i.Kind is Kind.Raw or Kind.Made or Kind.Food or Kind.Rune or Kind.Potion or Kind.Ammo or Kind.Seed;
    /// <summary>What the rider gets for one.</summary>
    public static int Bid(string item) => Trades(Items.Of(item)) ? Math.Max(1, (int)(Items.Of(item).Value * Sells)) : 0;
    /// <summary>What one costs the rider.</summary>
    public static int Ask(string item) { var i = Items.Of(item); return i.Kind == Kind.Look ? i.Value : (int)MathF.Ceiling(i.Value * Buys); }
    public static int Ask(in Gear g) { float v = 0; foreach (var (i, n) in Jobs.Recipe(g).In) v += Items.Of(i).Value * n; return (int)(v * Buys * Wage); }

    /// <summary>The same for somebody the smiths know.</summary>
    public static int Ask(Hero h, in Gear g) => (int)(Ask(g) * (1 - h.Gift(Skill.Smithing, Gift.Cheap) - h.Perk(Does.Cheap)));

    /// <summary>How many of a thing are sold to one rider in four hours: a quarter of an hour's work or so.</summary>
    public static int Limit(Item i) => i.Kind switch { Kind.Raw => 30, Kind.Made => 10, Kind.Food => 20, Kind.Rune => 100, Kind.Ammo => 200, Kind.Potion => 3, Kind.Seed => 6, _ => 0 };
    /// <summary>The same for this rider: a vault of their own opens doors.</summary>
    public static int Limit(Hero h, Item i) => (int)(Limit(i) * (1 + Home.Credit(h.Grade("vault"))));

    static void Turn(Hero h)
    {
        int now = (int)(h.Seconds / (Hours * 3600));
        if (now != h.BoughtIn) { h.BoughtIn = now; h.Bought.Clear(); }
    }

    /// <summary>Whether it is on the shelf for this rider at all, money and limits aside.</summary>
    public static bool Offers(Hero h, string item)
    {
        var i = Items.Of(item);
        if (i.Kind == Kind.Look) return i.Value > 0 && h.Has(item) == 0;
        if (!Trades(i) || Tiers.Seals(Tiers.For(i.Level)) > h.Seals) return false;
        if (i.Kind == Kind.Seed) return h[Skill.Farming] >= i.Level;
        return Jobs.Making(item) is { } job ? h[job.Skill] >= job.Level : h.Best >= i.Level;
    }
    public static bool Offers(Hero h, in Gear g) => !g.Prize && g.Tier < Tiers.All.Length - 1 && h.MayWear(g) && !h.Owned.Contains(g);

    /// <summary>How many of this the rider can have right now.</summary>
    public static int Left(Hero h, string item)
    {
        if (!Offers(h, item)) return 0;
        Turn(h);
        var i = Items.Of(item);
        return Math.Min(i.Kind == Kind.Look ? 1 : Limit(h, i) - h.Bought.GetValueOrDefault(item), h.Has("coins") / Ask(item));
    }
    /// <summary>One piece of gear in four hours.</summary>
    public static bool Left(Hero h, in Gear g) { Turn(h); return Offers(h, g) && !h.Bought.ContainsKey("gear") && h.Has("coins") >= Ask(h, g); }

    public static bool Buy(Hero h, string item, int n = 1)
    {
        if (n < 1 || Left(h, item) < n || !h.Take("coins", Ask(item) * n)) return false;
        Hero.Add(h.Bank, item, n); Hero.Add(h.Bought, item, n);
        return true;
    }
    public static bool Buy(Hero h, in Gear g)
    {
        if (!Left(h, g) || !h.Take("coins", Ask(h, g))) return false;
        Hero.Add(h.Bought, "gear", 1); h.Give(g);
        return true;
    }
    public static bool Sell(Hero h, string item, int n = 1)
    {
        if (n < 1 || Bid(item) == 0 || !h.Take(item, n)) return false;
        Hero.Add(h.Bank, "coins", (int)Math.Min(int.MaxValue / 2 - h.Has("coins"), (long)Bid(item) * n));
        return true;
    }
}
