using Sapien.Combat;
using Sapien.Interface;
using Sapien.Loot;
using Sapien.Market;
using Sapien.Net;

namespace Sapien.Game;

/// <summary>The auction hall's page and the mailbox, as the server last said, and the requests to change them.</summary>
sealed class OwnMarket(GameView view) : TradingView
{
    MarketNews _news;
    readonly ItemRequests _line = new();

    public override bool AtHall => view.Items.AtAuctions(view.Me.State.Position);
    public override bool AtMail => AtHall || view.Items.AtBank(view.Me.State.Position);
    public override ref readonly MarketNews Ledger => ref _news;
    public override int Waiting => _line.Count;
    public override void Ask(MarketOp op, int a = 0, int b = 0) => _line.Ask(MarketEdit.Index(op), a, b);

    /// <summary>Before this player's own tick.</summary>
    public void Hear(ILink link) => link.Marketed(ref _news);

    /// <summary>Once for every input: the oldest request rides along until it is answered.</summary>
    public void Send(ref PlayerInput input)
    {
        byte done = _line.Answered(_news.Ack);
        if (done != 0) Answered?.Invoke(MarketEdit.Op(done), _news.Result);
        _line.Send(_news.Ack, ref input.EditIndex, ref input.EditValue);
    }
}
