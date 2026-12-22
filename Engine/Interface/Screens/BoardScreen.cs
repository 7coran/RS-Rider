using System.Numerics;

namespace Sapien.Interface;

/// <summary>
/// The board at a dungeon's gate: three orders of which one is taken, prices on the heads of killers, and what is open between this player
/// and whoever killed them. Beside it the small sign that tells of the board while standing before it. Takes plain values; its look is Look/Board.css.
/// </summary>
public sealed class BoardScreen
{
    sealed class Offer { public required Element Row, Progress; public required Label Words, Marks, Count, Taken; public required Bar Bar; }
    sealed class Head { public required Element Row; public required Label Name, Price, Below; }

    readonly Element _box, _orders, _noOrders, _right, _noHeads, _score, _own, _sign;
    readonly Label _waits, _scoreWords, _scoreMarks, _scoreBelow, _ownMarks, _ownNote, _signWords;
    readonly Offer[] _offers;
    readonly Head[] _heads;
    readonly Touch _touch = new();

    public bool IsOpen { get; private set; }
    /// <summary>An order was pressed.</summary>
    public Action<int> Took = _ => { };

    /// <param name="screen">Where the window lies.</param><param name="below">Where the sign lies while playing.</param>
    public BoardScreen(Element screen, Element below, int offers, int heads)
    {
        _box = Ui.Window(screen, "board gone", "The gate's board", out _);
        var close = Ui.Button(_box, "board-close", "Close", "Esc");
        _touch.Add(close, () => SetOpen(false));
        var sides = Ui.Box(_box, "board-sides");

        _orders = Ui.Box(sides, "board-orders");
        Ui.Text(_orders, "board-head", "Orders for one run");
        _waits = Ui.Text(_orders, "board-note");
        _offers = new Offer[offers];
        for (int i = 0; i < offers; i++)
        {
            int at = i;
            var row = Ui.Box(_orders, "order");
            Ui.Box(row, "order-dot");
            var middle = Ui.Box(row, "order-middle");
            var words = Ui.Text(middle, "order-words");
            var progress = Ui.Box(middle, "order-progress gone");
            var bar = new Bar("bar-order");
            progress.Add(bar);
            var count = Ui.Text(progress, "order-count");
            var side = Ui.Box(row, "order-side");
            var marks = Ui.Coins(side, "order-marks");
            _offers[i] = new() { Row = row, Words = words, Progress = progress, Bar = bar, Count = count, Marks = marks, Taken = Ui.Text(side, "order-taken") };
            _touch.Add(row, () => Took(at));
        }
        _noOrders = Ui.Text(_orders, "board-none gone", "No order waits. The next one comes tomorrow.");

        _right = Ui.Box(sides, "board-right");
        Ui.Text(_right, "board-head", "Wanted");
        Ui.Text(_right, "board-note", "They killed strangers. Bring out their tag and the price is yours.");
        _heads = new Head[heads];
        for (int i = 0; i < heads; i++)
        {
            var row = Ui.Box(_right, "wanted gone");
            var who = Ui.Box(row, "wanted-who");
            _heads[i] = new() { Row = row, Name = Ui.Text(who, "wanted-name"), Below = Ui.Text(who, "wanted-below", "Down there now"), Price = Ui.Coins(row, "wanted-price") };
        }
        _noHeads = Ui.Text(_right, "board-none", "Nobody has a price on their head.");

        _score = Ui.Box(_right, "score gone");
        Ui.Text(_score, "score-head", "A score to settle");
        var line = Ui.Box(_score, "score-line");
        _scoreWords = Ui.Text(line, "score-words");
        _scoreMarks = Ui.Coins(line, "wanted-price");
        _scoreBelow = Ui.Text(_score, "wanted-below", "Down there now");
        _own = Ui.Box(_right, "score own gone");
        line = Ui.Box(_own, "score-line");
        Ui.Text(line, "score-words", "The price on your own head");
        _ownMarks = Ui.Coins(line, "wanted-price");
        _ownNote = Ui.Text(_own, "score-note");

        _sign = Ui.Box(below, "board-sign");
        Ui.Key(_sign, "J", true);
        var signSide = Ui.Box(_sign, "board-sign-side");
        Ui.Text(signSide, "board-sign-name", "Read the gate's board");
        _signWords = Ui.Text(signSide, "board-sign-words");
    }

    public void SetOpen(bool open)
    {
        if (IsOpen == open) return;
        IsOpen = open;
        Ui.On(_box, "gone", !open);
        _touch.Release();
        Touch.Sound(open ? HudSound.Open : HudSound.Close);
    }

    public void Frame(in Hands hands)
    {
        if (!IsOpen) return;
        if (hands.Escape) { SetOpen(false); return; }
        _touch.Update(in hands);
    }

    /// <summary>Where an order lies, for scripts.</summary>
    public Vector2 At(int offer) => _offers[offer].Row.World.Middle;

    /// <param name="waits">How many orders wait, in words.</param>
    public void SetOrders(bool on, bool any, string waits)
    {
        Ui.On(_orders, "gone", !on);
        Ui.On(_noOrders, "gone", any);
        Ui.On(_waits, "gone", !any);
        Ui.Say(_waits, waits);
        foreach (var o in _offers) Ui.On(o.Row, "gone", !any);
    }

    /// <param name="done">What of it is done in this run, of how much; <paramref name="of"/> 0 = nothing to count.</param>
    public void SetOffer(int i, string words, string marks, bool taken, int done, int of)
    {
        var o = _offers[i];
        Ui.Say(o.Words, words);
        Ui.Say(o.Marks, marks);
        Ui.On(o.Row, "taken", taken);
        Ui.Say(o.Taken, taken ? "Taken" : "Take this one");
        Ui.On(o.Progress, "gone", !taken || of == 0 || done == 0);
        o.Bar.Set(of == 0 ? 0f : done / (float)of);
        Ui.Say(o.Count, of == 0 ? "" : $"{done} of {of}");
    }

    public void SetWanted(bool on, bool any)
    {
        Ui.On(_right, "gone", !on);
        Ui.On(_noHeads, "gone", any);
    }

    /// <param name="name">"" = nobody.</param>
    public void SetHead(int i, string name, string price, bool below)
    {
        var h = _heads[i];
        Ui.On(h.Row, "gone", name.Length == 0);
        Ui.Say(h.Name, name); Ui.Say(h.Price, price);
        Ui.On(h.Below, "gone", !below);
    }

    /// <param name="words">Who killed this player; "" = nobody.</param>
    public void SetScore(string words, string marks, bool below)
    {
        Ui.On(_score, "gone", words.Length == 0);
        Ui.Say(_scoreWords, words); Ui.Say(_scoreMarks, marks);
        Ui.On(_scoreBelow, "gone", !below);
    }

    /// <param name="marks">"" = none.</param><param name="note">How to get rid of it.</param>
    public void SetOwn(string marks, string note) { Ui.On(_own, "gone", marks.Length == 0); Ui.Say(_ownMarks, marks); Ui.Say(_ownNote, note); }

    /// <summary>While standing before the gate.</summary>
    public void SetSign(bool shown, string words) { Ui.On(_sign, "shown", shown); Ui.Say(_signWords, words); }
}
