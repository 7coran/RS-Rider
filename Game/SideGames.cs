using Rider.Bike;
using Rider.Rules;

namespace Rider.Game;

/// <summary>The short games beside a ride: which is worth more, stop the wheel, true or false, and sorting left and right.</summary>
public enum Pastime : byte { Worth, Wheel, Truth, Sort }
/// <summary>Nothing, "a quick game?", how it goes, the game itself, and what it came to.</summary>
public enum PastimeStage : byte { Quiet, Offer, Ready, Playing, Result }

/// <summary>One side of a question: a picture's name in the sheets or nothing, what stands there, and what is told once somebody has answered.</summary>
public readonly record struct SideCard(string Icon, string Name, string After = "");
/// <summary>A question with two answers.</summary>
/// <param name="Middle">A picture that belongs to neither side: what is to be sorted.</param><param name="After">What is told once it is answered.</param>
public sealed record SideAsk(string Text, SideCard A, SideCard B, Press Right, string Middle = "", string After = "");

/// <summary>A game that somebody else keeps, a window of its own: here it is only offered.</summary>
/// <param name="Icon">Its picture in the sheets.</param><param name="Open">Begins it.</param><param name="Going">It is open: until it is shut nothing else is offered, and no button is taken from it.</param>
public sealed record SideGuest(string Name, string How, string Icon, Action Open, Func<bool> Going);

/// <summary>
/// Short games for somebody who only pedals, played with two buttons and joined with one. Legs and leaning never count, nothing here touches the ride, and whoever does nothing is left alone:
/// an offer goes by itself after twelve seconds, a game after fifteen without a press. No drawing and no window; real seconds; the same seed and the same presses give the same games.
/// </summary>
public sealed class SideGames
{
    /// <summary>Seconds without an offer at the start of a ride, between two offers, and between them for somebody who let three go by.</summary>
    public const float First = 180, Between = 360, Seldom = 720;
    public const float OfferFor = 12, ReadyFor = 3, ResultFor = 8, IdleFor = 15; const int Hot = 5;
    public static readonly (string Name, string How, string Icon, float Seconds)[] About =
    [
        ("Worth more", "Two things. Press the side of the better one. A wrong one costs a point.", "coins_1000", 70), ("Stop the wheel", "Press when the valve is on the green. Any button.", "gear_wheels_5", 60),
        ("True or false", "Do you believe it? A wrong answer costs a point.", "scroll2", 70), ("Left or right", "Send it to its side. Quickly. A wrong one costs a point.", "hat_cone", 64),
    ];

    readonly Func<string, int> _best; readonly Action<string, int> _keep; ulong _dice; double _clock, _next = First; float _calm, _idle, _since, _waited; int _passed; bool _pressed; readonly List<Pastime> _had = [];

    /// <param name="best">The best score so far of the game with this name.</param><param name="keep">Told a new one.</param>
    public SideGames(ulong seed, Func<string, int>? best = null, Action<string, int>? keep = null) { Dictionary<string, int> own = []; _dice = seed * 2 + 1; (_best, _keep) = (best ?? (n => own.GetValueOrDefault(n)), keep ?? ((n, s) => own[n] = s)); }

    /// <summary>Off: nothing is offered.</summary>
    public bool Offers = true;
    /// <summary>The gear buttons play as well. For whoever has nothing else in their hands; they still change gear.</summary>
    public bool Levers;

    public PastimeStage Stage { get; private set; } public Pastime Game { get; private set; }
    /// <summary>Seconds left of the offer, the game or what is shown.</summary>
    public float Left { get; private set; }
    /// <summary>All of them, for a bar.</summary>
    public float Whole { get; private set; }
    /// <summary>Something of the ride wants an answer: the game stands still, and buttons go to the ride.</summary>
    public bool Waits { get; private set; }
    /// <summary>On the screen just now.</summary>
    public bool Shown => Stage != PastimeStage.Quiet;
    /// <summary>It takes left and right.</summary>
    public bool Listens => Shown && !Waits;
    public int Score { get; private set; } /// <summary>Right answers in a row; from the fifth on each counts double.</summary>
    public int Row { get; private set; } public bool Doubles => Row >= Hot;
    public int Best => _best(Name); public bool NewBest { get; private set; } /// <summary>A line about how it went.</summary>
    public string Verdict { get; private set; } = "";
    /// <summary>Games of others that are offered as well, and the one that is offered just now.</summary>
    public readonly List<SideGuest> Guests = []; public SideGuest? Guest { get; private set; } SideGuest? _guest;
    public string Name => Guest?.Name ?? About[(int)Game].Name; public string Icon => Guest?.Icon ?? About[(int)Game].Icon;
    /// <summary>How many were offered, and how many joined.</summary>
    public int Offered { get; private set; } public int Joined { get; private set; }

