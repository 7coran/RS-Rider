using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

// What was picked up and what went wrong, and the word for the use key over loot.
public sealed partial class Bags
{
    Element _newsBox, _promptBox;
    Label _promptWords;
    readonly Element[] _newsLines = new Element[8];
    readonly Label[] _newsWords = new Label[8];
    readonly Colour[] _newsColours = new Colour[8];

    void BuildNews()
    {
        _newsBox = Ui.Box(_screen, "news");
        for (int i = 0; i < _newsLines.Length; i++)
        {
            _newsLines[i] = Ui.Box(_newsBox, "news-line");
            _newsWords[i] = Ui.Text(_newsLines[i], "news-words");
        }
        _promptBox = Ui.Box(_screen, "prompt");
        Ui.Key(_promptBox, "E", true);
        _promptWords = Ui.Text(_promptBox, "prompt-words", "Loot");
    }

    void SyncNews()
    {
        float now = _now;
        for (int i = 0; i < _feed.Length; i++)
        {
            ref var f = ref _feed[i];
            bool on = f.Text != null && now < f.Until && (!_open || i < 3);
            Ui.On(_newsLines[i], "shown", on);
            if (!on || ReferenceEquals(_newsWords[i].Text, f.Text) && _newsColours[i] == f.Colour) continue;
            Ui.Say(_newsWords[i], f.Text);
            _newsColours[i] = f.Colour;
            if (!Art.Line) _newsWords[i].Ink = f.Colour;
        }
        Ui.On(_newsBox, "at-inventory", _open);
        SyncRaidPlay(out string search);
        bool prompt = search != null;
        if (prompt) Ui.Say(_promptWords, search);
        Ui.On(_promptBox, "shown", prompt);
    }
}
