using System.Numerics;

namespace Sapien.Interface;

/// <summary>
/// What a fight puts on the screen: crosshair and hit marker, Rhythm under it, the cast bar, the locked target with
/// its frame and brackets, wind-ups that can be broken, weak spots and the rounds in a gun. Knows nothing of the
/// game: <c>TargetHud</c> feeds it every frame, positions in panel units. Moving things only move pixels, never the layout.
/// </summary>
public sealed class FightScreen
{
    public enum Mark { Hit, Precise, Kill }

    /// <summary>Small diamonds that fill: Rhythm, and how much a wind-up still takes.</summary>
    sealed class Pips
    {
        public readonly Element Box;
        readonly List<Element> _all = new();
        int _have = -1, _need = -1;

        public Pips(Element parent, string classes) => Box = Ui.Box(parent, "pips " + classes);

        public void Set(int have, int need)
        {
            if (have == _have && need == _need) return;
            _have = have;
            _need = need;
            while (_all.Count < need)
            {
                Element pip = Ui.Box(Box, "pip");
                Ui.Box(pip, "pip-stone");
                _all.Add(pip);
            }
            for (int i = 0; i < _all.Count; i++)
            {
                Ui.On(_all[i], "gone", i >= need);
                Ui.On(_all[i], "full", i < have);
            }
        }
    }

    sealed class Windup
    {
        public Element Box;
        public Bar Bar;
        public Pips Pips;
        public Label Word;
        public bool Broken, Elite;
    }

    sealed class Lasting
    {
        public Element Box, Picture;
        public Bar Bar;
        public Label Time;
        public Picture Shown;
        public int Seconds = -1;
    }

    public readonly Element Root;

    readonly Element _cross, _marker, _say, _peril;
    readonly Element[] _blows = new Element[Blows];
    /// <summary>So many blows can be told apart at once.</summary>
    public const int Blows = 4;
    readonly Element[] _strokes = new Element[4];
    readonly Label _sayWords;

    readonly Element _rhythm;
    readonly Pips _beat;
    readonly Bar _beatLeft;

    readonly Element _cast, _castPicture;
    readonly Bar _castBar;
    readonly Label _castName, _castTime;
    Picture _castShown;
    int _castTenths = -1;

    readonly Element _target, _windupLine;
    readonly Label _name, _level, _healthText, _windupName;
    readonly Bar _health;
    readonly IFills _windup;
    readonly Pips _breaks;
    readonly Element _lastingRow;
    readonly List<Lasting> _lasting = new();
    int _healthNow = -1, _healthMost = -1;

    readonly Element _lock;
    readonly List<Windup> _windups = new();
    readonly List<Element> _spots = new();
    int _windupsUsed, _spotsUsed;

    readonly Element _ammo, _shells, _load, _sweet;
    readonly Label _rounds, _magazine, _reload;
    readonly Bar _reloadBar;
    readonly List<Element> _shell = new();
    int _roundsNow = -1, _roundsMost = -1;

    float _crossAlpha = -1f, _crossOpen = -1f, _markSize = -1f, _markAlpha = -1f, _ammoAlpha = -1f;