    /// <summary>The question, or null in the game with the wheel.</summary>
    public SideAsk? Ask { get; private set; }
    /// <summary>What was answered to it, None before that, and whether that was right.</summary>
    public Press Answer { get; private set; } public bool Right { get; private set; } /// <summary>The points it brought or cost.</summary>
    public int Gain { get; private set; }
    /// <summary>Said over everything between two parts of a game.</summary>
    public string Notice { get; private set; } = "";
    float _hold;
    /// <summary>The wheel, all in turns: where the valve is, the middle of the green, how wide the green is, turns a second.</summary>
    public float Valve { get; private set; } public float Green { get; private set; } public float Wide { get; private set; } public float Turns { get; private set; }

    /// <summary>A new ride: three quiet minutes again.</summary>
    public void Anew() { Stage = PastimeStage.Quiet; _next = Math.Max(_next, _clock + First); }

    /// <param name="may">Nothing else asks. Offers come only then, and a game stands still without it.</param>
    public void Step(float dt, bool may)
    {
        if (!(dt > 0)) return; _clock += dt; _since += dt; _calm = may ? _calm + dt : 0; Waits = false;
        if (_guest is { } open) { if (open.Going()) { _next = _clock + Between; return; } _guest = null; }
        if (Guests.Exists(g => g.Going())) may = false;
        switch (Stage)
        {
            case PastimeStage.Quiet:
                if (!Offers || _clock < _next || _calm < 4) return;
                var from = Enum.GetValues<Pastime>().Where(g => !_had.TakeLast(2).Contains(g)).ToArray(); Offered++; int which = Roll(from.Length + Guests.Count(g => g != _last)); Go(from[Math.Min(which, from.Length - 1)], PastimeStage.Offer, OfferFor); _last = Guest = which < from.Length ? null : Guests.Where(g => g != _last).ElementAt(which - from.Length); break;
            case PastimeStage.Offer: if (!may || !Offers) Rest(); else if ((Left -= dt) <= 0) { _passed++; Rest(); } break;
            case PastimeStage.Result: if (!may || (Left -= dt) <= 0) Rest(); break;
            default:
                // whoever is asked something by the ride answers that first; a game that waits for a minute isn't missed any more
                if (Waits = !may) { if ((_waited += dt) > 60) Rest(); return; }
                _waited = 0;
                if (Stage == PastimeStage.Ready) { if ((Left -= dt) <= 0) Play(); return; }
                Left -= dt;
                if (_hold > 0) { if ((_hold -= dt) > 0) return; if (Left > 0) Fresh(); }
                if (Left <= 0) { End(); return; }
                if (Game == Pastime.Wheel) Valve = Part(Valve + Turns * dt);
                if ((_idle += dt) > IdleFor) End(); break;
        }
    }

    /// <summary>A button. True when the game took it, false when it belongs to the ride.</summary>
    public bool Press(Press press)
    {
        if (!Listens) return false;
        if (Levers && press is (Bike.Press.ShiftDown or Bike.Press.ShiftUp)) press = press == Bike.Press.ShiftUp ? Bike.Press.Right : Bike.Press.Left;
        if (press == Bike.Press.Back) { Leave(); return true; }
        // the wheel can be stopped with the big button as well; everywhere else that one is the ride's
        if (press == Bike.Press.Ok && Game == Pastime.Wheel && Stage == PastimeStage.Playing) press = Bike.Press.Right;
        if (press is not (Bike.Press.Left or Bike.Press.Right)) return false;
        switch (Stage)
        {
            // a press that was on its way to something else doesn't join, and the last one of a game doesn't shut what it came to
            case PastimeStage.Offer: if (_since < 0.7f) break; if (press == Bike.Press.Right) { _passed = 0; if (Guest is { } other) { Joined++; Rest(); (_guest = other).Open(); } else Begin(Game); } else { _passed++; Rest(); } break;
            case PastimeStage.Result: if (_since > 1.2f) Rest(); break;
            case PastimeStage.Playing: _idle = 0; _pressed = true; if (_hold <= 0) Answers(press); break;
        }
        return true;
    }
    /// <summary>Out of it at once. What was reached still counts.</summary>
    public void Leave() { if (Stage == PastimeStage.Offer) _passed++; if (Stage == PastimeStage.Playing) Keep(); Rest(); }
    /// <summary>This game now, without being asked.</summary>
    public void Begin(Pastime game) { Joined++; Go(game, PastimeStage.Ready, ReadyFor); }

