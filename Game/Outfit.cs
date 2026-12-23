using Rider.Rules;

namespace Rider.Game;

/// <summary>What the rider has on, as pieces of <see cref="Dresser"/>: the gear of the style they fight in, the weapon on the back or in hand, and the cape of whoever mastered something.</summary>
readonly record struct Outfit(Style Style, int Body, int Helm, int Weapon, int Cape, Outfit.Carries How, string? Hat = null, string? Cloak = null)
{
    public enum Carries : byte { Back, Hand, Drawn }
    public static readonly Outfit Plain = new(Style.Melee, -1, -1, -1, -1, Carries.Back);

    public static Outfit Of(Hero h, Carries how)
    {
        int Tier(Slot s) => h.Worn[(int)h.Style, (int)s]?.Tier ?? -1;
        // the skill they fight with goes first, then the first there is
        int cape = -1; for (int i = 0; i < Levels.Count; i++) if (h[(Skill)i] >= Levels.Most && (cape < 0 || (Skill)i == Hero.Of(h.Style))) cape = i;
        // what they chose to show off with goes over that, as far as somebody has modelled it
        string? hat = h.Shown.GetValueOrDefault("hat"), cloak = h.Shown.GetValueOrDefault("cape"); if (cloak != null && Enum.TryParse(cloak["cape_".Length..], out Skill of)) (cape, cloak) = ((int)of, null);
        return new(h.Style, Tier(Slot.Body), Tier(Slot.Helm), Tier(Slot.Weapon), cape, how, Trophies.Contains(hat) ? hat : null, Trophies.Contains(cloak) ? cloak : null);
    }

    /// <summary>What there is to show off with (tools/models/trophies.py), by the names in Rules/Items.cs.</summary>
    public static readonly string[] Trophies = ["hat_toll", "hat_plume", "hat_triplets", "cape_deposit", "cape_bruin", "cape_headwind"];

    /// <summary>Tiers one to three share a shape, then four to six, then the last two.</summary>
    static int Shape(int tier) => tier < 3 ? 1 : tier < 6 ? 2 : 3;
    static readonly string[] s_body = ["plate", "hide", "robe"], s_helm = ["helm", "hood", "hat"], s_weapon = ["sword", "bow", "staff"];
    public (string, int)[] Pieces()
    {
        var all = new List<(string, int)>(); int s = (int)Style;
        all.Add(Hat != null ? (Hat, 0) : Helm < 0 ? ("hair", 0) : (s_helm[s] + Shape(Helm), Helm));
        if (Body < 0) all.AddRange([("top", 0), ("legs", 0), ("hands", 0), ("shoes", 0)]); else all.Add((s_body[s] + Shape(Body), Body));
        if (Cloak != null) all.Add((Cloak, 0)); else if (Cape >= 0) all.Add(("cape", Cape));
        // nothing fits on a back that carries a picture or a storm
        if (Weapon < 0 || Cloak != null && How == Carries.Back) return [.. all];
        // a cape lies over what is on the back, and a hidden sword is better than one that sticks out of it
        all.Add((s_weapon[s] + Shape(Weapon) + How switch { Carries.Back => "_back", Carries.Drawn when Style == Style.Ranged => "_drawn", _ => "" }, Weapon));
        if (Style == Style.Ranged && How != Carries.Back) all.Add(("quiver", Weapon));
        return [.. all];
    }
    /// <summary>Every piece there is.</summary>
    public static IEnumerable<string> All => s_body.Concat(s_helm).Concat(s_weapon).SelectMany(n => new[] { n + 1, n + 2, n + 3 }).Concat(s_weapon.SelectMany(n => new[] { n + "1_back", n + "2_back", n + "3_back" })).Concat(["bow1_drawn", "bow2_drawn", "bow3_drawn", "quiver", "cape", "hair", "top", "legs", "hands", "shoes", .. Trophies]);
}
