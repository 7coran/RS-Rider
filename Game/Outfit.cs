using Rider.Rules;

namespace Rider.Game;

/// <summary>How the rider looks under all gear: chosen at the first start, changed in the rider's tab. Numbers into <see cref="Hues"/> and into the hair styles there are.</summary>
public sealed record Looks
{
    public int Hair { get; init; } public int HairHue { get; init; } public int Skin { get; init; } public int Jersey { get; init; } public int Shorts { get; init; } public bool Beard { get; init; }

    /// <summary>What a material of a body is called when its colour can be chosen, and the colours, as seen (from tools/models, which paints the pictures under them in light greys).</summary>
    public static readonly (string Material, uint[] Colours)[] Hues =
    [
        ("hair", [0x9B5B2C, 0x2B2724, 0x6E4630, 0xB6401D, 0xE3B566, 0xD9D6CF]), ("skin", [0xECAB80, 0xFFD2B4, 0xFFBF96, 0xC98F62, 0x97633F, 0x5F3B28]),
        ("jersey", [0x9E1D19, 0x2F56A6, 0x2F7A41, 0xDDA62A, 0x6A3C93, 0x1F8C8C, 0xCF5F1E, 0x3B3A40]), ("shorts", [0x2F2F38, 0x2B3F66, 0x5A3A28, 0x3B5636, 0x7A2430, 0xB8B0A0]),
    ];
    /// <summary>How somebody looks who chose nothing: as the two bodies were painted.</summary>
    public static Looks First(bool woman) => woman ? s_her : s_his;
    static readonly Looks s_his = new(), s_her = new() { HairHue = 3, Skin = 2 };
    /// <summary>What the hair styles are called; the last one is none at all.</summary>
    public static string[] Styles(bool woman) => woman ? ["Ponytail", "Cropped", "Fringe", "Curls", "Plaits", "Bald"] : ["Swept up", "Cropped", "Tied back", "Curls", "Crest", "Bald"];
    public const int Bald = 5;
    /// <summary>Which colour of the kind with this number, from 0.</summary>
    public int this[int kind] => kind switch { 0 => HairHue, 1 => Skin, 2 => Jersey, _ => Shorts };
    public Looks With(int kind, int to) => kind switch { 0 => this with { HairHue = to }, 1 => this with { Skin = to }, 2 => this with { Jersey = to }, _ => this with { Shorts = to } };
    public static Looks Any(Random by, bool woman) => new() { Hair = by.Next(Bald + 1), HairHue = by.Next(Hues[0].Colours.Length), Skin = by.Next(Hues[1].Colours.Length), Jersey = by.Next(Hues[2].Colours.Length), Shorts = by.Next(Hues[3].Colours.Length), Beard = !woman && by.Next(3) == 0 };
}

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
    public (string, int)[] Pieces(Looks? look = null)
    {
        var all = new List<(string, int)>(); int s = (int)Style;
        if (Hat != null) all.Add((Hat, 0)); else if (Helm >= 0) all.Add((s_helm[s] + Shape(Helm), Helm)); else if (look is not { Hair: Looks.Bald }) all.Add((Haired(look?.Hair ?? 0), 0));
        // its tip would show under a deep hood, and nobody sees it behind a visor
        if (look is { Beard: true } && (Hat != null || Helm < 0 || Style == Style.Magic || Shape(Helm) == 1)) all.Add(("beard", 0));
        if (Body < 0) all.AddRange([("top", 0), ("legs", 0), ("hands", 0), ("shoes", 0)]); else all.Add((s_body[s] + Shape(Body), Body));
        if (Cloak != null) all.Add((Cloak, 0)); else if (Cape >= 0) all.Add(("cape", Cape));
        // nothing fits on a back that carries a picture or a storm
        if (Weapon < 0 || Cloak != null && How == Carries.Back) return [.. all];
        // a cape lies over what is on the back, and a hidden sword is better than one that sticks out of it
        all.Add((s_weapon[s] + Shape(Weapon) + How switch { Carries.Back => "_back", Carries.Drawn when Style == Style.Ranged => "_drawn", _ => "" }, Weapon));
        if (Style == Style.Ranged && How != Carries.Back) all.Add(("quiver", Weapon));
        return [.. all];
    }
    /// <summary>The first style is "hair", the next ones "hair_2" and so on.</summary>
    public static string Haired(int style) => style == 0 ? "hair" : $"hair_{style + 1}";
    /// <summary>Every piece there is.</summary>
    public static IEnumerable<string> All => s_body.Concat(s_helm).Concat(s_weapon).SelectMany(n => new[] { n + 1, n + 2, n + 3 }).Concat(s_weapon.SelectMany(n => new[] { n + "1_back", n + "2_back", n + "3_back" })).Concat(["bow1_drawn", "bow2_drawn", "bow3_drawn", "quiver", "cape", "beard", .. Enumerable.Range(0, Looks.Bald).Select(Haired), "top", "legs", "hands", "shoes", .. Trophies]);
}
