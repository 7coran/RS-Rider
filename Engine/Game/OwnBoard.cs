using System.Numerics;
using Sapien.Interface;
using Sapien.Loot;
using Sapien.Player;
using Sapien.Twists;

namespace Sapien.Game;

/// <summary>
/// Feeds the board at the dungeon's gate (<see cref="BoardScreen"/>): orders, prices on heads and the score to settle. J before the gate opens it,
/// F9 anywhere outside. The order taken is also in the list of tasks while down there. Words are made only when what they say has changed.
/// </summary>
sealed class OwnBoard
{
    const float NearGate = 14f;
    public readonly BoardScreen Screen;
    readonly DungeonView _deep;
    readonly Errands _errands;
    readonly GameView _view;
    readonly string[] _texts = new string[Orders.Offers], _pays = new string[Orders.Offers];
    readonly Order[] _offers = new Order[Orders.Offers];
    int _seed = int.MinValue, _state = -1, _waiting = -1, _price = -1, _owed = -1;
    long _foe = -1;
    bool _below, _haveBoard;
    WantedBoard _board;
    string _sign = "", _signFor = "";

    public OwnBoard(Element screen, Element below, GameView view, DungeonView deep, Errands errands)
    {
        (_view, _deep, _errands) = (view, deep, errands);
        Screen = new(screen, below, Orders.Offers, WantedBoard.Size) { Took = i => deep.Ask(RaidOp.Order, i) };
    }

    Twist Rules => _view.Me.Kit.Twists;
    bool Any => Rules.Has(Twist.Orders) || Rules.Has(Twist.Wanted) || Rules.Has(Twist.Scores);
    /// <summary>There is a board, and the player is not down there.</summary>
    public bool CanOpen => Any && !_deep.Goods.Inside;
    public bool AtGate => CanOpen && Vector3.DistanceSquared(_view.Me.Feet, _deep.Layout.Gate) < NearGate * NearGate;

    /// <param name="covered">A window lies over the picture.</param>
    public void Frame(in Hands hands, bool covered)
    {
        if (Screen.IsOpen && !CanOpen) Screen.SetOpen(false);
        Tell();
        Screen.SetSign(!covered && AtGate, _sign);
        Screen.Frame(in hands);
    }

    void Tell()
    {
        ref readonly var g = ref _deep.Goods;
        bool orders = Rules.Has(Twist.Orders), wanted = Rules.Has(Twist.Wanted), any = g.Orders.Waiting > 0;
        if (_seed != g.Orders.Seed)
        {
            (_seed, _state) = (g.Orders.Seed, -1);
            for (int i = 0; i < Orders.Offers; i++) { _offers[i] = Orders.Offer(_seed, i, _deep.Layout); (_texts[i], _pays[i]) = (_offers[i].Text(_deep.Layout), Ui.Number(_offers[i].Marks)); }
        }
        int state = g.Orders.Pick << 16 | g.Orders.Done << 8 | (g.Inside ? 4 : 0) | (g.Crew ? 2 : 0) | (orders ? 1 : 0);
        if (_state != state || _waiting != g.Orders.Waiting)
        {
            (_state, _waiting) = (state, g.Orders.Waiting);
            Screen.SetOrders(orders, any, _waiting <= 1 ? "Pick one. It pays when you come out alive with it done." : $"Pick one. It pays when you come out alive with it done. {_waiting} wait, one after the other.");
            for (int i = 0; i < Orders.Offers; i++)
            {
                var (done, of) = Count(in _offers[i], g.Orders.Done);
                Screen.SetOffer(i, _texts[i], _pays[i], i == g.Orders.Pick, done, of);
            }
            int pick = g.Orders.Pick % Orders.Offers;
            _signFor = orders && any ? _texts[pick] : "";
            var (n, all) = Count(in _offers[pick], g.Orders.Done);
            _errands.SetOrder(orders && any && g.Inside && !g.Crew ? _texts[pick] : "", all == 0 ? "" : $"{n}/{all}", all > 0 && n >= all);
            _sign = _signFor == "" ? "Orders, and prices on heads" : "Your order: " + _signFor;
        }
        long foe = Rules.Has(Twist.Scores) ? g.Score.Foe : 0;
        if (_foe != foe || _owed != g.Score.Owed || _below != g.Score.Below)
        {
            (_foe, _owed, _below) = (foe, g.Score.Owed, g.Score.Below);
            Screen.SetScore(foe == 0 ? "" : $"{g.Score.Name} killed you. Bring out their tag.", Ui.Number(_owed), _below);
        }
        int price = wanted ? g.Price << 8 | g.PriceRuns : 0;
        if (_price != price)
        {
            _price = price;
            Screen.SetOwn(g.Price == 0 || !wanted ? "" : Ui.Number(g.Price), g.PriceRuns == 1 ? "Come out alive once more without a murder and it is paid back to you." : $"Come out alive {g.PriceRuns} times without another murder and it is paid back to you.");
        }
        bool nobody = true;
        for (int i = 0; i < WantedBoard.Size; i++)
        {
            ref readonly var w = ref _deep.Run.Wanted[i];
            nobody &= w.Price == 0;
            if (_haveBoard && w.Price == _board[i].Price && w.Below == _board[i].Below && w.Name.Is(in _board[i].Name)) continue;
            _board[i] = w;
            Screen.SetHead(i, w.Price == 0 ? "" : w.Name.ToString(), Ui.Number(w.Price), w.Below);
        }
        _haveBoard = true;
        Screen.SetWanted(wanted || Rules.Has(Twist.Scores), !nobody);
    }

    /// <summary>What can be counted of an order: rooms, cords. Light and pack are kept or not, which only the end shows.</summary>
    static (int done, int of) Count(in Order o, int done) => o.Kind switch
    {
        OrderKind.Rooms => (BitOperations.PopCount((uint)done), 3),
        OrderKind.Dark or OrderKind.Light => (0, 0),
        _ => (Math.Min(done, o.Of), o.Of),
    };
}
