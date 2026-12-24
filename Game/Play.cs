using System.Numerics;
using Rider.Bike;
using Rider.Body;
using Rider.Rules;

namespace Rider.Game;

/// <summary>Something for the corner of the eye: a level, a drop, a won fight.</summary>
public readonly record struct Note(string Text, byte Weight, double At);

/// <summary>
/// The whole game but for its picture: the bike's signals go in, the roads and the rules move on, and what is to be seen and said comes out. Runs as fast as
/// it is stepped, so a script can ride an evening in seconds.
/// </summary>
public sealed partial class Play
{
    /// <summary>Metres in this small world for one metre ridden. The distance told and kept is the one ridden.</summary>
    public const float Pace = 0.75f;

    public readonly Roads Roads; public readonly Riding Riding; public readonly Adventure Game; public readonly BikeLink Bike; public readonly string? SaveTo;
    /// <summary>The folder of the finished level, or null: then the world is of plain shapes. <see cref="Plain"/> leaves the finer light out.</summary>
    public string? Level { get; init; } public bool Plain { get; init; }
    /// <summary>Another file of light worked out ahead than the one beside the level (<see cref="Settle"/>).</summary>
    public string? Light { get; init; }
    /// <summary>Rays are sent though the light was worked out ahead: only to compare the two.</summary>
    public bool Rays { get; init; }
    public Hero Hero => Game.Hero;
    /// <summary>The weather and the season.</summary>
    public Sky Sky { get; } = new(); readonly double _played;
    public BikeNow Now; public float Speed, Turned, Wheel; public double Time;
    public readonly List<Note> Notes = [];
    public Line? Said { get; private set; }
    public Choice[] Choices { get; private set; } = [];
    readonly Queue<Line> _lines = []; Choice[] _after = []; readonly List<Line> _later = []; float _saidFor, _chooseFor; double _spokeAt = -10;
    /// <summary>What the OK button does now, or null.</summary>
    public string? Offer { get; private set; }
    public Spot? Here { get; private set; }
    /// <summary>Where the work that is going on was begun.</summary>
    public Spot? Bench { get; private set; }
    /// <summary>Where the short goal at the top sends the rider, or null.</summary>
    public Spot? Goal { get; private set; }
    public string GoalName = "", GoalText = "";
    /// <summary>Told large in the middle for a moment.</summary>
    public string Big = ""; public double BigUntil;
    /// <summary>The rider's pages are open, and who looks after what is pressed in them.</summary>
    public bool Sheet; public Func<Press, bool>? Page; float _leant; public Action<string>? Opens;
    /// <summary>A large window is open that has the bars and buttons whatever else is going on.</summary>
    public bool Reading;
    /// <summary>What the last one beaten left on the road, for the picture only: it is in the bag already.</summary>
    public readonly List<string> Fallen = [];
    /// <summary>The foe's stand on the road ahead of the rider, metres.</summary>
    public float FoeAt = 14; public double StruckAt = -10, HitAt = -10, FellAt = -10, TrippedAt = -10, ChestAt = -100;
    Foe? _again; double _againUntil; Spot? _left; string _aim = ""; double _saved, _goalAt = -10; float _tick; bool _ok, _eat, _special; string? _banked;

    public Play(Roads roads, Hero hero, IReadOnlyDictionary<string, Quest> quests, BikeLink bike, ulong seed, string? saveTo, Clues? clues = null, Diaries? diaries = null, string? rides = null)
    {
        (Roads, Bike, SaveTo) = (roads, bike, saveTo);
        Game = new(hero, quests, seed, clues, diaries);
        _voices = new(hero);
        int at = Array.IndexOf(roads.Nodes, hero.At);
        Riding = new(roads, at >= 0 ? at : roads.Start);
        Routes = new(this, roads, RouteText.For(roads, roads.RouteFile), saveTo == null ? null : saveTo + ".routes", (int)(DateTime.Today - new DateTime(2026, 1, 1)).TotalDays, seed);
        Menu = new(Routes, this); Training = new(this, rides); Tour = new(this, saveTo == null ? null : saveTo + ".trip"); _played = hero.Seconds; Sky.Step(0, _played, null);
    }
    public readonly Training Training;

    // ---- what routes need of the game
    public readonly RouteRide Routes; public readonly RouteMenu Menu;
    public void Note(string text, byte weight = 0) => Tell(text, weight);
    public void Loud(string text, float seconds) => Shout(text, seconds);
    /// <summary>Something small went well.</summary>
    public double CheeredAt = -10, Fireworks = -10; public void Cheer() => CheeredAt = Time;
    /// <summary>The goal is looked for again at once.</summary>
    public void Fresh() => _goalAt = -10;
    readonly Dictionary<int, float[]> _far = [];
    public float[] Far(int node) => _far.TryGetValue(node, out var f) ? f : _far[node] = Roads.Far(node);
    public float[] Far(Spot s) => Far(Roads.Nearest(s.At));
    /// <summary>The route finished last. A stop that was missed on it is ridden to straight away, not round the whole route again.</summary>
    string _routed = "";
    public void Rode(string route) { _routed = route; Game.News.Clear(); Game.Tell(Aim.Ride, route); foreach (var e in Game.News.ToArray()) Hear(e); Game.News.Clear(); Keep(); }

