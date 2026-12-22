using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;
using System.Text;

namespace Sapien.Interface;

// Words: what a piece would change, and the search field.
public sealed partial class Bags
{
    static readonly string[] Numbers = new string[1024];
    static string Number(int n) => (uint)n < 1024u ? Numbers[n] ??= n.ToString() : n.ToString();

    static readonly string[] SlotNames = { "Head", "Shoulders", "Chest", "Arms", "Legs", "Boots", "Trinket", "Trinket", "Bag", "Main hand", "Off hand", "Main hand", "Off hand", "Bag", "Bag", "Bag" };
    const string Better = "<color=#3FE04A>", Worse = "<color=#FF5A4A>", Faint = "<color=#8E8A84>";

    readonly StringBuilder _sb = new();

    /// <summary>"+8% damage and healing" against what is worn, or why it can't be worn.</summary>
    static void Compare(StringBuilder sb, LootView loot, in Item item, string joint)
    {
        GearSlots gear = loot.Gear;
        if (item.IsEmpty || !ItemCatalog.Get(item).IsWorn) return;
        if (item.BaseLevel > loot.Level + GearRules.LevelsAhead) { sb.Append(joint).Append(Worse).Append("Needs level ").Append(item.BaseLevel - GearRules.LevelsAhead).Append("</color>"); return; }
        GearSlot slot = GearRules.BestSlot(item, in gear, loot.ActiveSet);
        if (ItemCatalog.Get(item).Type == ItemType.Bag)
        {
            int more = slot < GearSlot.Count ? Inventory.BagSpace(item) - Inventory.BagSpace(gear.Get((int)slot)) : 0;
            if (more > 0) sb.Append(joint).Append(Better).Append('+').Append(more).Append(" bag slots</color>");
            else sb.Append(joint).Append(Faint).Append("No bigger than your bags</color>");
            return;
        }
        if (slot >= GearSlot.Count) return;
        GearRules.Compare(in gear, item, slot, out float damage, out float health);
        bool any = Percent(sb, joint, damage, " damage and healing");
        any |= Percent(sb, joint, health, " health");
        if (!any) sb.Append(joint).Append(Faint).Append("Same as worn</color>");
    }

    static bool Percent(StringBuilder sb, string joint, float v, string what)
    {
        int p = (int)MathF.Round(v * 100f);
        if (p == 0) return false;
        sb.Append(joint).Append(p > 0 ? Better : Worse).Append(p > 0 ? "+" : "\u2212").Append(Math.Abs(p)).Append('%').Append(what).Append("</color>");
        return true;
    }

    /// <summary>1 = an upgrade over what is worn, -1 = a step down, 0 = neither.</summary>
    public static int Verdict(LootView loot, in Item item)
    {
        GearSlots gear = loot.Gear;
        GearSlot slot = GearRules.BestSlot(item, in gear, loot.ActiveSet);
        if (slot >= GearSlot.Count) return 0;
        if (GearRules.IsBagSlot(slot)) return Inventory.BagSpace(item).CompareTo(Inventory.BagSpace(gear.Get((int)slot)));
        GearRules.Compare(in gear, item, slot, out float d, out float h);
        float v = d + h;
        return v > 0.004f ? 1 : v < -0.004f ? -1 : 0;
    }

    // ------------------------------------------------------------------ search and kinds

    static readonly string[] KindNames = { "All", "Weapons", "Armour", "Treasure" };
    string _find = "", _findShown = "";
    int _kind;
    bool _typing;
    readonly Dictionary<ulong, bool> _matches = new();

    /// <summary>Whether something should stand out: it fits the search and the kind picked.</summary>
    bool Matches(in Item it)
    {
        if (_find.Length == 0 && (_kind == 0 || !_raidTab)) return true;
        ulong key = Kind(it) | (it.Loan ? 1ul << 63 : 0);
        if (_matches.TryGetValue(key, out bool known)) return known;
        ref readonly var d = ref ItemCatalog.Get(it);
        bool ok = !_raidTab || _kind switch
        {
            1 => d.Type == ItemType.Weapon,
            2 => d.Type is ItemType.Armour or ItemType.Pack,
            3 => d.Type is ItemType.Relic or ItemType.Core,
            _ => true,
        };
        if (ok && _find.Length > 0)
        {
            string all = ItemCatalog.Name(it) + " " + RaidLoot.RarityOf(it) + " " + d.Type + " " + (d.Type == ItemType.Armour ? SlotNames[(int)d.Slot] : "");
            foreach (string word in _find.Split(' ')) ok &= all.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
        }
        return _matches[key] = ok;
    }

    void SetFind(string text)
    {
        if (_find == text) return;
        _find = text;
        _matches.Clear();
    }

    void BeginTyping() => _typing = true;
    void EndTyping() => _typing = false;

    void TypingKeys(in Hands m)
    {
        if (m.Back && _find.Length > 0) SetFind(m.Ctrl ? "" : _find[..^1]);
        if (m.Typed != null) foreach (char c in m.Typed) if (!char.IsControl(c) && _find.Length < 24) SetFind(_find + c);
        if (m.Escape) { SetFind(""); EndTyping(); }
        else if (m.Enter) EndTyping();
    }
}
