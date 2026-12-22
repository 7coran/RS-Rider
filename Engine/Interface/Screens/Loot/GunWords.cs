using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Loot;

namespace Sapien.Interface;

/// <summary>How one gun shoots differently from another, in words and in the few numbers that differ.</summary>
public static class GunWords
{
    /// <summary>One number that is not the same: what it was, what it becomes, and whether that is better.</summary>
    public readonly record struct Line(string Name, string From, string To, bool Better);
    public const int Most = 4;

    public static GunSpec Of(in Item it) => it.IsEmpty ? null : GunRules.Spec(ItemCatalog.Get(it).Weapon);

    /// <summary>A round's damage, before what gear adds.</summary>
    static float Shot(in Item it, GunSpec gun) => WeaponCatalog.Get(ItemCatalog.Get(it).Weapon).Damage * gun.DamageShare;

    /// <param name="stronger">What the better gear alone adds to every shot, as a share.</param>
    /// <returns>How many lines were written; none when they shoot alike.</returns>
    public static int Compare(in Item was, in Item it, float stronger, Span<Line> into)
    {
        if (Of(was) is not { } a || Of(it) is not { } b || ReferenceEquals(a, b)) return 0;
        int n = 0;
        float hits = Shot(it, b) * (1f + stronger) / Shot(was, a);
        into[n++] = new("Damage a shot", "", (hits >= 1f ? "+" : "\u2212") + MathF.Round(MathF.Abs(hits - 1f) * 100f) + "%", hits >= 1f);
        if (a.ShotTicks != b.ShotTicks) into[n++] = new("Shots a second", (60f / a.ShotTicks).ToString("0.#"), (60f / b.ShotTicks).ToString("0.#"), b.ShotTicks < a.ShotTicks);
        if (a.Magazine != b.Magazine) into[n++] = new("Rounds", Ui.Number(a.Magazine), Ui.Number(b.Magazine), b.Magazine > a.Magazine);
        if (a.ReloadTicks != b.ReloadTicks) into[n++] = new("Reload", (a.ReloadTicks / 60f).ToString("0.0") + " s", (b.ReloadTicks / 60f).ToString("0.0") + " s", b.ReloadTicks < a.ReloadTicks);
        return n;
    }

    /// <summary>The one thing the hands will notice, or null when they shoot alike.</summary>
    public static string Feel(in Item was, in Item it, float stronger)
    {
        if (Of(it) is not { } b) return null;
        if (Of(was) is not { } a) return b.Single ? "One shot a pull, " + b.Magazine + " before you reload." : "Fires as long as you hold it, " + b.Magazine + " rounds.";
        if (ReferenceEquals(a, b)) return null;
        float hits = Shot(it, b) * (1f + stronger) / Shot(was, a), pace = (float)a.ShotTicks / b.ShotTicks;
        string way = a.Single == b.Single ? "" : b.Single ? "One shot a pull. " : "Fires as long as you hold it. ";
        if (hits > 1.25f && pace < 0.9f) return way + "Slower, and every shot hits " + (hits >= 2.5f ? "far " : "") + "harder.";
        if (hits < 0.8f && pace > 1.1f) return way + "Much faster, and every shot lighter.";
        return way + (pace > 1.1f ? "It shoots faster." : pace < 0.9f ? "It shoots slower." : hits > 1f ? "Every shot hits harder." : "Every shot is lighter.");
    }
}
