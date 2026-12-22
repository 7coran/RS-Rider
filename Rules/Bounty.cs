namespace Rider.Rules;

/// <param name="OnFoe">Asks for a foe to be named with it.</param>
/// <param name="Again">Can be bought as often as one likes.</param>
public sealed record Offer(string Id, string Name, string Does, int Price, bool OnFoe = false, bool Again = false);

/// <summary>What the bounty clerk gives for contract points. Points come with every finished contract and with nothing else.</summary>
public static class Bounty
{
    public const int Blocks = 3, Liked = 4, Seeds = 3;
    public const float Mask = 0.05f, Longer = 2f, Scrolls = 2f;
    public static readonly Offer[] List =
    [
        new("seeds", "Seeds, unmarked", $"{Seeds} seeds of your Farming tier.", 6, Again: true),
        new("lamp", "Lamp, slightly used", "A small lamp, for a skill of your choice.", 15, Again: true),
        new("favourite", "Favourite foe", $"This one comes up {Liked} times as often. Naming another replaces it.", 20, true, true),
        new("block", "Restraining order", $"Never this one again. {Blocks} at most.", 25, true, true),
        new("long", "Bulk orders", "Contracts are twice as long, and pay twice the points.", 30),
        new("mask", "Clothes peg", $"For the smell. Contract foes hurt {Mask:0%} more.", 45),
        new("scrolls", "Read their mail", "Contract foes carry twice as many clue scrolls.", 60),
        new("flag", "The crossed-out list", "Hangs off your saddle. Says enough.", 120),
    ];
    public static Offer Of(string id) => Array.Find(List, o => o.Id == id) ?? throw new ArgumentException("no such offer: " + id);

    public static int Points(Hero h) => h.Counts.GetValueOrDefault("bounty points");
    public static int Contracts(Hero h) => h.Counts.GetValueOrDefault("contracts");
    public static bool Has(Hero h, string id) => h.Marks.Contains("bounty " + id);
    public static string? Favourite(Hero h) => h.Marks.FirstOrDefault(m => m.StartsWith("favourite "))?[10..];
    public static IEnumerable<string> Blocked(Hero h) => h.Marks.Where(m => m.StartsWith("block ")).Select(m => m[6..]);

    /// <summary>What the next contract pays: more for bigger foes, three times as much every fifth and five times every tenth.</summary>
    public static int Pays(Foe f, int number, bool longer) => (2 + Tiers.For(f.Level) / 2) * (number % 10 == 0 ? 5 : number % 5 == 0 ? 3 : 1) * (longer ? 2 : 1);

    public static bool May(Hero h, string id, string? foe = null)
    {
        var o = Of(id);
        if (Points(h) < o.Price || !o.Again && Has(h, id)) return false;
        if (!o.OnFoe) return true;
        if (foe == null || !Foes.Knows(foe) || Foes.Of(foe).Boss) return false;
        return id == "block" ? !Blocked(h).Contains(foe) && Blocked(h).Count() < Blocks && Favourite(h) != foe : Favourite(h) != foe && !Blocked(h).Contains(foe);
    }
    public static bool Buy(Hero h, string id, string? foe = null)
    {
        if (!May(h, id, foe)) return false;
        Hero.Add(h.Counts, "bounty points", -Of(id).Price);
        switch (id)
        {
            case "seeds": Hero.Add(h.Bank, "seed" + Tiers.For(h[Skill.Farming]), Seeds); break;
            case "lamp": h.Lamps[0]++; break;
            case "favourite": h.Marks.RemoveWhere(m => m.StartsWith("favourite ")); h.Marks.Add("favourite " + foe); break;
            case "block": h.Marks.Add("block " + foe); break;
            default: h.Marks.Add("bounty " + id); if (id is "mask" or "flag") Hero.Add(h.Bank, id == "mask" ? "hat_peg" : "flag_bounty", 1); break;
        }
        return true;
    }
    /// <summary>Takes a name off the list again, for nothing.</summary>
    public static bool Unblock(Hero h, string foe) => h.Marks.Remove("block " + foe);

    /// <summary>Whom the clerk may name for this rider, a favourite as often as he is liked.</summary>
    public static List<Foe> Fit(Hero h)
    {
        float own = h.Best; var no = Blocked(h).ToHashSet(); string? liked = Favourite(h);
        var fit = Foes.List.Where(f => !f.Boss && f.Level <= own + 3 && f.Level >= own * 0.6f - 4).ToList();
        if (fit.Any(f => !no.Contains(f.Id))) fit.RemoveAll(f => no.Contains(f.Id));
        if (fit.Find(f => f.Id == liked) is { } one) for (int i = 1; i < Liked; i++) fit.Add(one);
        return fit;
    }
}