    void Tell(string text, byte weight = 0) { Put(text + (char.IsLetterOrDigit(text[^1]) ? "." : ""), Channel.Game, "", weight == 2 ? Good : -1); Notes.Add(new(text, weight, Time)); if (Notes.Count > 40) Notes.RemoveAt(0); }
    void Shout(string text, float seconds = 2.5f) => (Big, BigUntil) = (text, Time + seconds);
    void Say(IEnumerable<Line> lines, Choice[]? after = null) { foreach (var l in _voices.Say(lines)) _lines.Enqueue(l); if (after is { Length: > 0 }) _after = after; }

    /// <summary>The guided test of the trainer is open: time stands still here, and nothing is asked of the trainer but by the test.</summary>
    public bool Testing;
    public void Step(float dt)
    {
        if (Testing) { Now = Bike.Now; while (Bike.TryPress(out var press)) Page?.Invoke(press); return; }
        if (Paused && Stands1(dt)) return;
        Time += dt; Sky.Step(dt, _played + Time, Daytime.Rains(this));
        Now = Bike.Now; Leads1(); Game.Held = Bike.Settings.Holds && !ByKeys && !Now.OnFoot;
        Presses();
        AskKeys();
        if (!JustRiding || Goes || Said != null || Choices.Length > 0 || _lines.Count > 0 || _after.Length > 0) Talk(dt);
        if (!JustRiding) { if (_voices.Step(this, dt) is { } heard) Passing(heard); Reads(dt); }

        bool stands = Game.Doing == Doing.Working || Sheet && Game.Doing == Doing.Riding && !Now.Pedalling;
        Routes.Steer(); Routes.Feel(dt);
        var ask = Training.Ask(Ask());
        // the one-minute check has the trainer to itself, until something in the world wants the legs
        if (Check is { Done: false } check) { if (Game.Doing != Doing.Riding || ByKeys) Check = null; else { check.Step(dt, Now); if (!check.Done) ask = check.Ask; } }
        if (Bike.WantsCalibration && !_reminded) { _reminded = true; Put("Your trainer is warm and wasn't calibrated for a while. Rider tab, Devices, Calibrate: it takes a minute.", Channel.Game, "", 0x0000B0); }
        Bike.Ask(ask with { Speed = Speed });
        var from = Riding.At; float metres = Moves(dt, stands), y = from.Y;
        bool reads = Answers && !Letters; Riding.Seat = Company?.You.Across; if (!Riding.Stray) Riding.Move(metres * Pace, reads || Riding.Seat != null ? 0 : Now.Steer, dt, Riding.Seat != null ? 0 : reads || Game.Fight != null ? Now.Steer : null); Learns();
        Turns(dt, MathF.Min(Vector3.Distance(from, Riding.At), metres * Pace * 1.5f), stands);
        Menu.Lean(Leant);
        if ((Sheet || Reading) && MathF.Abs(Leant) > 0.6f) { if ((_leant -= dt) <= 0) { _leant = 0.28f; Page?.Invoke(Leant < 0 ? Press.Left : Press.Right); } } else _leant = 0;
        // metres up count wherever they come from: the legs lifted them
        float rise = metres == 0 ? 0 : Routes.Now == RouteRide.Stage.On || Loose ? Routes.Slope * metres : Math.Clamp(Riding.At.Y - y, -1, 1), up = MathF.Max(0, rise);
        Routes.Step(dt, metres); Training.Step(dt, metres / Swift);
        Rolls(dt, metres, rise);
        Game.Depth = Roads.Depth(Riding.At);
        _climbed += up; _rode += metres;
        for (_tick += dt; _tick >= Ride.Dt - 1e-5f; _tick -= Ride.Dt)
        {
            var pedal = new Pedal(Now.Effort, Now.Cadence, Now.Steer, _eat, _special, _ok, Now.OnFoot, Now.Knees, Now.Walks);
            Game.Step(pedal, _rode, MathF.Min(_climbed, 1));
            (_rode, _climbed, _eat, _special, _ok) = (0, 0, false, false, false);
            foreach (var e in Game.News.ToArray()) Hear(e);
        }
        Need = Asked();
        FoeAt += ((Game.Fight != null ? 5.5f : 16) - FoeAt) * (1 - MathF.Exp(-dt * 2));
        if (!JustRiding) { Around(); Tour.Step(dt); } Meanwhile.Step(dt); Led(dt);
        if (Time - _goalAt > 1) { _goalAt = Time; Aims(); }
        if (Time > _placeAt) { _placeAt = Time + 0.5; if (!JustRiding || Goes) Places(); }
        if (Time - _saved > 60) Keep();
    }
    /// <summary>Something stands on the screen that wants an answer.</summary>
    bool Answers => Choices.Length > 0 || Menu.Shown || Sheet || Reading;
    /// <summary>Nothing but the way ahead: no question, no fight, no work.</summary>
    public bool OpenRoad => !Answers && Game.Doing == Doing.Riding && Game.Fight == null;
    float _rode, _climbed; bool _reminded;
    /// <summary>The trainer is being tried out.</summary>
    public Tryout? Check;
    readonly Voices _voices;

