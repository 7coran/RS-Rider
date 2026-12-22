using System.Numerics;
using Sapien.Combat;
using Sapien.Interface;
using Sapien.Loot;
using Sapien.Net;

namespace Sapien.Game;

/// <summary>This player's side of a trade, as the server last said, and the requests to change it. The inventory shows it.</summary>
sealed class OwnTrade(GameView view) : DealView
{
    TradeNews _news;
    readonly ItemRequests _line = new();
    IReadOnlyList<BodyNews> _others = [];

    /// <summary>Trades by itself; null = the person does.</summary>
    public TradeScript? Script;

    public override TradeStage Stage => _news.Stage;
    public override ref readonly TradeNews Ledger => ref _news;
    public override int Tick => view.Me.Tick;
    public override void Ask(TradeOp op, int a = 0, int b = 0) => _line.Ask(TradeEdit.Index(op), a, b);

    /// <summary>Nobody is offered where E means something else already.</summary>
    public override int Near(bool asked)
    {
        if (!asked && (view.Prompt != null || view.Screens.Windows.Raid?.Prompt != null)) return 0;
        var me = view.Me.State.Position;
        (int id, float far) = (0, Trader.Reach * 0.6f);
        foreach (var o in _others)
        {
            if (o.Side != Side.Players || o.Foe.Id != 0 || o.Kind != default || o.Health <= 0 || asked && o.Id != _news.Partner) continue;
            float d = Belongings.Distance(me, o.Feet);
            if (d < (asked ? Trader.Reach : far)) (id, far) = (o.Id, d);
        }
        return id;
    }

    /// <summary>Before this player's own tick.</summary>
    public void Hear(ILink link, IReadOnlyList<BodyNews> others) { _others = others; link.Traded(ref _news); }

    /// <summary>Once for every input: the oldest request rides along until it is answered.</summary>
    public void Send(ref PlayerInput input)
    {
        byte done = _line.Answered(_news.Ack);
        if (done != 0) Answered?.Invoke(TradeEdit.Op(done), _news.Result);
        Script?.Step(in _news, in view.Items.Goods, 0, Tick);
        _line.Send(_news.Ack, ref input.EditIndex, ref input.EditValue);
    }
}