    void Go(Pastime game, PastimeStage stage, float seconds) { Guest = null; (Game, Stage, Left, Whole, _since, _waited, Waits) = (game, stage, seconds, seconds, 0, 0, false); if (stage != PastimeStage.Result) (Score, Row, NewBest, Ask, Answer, Notice) = (0, 0, false, null, Bike.Press.None, ""); }
    void Rest() { Guest = null; if (_had.Count == 0 || _had[^1] != Game || Stage == PastimeStage.Offer) _had.Add(Game); if (_had.Count > 8) _had.RemoveAt(0); Stage = PastimeStage.Quiet; Waits = false; _next = _clock + (_passed >= 3 ? Seldom : Between) + Roll(60); }
    void Play()
    {
        Go(Game, PastimeStage.Playing, About[(int)Game].Seconds); (_idle, _hold, _pressed, _asked, _part) = (0, 0, false, 0, 0);
        if (Game == Pastime.Sort) { _sorts = [.. Mixed(s_sorts.Length).Take(3)]; } (Valve, Turns, Wide) = (Unit(), 0.34f, 0.2f); Fresh();
    }
    bool Keep() { if (Score <= 0 || Score <= Best) return false; _keep(Name, Score); return true; }
    void End()
    {
        bool idle = _idle > IdleFor, best = Keep(); if (!_pressed) { Rest(); return; }
        int good = Game == Pastime.Sort ? 60 : 25; string[] lines = best ? s_top : Score >= good ? s_good : s_low;
        Go(Game, PastimeStage.Result, ResultFor); (NewBest, Verdict) = (best, idle ? "Your thumb has left the game. Your legs stayed." : lines[Roll(lines.Length)]);
    }
    static readonly string[] s_top = ["Nobody saw it. It still counts.", "Tell everybody. They'll love that.", "A thumb like that should have a cape."], s_good = ["Not bad for a tired head.", "The guards nod. Slightly.", "Your thumb is warm now."],
        s_low = ["Your legs did better.", "Blame the oxygen.", "The chicken had more. The chicken cheats."];

    void Answers(Press press)
    {
        Answer = press;
        if (Game == Pastime.Wheel)
        {
            // a button takes a moment to be heard, so the valve may have been on the green just before
            float off = MathF.Min(Off(Valve), Off(Part(Valve - Turns * 0.07f))); Right = off <= Wide / 2; _hold = Right ? 0.8f : 1.2f;
            if (Right) { Turns = MathF.CopySign(MathF.Min(MathF.Abs(Turns) + 0.05f, 1), Turns); Wide = MathF.Max(0.11f, Wide - 0.007f); } else { Turns *= 0.75f; if (MathF.Abs(Turns) < 0.3f) Turns = MathF.CopySign(0.3f, Turns); Wide = MathF.Min(0.2f, Wide + 0.02f); }
        }
        else { Right = press == Ask!.Right; _hold = Game switch { Pastime.Sort => Right ? 0.22f : 0.9f, Pastime.Truth => Right ? 1.9f : 2.6f, _ => Right ? 1.3f : 2 }; }
        // guessing blindly must not pay: a wrong answer takes a point away again, a missed wheel only slows down
        if (Right) Row++; else Row = 0; Gain = Right ? Doubles ? 2 : 1 : Game == Pastime.Wheel ? 0 : -Math.Min(Score, 1); Score += Gain;
    }
    float Off(float at) { float d = MathF.Abs(at - Green); return MathF.Min(d, 1 - d); }
    static float Part(float v) => v - MathF.Floor(v);

    // ---- the next question

    int _asked, _part; int[] _sorts = []; Press _side; int _same;
    void Fresh()
    {
        Answer = Bike.Press.None; Notice = ""; _asked++;
        switch (Game)
        {
            // the green is never where the valve just was, and every third time the wheel turns the other way
            case Pastime.Wheel: Green = Part(Valve + 0.35f + Unit() * 0.4f); if (_asked % 3 == 0) Turns = -Turns; break;
            case Pastime.Worth: Ask = Worth(); break;
            case Pastime.Truth: Ask = Truth(); break;
            case Pastime.Sort:
                // four parts of a quarter each: three kinds of things, and the last one again with its sides changed
                int part = Math.Min(3, (int)((1 - Left / Whole) * 4)); if (part != _part) { _part = part; Notice = part == 3 ? "Now the other way round!" : "Something else!"; _hold = 1.6f; _asked--; }
                Ask = Sort(s_sorts[_sorts[Math.Min(part, 2)]], part == 3); break;
        }
    }
    /// <summary>The side of the right answer, never the same more than three times.</summary>
    Press Side() { var s = Roll(2) == 0 ? Bike.Press.Left : Bike.Press.Right; if (s == _side && ++_same >= 3) s = s == Bike.Press.Left ? Bike.Press.Right : Bike.Press.Left; if (s != _side) (_side, _same) = (s, 0); return s; }