    void Presses()
    {
        while (Bike.TryPress(out var press))
        {
            if (First?.Invoke(press) == true) continue;
            if (Jump.Press(press)) continue;
            if (Side?.Press(press) == true) continue;
            // the derailleur is heard, and may choose in windows for whoever wants that; on the road it only changes gear
            if (press is Press.ShiftUp or Press.ShiftDown) { if (!Bike.Settings.LeversChoose || !(Choices.Length > 0 || Sheet || Reading || Menu.Shown)) continue; press = press == Press.ShiftUp ? Press.Right : Press.Left; }
            if (Reading && Page?.Invoke(press) == true) continue;
            // the same button twice: from the routes on to the trip, and there the bars go through the window
            if (Menu.Shown && press is Press.Action3) { if (JustRiding) { Change(); continue; } Menu.Close(); Sheet = true; Opens?.Invoke("trip"); continue; }
            if (Choices.Length == 0 && Menu.Press(press)) continue;
            if (JustRiding && !(Choices.Length > 0 && press is Press.Left or Press.Right or Press.Ok)) { Pressed(press); continue; }
            if (Closes(press)) continue;
            if (Choices.Length > 0 && press is Press.Left or Press.Right or Press.Ok) { Pick(press == Press.Right ? Choices.Length - 1 : press == Press.Ok ? Marked : 0); continue; }
            if (Sheet && Game.Doing is Doing.Riding or Doing.Working && Page?.Invoke(press) == true) continue;
            switch (press)
            {
                case Press.Ok: if (Game.Doing is Doing.Fighting) _ok = true; else if (Said != null) Skip(); else if (Finished != null) Finished = null; else if (Offer != null) { if (Time - _hushed > 0.8) Use(); } else if (Grown != null) Read(); else if (Tour.Held) Tour.GoOn(); else if (Goes) TakesOver(); break;
                case Press.Back: if (Sheet) Sheet = false; else if (Said != null) Hush(); else if (Game.Doing is Doing.Working or Doing.Fighting or Doing.Hunting) { _left = Here; Game.Leave(); } else if (Game.Doing == Doing.Riding) { if (Routes.Now != RouteRide.Stage.None) Menu.Open(); else { Sheet = true; Opens?.Invoke("next"); } } break;
                case Press.Action3: Menu.Open(); break;
                case Press.UTurn or Press.Down: Round(); break;
                case Press.Up or Press.Action1: if (Game.Fight?.Spirit >= 1) _special = true; else if (Game.Doing == Doing.Riding) { Hero.Style = (Style)(((int)Hero.Style + 1) % 3); Tell($"{Hero.Style}: {StyleHow(Hero.Style)}", 1); } break;
                case Press.Action2: _eat = true; break;
                case Press.Map: Sheet = !Sheet; break;
            }
        }
    }
    public static string StyleHow(Style s) => s switch { Style.Melee => "push hard", Style.Ranged => "spin fast", _ => "hold steady" };

    /// <summary>Cuts a talk short. True while there is one: a question that stands goes on waiting for its answer.</summary>
    public bool Hush() { if (Said != null) { _lines.Clear(); Said = null; Choices = _after; _after = []; _chooseFor = 10; return true; } return Choices.Length > 0; }
    double _hushed = -9; float _breath;
    /// <summary>Whether the line on the screen is being said aloud, told by <see cref="Speech"/>.</summary>
    public Aloud Voice;
    /// <summary>The line after this one, to be read ahead.</summary>
    public Line? Coming => _lines.TryPeek(out var next) ? next : null;
    bool _centred; float _held;
    void Skip() { Voice = Aloud.Unheard; _saidFor = 0; }
    void Talk(float dt)
    {
        if (Choices.Length > 0)
        {
            // hands on the bars choose, and nobody has to
            // but the turn or step that was being made when the question came is no answer: the hands come back to the middle first, and an answer is held for a moment
            if (MathF.Abs(Leant) < 0.25f) (_centred, _held) = (true, 0); else if (_centred && MathF.Abs(Leant) > 0.7f) { if ((_held += dt) > 0.25f) Pick(Leant < 0 ? 0 : Choices.Length - 1); }
            else _held = 0;
            if (Choices.Length > 0 && (_chooseFor -= dt) <= 0) { if (_picks == null || Goes) Pick(Marked); else { (Choices, _picks, _lampAt) = ([], null, Time + 1200); Put("It waits in your bags. Use it there whenever you like."); } }
            return;
        }
        _centred = false;
        _saidFor -= dt;
        // a voice says when it is done, but never holds anybody up for good
        if (Said != null && Voice switch { Aloud.Speaking => _saidFor > -15, Aloud.Finished => (_breath += dt) < 0.35f, _ => _saidFor > 0 }) return;
        if (_lines.TryDequeue(out var line)) { Said = line; Voice = Aloud.Unheard; _breath = 0; Put(line.Says, Channel.Private, line.Who); _saidFor = 1.4f + 0.33f * line.Says.Split(' ').Length; _spokeAt = Time; return; }
        // one press too many at the end of a talk doesn't begin the work beside it
        if (Said != null) _hushed = Time; Said = null;
        if (_after.Length > 0) { Choices = _after; _after = []; _chooseFor = 10; }
    }
    void Pick(int i) { var c = Choices[i]; Choices = []; if (_picks is { } own) { _picks = null; own(i); return; } Game.Journal.Choose(c); Said = null; _lines.Clear(); Say([new("You", c.Says), .. c.After, .. _later]); _later.Clear(); }

