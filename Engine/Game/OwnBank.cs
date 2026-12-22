using Sapien.Combat;
using Sapien.Interface;
using Sapien.Loot;
using Sapien.Net;

namespace Sapien.Game;

/// <summary>This account's bank, as the server last said, and the requests to change it.</summary>
sealed class OwnBank(GameView view) : BankView
{
    BankNews _news;
    bool _known;
    readonly ItemRequests _line = new();

    public override bool Here => view.Items.AtBank(view.Me.State.Position);
    public override bool Known => _known;
    public override ref readonly BankNews Ledger => ref _news;
    public override int Waiting => _line.Count;
    public override void Ask(BankOp op, int a = 0, int b = 0) => _line.Ask(BankEdit.Index(op), a, b);

    /// <summary>Before this player's own tick.</summary>
    public void Hear(ILink link) => _known |= link.Banked(ref _news);

    /// <summary>Once for every input: the oldest request rides along until it is answered.</summary>
    public void Send(ref PlayerInput input)
    {
        byte done = _line.Answered(_news.Ack);
        if (done != 0) Answered?.Invoke(BankEdit.Op(done), _news.Result);
        _line.Send(_news.Ack, ref input.EditIndex, ref input.EditValue);
    }
}