    public FightScreen(Element parent)
    {
        Root = Ui.Box(parent, "fight");

        _peril = Ui.Box(Root, "peril");
        _peril.Fade = 0f;
        Element world = Ui.Box(Root, "fight-world");
        _lock = Moving(world, "lock gone");
        for (int i = 0; i < 4; i++) Ui.Box(_lock, "lock-corner lock-corner-" + i);

        Element middle = Ui.Box(Root, "aim");
        for (int i = 0; i < _blows.Length; i++)
        {
            _blows[i] = Ui.Box(middle, "blow");
            _blows[i].Fade = 0f;
            _blows[i].Add(new Ring("blow-arc blow-dark", -0.058f, 0.058f, Art.Line ? 7f : 17f));
            _blows[i].Add(new Ring("blow-arc", -0.055f, 0.055f, Art.Line ? 4f : 11f));
        }
        _cross = Ui.Box(middle, "cross");
        for (int i = 0; i < 4; i++) _strokes[i] = Moving(_cross, i switch { 0 => "stroke stroke-up", 1 => "stroke stroke-up stroke-low", 2 => "stroke stroke-side", _ => "stroke stroke-side stroke-right" });
        Ui.Box(_cross, "cross-dot");
        _marker = Moving(middle, "marker");
        for (int i = 0; i < 4; i++) Ui.Box(Ui.Box(_marker, "marker-arm marker-arm-" + i), "marker-tick");

        _stuck = Ui.Text(middle, "stuck");
        _rhythm = Ui.Box(middle, "rhythm");
        _beat = new Pips(_rhythm, "pips-rhythm");
        _rhythm.Add(_beatLeft = new Bar("bar-rhythm"));

        _say = Ui.Box(Root, "fight-say");
        _sayWords = Ui.Text(_say, "fight-say-words");

        _cast = Ui.Box(Root, "cast");
        if (Art.Steel) Ui.Box(_cast, "sign-pane cast-pane").Image = Art.Pane(46, 4, 0); else Ui.Plate(_cast, "cast-plate");
        _castPicture = Ui.Box(_cast, "cast-picture");
        Element castBody = Ui.Box(_cast, "cast-body");
        Element castLine = Ui.Box(castBody, "cast-line");
        _castName = Ui.Text(castLine, "cast-name");
        _castTime = Ui.Text(castLine, "cast-time");
        castBody.Add(_castBar = new Bar("lean bar-cast"));

        _target = Ui.Box(Root, "foe");
        if (Art.Steel)
        {
            Ui.Box(_target, "foe-dusk");
            Element line = Ui.Box(_target, "foe-line");
            _name = Ui.Text(line, "foe-name");
            _level = Ui.Text(line, "foe-level");
            _healthText = Ui.Text(line, "foe-health");
            _target.Add(_health = new Bar("lean bar-foe"));
            // what is about to land is said where the eyes are: an arc that closes under the crosshair, and what to do about it
            _windupLine = Ui.Box(middle, "windup");
            _windupLine.Add(new Ring("windup-arc windup-dark", 0.365f, 0.635f, 13f));
            _windupLine.Add(new Ring("windup-arc windup-ground", 0.375f, 0.625f, 8f));
            var arc = new Ring("windup-arc windup-fill", 0.375f, 0.625f, 8f, back: true);
            _windupLine.Add(arc);
            _windup = arc;
            _windupName = Ui.Text(_windupLine, "windup-name");
        }
        else if (Art.Line)
        {
            _name = Ui.Text(_target, "foe-name");
            _level = Ui.Text(_target, "gone");
            _healthText = Ui.Text(_target, "gone");
            _target.Add(_health = new Bar("lean bar-foe"));
            // a blow that is coming stands under the crosshair, locked on or not: what to do, and a line that fills until it lands
            _windupLine = Ui.Box(middle, "foe-windup");
            _windupName = Ui.Text(_windupLine, "windup-name");
            var bar = new Bar("lean bar-windup");
            _windupLine.Add(bar);
            _windup = bar;
        }
        else
        {
            Element frame = Ui.Box(_target, "foe-frame");
            Ui.Plate(frame, "foe-plate");
            Element medal = Ui.Box(frame, "medal foe-medal");
            Ui.Box(medal, "medal-stone");
            _level = Ui.Text(medal, "medal-level");
            Element body = Ui.Box(frame, "foe-body");
            _name = Ui.Text(body, "foe-name");
            body.Add(_health = new Bar("bar-health bar-foe"));
            _healthText = Ui.Text(_health, "bar-text");
            _windupLine = Ui.Box(_target, "foe-windup");
            var bar = new Bar("bar-windup");
            _windupLine.Add(bar);
            _windup = bar;
            _windupName = Ui.Text(bar, "bar-text bar-text-small");
        }
        _breaks = new Pips(_windupLine, "pips-break");
        _lastingRow = Ui.Box(_target, "foe-lasting");

        _ammo = Ui.Box(Root, "ammo");
        Element count = Ui.Box(_ammo, "ammo-line");
        _rounds = Ui.Text(count, "ammo-rounds");
        _magazine = Ui.Text(count, "ammo-magazine");
        _shells = Ui.Box(_ammo, "ammo-shells");
        Element load = _load = Ui.Box(middle, "ammo-load"); // where the eyes are
        _reload = Ui.Text(load, "ammo-word", "Reloading");
        load.Add(_reloadBar = new Bar("lean bar-load"));
        _sweet = Ui.Box(_reloadBar, "load-sweet");
    }

