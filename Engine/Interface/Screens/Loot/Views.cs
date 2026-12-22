using Sapien.Guild;
using Sapien.Loot;

namespace Sapien.Interface;

// What the inventory looks at and asks. The game fills these in; nothing here changes an item by itself.

/// <summary>The player's main gear, bags and the loot in reach.</summary>
public abstract class LootView
{
    public static implicit operator bool(LootView v) => v != null;

    /// <summary>What the server last said.</summary>
    public abstract ref readonly Goods Ledger { get; }
    public ref readonly GearSlots Gear => ref Ledger.Gear;
    public ref readonly BagSlots Bag => ref Ledger.Bag;
    public ref readonly PileSlots OpenPile => ref Ledger.Open;
    public LookSet Looks => Ledger.Looks;
    public int Level => Ledger.Level;
    /// <summary>Weapon set in hand, 0 or 1.</summary>
    public abstract int ActiveSet { get; }
    /// <summary>What gear and level amount to.</summary>
    public abstract GearStats Stats { get; }
    /// <summary>Requests still on their way.</summary>
    public abstract int Pending { get; }
    public virtual int RaidRank => 0;
    public ulong KnownPatterns => Treasure.Patterns(Ledger.Wallet, RaidRank);
    public ulong OwnedLooks => Treasure.Looks(Ledger.Wallet, RaidRank);
    /// <summary>On a run: main gear is stowed.</summary>
    public virtual bool InRaid => false;
    public abstract bool Dead { get; }
    /// <summary>E would open loot or a chest from here.</summary>
    public abstract bool CanLoot { get; }
    public abstract bool AtBench { get; }
    /// <summary>Goes up when everything was put back at once (a character loaded): nothing of it is news.</summary>
    public virtual int Restored => 0;
    public abstract void Ask(LootOp op, int a = 0, int b = 0);
    /// <summary>How a request went.</summary>
    public Action<LootOp, LootResult> Answered;
}

/// <summary>What has been built into the player's home.</summary>
public struct HomeNews
{
    public int Laid, ThisWeek;
    public byte PerkTier;
    public readonly int Tier => HouseRules.TierOf(Laid);
    public readonly HousePerks Perks => new(PerkTier);
}

/// <summary>The raid side: kit, pack, pouch, Locker and the run they are on.</summary>
public abstract class RaidView
{
    public static implicit operator bool(RaidView v) => v != null;

    public abstract ref readonly RaidGoods Ledger { get; }
    /// <summary>The server has said what is in it. Before that nothing in it is news.</summary>
    public virtual bool Known => true;
    public ref readonly GearSlots Kit => ref Ledger.Kit;
    public ref readonly PackSlots Pack => ref Ledger.Pack;
    public ref readonly PouchSlots Pouch => ref Ledger.Pouch;
    public ref readonly LockerSlots Locker => ref Ledger.Locker;
    public ref readonly StashSlots Stash => ref Ledger.Stash;
    public bool Inside => Ledger.Inside;
    public bool Lantern => Ledger.Lantern;
    public int HouseRows => Ledger.HouseRows;
    public abstract int Tick { get; }
    public float LeavingIn => Ledger.LeaveTick == 0 ? 0f : Math.Max(0f, (Ledger.LeaveTick - Tick) / 60f);
    public abstract int Pending { get; }
    public abstract bool AtLocker { get; }
    public virtual HomeNews Home => default;
    /// <summary>How well one shows here, 0 dark to 1 seen, and seconds until the tide.</summary>
    public virtual float Exposure => 1f;
    public virtual float TimeLeft => float.PositiveInfinity;
    /// <summary>Whether the smugglers would take the player now; null where there are none.</summary>
    public virtual CrewAnswer? Crew => null;
    /// <summary>What a bell tells everybody, and what keeps the player waiting here; null for nothing.</summary>
    public virtual string Bell => null;
    public virtual string Waits => null;
    /// <summary>Something to look through is in reach.</summary>
    public virtual bool CanSearch(out RaidSource source) { source = default; return false; }
    public abstract void Ask(RaidOp op, int a = 0, int b = 0);
    public Action<RaidOp, LootResult> Answered;
}

/// <summary>What the account keeps at the bank, for all of its characters.</summary>
public abstract class BankView
{
    public static implicit operator bool(BankView v) => v != null;

    /// <summary>The player stands in the bank; only there anything can be asked for.</summary>
    public abstract bool Here { get; }
    /// <summary>The server's word on the bank has come; until then there is nothing to show.</summary>
    public abstract bool Known { get; }
    public abstract ref readonly BankNews Ledger { get; }
    /// <summary>Requests that have not been answered.</summary>
    public abstract int Waiting { get; }
    public abstract void Ask(BankOp op, int a = 0, int b = 0);
    public Action<BankOp, LootResult> Answered;
}

/// <summary>A trade with somebody near by.</summary>
public abstract class DealView
{
    public static implicit operator bool(DealView v) => v != null;

    public abstract TradeStage Stage { get; }
    public abstract ref readonly TradeNews Ledger { get; }
    public ref readonly TradeSlots Offers => ref Ledger.Offers;
    public abstract int Tick { get; }
    /// <summary>Number of a player beside this one (who has asked, if <paramref name="asked"/>), or 0.</summary>
    public abstract int Near(bool asked);
    public abstract void Ask(TradeOp op, int a = 0, int b = 0);
    public Action<TradeOp, LootResult> Answered;
}