    /// <summary>What is close by, and what the one button would do about it.</summary>
    void Around()
    {
        Look();
        _detour = Offer == null && Routes.Offer() is { } off && (Offer = off) != null;
    }
    void Look()
    {
        Offer = null; Here = null;
        if (Game.Doing != Doing.Riding) return;
        // nobody chats or banks in the middle of a race
        if (Routes is { Race: not null, Now: RouteRide.Stage.On }) return;
        // whoever is led somewhere isn't asked about everything on the way: only the place itself answers, unless they stop for something
        _stood = Speed < 1.5f ? _stood == 0 ? Time : _stood : 0; if (Goes && Game.Doing == Doing.Riding && !(_stood > 0 && Time - _stood > Stands)) return; bool led = !Rambles && (Wish != null || Tour.Goes || Routes.Now is RouteRide.Stage.On or RouteRide.Stage.ToStart) && !(_stood > 0 && Time - _stood > Stands); var to = Wish ?? Goal;
        // before the first quest nobody is lured away from it by whatever stands beside the start; a click still does anything
        _rolled |= Speed > 3; if (Hero.Quests.Count == 0 && !_rolled && Goal != null && !Rambles) led = true;
        // on a route the only other thing is what a quest wants on its way
        if (led && Wish == null && Routes.Now != RouteRide.Stage.None && !Game.Journal.Running.Any(r => r.Item1.Name == GoalName)) to = null;
        if (_again is { } f && Time < _againUntil && (!led || to is { Kind: "foe" } && to.What == f.Id)) { Offer = $"Fight another {Low(f)}"; }
        Spot? near = null; float best = float.MaxValue;
        foreach (var s in Roads.Spots)
        {
            float d = Vector3.Distance(s.At, Riding.At);
            // a bank that was left behind opens again, also in streets where something else is always near
            if (d >= s.Reach) { if (s.Id == _banked) _banked = null; continue; }
            d += s == to ? -1000 : s.Kind == "bank" && _banked != s.Id ? -500 : s == _left || Offered(s) == null ? 500 : 0;
            if (d < best) (near, best) = (s, d);
        }
        if (Goal is { Kind: "route" } off && Routes.Now == RouteRide.Stage.None && Vector3.Distance(off.At, Riding.At) < off.Reach) near = off;
        if (near == null) { _left = null; _banked = null; return; }
        if (near != _left) _left = null;
        Here = near;
        if (near.Kind == "bank" && _banked != near.Id)
        {
            Banks(near); BackToWork(near);
            return;
        }
        if (near == Goal && near.Kind != "foe") (_again, Offer) = (null, null);   // who is waited for comes before another round
        if (Offer != null || near == _left || led && near != to) return;
        Offer = Offered(near);
    }
    /// <summary>All of it into the bank, food for the way out of it, and what was found is opened.</summary>
    void Banks(Spot bank)
    {
        _banked = bank.Id; float had = Hero.Load; int sold = Game.PutAway(); Game.Pack(); _full = false;
        if (!Goes) Hero.At = Roads.Nodes[Roads.Nearest(bank.At)];
        Keep();
        // riding past a bank with nothing for it is no news
        if ((sold > 0 || MathF.Abs(Hero.Load - had) > 0.01f) && !JustRiding) Tell(sold > 0 ? $"Banked. The loot sold for {sold} coins" : "Banked", 1); Unpack();
    }
    /// <summary>What goes on by itself is taken into the rider's own hands, in the middle of it. Only riding, and in the group, there is nothing to stop for.</summary>
    public bool TakesOver() { if (JustRiding || !Goes || !Game.TakeOver()) return false; Bench = null; FoeAt = 14; Shout("Your turn", 1.5f); return true; }
    /// <summary>Seconds of standing still that say: I mean this place, not the one I was led to.</summary>
    const double Stands = 3; double _stood; bool _rolled;
    bool _detour;
    string? Offered(Spot s) => s.Kind switch
    {
        "talk" or "route" => s.Say,
        "bank" => Speed < 2 ? "Open the bank" : null,
        "contract" => Hero.Contract == null ? s.Say : null,
        "foe" => Game.MayFight(Foes.Of(s.What)) ? s.Say : null,
        "job" => s.What == "smelt" && Best() is { } g ? $"Make {g.Name}" : Pickable(s.What) is { } j ? $"{s.Say}: {j.Name.ToLowerInvariant()}" : null,
        _ => OfferedMore(s),
    };
    public static string Low(Foe f) => f.Name.StartsWith("The ") || f.Boss ? f.Name : f.Name.ToLowerInvariant();

    /// <summary>The best of this work that the rider is good enough for and has everything for.</summary>
    Job? Pickable(string what) => Jobs.List.Where(j => j.Id.StartsWith(what) && Hero[j.Skill] >= j.Level && j.In.All(i => Hero.Has(i.Item) >= i.Count)).MaxBy(j => (j.Out.Item == _want, j.Level));

    /// <summary>The best thing that can be made now and beats what is worn.</summary>
    Gear? Best()
    {
        Gear? best = null; float gain = 0;
        foreach (var slot in Enum.GetValues<Slot>())
            for (int t = 0; t < Tiers.All.Length; t++)
                foreach (var style in slot >= Slot.Frame ? [Style.Melee] : new[] { Hero.Style, Style.Melee, Style.Ranged, Style.Magic }.Distinct())
                {
                    var g = new Gear(slot, t, style);
                    if (!Hero.CanMake(g) || !Hero.MayWear(g)) continue;
                    float more = g.Power - (Hero.Worn[(int)(slot >= Slot.Frame ? 0 : style), (int)slot]?.Power ?? 0);
                    if (style != Hero.Style && slot < Slot.Frame) more *= 0.6f;
                    if (more > gain) (best, gain) = (g, more);
                }
        return best;
    }

