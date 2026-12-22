using System.Text;

namespace Sapien.Interface;

/// <summary>Who hears a line, and how it looks. The order is that of Sapien.Social.Channel, then the game's own words.</summary>
public enum Voice { Say, Yell, Party, Guild, Zone, Whisper, Sent, Game }

/// <summary>
/// Talking: what was said at the lower left, which fades when nothing is new, and the line to type in. Enter opens it, Tab goes on to the
/// next kind of talk, and "/p", "/z", "/w Name" or "/r" at the start chooses one. Takes plain values. Its look is Look/Together.css.
/// </summary>
public sealed class TalkScreen
{
    const int Kept = 80, Longest = 200;
    /// <summary>Seconds a line stays without being looked for.</summary>
    const float Stays = 14f;

    static readonly string[] Looks = ["say", "yell", "party", "guild", "zone", "whisper", "sent", "game"];
    static readonly string[] Titles = ["Say", "Yell", "Party", "Guild", "City"];

    sealed class Line { public required Label Text; public float At; public bool Old; public string Name = ""; }

    readonly Element _root, _list, _entry, _field, _caret;
    readonly Label _to, _typed, _hint;
    readonly Queue<Line> _lines = new();
    readonly StringBuilder _words = new();
    Voice _voice = Voice.Say;
    string _name = "", _answerTo = "";
    float _now, _blink, _scroll;
    bool _scrolled;

    /// <summary>The line is open: letters belong to it.</summary>
    public bool Typing { get; private set; }

    /// <summary>What the player said: how, to whom (a whisper), the words.</summary>
    public Action<Voice, string, string> Said = (_, _, _) => { };
    /// <summary>"/invite Name", "/friend Name" and the like: the word and what follows. False when the game knows no such word.</summary>
    public Func<string, string, bool> Order = (_, _) => false;
    /// <summary>Whether somebody would hear it: Tab passes over the others.</summary>
    public Func<Voice, bool> Heard = _ => true;

    public TalkScreen(Element root)
    {
        _root = Ui.Box(root, "chat");
        var clip = Ui.Box(_root, "chat-lines");
        _list = Ui.Box(clip, "chat-list");
        _entry = Ui.Box(_root, "chat-entry");
        _to = Ui.Text(_entry, "chat-to");
        _field = Ui.Box(_entry, "chat-field");
        _typed = Ui.Text(_field, "chat-typed");
        _caret = Ui.Box(_field, "chat-caret");
        _hint = Ui.Text(_entry, "chat-hint", "Tab");
    }

    public void SetAway(bool away) => Ui.On(_root, "away", away && !Typing);

    /// <summary>A line that was heard.</summary>
    public void Hear(Voice how, string name, string words)
    {
        string said = how switch
        {
            Voice.Say => $"{name}: {words}", Voice.Yell => $"{name} yells: {words}", Voice.Party => $"[Party] {name}: {words}", Voice.Guild => $"[Guild] {name}: {words}",
            Voice.Zone => $"[City] {name}: {words}", Voice.Whisper => $"{name} whispers: {words}", Voice.Sent => $"To {name}: {words}", _ => words,
        };
        if (how == Voice.Whisper) _answerTo = name;
        Line line;
        if (_lines.Count >= Kept) { line = _lines.Dequeue(); line.Text.Remove(); foreach (string look in Looks) Ui.On(line.Text, look, false); }
        else line = new() { Text = new Label("chat-line") };
        Ui.Say(line.Text, said);
        Ui.On(line.Text, Looks[(int)how], true);
        Ui.On(line.Text, "old", false);
        (line.At, line.Old, line.Name) = (_now, false, name);
        _list.Add(line.Text);
        _lines.Enqueue(line);
    }

    /// <summary>Open the line, to whisper when a name is given.</summary>
    public void Begin(string whisperTo = "")
    {
        Typing = true;
        if (whisperTo != "") (_voice, _name) = (Voice.Whisper, whisperTo);
        else if (_voice == Voice.Whisper || !Heard(_voice)) _voice = Voice.Say;
        _words.Clear();
        Ui.On(_root, "typing", true);
        Show();
    }

    public void End()
    {
        Typing = false;
        _words.Clear();
        _scroll = 0f;
        Ui.On(_root, "typing", false);
        Show();
    }