    static Element Moving(Element parent, string classes)
    {
        Element e = Ui.Box(parent, classes);
        return e;
    }

    static void At(Element e, float x, float y) => e.Shift = new(x, y);

    /// <summary>Out of the way of a full screen window.</summary>
    public void SetAway(bool away) => Ui.On(Root, "away", away);

    /// <summary>Nothing has happened for a while: rounds and the like may go.</summary>
    public void SetCalm(bool calm) => Ui.On(Root, "calm", calm);

    // ------------------------------------------------------------------ the middle of the screen

    /// <param name="open">How far the strokes stand apart beyond their rest, for a gun's spread.</param>
    public void SetCross(float alpha, float open)
    {
        if (MathF.Abs(alpha - _crossAlpha) > 0.004f) _cross.Fade = _crossAlpha = alpha;
        if (MathF.Abs(open - _crossOpen) < 0.1f) return;
        _crossOpen = open;
        At(_strokes[0], 0f, -open);
        At(_strokes[1], 0f, open);
        At(_strokes[2], -open, 0f);
        At(_strokes[3], open, 0f);
    }

    /// <param name="alpha">0 when there is none.</param>
    /// <param name="wide">1 in its first instant, 0 once it has closed to its size.</param>
    public void SetMarker(Mark mark, float alpha, float wide)
    {
        if (MathF.Abs(alpha - _markAlpha) > 0.004f) _marker.Fade = _markAlpha = alpha;
        if (alpha <= 0f) return;
        Ui.On(_marker, "precise", mark == Mark.Precise);
        Ui.On(_marker, "kill", mark == Mark.Kill);
        float size = 1f + 0.55f * wide;
        if (MathF.Abs(size - _markSize) < 0.004f) return;
        _markSize = size;
        _marker.Scale = new(size, size);
    }

    /// <summary>Where a blow came from that hurt the player: a red arc round the crosshair.</summary>
    /// <param name="turn">Degrees clockwise from straight ahead.</param><param name="alpha">0 when there is none.</param>
    public void SetBlow(int i, float turn, float alpha)
    {
        _blows[i].Fade = alpha;
        if (alpha > 0f) _blows[i].Turn = turn;
    }

    /// <summary>The edges of the picture redden, 0 to 1: little health left, or a hard blow just now.</summary>
    public void SetPeril(float part) => _peril.Fade = part;

    /// <param name="left">Time until it falls, 1 to 0.</param>
    public void SetRhythm(int stacks, int most, float left)
    {
        Ui.On(_rhythm, "shown", stacks > 0);
        if (stacks <= 0) return;
        _beat.Set(stacks, most);
        Ui.On(_rhythm, "peak", stacks == most);
        _beatLeft.Set(left);
    }

    /// <summary>A short refusal under the crosshair ("No target"); null takes it away.</summary>
    public void SetSay(string words, bool good = false)
    {
        Ui.On(_say, "good", good);
        Ui.On(_say, "shown", words != null);
        if (words != null) Ui.Say(_sayWords, words);
    }

    /// <param name="part">How full the bar is: a cast fills, a beam runs out.</param>
    /// <param name="left">Seconds left.</param>
    public void SetCast(string name, Picture picture, float part, float left, bool beam)
    {
        Ui.On(_cast, "shown", true);
        Ui.On(_cast, "beam", beam);
        Ui.Say(_castName, name);
        if (_castShown != picture)
        {
            _castShown = picture;
            _castPicture.Image = picture;
            Ui.On(_castPicture, "gone", !picture);
        }
        _castBar.Set(part);
        int tenths = (int)MathF.Ceiling(left * 10f);
        if (tenths == _castTenths) return;
        _castTenths = tenths;
        Ui.Say(_castTime, Tenths(tenths));
    }

    public void ClearCast() => Ui.On(_cast, "shown", false);

