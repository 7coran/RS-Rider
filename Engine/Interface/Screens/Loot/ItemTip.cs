using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

/// <summary>
/// An item's card: name on its quality's light, a large item level with what it means against the worn piece, its
/// trait, and what stands in the way of wearing it. Read top to bottom, the first two lines answer "is it better?".
/// </summary>
public sealed class ItemTip : Element
{
    readonly ItemSlot _picture;
    readonly Label _eyebrow, _name, _kind, _level, _levelWord, _gain, _traitName, _traitText, _lost, _needs, _note, _warning;
    readonly Element _studs, _levelRow, _verdict, _trait, _damage, _health;
    readonly Label _damageBy, _healthBy, _same, _verdictName;
    readonly Element _foot;

    public ItemTip()
    {
        Dress("tip");
        Ui.Box(this, "panel-grain");
        Ui.Box(this, "tip-light");
        Ui.Box(this, "tip-edge");
        _eyebrow = Ui.Text(this, "tip-eyebrow eyebrow");
        Element head = Ui.Box(this, "tip-head");
        Element words = Ui.Box(head, "tip-words");
        _name = Ui.Text(words, "tip-name");
        _kind = Ui.Text(words, "tip-kind");
        head.Add(_picture = new ItemSlot("tip-picture"));
        _levelRow = Ui.Box(this, "tip-level-row");
        _level = Ui.Text(_levelRow, "tip-level");
        Element side = Ui.Box(_levelRow, "tip-level-side");
        _levelWord = Ui.Text(side, "tip-level-word", "Item level");
        _studs = Ui.Box(side, "tip-studs");
        for (int i = 0; i < GearRules.MaxStep; i++) Ui.Box(_studs, "tip-stud");
        _gain = Ui.Text(_levelRow, "tip-gain");
        _verdict = Ui.Box(this, "tip-part");
        _verdictName = Ui.Text(_verdict, "eyebrow tip-part-name", "IF YOU WEAR IT");
        _damage = Row("Damage and healing", out _damageBy);
        _health = Row("Health", out _healthBy);
        _same = Ui.Text(_verdict, "tip-same");
        _lost = Ui.Text(_verdict, "tip-lost");
        _trait = Ui.Box(this, "tip-part tip-trait");
        _traitName = Ui.Text(_trait, "tip-trait-name");
        _traitText = Ui.Text(_trait, "tip-trait-text");
        _foot = Ui.Box(this, "tip-foot");
        _needs = Ui.Text(_foot, "tip-needs");
        _note = Ui.Text(_foot, "tip-note");
        _warning = Ui.Text(this, "tip-warning");
    }

    Element Row(string name, out Label by)
    {
        Element row = Ui.Box(_verdict, "tip-row");
        Ui.Box(row, "tip-arrow");
        Ui.Text(row, "tip-row-name", name);
        by = Ui.Text(row, "tip-by");
        return row;
    }

    static void Put(Label l, string text)
    {
        Ui.Say(l, text ?? "");
        Ui.On(l, "gone", string.IsNullOrEmpty(text));
    }

