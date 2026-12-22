namespace Sapien.Interface;

/// <summary>
/// What the world tells you: quests at the right, the use prompt, where you are, news, talking to people, falling and
/// travelling. Knows nothing of the game: <c>ZoneHud</c> feeds it.
/// </summary>
public sealed class ZoneScreen
{
    public readonly WorldSigns Signs;
    readonly Element _root, _tracker, _trackerList, _prompt, _banner, _newsBox, _veil, _death, _talk, _talkList;
    readonly Label _promptWords, _bannerSmall, _bannerWords, _veilWords, _deathSub, _talkName;
    readonly Bar _hold;
    readonly Element _holdWord;
    readonly Element[] _news = new Element[4];
    readonly Label[] _newsWords = new Label[4];
    readonly float[] _newsUntil = new float[4];
    float _bannerUntil, _veilShown = -1f;
    readonly Touch _touch = new();
    Action _first;

    public ZoneScreen(Element root)
    {
        _root = root;
        Signs = new WorldSigns(root);

        _tracker = Ui.Box(root, "tracker");
        Element head = Ui.Box(_tracker, "tracker-head");
        Ui.Text(head, "tracker-title", "Quests");
        _trackerList = Ui.Box(_tracker, "tracker-list");

        _banner = Ui.Box(root, "banner");
        _bannerSmall = Ui.Text(_banner, "banner-small");
        _bannerWords = Ui.Text(_banner, "banner-words");
        Ui.Box(_banner, "banner-rule");

        _newsBox = Ui.Box(root, "events");
        for (int i = 0; i < _news.Length; i++)
        {
            _news[i] = Ui.Box(_newsBox, "event");
            _newsWords[i] = Ui.Text(_news[i], "event-words");
        }

        _prompt = Ui.Box(root, "use");
        Element line = Ui.Box(_prompt, "use-line");
        _holdWord = Ui.Text(line, "use-hold", "Hold");
        Ui.Key(line, "E", true);
        _promptWords = Ui.Text(line, "use-words");
        _prompt.Add(_hold = new Bar("bar-hold"));

        Element talk = _talk = Ui.Box(root, "talk");
        Element panel = Ui.Window(talk, "talk-panel", "", out _talkName);
        _talkList = Ui.Box(panel, "talk-list");

        _veil = Ui.Box(root, "veil gone");
        _veilWords = Ui.Text(_veil, "veil-words");
        _death = Ui.Box(root, "death");
        Ui.Text(_death, "death-words", "You have fallen");
        Ui.Box(_death, "banner-rule");
        _deathSub = Ui.Text(_death, "death-sub");
    }

    // ------------------------------------------------------------------ quests

    public void ClearQuests()
    {
        _trackerList.Clear();
        Ui.On(_tracker, "shown", false);
    }

    public Element AddQuest(string title, bool ready)
    {
        Ui.On(_tracker, "shown", true);
        Element q = Ui.Box(_trackerList, ready ? "quest ready" : "quest");
        Element line = Ui.Box(q, "quest-line");
        if (ready) Ui.Text(line, "quest-sign", "?");
        Ui.Text(line, "quest-title", title);
        return q;
    }

    public static void AddGoal(Element quest, string what, int have, int need)
    {
        bool done = have >= need;
        Element line = Ui.Box(quest, done ? "goal done" : "goal");
        Ui.Box(line, "goal-dot");
        Ui.Text(line, "goal-words", what);
        if (need > 1) Ui.Text(line, "goal-count", have + " / " + need);
    }

    // ------------------------------------------------------------------ prompt

    /// <param name="held">0 to 1 while a hold runs, below 0 when a press is enough.</param>
    public void SetPrompt(string words, float held)
    {
        Ui.On(_prompt, "shown", words != null);
        if (words == null) return;
        Ui.Say(_promptWords, words);
        Ui.On(_hold, "gone", held <= 0f);
        Ui.On(_holdWord, "gone", held < 0f);
        if (held > 0f) _hold.Set(held);
    }

