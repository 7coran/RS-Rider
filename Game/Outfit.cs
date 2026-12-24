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
    /// <summary>Everything as it came.</summary>
    public static readonly Looks Plain = new();
    /// <summary>Which colour of the kind with this number: 0 is the one they came in, 1 the first of the table.</summary>
    public int this[int kind] => kind switch { 0 => HairHue, 1 => Skin, 2 => Jersey, _ => Shorts };
    public Looks With(int kind, int to) => kind switch { 0 => this with { HairHue = to }, 1 => this with { Skin = to }, 2 => this with { Jersey = to }, _ => this with { Shorts = to } };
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

    /// <summary>What there is to show off with: every hat and cape by a name of Rules/Items.cs that lies in Content/models/gear for a man and for a woman, or for both at once.</summary>
    public static readonly string[] Trophies = There("gear", "hat_", "cape_");
    /// <summary>The names under a folder of Content/models that start with one of these, in one order everywhere: the first kind first. None where there is no such folder.</summary>
    internal static string[] There(string folder, params string[] kinds)
    {
        string at = Path.Combine(AppContext.BaseDirectory, "Content", "models", folder); if (!Directory.Exists(at)) return [];
        bool Whole(string name) => File.Exists(Path.Combine(at, name + ".pack")) || File.Exists(Path.Combine(at, name, "rider_m.pack")) && File.Exists(Path.Combine(at, name, "rider_f.pack"));
        return [.. kinds.SelectMany(kind => Directory.EnumerateFileSystemEntries(at, kind + "*").Select(e => Path.GetFileNameWithoutExtension(e)!).Distinct().Where(Whole).Order(StringComparer.Ordinal))];
    }

    /// <summary>Each tier has a shape of its own, numbered from 10; where it is missing, or with -old-gear, one of the three of before: tiers one to three share it, then four to six, then the last two.</summary>
    static string Shape(string kind, int tier) => s_shapes.TryGetValue((kind, tier), out var known) ? known : s_shapes[(kind, tier)] = !s_old && There("gear", kind + (10 + tier)).Contains(kind + (10 + tier)) ? kind + (10 + tier) : kind + (tier < 3 ? 1 : tier < 6 ? 2 : 3);
    static readonly Dictionary<(string, int), string> s_shapes = []; static readonly bool s_old = Environment.GetCommandLineArgs().Contains("-old-gear");
    /// <summary>What goes on the head and leaves a chin with a beard free.</summary>
    static readonly string[] s_open = ["helm1", "hood1", "helm10", "helm16", "hood10", "hood11", "hood12", "hood13", "hood17"];
    static readonly string[] s_body = ["plate", "hide", "robe"], s_helm = ["helm", "hood", "hat"], s_weapon = ["sword", "bow", "staff"];
    public (string, int)[] Pieces(Guise kind, Looks? look = null)
    {
        var all = new List<(string, int)>(); int s = (int)Style;
        if (Hat != null) all.Add((Hat, 0)); else if (Helm >= 0) all.Add((Shape(s_helm[s], Helm), Helm)); else if (kind.Haired(look?.Hair ?? 0) is { Length: > 0 } hair) all.Add((hair, 0));
        // its tip would show under a deep hood, and nobody sees it behind a visor
        if (kind.Beard && (look?.Beard ?? kind.Bearded) && (Hat != null || Helm < 0 || Style == Style.Magic || s_open.Contains(Shape(s_helm[s], Helm)))) all.Add(("beard", 0));
        if (Body < 0) all.AddRange([("top", 0), ("legs", 0), ("hands", 0), ("shoes", 0)]); else all.Add((Shape(s_body[s], Body), Body));
        if (Cloak != null) all.Add((Cloak, 0)); else if (Cape >= 0) all.Add(("cape", Cape));
        // nothing fits on a back that carries a picture or a storm
        if (Weapon < 0 || Cloak != null && How == Carries.Back) return [.. all];
        // a cape lies over what is on the back, and a hidden sword is better than one that sticks out of it
        all.Add((Shape(s_weapon[s], Weapon) + How switch { Carries.Back => "_back", Carries.Drawn when Style == Style.Ranged => "_drawn", _ => "" }, Weapon));
        if (Style == Style.Ranged && How != Carries.Back) all.Add(("quiver", Weapon));
        return [.. all];
    }
    static IEnumerable<string> Shapes(string kind) => Enumerable.Range(0, 8).Select(t => Shape(kind, t)).Distinct();
    /// <summary>Every piece there is.</summary>
    public static IEnumerable<string> All => s_body.Concat(s_helm).Concat(s_weapon).SelectMany(Shapes).Concat(s_weapon.SelectMany(Shapes).Select(n => n + "_back")).Concat(Shapes("bow").Select(n => n + "_drawn")).Concat(["quiver", "hat1", "cape", "beard", .. Guise.All.SelectMany(k => k.Hair ?? []).Where(h => h != "").Distinct(), "top", "legs", "hands", "shoes", .. Trophies]);
}
