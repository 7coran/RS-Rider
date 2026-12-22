using Sapien.Loot;
using Sapien.Sound;

namespace Sapien.Game;

/// <summary>
/// The sounds of what this player owns. Goes by what changed, not by which key or button did it, so every screen is heard alike:
/// a sack opened, something new in the bag, a piece put on.
/// </summary>
sealed class ItemSounds(SoundEngine sound)
{
    Goods _was;
    bool _known;

    /// <summary>Every frame, with what the server last said.</summary>
    public void Frame(ref Goods now)
    {
        if (_known && Same(ref now)) return;
        if (_known) Tell(ref now);
        // what somebody arrives with is not a find
        _known |= now.Xp > 0 || now.Ack != 0 || Any(ref now);
        _was = now;
    }

    /// <summary>A request was answered: said for those that change nothing one could see from outside.</summary>
    public void Answered(LootOp op, LootResult result)
    {
        if (result != LootResult.Ok) { sound.Own("Refused"); return; }
        switch (op)
        {
            case LootOp.Salvage or LootOp.SalvageOutgrown: sound.Own("Break"); break;
            case LootOp.Temper or LootOp.Ascend or LootOp.Infuse or LootOp.Imprint: sound.Own("Upgrade"); break;
            case LootOp.Move or LootOp.Sort: sound.Own("Place", 0.7f); break;
            case LootOp.ToggleKeep: sound.Own("Tick"); break;
            case LootOp.Wear: sound.Own("Wear"); break;
        }
    }

    bool Same(ref Goods now)
    {
        if (now.OpenPile != _was.OpenPile || now.Refused != _was.Refused) return false;
        for (int i = 0; i < BagSlots.Size; i++) if (!now.Bag.Get(i).Equals(_was.Bag.Get(i))) return false;
        for (int i = 0; i < (int)GearSlot.Count; i++) if (!now.Gear.Get(i).Equals(_was.Gear.Get(i))) return false;
        return true;
    }

    static bool Any(ref Goods g) { for (int i = 0; i < (int)GearSlot.Count; i++) if (!g.Gear.Get(i).IsEmpty) return true; return false; }

    void Tell(ref Goods now)
    {
        if (now.Refused != _was.Refused) sound.Own("Refused");
        bool worn = false;
        for (int i = 0; i < (int)GearSlot.Count; i++)
        {
            Item a = _was.Gear.Get(i), b = now.Gear.Get(i);
            // an upgrade is the same thing made better, and has its own sound
            worn |= a.IsEmpty != b.IsEmpty || a.Def != b.Def;
        }
        int more = 0;
        var best = Rarity.Common;
        for (int i = 0; i < BagSlots.Size; i++)
        {
            if (!_was.Bag.Get(i).IsEmpty) more--;
            var it = now.Bag.Get(i);
            if (it.IsEmpty) continue;
            more++;
            if (_was.Bag.Get(i).IsEmpty && it.Rarity > best) best = it.Rarity;
        }
        if (worn) sound.Own("Wear");
        else if (more > 0) { sound.Own("Pick"); if (best >= Rarity.Epic) sound.Own("Rare", after: 0.08f); }
        // a pile lies open to whoever stands at it: only what was opened by hand is heard
        else if (now.Emptied != _was.Emptied) sound.Own("Open");
    }
}