    // ------------------------------------------------------------------ news

    public void ShowPlace(string small, string name, float until)
    {
        Ui.Say(_bannerSmall, small ?? "");
        Ui.On(_bannerSmall, "gone", string.IsNullOrEmpty(small));
        Ui.Say(_bannerWords, name);
        _bannerUntil = until;
    }

    public void Tell(string words, bool great, float until)
    {
        for (int i = _news.Length - 1; i > 0; i--)
        {
            Ui.Say(_newsWords[i], _newsWords[i - 1].Text);
            Ui.On(_news[i], "great", _news[i - 1].Has("great"));
            _newsUntil[i] = _newsUntil[i - 1];
        }
        Ui.Say(_newsWords[0], words);
        Ui.On(_news[0], "great", great);
        _newsUntil[0] = until;
    }

    /// <summary>Steps back while a full screen window is open over it; news still shows.</summary>
    public void SetQuiet(bool quiet, bool noQuests)
    {
        Ui.On(_tracker, "zone-quiet", noQuests);
        Ui.On(Signs.Root, "zone-quiet", quiet);
    }

    /// <summary>Once a frame.</summary>
    public void Tick(float now)
    {
        Ui.On(_banner, "shown", now < _bannerUntil);
        for (int i = 0; i < _news.Length; i++) Ui.On(_news[i], "shown", now < _newsUntil[i]);
    }

    // ------------------------------------------------------------------ talking

    public void OpenTalk(string name)
    {
        Ui.Say(_talkName, name);
        Ui.On(_talk, "shown", true);
        ClearTalk();
    }

    public void ClearTalk()
    {
        _talkList.Clear();
        _touch.Clear();
        _first = null;
    }

    public void CloseTalk()
    {
        Ui.On(_talk, "shown", false);
        _touch.Clear();
        _first = null;
    }

    public void Say(string words, bool soft = false) => Ui.Text(_talkList, soft ? "talk-words soft" : "talk-words", words);

    /// <summary>A quest's name; the sign tells what it is: "!" on offer, "?" done, null under way.</summary>
    public void TalkQuest(string sign, string title, string note)
    {
        Element line = Ui.Box(_talkList, _talkList.Count > 0 ? "talk-quest next" : "talk-quest");
        if (sign != null) Ui.Text(line, "quest-sign", sign);
        Ui.Text(line, "talk-title", title);
        if (note != null) Ui.Text(line, "talk-note", note);
    }

    public void Reward(string what)
    {
        Element line = Ui.Box(_talkList, "reward");
        Ui.Text(line, "eyebrow", "REWARD");
        Ui.Text(line, "reward-words", what);
    }

    /// <summary>The first choice also answers to E, the last one to Esc.</summary>
    public void Choice(string words, Action press, bool enabled, bool leave = false)
    {
        string key = leave ? "Esc" : _first == null && enabled ? "E" : null;
        Element b = Ui.Button(_talkList, leave ? "talk-choice" : "talk-choice button-main", words, key);
        if (!enabled) { Ui.On(b, "off", true); return; }
        if (!leave) _first ??= press;
        _touch.Add(b, press);
    }

    public void TickTalk(bool useKey, in Hands hands)
    {
        if (useKey && _first != null) { _first(); return; }
        _touch.Update(in hands);
    }

    // ------------------------------------------------------------------ falling, travelling

    public void SetVeil(float dark, string words)
    {
        Ui.On(_veil, "gone", dark <= 0f);
        if (dark <= 0f || MathF.Abs(dark - _veilShown) < 0.002f) return;
        _veilShown = dark;
        _veil.Fade = dark;
        Ui.Say(_veilWords, words);
    }

    public void SetDead(bool dead, string sub)
    {
        Ui.On(_death, "shown", dead);
        if (dead) Ui.Say(_deathSub, sub);
    }
}
