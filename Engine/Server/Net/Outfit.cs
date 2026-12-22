using Sapien.Loot;

namespace Sapien.Online;

/// <summary>
/// What everybody may see of a player's gear: the armour set on each part of the body, the looks they put on, their level, and in a dungeon
/// whether they carry a light. Never an item's numbers. The server works it out from <see cref="Belongings"/> by itself; the weapon in each hand
/// is told apart (<see cref="Other.Weapon"/>).
/// </summary>
public struct Outfit
{
    /// <summary>From <see cref="GearSlot.Head"/> to <see cref="GearSlot.Boots"/>, 1 + the <see cref="ArmourSet"/>, 0 for nothing worn there.</summary>
    [System.Runtime.CompilerServices.InlineArray(ItemCatalog.ArmourSlots)] public struct Sets { byte _; }
    public Sets Armour;
    public LookSet Looks;
    public byte Level;
    public bool Lantern;

    public static Outfit Of(Belongings goods)
    {
        var o = new Outfit { Looks = goods.Goods.Looks, Level = (byte)Math.Min(goods.Goods.Level, 255), Lantern = goods.InRaid && goods.Raid.Mine.Lantern };
        // in a dungeon the raid's own kit is worn and everything else is stowed
        var gear = goods.InRaid ? goods.Raid.Mine.Kit : goods.Goods.Gear;
        o.Put(in gear);
        return o;
    }

    /// <summary>The armour out of these slots.</summary>
    public void Put(in GearSlots gear)
    {
        for (int i = 0; i < ItemCatalog.ArmourSlots; i++)
            Armour[i] = !gear.Get(i).IsEmpty && ItemCatalog.Get(gear.Get(i)) is { Type: ItemType.Armour } item ? (byte)(1 + (int)item.Set) : (byte)0;
    }

    /// <summary>In <see cref="Worn.Dress"/>: the armour, the looks, and the rest.</summary>
    public readonly Worn.Four Pack()
    {
        var d = new Worn.Four();
        for (int i = 0; i < ItemCatalog.ArmourSlots; i++) d[0] |= (Armour[i] & 31) << 5 * i;
        for (int i = 0; i < (int)LookSlot.Count; i++) d[1] |= (Looks.Get((LookSlot)i) & 63) << 6 * i;
        d[2] = Level | (Lantern ? 256 : 0);
        return d;
    }

    /// <summary>Nothing for a creature.</summary>
    public static Outfit Read(in Other who)
    {
        return who.Player ? Read(in who.Dress) : default;
    }

    public static Outfit Read(in Worn.Four dress)
    {
        var o = new Outfit();
        for (int i = 0; i < ItemCatalog.ArmourSlots; i++) o.Armour[i] = (byte)(dress[0] >> 5 * i & 31);
        for (int i = 0; i < (int)LookSlot.Count; i++) o.Looks.Set((LookSlot)i, (byte)(dress[1] >> 6 * i & 63));
        (o.Level, o.Lantern) = ((byte)dress[2], (dress[2] & 256) != 0);
        return o;
    }

    /// <summary>The set worn there, or <see cref="ArmourSet.Count"/> for none.</summary>
    public readonly ArmourSet Set(GearSlot slot) => (int)slot < ItemCatalog.ArmourSlots && Armour[(int)slot] != 0 ? (ArmourSet)(Armour[(int)slot] - 1) : ArmourSet.Count;
}