    static readonly Item[] s_worth = [.. Items.All.Values.Where(i => Coins(i) >= 3 && i.Kind is (Kind.Raw or Kind.Made or Kind.Food or Kind.Potion or Kind.Loot or Kind.Load or Kind.Rune))], s_food = [.. Items.All.Values.Where(i => i.Kind == Kind.Food && i.Heals > 0)];
    /// <summary>What the window of prices says about it.</summary>
    static int Coins(Item i) => Exchange.Bid(i.Id) is > 0 and var bid ? bid : i.Value;
    SideAsk Worth()
    {
        bool heals = Roll(3) == 0; var pool = heals ? s_food : s_worth; int Of(Item i) => heals ? i.Heals : Coins(i);
        // far apart at first, closer with every one that was right, never so close that only a bank clerk knows
        double least = heals ? 1.25 : Math.Max(1.7, 5 - 0.35 * _asked), most = heals ? 9 : Math.Max(6, 60 - 4 * _asked); Item a, b; int tries = 0;
        do { a = pool[Roll(pool.Length)]; b = pool[Roll(pool.Length)]; } while ((Of(a) < Of(b) * least || Of(a) > Of(b) * most) && tries++ < 400 || Of(a) == Of(b)); if (Of(a) < Of(b)) (a, b) = (b, a);
        SideCard Card(Item i) => new(i.Id, i.Name, heals ? $"heals {i.Heals}" : $"{Coins(i):N0} coins"); var side = Side();
        return side == Bike.Press.Left ? new(heals ? "Which fills you up more?" : "Which is worth more?", Card(a), Card(b), side) : new(heals ? "Which fills you up more?" : "Which is worth more?", Card(b), Card(a), side);
    }

    /// <summary>What goes left, what goes right, and the pictures of both.</summary>
    static readonly (string Left, string Right, string[] A, string[] B)[] s_sorts =
    [
        ("Mine", "Fish", [.. Ids("ore", 8), "essence"], Ids("fish", 8)), ("Eat", "Wear", [.. Ids("food", 8), .. Ids("pie", 8)], [.. Ids("gear_helm_melee_", 8), .. Ids("gear_body_ranged_", 8), "hat_crown", "hat_fez", "hat_cone"]),
        ("Chop", "Grow", Ids("log", 8), Ids("crop", 8)), ("Drink", "Bury", Ids("potion", 8), ["bones", "big_bones", "dragon_bones"]), ("Shoot", "Cast", Ids("arrow", 8), Ids("rune", 8)),
        ("Knight", "Bicycle", [.. Ids("gear_weapon_melee_", 8), .. Ids("gear_body_melee_", 8)], [.. Ids("gear_frame_", 8), .. Ids("gear_wheels_", 8), .. Ids("gear_drivetrain_", 8)]),
    ];
    static string[] Ids(string id, int many) => [.. Enumerable.Range(0, many).Select(i => id + i)];
    string _shown = "";
    SideAsk Sort((string Left, string Right, string[] A, string[] B) s, bool turned)
    {
        var side = Side(); var pool = side == Bike.Press.Left ^ turned ? s.A : s.B; string icon; do icon = pool[Roll(pool.Length)]; while (icon == _shown); _shown = icon;
        return new("", new("", turned ? s.Right : s.Left), new("", turned ? s.Left : s.Right), side, icon);
    }
    /// <summary>Every picture a game may show, for a trial that they are all there.</summary>
    public static IEnumerable<string> Pictures => s_worth.Concat(s_food).Select(i => i.Id).Concat(s_sorts.SelectMany(s => s.A.Concat(s.B))).Concat(About.Select(a => a.Icon)).Distinct();