    void Use()
    {
        if (_again is { } f && Time < _againUntil) { _againUntil = 0; Game.Begin(f); FoeAt = 14; return; }
        if (_detour) { Routes.TakeDetour(); return; }
        if (Here is not { } s) return;
        Bench = s; if (Wish == s) Wish = null;
        switch (s.Kind)
        {
            case "talk": Meet(s); _left = s; break;
            case "route": Routes.Begin(Routes.All.First(r => r.Id == s.What)); break;
            case "contract": Game.NewContract(); foreach (var e in Game.News) Hear(e); _left = s; break;
            case "foe": if (Game.Begin(Foes.Of(s.What))) FoeAt = 14; break;
            case "job":
                if (s.What == "smelt" && Best() is { } g) { Hero.Make(g); Tell("New: " + g.Name, 2); Shout(g.Name + "!"); Keep(); }
                else if (Pickable(s.What) is { } j && Game.Begin(j)) Shout(j.Name, 1.5f);
                break;
            default: UseMore(s); if (s.Kind is "bank" or "exchange" && Speed < 2) Opens?.Invoke(s.Kind); break;
        }
    }

    void Meet(Spot s)
    {
        Game.News.Clear();
        int before = Game.News.Count;
        foreach (var (q, step, _) in Game.Journal.Running.ToArray()) if (step.Aim == Aim.Bring && q.Giver == s.What) Game.Tell(Aim.Bring, step.What);
        if (Game.News.Count == before) Game.Tell(Aim.Talk, s.What);
        if (Game.News.Count == before && Game.Journal.Next(s.What) is { } fresh)
        {
            Game.Journal.Begin(fresh); Tell("New quest: " + fresh.Name, 2);
            Game.Tell(Aim.Talk, s.What);
        }
        if (Game.News.Count == before && !OffersChess(s.What)) Say([new(s.What, "Do you mind? I'm working. Allegedly.")]);
        foreach (var e in Game.News.ToArray()) Hear(e);
        Game.News.Clear();
    }

    /// <summary>Whoever else wants to know what happens: the sounds.</summary>
    public Action<Event>? Heard; bool _retold;
    void Hear(Event e)
    {
        if (!_retold) Training.Ledger.Hear(e);
        if (Won(e)) return; if (Goes && Meanwhile.Hears(e)) return;
        // whoever only rides learns just as much, and hears of it at the end
        if (JustRiding && !(Goes && (e.What is What.QuestStep or What.QuestDone or What.Seal || e is { What: What.Drop, Worth: true }))) { if (e.What == What.Level) _levels.Add((e.Skill, e.Count)); else if (e.What is What.Find or What.Sent or What.Pet or What.Logged or What.Rank or What.Errand or What.Page or What.Ripe or What.Enough) _heard.Add(e); return; }
        Heard?.Invoke(e); Tour.Hear(e);
        switch (e.What)
        {
            case What.Made: if (e.Who != "coins" || e.Count > 0) Put(Worked(e.Who, e.Count)); break;
            case What.Drop:
                if (Fallen.Count < 12 && FellAt == Time) Fallen.Add(e.Who);
                var item = Items.All.GetValueOrDefault(e.Who); string drop = item == null || e.Count == 1 ? item?.Name ?? e.Who : $"{e.Count:N0} x {item.Name}";
                if (e.Worth) { Put("Valuable drop: " + drop, Channel.Game, "", Loot); Put($"{Hero.Name} received a drop: {drop}", Channel.Clan); Notes.Add(new("+" + drop, 2, Time)); } else Put("You find: " + drop + "."); break;
            case What.Level:
                Put($"Congratulations, you've just advanced your {e.Skill} level. You are now level {e.Count}.", Channel.Game, "", 0x0000B0); Put($"{Hero.Name} has reached {e.Skill} level {e.Count}.", Channel.Clan);
                _grown.Enqueue(new(e.Skill, e.Count, string.Join(". ", Unlocks.At(e.Skill, e.Count).Take(2)))); Fireworks = Time; break;
            case What.Ran_Out: Tell("Nothing left to work with", 1); _left = Here; break;
            case What.Full: _left = Here; if (!ToBank() && !_full) Tell("The bags are full. Find a bank", 1); _full = true; break;
            case What.Won: var foe = Foes.Of(e.Who); if (e.Count > 0) Put($"{Foes.Better(foe).Name} is down. Look at all that.", Channel.Clan); _beaten = 0; FellAt = Time; Fallen.Clear(); if (foe.Boss) ChestAt = Time; Tell($"{foe.Name} is down", 1); _again = foe.Boss ? null : foe; _againUntil = Time + 12; break;
            case What.Fell: Tell($"You fell in the Wilderness: only {Hero.Keeps} things stay in your bags. What you lost was worth {e.Count:N0} coins", 2); break;
            case What.Lost: TrippedAt = Time; _beaten++; Shout($"{Foes.Of(e.Who).Name} beat you", 4); Tell("Beaten by " + Low(Foes.Of(e.Who)), 1); break;
            case What.Seal: Shout("Seal " + e.Count + " is yours", 4); Tell("Better gear can be worn now", 2); Keep(); break;
            case What.Hunted: Shout("Somebody's behind you. Ride!", 3); break;
            case What.Escaped: Shout("Lost them"); break;
            case What.Caught: TrippedAt = Time; Shout("Caught!"); break;
            case What.Contract: Tell(e.Count > 0 ? $"Contract: {e.Count} times {Low(Foes.Of(e.Who))}" : "Contract done", 2); break;
            case What.Enough: Tell("That was plenty for today. Easy riding still counts", 2); break;
            case What.Blow: if (e.Told == Told.Ate) Put($"You eat something and feel better. {Game.Fight?.Food ?? 0} more in your bags."); if (e.Told == Told.Struck) StruckAt = TrippedAt = Time; if (e.Told == Told.Shielded) Put($"The big one lands and does nothing. {(Game.Fight!.Shields > 0 ? "You can do that again." : "That was the last of those.")}"); if (e.Told is Told.Dodged or Told.Broke) HitAt = Time; break;
            case What.QuestStep or What.QuestDone:
                bool told = e.Step!.Aim is Aim.Talk or Aim.Bring;
                // people talk when they are met; for everything else they have a word on the way there
                if (told) Say(e.Step.Lines, e.Step.Choices); else Tell("Done: " + e.Step.Short, 1);
                if (e.What == What.QuestDone) { Tell("Quest done: " + e.Quest!.Name, 2); if (Goes) Shout("Quest done: " + e.Quest.Name, 4); else (Finished, FinishedUntil) = (e.Quest, Time + 12); Keep(); }
                else if (Hero.Quests[e.Quest!.Id] is >= 0 and var step && e.Quest.Steps[step] is { Aim: not (Aim.Talk or Aim.Bring) } next) { if (_after.Length > 0) _later.AddRange(next.Lines); else Say(next.Lines, next.Choices); if (next.AtBoard) Boarded(next); }
                _goalAt = -10;
                break;
            default: HearMore(e); break;
        }
    }