    static readonly string[] TenthWords = new string[256];
    static string Tenths(int n) => (uint)n < 256u ? TenthWords[n] ??= n / 10 + "." + n % 10 : Ui.Number(n / 10);

    // ------------------------------------------------------------------ the locked target

    public void SetTarget(string name, int level, WorldSigns.Threat threat, bool elite)
    {
        Ui.On(_target, "shown", true);
        Ui.Say(_name, name);
        Ui.Say(_level, level > 0 ? Ui.Number(level) : "");
        Ui.On(_target, "elite", elite);
        Ui.On(_target, "easy", threat == WorldSigns.Threat.Easy);
        Ui.On(_target, "hard", threat == WorldSigns.Threat.Hard);
        Ui.On(_target, "deadly", threat == WorldSigns.Threat.Deadly);
    }

    public void ClearTarget()
    {
        Ui.On(_target, "shown", false);
        Ui.On(_lock, "gone", true);
    }

    public void SetTargetHealth(int now, int most)
    {
        if (now == _healthNow && most == _healthMost) return;
        _healthNow = now;
        _healthMost = most;
        _health.Set(most > 0 ? now / (float)most : 0f);
        Ui.Say(_healthText, Art.Steel ? Ui.Number(now) : now + " / " + most);
    }

    /// <summary>What is about to land, and what to do about it; null when nothing.</summary>
    /// <param name="have">So far towards breaking it, of <paramref name="need"/>.</param><param name="firm">It cannot be broken.</param>
    public void SetTargetWindup(string? name, float part, int have, int need, bool firm = false)
    {
        Ui.On(_windupLine, "shown", name != null);
        Ui.On(_windupLine, "broken", false);
        if (name == null) return;
        Ui.Say(_windupName, name);
        _windup.Set(part);
        Ui.On(_windupLine, "firm", firm);
        _breaks.Set(have, need);
    }

    public void SetTargetBroken()
    {
        Ui.On(_windupLine, "shown", true);
        Ui.On(_windupLine, "firm", false);
        Ui.On(_windupLine, "broken", true);
        Ui.Say(_windupName, "Broken");
        _windup.Set(1f);
        _breaks.Set(0, 0);
    }

    /// <summary>One of your effects on the target: its picture, the time left (1 to 0) and in seconds.</summary>
    public void SetLasting(int i, Picture picture, float part, float seconds)
    {
        while (_lasting.Count <= i)
        {
            var made = new Lasting { Box = Ui.Box(_lastingRow, "lasting") };
            made.Picture = Ui.Box(made.Box, "lasting-picture");
            made.Box.Add(made.Bar = new Bar("lean bar-lasting"));
            made.Time = Ui.Text(made.Box, "lasting-time");
            _lasting.Add(made);
        }
        Lasting l = _lasting[i];
        Ui.On(l.Box, "gone", false);
        if (l.Shown != picture) { l.Shown = picture; l.Picture.Image = picture; }
        l.Bar.Set(part);
        int whole = (int)MathF.Ceiling(seconds);
        if (whole != l.Seconds) { l.Seconds = whole; Ui.Say(l.Time, Ui.Number(whole)); Ui.On(l.Box, "ending", whole <= 3); }
    }

    /// <summary>Puts away the effects from this place on.</summary>
    public void EndLasting(int from)
    {
        for (int i = from; i < _lasting.Count; i++) Ui.On(_lasting[i].Box, "gone", true);
    }

    /// <param name="half">Half of its width and height.</param>
    /// <param name="live">Skills would go there now.</param>
    public void SetLock(Vector2 centre, Vector2 half, bool live)
    {
        Ui.On(_lock, "gone", false);
        Ui.On(_lock, "faint", !live);
        At(_lock, centre.X, centre.Y);
        for (int i = 0; i < 4; i++) At(_lock[i], (i & 1) == 0 ? -half.X : half.X, i < 2 ? -half.Y : half.Y);
    }

    public void ClearLock() => Ui.On(_lock, "gone", true);

    // ------------------------------------------------------------------ over the enemies

    public void Begin() => _windupsUsed = _spotsUsed = 0;