    // ---- true or false. What is said of this world is worked out from its own numbers; the rest is only what surely holds
    static readonly (string Says, bool True, string After)[] s_truths =
    [
        ("Level 92 is half of the way to level 99.", true, "In points it is. Sorry."), ("Level 50 is half of the way to level 99.", false, "Level 92 is. Really."), ("The highest level of a skill is 99.", true, "And then you get a cape."),
        ("There is a skill called Napping.", false, "You'd be level 99."), ("Hunter is a skill.", true, "So is falling over boxes."), ("Hitpoints is a skill.", true, "Being hit teaches a lot."), ("Cycling is one of the skills of RuneScape.", false, "They call it Agility here."),
        ("The knights of Falador wear white.", true, "Imagine their laundry."), ("Varrock lies south of Lumbridge.", false, "North. Follow the noise."), ("Al Kharid lies in the desert.", true, "Bring water. And coins."),
        ("The Wilderness begins north of Varrock.", true, "So does running."), ("Lumbridge has a castle.", true, "With a kitchen that has no eggs."), ("The Grand Exchange is in Falador.", false, "In Varrock. Mind the crowd."),
        ("Bronze is made of copper and tin.", true, "One of each."), ("Free armour trimming is a real service.", false, "Nobody ever got it back."), ("Lumbridge's cook needs an egg, milk and flour.", true, "He has asked for years."), ("Lumbridge's cook needs an egg, milk and a bicycle.", false, "Flour. He'd fall off."),
        ("A spell turns bones into bananas.", true, "Nobody asks how."), ("A spell turns bananas into coins at a bank.", false, "That's called a shop."), ("Party hats came out of crackers.", true, "Now they cost a castle."), ("You bury bones for Prayer.", true, "The bones don't mind."), ("You bury coins for Prayer.", false, "That's just losing money."),
        ("RuneScape opened in 2001.", true, "Some are still at it."), ("Cabbages grow on trees.", false, "In a field. In rows."), ("Runes are made of essence.", true, "And of a long walk."), ("Yew trees give magic logs.", false, "Yew logs. Honest trees."),
        ("Riding close behind somebody is easier.", true, "They do the work. Say thanks."), ("The Tour de France began in 1903.", true, "They're nearly done."), ("The yellow jersey is for the last rider.", false, "For the first. Nice try."), ("The Tour's best climber wears dots.", true, "Red ones. On purpose."),
        ("On a steep climb wind matters more than weight.", false, "Weight. Leave the anvil."), ("On the flat the wind is your biggest enemy.", true, "And it has no health bar."), ("A bicycle's chain sits on the right.", true, "Your trousers know."), ("Penny-farthings had two equal wheels.", false, "One huge, one tiny."),
        ("A marathon is longer than 50 km.", false, "42.2. It feels like 50."), ("An hour on a trainer has 90 minutes.", false, "It only feels like it."), ("A bicycle was once called a velocipede.", true, "Say it out loud. Lovely."), ("Brakes make you faster.", false, "Ask any wall."),
    ];
    readonly HashSet<string> _told = [];
    SideAsk Truth()
    {
        string says = "", after = ""; bool holds = false;
        for (int tries = 0; tries < 200; tries++)
        {
            int kind = Roll(4); if (kind > 1) (says, holds, after) = s_truths[Roll(s_truths.Length)];
            else if (kind == 1)
            {
                var all = Foes.List.Where(f => !f.Boss).ToArray(); var (a, b) = (all[Roll(all.Length)], all[Roll(all.Length)]); if (Math.Abs(a.Combat - b.Combat) < 12) continue; holds = a.Combat > b.Combat; says = $"{A(a.Name, true)} has a higher level than {A(b.Name, false)}."; after = $"{a.Combat} against {b.Combat}.";
            }
            else { var (a, b) = (s_food[Roll(s_food.Length)], s_food[Roll(s_food.Length)]); if (Math.Abs(a.Heals - b.Heals) < 6) continue; holds = a.Heals > b.Heals; says = $"{a.Name} {(a.Name.EndsWith('s') ? "heal" : "heals")} more than {b.Name.ToLowerInvariant()}."; after = $"{a.Heals} against {b.Heals}."; }
            if (_told.Add(says)) break; if (_told.Count > 400) _told.Clear();
        }
        return new(says, new("", "True"), new("", "False"), holds ? Bike.Press.Left : Bike.Press.Right, "", after);
    }
    static string A(string name, bool first) { string n = name.ToLowerInvariant(); return (first ? "A" : "a") + ("aeio".Contains(n[0]) ? "n " : " ") + n; }

    // ---- dice of its own, so that nothing else's change it
    ulong Next() { ulong z = _dice += 0x9E3779B97F4A7C15; z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9; z = (z ^ z >> 27) * 0x94D049BB133111EB; return z ^ z >> 31; }
    int Roll(int n) => (int)(Next() % (ulong)n); SideGuest? _last;
    float Unit() => (Next() >> 40) / (float)(1 << 24);
    int[] Mixed(int n) { int[] all = [.. Enumerable.Range(0, n)]; for (int i = n - 1; i > 0; i--) { int k = Roll(i + 1); (all[i], all[k]) = (all[k], all[i]); } return all; }
}