    /// <summary>Once a frame.</summary>
    /// <param name="next">Tab was pressed.</param>
    public void Frame(in Hands hands, bool next, float dt)
    {
        _now += dt;
        foreach (var l in _lines)
        {
            if (l.Old || _now - l.At < Stays) { if (!l.Old) break; continue; }
            l.Old = true;
            Ui.On(l.Text, "old", true);
        }
        if (!Typing) { Scroll(0f); return; }
        Scroll(hands.Wheel);
        Ui.On(_field, "long", _typed.World.W > _field.World.W - 6f);
        _blink = (_blink + dt) % 1f;
        Ui.On(_caret, "off", _blink > 0.55f);
        if (hands.Escape) { End(); return; }
        if (hands.Enter) { Send(); return; }
        bool changed = false;
        if (hands.Back && _words.Length > 0)
        {
            int n = char.IsLowSurrogate(_words[^1]) && _words.Length > 1 ? 2 : 1;
            _words.Length -= n; changed = true;
        }
        else if (hands.Back && _voice == Voice.Whisper) { _voice = Voice.Say; changed = true; }
        if (hands.Typed != null) foreach (char c in hands.Typed) if (!char.IsControl(c) && _words.Length < Longest) { _words.Append(c); changed = true; if (c == ' ') Prefix(); }
        if (next) { Next(); changed = true; }
        if (changed) Show();
    }

    void Next()
    {
        for (int i = 0; i < Titles.Length; i++)
        {
            _voice = _voice >= Voice.Zone ? Voice.Say : _voice + 1;
            if (Heard(_voice)) return;
        }
        _voice = Voice.Say;
    }

    /// <summary>"/p " and its like at the start of a line choose who hears it.</summary>
    void Prefix()
    {
        if (_words[0] != '/') return;
        string all = _words.ToString();
        int end = all.IndexOf(' ');
        Voice? to = all[1..end].ToLowerInvariant() switch { "s" or "say" => Voice.Say, "y" or "yell" => Voice.Yell, "p" or "party" => Voice.Party, "g" or "guild" => Voice.Guild, "z" or "zone" or "city" => Voice.Zone, "w" or "whisper" or "tell" => Voice.Whisper, "r" or "reply" => Voice.Sent, _ => null };
        if (to == null) return;
        if (to == Voice.Sent) { if (_answerTo != "") (_voice, _name) = (Voice.Whisper, _answerTo); }
        else if (to == Voice.Whisper)
        {
            // the name ends with a comma or the next space; a name in two parts is written with quotes
            string rest = all[(end + 1)..];
            bool quoted = rest.StartsWith('"');
            int close = quoted ? rest.IndexOf('"', 1) : rest.IndexOf(' ');
            if (close <= 0) return;
            (_voice, _name) = (Voice.Whisper, rest[(quoted ? 1 : 0)..close]);
        }
        else _voice = to.Value;
        _words.Clear();
    }

    void Send()
    {
        string words = _words.ToString().Trim();
        var (voice, name) = (_voice, _voice == Voice.Whisper ? _name : "");
        End();
        if (words == "") return;
        if (words[0] == '/')
        {
            int end = words.IndexOf(' ');
            string order = end < 0 ? words[1..] : words[1..end], rest = end < 0 ? "" : words[(end + 1)..].Trim();
            if (!Order(order.ToLowerInvariant(), rest)) Hear(Voice.Game, "", $"There is no \"/{order}\"");
            return;
        }
        Said(voice, name, words);
    }

    void Show()
    {
        Ui.Say(_to, _voice == Voice.Whisper ? "To " + _name : Titles[(int)_voice]);
        for (int i = 0; i < Looks.Length; i++) Ui.On(_entry, Looks[i], i == (int)_voice);
        Ui.Say(_typed, _words.ToString());
        _blink = 0f;
    }

    void Scroll(float wheel)
    {
        float most = MathF.Max(0f, _list.World.H - _list.Parent!.World.H);
        _scroll = Math.Clamp(_scroll + wheel * 60f, 0f, most);
        bool scrolled = _scroll > 0f;
        if (scrolled || _scrolled) _list.Shift = new(0f, _scroll);
        _scrolled = scrolled;
    }
}
