namespace Rider.Game.Old;

/// <summary>
/// Commands by voice on the screen: the question before the microphone is ever opened, the page of the options, the list of what can be said, and the sign that is there for as long as it is open.
/// </summary>
sealed partial class OldScreen
{
    /// <summary>The voice part, or null where there is none.</summary>
    public Spoken? Voice { get; private set; }
    /// <summary>Gives it the screen: what is open, and how to open and shut it.</summary>
    public void Listen(Spoken to)
    {
        Voice = to; to.Offers = () => Pane == Pane.Next ? _deeds.Length : 0; to.Take = i => { var d = _deeds[i]; Shut(); d.Go(); };
        to.Window = () => P.Menu.Shown ? "routes" : Pane switch { Pane.None => P.Sheet ? "panel" : "", Pane.Next => "next", Pane.Summary => "summary", Pane.Own when SheetOpen(AskSheet) => "ask", Pane.Own when SheetOpen(SaySheet) => "say", Pane.Map => "map", Pane.Statistics => "statistics", _ => "window" };
        to.Shut = () => { if (P.Menu.Shown) P.Menu.Close(); else if (Pane != Pane.None) { _ride = null; Shut(); } else if (P.Sheet) P.Sheet = false; else return false; P.Reading = false; _painted = -1; return true; };
        to.Open = what =>
        {
            if (what == "next") { if (Pane != Pane.Next) Next(); return; } P.Menu.Close(); if (what == "statistics") { AllStatistics(); return; }
            bool from = Pane == Pane.Options; if (what == "map") { (Pane, _walksFirst) = (Pane.Map, true); D.Forget(); _painted = -1; } else OpenSheet(what == "say" ? SaySheet : AskSheet); _fromAll = from;
        };
        to.Leaves = () => (Leaves ?? Finished)?.Invoke(); to.Changed = () => Changed?.Invoke();
    }

    const string SaySheet = "voice-help", AskSheet = "voice-asks";
    const string MicAsks = "Commands by voice?", MicPromise = "The microphone listens while you ride. What it hears is understood on this computer, kept in memory for a few seconds, and never saved or sent.", MicFetches = $"Speech recognition by {Rider.Voice.Fetched.Makers}, free for non-commercial use. Your yes fetches it once from its makers' page, {Rider.Voice.Fetched.Megabytes}.";
    static readonly string[] s_mic = ["Say \"Hey Rider\", then what you want: \"turn round\", \"stop\", \"map\".", "Or press H, or a button of a clicker, and speak without the name.", "A red dot is on the screen for as long as it listens. On the first page it is off, and so it is whenever the game starts."];
    /// <summary>What the microphone is for, what it never does, and yes or no.</summary>
    [Sheet(AskSheet)]
    void VoiceAsks(int x, int y)
    {
        int lx = x + 14, w = AllW - 28, by = y + AllH - 62, ly = y + 52; Sheet2(x, y, MicAsks); void Say(string text, int at, int wide, int ink) { foreach (string l in D.Plain.Break(text, wide / 2)) { D.Text(D.Plain, l, at, ly, ink, true, 2); ly += 27; } }
        Say(MicPromise, lx + 8, w - 16, Tint.White); ly += 8; D.Sunk(lx, ly, w, by - 8 - ly); D.Text(D.Bold, "How it works", lx + 12, ly + 5, Tint.Orange, true, 2); ly += 33;
        foreach (string s in s_mic) { C.Fill(lx + 14, ly + 13, 6, 6, Tint.Orange); Say(s, lx + 30, w - 48, 0xD8D0B0); ly += 3; }
        Say(MicFetches, lx + 12, w - 24, 0xD8D0B0);
        Large(lx, by, 550, "Enter: yes, listen while I ride", () => { Voice?.Yes(); Shut(); }); Large(lx + w - 292, by, 292, "Esc: not now", Shut);
    }

