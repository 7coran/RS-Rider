namespace Sapien.Interface;

/// <summary>How a rock is worked: what to do, a mark for every strike, and what came of it. Its look is Look/Board.css.</summary>
public sealed class StrikeMeter
{
    readonly Element _box, _row;
    readonly Label _words, _under;
    readonly Element[] _marks;

    public StrikeMeter(Element root, int strikes)
    {
        _box = Ui.Box(root, "strikes");
        _words = Ui.Text(_box, "strikes-words");
        _row = Ui.Box(_box, "strikes-row");
        _marks = new Element[strikes];
        for (int i = 0; i < strikes; i++) Ui.Box(_marks[i] = Ui.Box(_row, "strike"), "strike-fill");
        _under = Ui.Text(_box, "strikes-under");
    }

    /// <param name="good">Strikes that hit the flaw.</param><param name="struck">All of them so far.</param><param name="over">Nothing more is to be done here.</param>
    public void Set(bool shown, string words, string under, int good, int struck, bool over)
    {
        Ui.On(_box, "shown", shown);
        if (!shown) return;
        Ui.Say(_words, words); Ui.Say(_under, under);
        Ui.On(_box, "over", over);
        for (int i = 0; i < _marks.Length; i++) { Ui.On(_marks[i], "good", i < good); Ui.On(_marks[i], "missed", i >= good && i < struck); }
    }
}
