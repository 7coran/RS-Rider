using Sapien.Loot;

namespace Sapien.Game;

/// <summary>What a scripted player does in a trade: asks or agrees to one, puts some things in, waits, and agrees. For films and pictures of two players trading.</summary>
sealed class TradeScript(Action<TradeOp, int, int> ask, int things, int cores, bool asks)
{
    int _wait, _step;

    /// <summary>Once a tick.</summary>
    /// <param name="other">The other player's number, 0 while nobody is near.</param>
    public void Step(in TradeNews news, in Goods mine, int other, int tick)
    {
        if (--_wait > 0) return;
        _wait = 40;
        switch (news.Stage)
        {
            case TradeStage.None:
                _step = 0;
                if (asks && other != 0 && news.Done == 0) ask(TradeOp.Invite, other, 0);
                break;
            case TradeStage.Invited:
                _wait = 150;        // long enough for a picture of the question
                if (_step++ > 0) { ask(TradeOp.Invite, news.Partner, 0); _step = 0; }
                break;
            case TradeStage.Open when _step <= things:
                for (int i = 0, n = 0; _step < things && i < mine.Bag.Length; i++)
                    if (TradeDeal.CanTrade(mine.Bag.Get(i)) && n++ == _step) { ask(TradeOp.Offer, i, LootEdit.Mark(mine.Bag.Get(i))); break; }
                if (_step++ == things) ask(TradeOp.Cores, 0, cores);
                break;
            case TradeStage.Open when !news.Agreed && tick > news.ReadyAt + (asks ? 60 : 240):
                ask(TradeOp.Accept, news.Version, 0);
                break;
        }
    }
}