    /// <summary>A wind-up that can be broken, over whoever makes it.</summary>
    public void PutWindup(Vector2 at, float part, int have, int need, bool elite, bool broken)
    {
        if (_windupsUsed == _windups.Count)
        {
            var made = new Windup { Box = Moving(_lock.Parent!, "over") };
            Element body = Ui.Box(made.Box, "over-body");
            body.Add(made.Bar = new Bar("lean bar-over"));
            made.Pips = new Pips(body, "pips-over");
            made.Word = Ui.Text(body, "over-word", "Broken");
            _windups.Add(made);
        }
        Windup w = _windups[_windupsUsed++];
        Ui.On(w.Box, "gone", false);
        Ui.On(w.Box, "broken", broken);
        Ui.On(w.Box, "elite", elite);
        At(w.Box, at.X, at.Y);
        if (broken) return;
        w.Bar.Set(part);
        w.Pips.Set(have, need);
    }

    /// <summary>A weak spot a shot would count on. <paramref name="opened"/> while it is open for a moment only.</summary>
    public void PutSpot(Vector2 at, float radius, bool opened)
    {
        if (_spotsUsed == _spots.Count)
        {
            Element made = Moving(_lock.Parent!, "weak");
            for (int i = 0; i < 4; i++) Moving(made, "weak-arm weak-arm-" + i);
            _spots.Add(made);
        }
        Element s = _spots[_spotsUsed++];
        Ui.On(s, "gone", false);
        Ui.On(s, "opened", opened);
        At(s, at.X, at.Y);
        At(s[0], 0f, -radius);
        At(s[1], radius, 0f);
        At(s[2], 0f, radius);
        At(s[3], -radius, 0f);
    }

    /// <summary>Puts away what nobody asked for this frame.</summary>
    public void End()
    {
        for (int i = _windupsUsed; i < _windups.Count; i++) Ui.On(_windups[i].Box, "gone", true);
        for (int i = _spotsUsed; i < _spots.Count; i++) Ui.On(_spots[i], "gone", true);
    }

    // ------------------------------------------------------------------ the gun

    readonly Label _stuck;
    int _stuckNow;

    /// <summary>So many of one's own slugs sit in whoever is under the crosshair: they all go off when the bolt goes home. 0 says nothing.</summary>
    public void SetStuck(int slugs)
    {
        if (slugs == _stuckNow) return;
        _stuckNow = slugs;
        Ui.On(_stuck, "shown", slugs > 0);
        if (slugs > 0) Ui.Say(_stuck, Ui.Number(slugs));
    }

    /// <param name="alpha">0 without a gun in first person.</param>
    /// <param name="reload">How far a reload is, or below 0.</param>
    /// <param name="sweet">A second press in the marked stretch of the bar ends the reload.</param>
    public void SetAmmo(float alpha, int rounds, int magazine, float reload, bool sweet = false, bool missed = false)
    {
        Ui.Say(_reload, missed ? "Fumbled" : "Reloading");
        Ui.On(_sweet, "shown", sweet);
        if (MathF.Abs(alpha - _ammoAlpha) > 0.004f) { _ammo.Fade = _ammoAlpha = alpha; Ui.On(_ammo, "gone", alpha <= 0f); }
        Ui.On(_load, "shown", alpha > 0f && reload >= 0f);
        if (alpha <= 0f) return;
        if (reload >= 0f) _reloadBar.Set(reload);
        if (rounds == _roundsNow && magazine == _roundsMost) return;
        if (magazine != _roundsMost)
        {
            while (_shell.Count < magazine) _shell.Add(Ui.Box(_shells, "shell"));
            for (int i = 0; i < _shell.Count; i++) Ui.On(_shell[i], "gone", i >= magazine);
            Ui.On(_shells, "many", magazine > 12);
        }
        _roundsNow = rounds;
        _roundsMost = magazine;
        Ui.Say(_rounds, Ui.Number(rounds));
        Ui.Say(_magazine, Ui.Number(magazine));
        Ui.On(_ammo, "low", rounds * 4 <= magazine);
        for (int i = 0; i < magazine; i++) Ui.On(_shell[i], "spent", i < magazine - rounds);
    }
}