    /// <summary>The short goal at the top and the way there. The first quest that runs, or somebody who has one.</summary>
    void Aims()
    {
        if (JustRiding && !Goes) { (Goal, GoalName, GoalText) = (Wish, Wish == null ? "" : "Way to", Wish?.Say ?? ""); if (Routes.Now == RouteRide.Stage.None) Riding.Lead(Goal?.At); return; }
        _want = null; if (Roaming && !Goes) { Aimless(); return; }
        var was = Goal; Goal = null; _at = was?.What; (GoalName, GoalText) = ("", "");
        Spot? Find(string kind, string what) => Roads.Spots.Where(s => s.Kind == kind && s.What == what).MinBy(s => Vector3.Distance(s.At, Riding.At));
        // where something missing comes from: made by hand if the rider can, or left by the weakest foe that has it on it
        Spot? Source(string item) => Jobs.List.Where(j => j.Out.Item == item && Hero[j.Skill] >= j.Level && j.In.All(i => Hero.Has(i.Item) >= i.Count)).Select(j => Find("job", j.Id.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7'))).FirstOrDefault(at => at != null)
            ?? Foes.List.Where(f => !f.Boss && Drops.Of(f.Id).Often.Any(d => d.Item == item)).Select(f => Find("foe", f.Id)).FirstOrDefault(at => at != null);
        // the nearest place where this skill can be worked at with what the bags hold, or where the stuff for it comes from
        Spot? Works(string skill)
        {
            var can = Jobs.List.Where(j => j.Skill.ToString() == skill && Hero[j.Skill] >= j.Level).ToArray();
            var ready = can.Where(j => j.In.All(i => Hero.Has(i.Item) >= i.Count)).ToArray();
            return Roads.Spots.Where(at => at.Kind == "job" && ready.Any(j => j.Id.StartsWith(at.What))).MinBy(at => Vector3.Distance(at.At, Riding.At))
                ?? can.OrderByDescending(j => j.Level).SelectMany(j => j.In).Select(i => Source(i.Item) is { } from ? Gathers(i.Item, from) : null).FirstOrDefault(from => from != null);
        }
        // a mine that has several kinds gives the one that is missing
        Spot Gathers(string item, Spot from) { _want = item; return from; }
        foreach (var (q, s, n) in Tour.Quest is { Length: > 0 } first ? Game.Journal.Leading.OrderByDescending(r => r.Item1.Id == first) : Game.Journal.Leading)
        {
            string name = GoalName, text = GoalText;
            GoalName = q.Name;
            GoalText = s.Short;
            Goal = Along(s) is { } route ? Off(route) : s.Aim switch
            {
                Aim.Talk => Find("talk", s.What), Aim.Kill => Find("foe", s.What), Aim.Hold => Works(s.What),
                Aim.Bring when Hero.Has(s.What) >= s.Count => Find("talk", q.Giver), Aim.Make => Find("job", Jobs.List.First(j => j.Out.Item == s.What).Id.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7')), Aim.Climb => Roam(false), Aim.Chase => Roam(true), Aim.Ride => Place(Array.IndexOf(Roads.Nodes, s.What)), Aim.Bring => Source(s.What) is { } from ? Gathers(s.What, from) : null, _ => null,
            };
            if (s.Aim == Aim.Bring && Hero.Has(s.What) < s.Count) GoalText = $"{s.Short} ({Hero.Has(s.What)}/{s.Count})";
            else if (s.Count > 1 && s.Aim != Aim.Bring) GoalText += $" ({n}/{s.Count}{(s.Aim == Aim.Hold ? " s" : "")})";
            // metres climbed count whatever else goes on, so beside the ride no quest waits for a hill
            if (Goes && (s.Aim == Aim.Climb || Goal != null && Meanwhile.Later(Goal))) { (Goal, GoalName, GoalText) = (null, name, text); continue; }
            if (Goal != null) break;
            if (name != "") (GoalName, GoalText) = (name, text);      // nowhere to lead to: the first stays on the sign, unless another has a place
        }
        // whoever keeps being beaten is better dressed first, whatever the quest says
        if (Wish == null && _beaten >= 2 && !Goes && Lacking() is { } gear && ToGet(gear, Find) is { } way) (GoalName, GoalText, Goal) = ("Too strong for now", $"You lost {_beaten} times, so better gear first. {way.Item2}", way.Item3);
        if (GoalName == "" && Wish == null) (GoalName, GoalText, Goal) = After(Find);
        _full &= Hero.Load > Hero.Room * 0.6f;
        if (_full && Wish == null && Find("bank", "") is { } bank) (GoalName, GoalText, Goal) = ("Bags full", "Put it all in the bank", bank);
        if (Wish != null) (GoalName, GoalText, Goal) = ("Way to", Wish.Say, Wish);
        string aim = GoalName + Game.Journal.Leading.Select(r => r.Item2.Short).FirstOrDefault(); if (Tour.On && !(Rambles && Tour.Held && Tour.Quick)) (GoalName, GoalText) = Tour.Sign();
        // whoever is wanted again for something new is spoken to at once, not only after riding off and coming back
        if (aim != _aim || Goal != was) { _aim = aim; if (_left == Goal) _left = null; }
        if (Routes.Now != RouteRide.Stage.None) return;      // a route leads by itself
        if (Goal != was || Riding.Goal == null != (Goal == null)) Riding.Lead(Goal?.At);
    }
    /// <summary>With no quest running: somebody who has one, the next seal, or what makes the rider strong enough for either. There is always something, and it says what it is for.</summary>
    (string, string, Spot?) After(Func<string, string, Spot?> find)
    {
        foreach (var q in Game.Journal.Offers) if (find("talk", q.Giver) is { } who) return ("Somebody needs you", who.Say, who);
        var gate = Foes.List.FirstOrDefault(f => f.Seal == Hero.Seals + 1 && find("foe", f.Id) != null);
        // a gate is tried when the rider is about its equal; before that it is what the training is for
        if (gate != null && Hero.Best >= gate.Level + 3 * _beaten) return ($"Seal {gate.Seal} of 8", $"Beat {gate.Name}", find("foe", gate.Id));
        if (Game.Journal.Lacks is { } l && l.Level - Hero[l.Skill] <= 3 && Trains(l.Skill, find) is { } at) return ("Learn", $"{l.Skill} {l.Level} opens {l.Quest.Name}", at);
        if (Lacking() is { } gear && ToGet(gear, find) is { } way) return way;
        var prey = Foes.List.Where(f => !f.Boss && f.Level <= MathF.Max(1, Hero.Best + 1 - 4 * MathF.Max(0, _beaten - 1)) && Game.MayFight(f) && find("foe", f.Id) != null).MaxBy(f => f.Level); if (prey == null) return ("", "", null);
        string why = Game.Journal.Later is { } later && later.Total - Hero.Total <= 10 ? $"Total level {later.Total} opens {later.Name}, now {Hero.Total}" : Game.Journal.Soon is { } soon && (gate == null || soon.Level < gate.Level) ? $"Fighting level {soon.Level} opens {soon.Quest.Name}" : gate != null ? $"Fighting level {gate.Level} for {gate.Name}, now {(int)Hero.Best}" : $"Every level counts, now {(int)Hero.Best}";
        return ("Get stronger", why, find("foe", prey.Id));
    }
    /// <summary>What is being gathered: a workplace that has several kinds gives this one.</summary>
    string? _want; int _beaten; bool _full;
    /// <summary>The piece of gear most behind what the rider could wear, or null.</summary>
    Gear? Lacking()
    {
        foreach (var slot in new[] { Slot.Weapon, Slot.Body, Slot.Helm })
            for (int t = Tiers.All.Length - 1; t >= 0; t--) { var g = new Gear(slot, t, Hero.Style); if (!Hero.MayWear(g)) continue; if (g.Power > (Hero.Worn[(int)Hero.Style, (int)slot]?.Power ?? 0)) return g; break; }
        return null;
    }
    /// <summary>The way to a piece of gear: bought when there is money for it, made otherwise, one missing thing after the other.</summary>
    (string, string, Spot?)? ToGet(Gear g, Func<string, string, Spot?> find)
    {
        if (Hero.CanMake(g) && find("job", "smelt") is { } smithy) return ("Better gear", $"Make the {g.Name.ToLowerInvariant()}", smithy);
        if (Exchange.Left(Hero, g) && find("exchange", "exchange") is { } shop) return ("Better gear", $"The Exchange sells a {g.Name.ToLowerInvariant()}", shop);
        var (parts, skill) = Jobs.Recipe(g);
        if (Hero[skill] < Jobs.Makes(g)) return Learns(skill, Jobs.Makes(g), g.Name, find, 0);
        foreach (var (item, n) in parts) if (Hero.Has(item) < n) return Gather(item, n, g.Name, find, 0);
        return null;
    }
    (string, string, Spot?)? Learns(Skill skill, int level, string why, Func<string, string, Spot?> find, int deep)
    {
        string text = $"{skill} {level} for {why}, now {Hero[skill]}"; 
        // a proper load first and then all of it at the smithy, rather than one bar's worth of ore at a time
        if (Trains(skill, find, 15) is { } at) return ("Better gear", text, at);
        return deep < 3 && Jobs.List.Where(j => j.Skill == skill && Hero[skill] >= j.Level && j.In.Length > 0).MaxBy(j => j.Level) is { } job && job.In.MinBy(i => Hero.Has(i.Item) / (float)i.Count) is var least && Gather(least.Item, least.Count * 25, why, find, deep + 1) is { } first ? (first.Item1, text, first.Item3) : null;
    }
    (string, string, Spot?)? Gather(string item, int n, string why, Func<string, string, Spot?> find, int deep)
    {
        string text = $"For your {why.ToLowerInvariant()}: {Hero.Has(item)} of {n} {Items.Of(item).Name.ToLowerInvariant()}{(item.StartsWith("bar") || item.StartsWith("rune") || item.StartsWith("log") ? "s" : "")}";
        if (Jobs.Making(item) is { } job)
        {
            if (Hero[job.Skill] < job.Level) return deep < 3 ? Learns(job.Skill, job.Level, Items.Of(item).Name.ToLowerInvariant(), find, deep + 1) : null;
            int sets = Math.Clamp(n - Hero.Has(item), 1, 25); if (_at == Place(job)) sets = 1;
            if (job.In.FirstOrDefault(i => Hero.Has(i.Item) < i.Count * sets) is { Item: { } first } part) return deep < 4 && Gather(part.Item, part.Count * sets, why, find, deep + 1) is { } way ? way : null;
            _want = item; string place = Place(job);
            return find("job", place) is { } at ? ("Better gear", text, at) : null;
        }
        return Foes.List.Where(f => !f.Boss && Game.MayFight(f) && Drops.Of(f.Id).Often.Any(d => d.Item == item)).Select(f => find("foe", f.Id)).FirstOrDefault(at => at != null) is { } prey ? ("Better gear", text, prey) : null;
    }
    /// <summary>Where a skill can be trained with what is there. Work that uses things up wants <paramref name="load"/> of them before it is ridden to, and then all are used.</summary>
    Spot? Trains(Skill s, Func<string, string, Spot?> find, int load = 1) => Jobs.List.Where(j => j.Skill == s && Hero[s] >= j.Level && j.In.All(i => Hero.Has(i.Item) >= i.Count * (_at == Place(j) ? 1 : load))).OrderByDescending(j => j.Level)
        .Select(j => find("job", Place(j))).FirstOrDefault(at => at != null);
    /// <summary>Where the goal was when it was last thought over.</summary>
    string? _at;
    static string Place(Job j) => j.Id == "mine_essence" ? j.Id : j.Id.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7');
    /// <summary>The named route that a step waits for, or null if it is being ridden already, was just ridden, or none is wanted.</summary>
    Route? Along(Step s)
    {
        string id = s.Aim == Aim.Ride ? s.What : s.Along;
        return id == "" || Routes.All.FirstOrDefault(r => r.Id == id) is not { } r || Routes.Now != RouteRide.Stage.None && Routes.Track!.Route == r || s.Aim != Aim.Ride && _routed == id ? null : r;
    }
    /// <summary>Where a route starts. It is offered there.</summary>
    Spot Off(Route r) { var start = Routes.Lay(r).Legs[0]; var road = Roads.All[start.Road]; return new("", "route", r.Id, Roads.At[start.Forward ? road.From : road.To], 14, "Ride " + r.Name); }
    /// <summary>A junction to ride to. Nothing is offered there.</summary>
    Spot? Place(int node) => node < 0 ? null : new("", "place", "", Roads.At[node], 0, "");
    int _roam = -1;
    /// <summary>Up the highest hill and down again, or from one end of the Wilderness to the other, for as long as it is asked for.</summary>
    Spot? Roam(bool wild)
    {
        if (_roam >= 0 && Vector3.Distance(Roads.At[_roam], Riding.At) > 20 && (!wild || Roads.Wild(Roads.At[_roam]))) return Place(_roam);
        var fit = Enumerable.Range(0, Roads.At.Length).Where(i => !wild || Roads.Wild(Roads.At[i]));
        _roam = wild ? fit.MaxBy(i => Vector3.Distance(Roads.At[i], Riding.At)) : fit.MaxBy(i => MathF.Abs(Roads.At[i].Y - Riding.At.Y));
        return Place(_roam);
    }
    /// <summary>Somewhere the rider asked to be led to, before any quest.</summary>
    public Spot? Wish;

    bool _unsaved;
    /// <summary>Writes everything down. False when the rider themself couldn't be.</summary>
    public bool Keep()
    {
        _saved = Time; Hero.At = Roads.Nodes[Roads.Nearest(Riding.At)];
        // a full disk or somebody else holding the file costs a minute, never the ride: it is tried again with the next one. The rider comes first, and no other file is in their way
        bool good = Try(() => { if (SaveTo != null) Save.Write(SaveTo, Hero); }); Try(Routes.Keep); Try(Tour.Write);
        if (!good && !_unsaved) Put("Your rider couldn't be saved just now. Is the disk full?"); _unsaved = !good; return good;
        static bool Try(Action does) { try { does(); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Sapien.Core.Log.Warn("Something couldn't be saved: " + e.Message); return false; } }
    }
}
