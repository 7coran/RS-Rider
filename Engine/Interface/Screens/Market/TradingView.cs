using System;
using Sapien.Loot;
using Sapien.Market;

namespace Sapien.Interface;

/// <summary>The auction hall and the mailbox, as their screens read them. A page is asked for with <see cref="MarketOp.Look"/>, and comes with another <see cref="MarketNews.Serial"/>.</summary>
public abstract class TradingView
{
    public static implicit operator bool(TradingView v) => v != null;

    /// <summary>In the auction hall, and where the mailbox can be emptied: there and at the bank.</summary>
    public abstract bool AtHall { get; }
    public abstract bool AtMail { get; }
    public abstract ref readonly MarketNews Ledger { get; }
    /// <summary>Requests that have not been answered.</summary>
    public abstract int Waiting { get; }
    public abstract void Ask(MarketOp op, int a = 0, int b = 0);
    public Action<MarketOp, LootResult> Answered;
}