    /// <param name="where">Where it is, in capitals over its name.</param>
    /// <param name="warning">What the next click does, when that can't be undone.</param>
    public void Show(LootView loot, in Item it, string where, bool compare, string warning)
    {
        ref readonly var d = ref ItemCatalog.Get(it);
        Rarity quality = RaidLoot.RarityOf(it);
        Ui.SetQuality(this, (int)quality);
        Put(_eyebrow, where);
        Ui.Say(_name, ItemCatalog.Name(it));
        Ui.Say(_kind, quality + " " + KindOf(in it, in d));
        _picture.Show(new Item { Def = it.Def, Rarity = it.Rarity, Count = 1 });

        Ui.On(_levelRow, "gone", !d.IsGear);
        Ui.On(_studs, "gone", false);
        Ui.Say(_levelWord, "Item level");
        int level = GearRules.ItemLevel(it);
        if (d.IsGear)
        {
            Ui.Say(_level, Ui.Number(level));
            for (int i = 0; i < GearRules.MaxStep; i++) Ui.On(_studs[i], "lit", i < it.Step);
        }

        GearSlots gear = loot.Gear;
        GearSlot slot = compare && d.IsWorn ? GearRules.BestSlot(it, in gear, loot.ActiveSet) : GearSlot.Count;
        bool canCompare = slot < GearSlot.Count;
        Item now = canCompare ? gear.Get((int)slot) : default;
        int more = canCompare && d.IsGear && !now.IsEmpty ? level - GearRules.ItemLevel(now) : 0;
        Put(_gain, more == 0 ? null : (more > 0 ? "+" : "\u2212") + Math.Abs(more));
        Ui.On(_gain, "worse", more < 0);

        Ui.On(_verdict, "gone", !canCompare);
        if (canCompare)
        {
            Ui.Say(_verdictName, now.IsEmpty ? d.Type == ItemType.Weapon ? "IF YOU TAKE IT UP" : "IF YOU WEAR IT" : "IF YOU SWAP");
            bool any = false;
            if (d.Type == ItemType.Bag)
            {
                int slots = Inventory.BagSpace(it) - Inventory.BagSpace(now);
                Put(_same, slots > 0 ? "+" + slots + " bag slots" : "No bigger than your bags");
                Ui.On(_same, "good", slots > 0);
                any = By(_damage, _damageBy, 0f) | By(_health, _healthBy, 0f);
            }
            else
            {
                GearRules.Compare(in gear, it, slot, out float damage, out float health);
                any = By(_damage, _damageBy, damage) | By(_health, _healthBy, health);
                Put(_same, any ? null : "Same strength as what you wear");
                Ui.On(_same, "good", false);
            }
            bool loses = d.IsGear && now.Trait != Trait.None && now.Trait != it.Trait;
            Put(_lost, loses ? "You lose " + TraitCatalog.Get(now.Trait).Name : null);
        }

        string does = it.Trait != Trait.None ? TraitCatalog.Describe(it) : d.Type switch
        {
            ItemType.Core => "Lifts a fully tempered piece to the next quality at an upgrade bench.",
            ItemType.Bag => "Holds " + Inventory.BagSpace(it) + " things.",
            _ => null,
        };
        Ui.On(_trait, "gone", does == null);
        if (does != null)
        {
            Put(_traitName, it.Trait != Trait.None ? TraitCatalog.Get(it.Trait).Name : null);
            Ui.Say(_traitText, does);
        }

        int needs = d.IsGear ? it.BaseLevel - GearRules.LevelsAhead : 0;
        Put(_needs, needs > 1 ? "Needs level " + needs : null);
        Ui.On(_needs, "bad", needs > loot.Level);
        Put(_note, it.Keep ? "Kept safe" : null);
        Ui.On(_foot, "gone", needs <= 1 && !it.Keep);
        Put(_warning, warning);
    }