    [Section("Game", 45, "Voice")]
    void VoiceOptions(int x)
    {
        // a screen without the voice part still shows the page
        var v = Voice; bool first = First is { Open: true };
        Tick(x, "Voice commands", first ? "The microphone opens when the ride begins, and closes when it ends." : "The microphone is open while this is on. Nothing it hears is saved or sent. It is off again when the ride ends.", v is { On: true }, () => v?.Toggle());
        Pick(x, "How to call", "", ["By name", "By button"], _wants.VoiceByButton ? 1 : 0, 132, i => _wants.VoiceByButton = i == 1, i => i == 0 ? "Say \"Hey Rider\" first. The key H and the button of a clicker work as well." : "Press H, or the button of a clicker that makes a screen black, and speak within five seconds."); if (_why == "") _why = "How the game knows that you mean it.";
        Tick(x, "Turn on by itself when I ride", _wants.VoiceYes ? "For whoever always wants it. The red dot shows it." : "For whoever always wants it, once the microphone was allowed above.", _wants.VoiceAlone, () => { _wants.VoiceAlone = !_wants.VoiceAlone; if (_wants is { VoiceAlone: true, VoiceYes: false }) v?.Toggle(); });
        Go(x, "What can I say?", "All commands on one page. You can also ask for it while riding: \"what can I say\".", "", Tint.White, "Show", () => v?.Open("say"), v != null);
        string[] told = [(_wants.VoiceByButton ? "Press H, then say " : $"Say \"{Rider.Voice.Ears.Name}\", then ") + "\"turn round\", \"stop\",", "\"map\", \"bank\", \"what next\" or \"music louder\".", "Tried on recordings only, not yet on a real ride.", "Speech recognition by Kroko.ai"];
        D.Sunk(x, _ay + 6, AllW - 208, told.Length * 28 + 14); for (int i = 0; i < told.Length; i++) D.Text(D.Plain, told[i], x + 12, _ay + 12 + i * 28, i < 2 ? Tint.White : 0xD8D0B0, true, 2); _ay += told.Length * 28 + 20;
    }

    /// <summary>All that can be said. What makes no sense at this moment is grey.</summary>
    [Sheet(SaySheet)]
    void VoiceSays(int x, int y)
    {
        Sheet2(x, y, _wants.VoiceByButton ? "Press H, then say" : $"Say \"{Rider.Voice.Ears.Name}\", then"); int lx = x + 14, w = AllW - 28, top = y + 50, half = w / 2, rows = (Spoken.All.Length + 1) / 2, step = Math.Min(32, 396 / rows); D.Sunk(lx, top, w, rows * step + 10); bool rides = Voice is { On: true } && First is not { Open: true };
        for (int i = 0; i < Spoken.All.Length; i++) { var c = Spoken.All[i]; int kx = lx + 10 + i / rows * half, ky = top + 6 + i % rows * step; bool may = !rides || Voice!.May(c.Id); D.Text(D.Plain, c.Shown, kx, ky, may ? Tint.Yellow : Tint.Grey, true, 2); D.Text(D.Plain, c.Does, kx + 172, ky, may ? Tint.White : Tint.Grey, true, 2); }
        int by = top + rows * step + 14; D.Middle(D.Plain, "One, two, three: answers, and the lines of a list", lx, by, w - 40, 0xD8D0B0, true, 2); Cross(x, y);
    }

