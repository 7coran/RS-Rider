using Rider.Rules;
using Sapien.Core;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>The colours that depend on what is worn: a model says "tier" or "robe_trim", and gets that of the tier (for a cape, of the skill) when it is shown.</summary>
sealed class Tones
{
    static readonly string[] s_names = ["tier", "tier_trim", "hide", "hide_trim", "robe", "robe_trim", "jewel", "cape", "cape_trim"];
    readonly uint[,] _all = new uint[s_names.Length + 1, Math.Max(8, Levels.Count)];
    enum Metal { Bronze, Iron, Steel, Mithril, Adamant, Rune, Dragon, Hellforged }

    /// <summary>The number of such a name; 0 for a material that is always the same.</summary>
    public static int Of(string material) => Array.IndexOf(s_names, material) + 1;
    public uint this[int name, int tier] => _all[name, Math.Clamp(tier, 0, name >= Of("cape") ? Levels.Count - 1 : 7)];

    public Tones(Scene scene, string packs)
    {
        Read("bike/tiers", n => ((int)Enum.Parse<Metal>(n[0], true), "tier" + (n.Length > 1 ? "_trim" : "")));
        if (File.Exists($"{packs}/gear/tones.pack")) Read("gear/tones", n => (int.Parse(n[1]), n[0] + (n.Length > 2 ? "_trim" : "")));
        void Read(string file, Func<string[], (int Tier, string Name)> split)
        {
            using var pack = Pack.Open($"{packs}/{file}.pack", out _);
            foreach (var m in new Model(pack!).About.Materials) { if (file.StartsWith("gear") && !m.Name.Contains('_')) continue; var (tier, name) = split(m.Name.Split('_')); _all[Of(name), tier] = scene.Coloured(scene.MadeMaterial(m, packs)); }
        }
    }
}