    /// <summary>A thing of the raid side: kit against the kit worn now, treasure with what it is worth.</summary>
    public void ShowKit(LootView loot, RaidView raid, in Item it, string where, bool compare)
    {
        ref readonly var d = ref ItemCatalog.Get(it);
        Rarity quality = RaidLoot.RarityOf(it);
        Ui.SetQuality(this, (int)quality);
        Put(_eyebrow, where);
        Ui.Say(_name, ItemCatalog.Name(it));
        RaidPack.Shape(in it, false, out int wide, out int high);
        Ui.Say(_kind, quality + " " + (d.Type switch { ItemType.Armour => d.Slot == GearSlot.Head ? "helm" : "body armour", _ => KindOf(in it, in d) }) + ", " + wide + " x " + high);
        _picture.Show(new Item { Def = it.Def, Rarity = it.Rarity, Count = 1 });

        // Learnt things are worth points only when they are known already.
        bool pattern = d.Type == ItemType.Pattern, look = d.Type == ItemType.Look;
        bool known = pattern && (loot.KnownPatterns & Treasure.Bit(it.Trait)) != 0 || look && (loot.OwnedLooks & LookCatalog.Bit(ItemCatalog.LookOf(d.Id))) != 0;
        int worth = d.Type == ItemType.Relic ? d.Worth : !known ? 0 : pattern ? Treasure.KnownPattern : Treasure.KnownLook;
        Ui.On(_levelRow, "gone", worth == 0);
        Ui.On(_studs, "gone", true);
        Put(_gain, null);
        if (worth > 0)
        {
            Ui.Say(_level, Ui.Number(worth));
            Ui.Say(_levelWord, "raid rank points\nfor carrying it out");
        }

        GearSlots kit = raid.Kit;
        GearSlot slot = !compare || !it.Kit ? GearSlot.Count : d.Type == ItemType.Pack ? GearSlot.Bag : RaidDesk.SlotFor(in it, in kit);
        bool canCompare = slot < GearSlot.Count;
        Item now = canCompare ? kit.Get((int)slot) : default;
        Ui.On(_verdict, "gone", !canCompare);
        if (canCompare)
        {
            Ui.Say(_verdictName, now.IsEmpty ? d.Type == ItemType.Weapon ? "IF YOU TAKE IT UP" : "IF YOU WEAR IT" : "IF YOU SWAP");
            float damage = 0f, health = 0f;
            string same;
            bool good = false;
            if (d.Type == ItemType.Pack)
            {
                RaidPack.Space(in it, out int w, out int h);
                RaidPack.Space(in now, out int ow, out int oh);
                int more = w * h - ow * oh;
                good = more > 0;
                same = w + " x " + h + " cells" + (more == 0 ? ", as many as now" : more > 0 ? ", " + more + " more" : ", " + -more + " fewer");
            }
            else
            {
                GearSlots after = kit;
                after.Set((int)slot, it);
                if (GearRules.IsMainHand(slot) && GearRules.IsTwoHanded(in it)) after.Set((int)slot + 1, default);
                int set = slot >= GearSlot.MainB ? 1 : 0;
                if (GearRules.IsWeaponSlot(slot)) damage = RaidRules.Damage(in after, set) / RaidRules.Damage(in kit, set) - 1f;
                else health = RaidRules.Health(in after) / RaidRules.Health(in kit) - 1f;
                same = null;
            }
            bool any = By(_damage, _damageBy, damage) | By(_health, _healthBy, health);
            Put(_same, same ?? (any ? null : "Same strength as what you wear"));
            Ui.On(_same, "good", good);
            Put(_lost, now.Trait != Trait.None && now.Trait != it.Trait ? "You lose " + TraitCatalog.Get(now.Trait).Name : null);
        }

        string head = it.Trait != Trait.None ? TraitCatalog.Get(it.Trait).Name : null;
        string does = d.Type switch
        {
            ItemType.Medicine => Wounds.Find(it.Def, out var m) ? m.Says + "." : null,
            ItemType.Round => RaidRound.Find(it.Def, out var r) ? r.Says + "." : null,
            ItemType.Tag => "The name of somebody who fell. The sexton pays whoever carries it out; for one of your own party it brings back what they lost.",
            ItemType.Relic when it.Def == ItemCatalog.SaintsHand => "Every bell speaks of whoever carries it. It fits no pouch and no pocket.",
            ItemType.Key => "Opens one locked door, once. The key breaks in the lock.",
            ItemType.Core => "Lifts a fully tempered piece of main gear to the next quality.",
            ItemType.Pattern => TraitCatalog.Describe(it.Trait, TraitCatalog.Get(it.Trait).Value) + (known ? "\nYou know this one." : "\nGet it out and you can put this trait on main gear at a bench."),
            ItemType.Look => known ? "You have this look." : "Get it out and the look is yours.",
            _ => it.Trait != Trait.None ? TraitCatalog.Describe(it) : null,
        };
        Ui.On(_trait, "gone", does == null);
        if (does != null) { Put(_traitName, head); Ui.Say(_traitText, does); }

        int price = RaidShop.SellPrice(in it);
        Put(_needs, d.Type is ItemType.Medicine ? it.Count + (it.Count == 1 ? " use left" : " uses left") : d.Type == ItemType.Round ? it.Count + " left" : price > 0 ? "Sells for " + price + " marks" : null);
        Ui.On(_needs, "bad", false);
        Put(_note, it.Loan ? "On loan for this run" : it.Insured ? "Insured" : null);
        Ui.On(_foot, "gone", !it.Loan && !it.Insured && price == 0 && d.Type is not (ItemType.Medicine or ItemType.Round));
        Put(_warning, null);
    }

    static bool By(Element row, Label by, float share)
    {
        int p = (int)MathF.Round(share * 100f);
        Ui.On(row, "gone", p == 0);
        if (p == 0) return false;
        Ui.On(row, "worse", p < 0);
        Ui.Say(by, (p > 0 ? "+" : "\u2212") + Math.Abs(p) + "%");
        return true;
    }

    internal static string KindOf(in Item it, in ItemDef d) => d.Type switch
    {
        ItemType.Armour => d.Slot switch { GearSlot.Head => "helm", GearSlot.Shoulders => "shoulders", GearSlot.Chest => "chest armour", GearSlot.Arms => "gauntlets", GearSlot.Legs => "leg armour", _ => "boots" },
        ItemType.Weapon => (GearRules.IsTwoHanded(it) ? "two-handed " : "one-handed ") + d.Name.ToLowerInvariant(),
        ItemType.Trinket => "trinket",
        ItemType.Bag => "bag",
        ItemType.Core => "upgrade material",
        ItemType.Pack => "pack",
        ItemType.Relic => "treasure",
        ItemType.Key => "key",
        ItemType.Tag => "lead tag",
        ItemType.Medicine => "medicine",
        ItemType.Round => "rounds",
        ItemType.Pattern => "pattern",
        ItemType.Look => "look",
        _ => "",
    };
}