    /// <summary>Every small box of this picture, so that the sign and the question find a place beside or under them, whoever painted them.</summary>
    readonly List<(int X, int Y, int W, int H)> _boxes = []; double _boxedAt;
    void Boxed(int x, int y, int w, int h) { if (_boxedAt != _clock) { _boxes.Clear(); _boxedAt = _clock; } _boxes.Add((x, y, w, h)); }
    /// <summary>The same height, or the first one further down where nothing lies across this line.</summary>
    int Below(int x, int y, int h) { for (int i = 0; i < _boxes.Count; i++) if (_boxes[i] is var b && x >= b.X && x < b.X + b.W && y < b.Y + b.H && y + h > b.Y) { y = b.Y + b.H + 6; i = -1; } return y; }
    /// <summary>
    /// The red dot while the microphone is open, how loud it is there, and what was understood. It has the camera's place at the left, or one beside it, and a strip at the very top
    /// while a window is open. In the middle stands only what needs an answer.
    /// </summary>
    void VoiceSign()
    {
        D.Inset = 0; if (Voice is not { } v) return; bool pane = Pane != Pane.None, seen = Camera is { } f && (f.Jogger.Watching || f.Leaner.Watching); Waits(v, pane);
        bool open = v.Ears.Listening, attends = v.Ears.Attends; string trouble = v.On ? v.Trouble ?? "" : "", said = v.Said; if (!open && said == "" && trouble == "" && v.Comes is { } got) said = $"Fetching speech recognition, {got * 100:0} %"; if (!open && trouble == "" && said == "") return;
        // for whoever asked for an answer the answer comes first, then the listening
        bool lit = attends && said == "" && trouble == ""; int ink = trouble != "" || said != "" && v.Wrong ? Tint.Yellow : said != "" ? 0x80FF80 : lit ? Tint.Yellow : Tint.White;
        string head = trouble != "" ? trouble : said != "" ? said : attends ? "Listening..." : "Microphone on";
        void Dot(int x, int y) { C.Disc(x, y, 7, 0x400806); C.Disc(x, y, 5.5f, open ? 0xFF3020 : 0x6A5A50); }
        void Loud(int x, int y, int w) => D.Bar(x, y, w, 7, open ? v.Ears.Level : 0, lit ? 0xE0C020 : 0x35A045, 0x23201B);
        if (pane)
        {
            string hints = lit ? "  " + string.Join(", ", v.Hints) : ""; string line = head + hints; while (D.Bold.Wide(line) > W - 120 && line.Contains(' ')) line = line[..line.LastIndexOf(' ')]; int w = 26 + D.Bold.Wide(line) + 52;
            Box(0, 0, w, 20); if (lit) C.Edge(0, 0, w, 20, Tint.Yellow); Dot(12, 10); D.Text(D.Bold, line, 24, 4, ink); Loud(w - 46, 7, 38); D.Inset = w + 4; return;
        }
        {
            // what was said and what is wrong is broken into lines; listening shows what may be said now
            bool large = lit || said != "" && trouble == ""; int wide = large || trouble != "" ? 228 : 176; var words = D.Bold.Break(head, large ? (wide - 40) / 2 : wide - 40); int step = large ? 26 : 16, h = words.Count * step + 24;
            string next = open && v.Said == "" && trouble == "" && !attends ? P.Riding.Called is { } side ? side < 0 ? "Next road to the left" : side > 0 ? "Next road to the right" : "Straight on next" : _wants.VoiceByButton ? "Press H to speak" : "Say \"Hey Rider\"" : ""; int hints = lit ? v.Hints.Length : 0; if (next != "") h += 16; if (hints > 0) h += hints * 16 + 4;
            // on a ride without a chatbox the corner is free, else it lies over the chatbox; beside the camera's sign, or beside the goal when that reaches down here
            int x = 4, y = P.JustRiding ? Tall - h - 6 : Tall - ChatH - 23 - h - 6; if (!P.JustRiding && (seen || _boxedAt == _clock && _boxes.Exists(b => b.X < 172 && b.Y + b.H > y && b.Y < y + h))) { x = seen ? 186 : 180; y -= 34; }
            Box(x, y, wide, h); if (lit) { C.Fill(x + 2, y + 2, wide - 4, h - 4, 0x8A6A10, 90); C.Edge(x, y, wide, h, Tint.Yellow); } Dot(x + 16, y + 8 + step / 2);
            int ly = y + 8; foreach (string l in words) { D.Text(D.Bold, l, x + 30, large ? ly - 1 : ly, ink, true, large ? 2 : 1); ly += step; }
            for (int i = 0; i < hints; i++) { D.Text(D.Bold, $"\"{v.Hints[i]}\"", x + 30, ly + 2, Tint.White); ly += 16; } if (hints > 0) ly += 4;
            if (next != "") { D.Text(D.Plain, next, x + 30, ly, 0xE0D4B4); ly += 16; } Loud(x + 30, ly + 2, wide - 42);
        }
    }

    /// <summary>What is about to happen, with the time that is left to say no, or how to go on after a stop.</summary>
    void Waits(Spoken v, bool pane)
    {
        string text = v.Coming, more = ""; if (text != "") more = v.Chooses ? "Say a number, or no" : v.Asks ? "Say yes or no" : ChessUp ? "Yes makes it now, no stops it" : "Say no to stay"; else if (P.Paused) (text, more) = ("Everything waits", v.Ears.Listening ? "Say \"go on\", press Enter, or pedal" : "Press Enter, or pedal"); else return;
        // beside the chessboard, never over it
        string[] lines = text.Split('\n'); int mid = ChessUp ? ChessMid : pane ? W / 2 : Mid, size = lines.Append(more).Max(l => D.Bold.Wide(l)) * 2 + 36 > (ChessUp ? ChessFree : W) ? 1 : 2, down = (lines.Length - 1) * 14 * size, w = Math.Max(lines.Max(l => D.Bold.Wide(l)), D.Plain.Wide(more)) * size + 36, h = (v.Coming != "" ? 78 : 66) + down, x = mid - w / 2, y = pane ? Math.Max(24, Tall / 4) : Below(Mid, Math.Max(_low + 40, Tall / 4), h);
        Box(x, y, w, h); if (pane) C.Fill(x + 2, y + 2, w - 4, h - 4, 0x2A231B, 200); C.Edge(x, y, w, h, Tint.Orange); for (int i = 0; i < lines.Length; i++) D.Middle(D.Bold, lines[i], x, y + 6 + i * 14 * size, w, Tint.Yellow, true, size); D.Middle(D.Plain, more, x, y + 34 + down, w, Tint.White, true, size); if (v.Coming != "") D.Bar(x + 12, y + 64 + down, w - 24, 8, v.Left, 0xE0A020, 0x23201B);
    }
}
