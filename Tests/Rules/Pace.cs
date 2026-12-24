using Rider.Rules;
namespace Rider.Tests;

/// <summary>Plays the whole game, ride by ride, by the real rules. What it says about hours is what the numbers really give, not what they were meant to.</summary>
sealed class Pace(Person who, IReadOnlyDictionary<string, Quest> quests, Clues clues, Diaries diaries, float minutes, int seed, Style style = Style.Melee, Difficulty level = Difficulty.Elite, bool asked = true)
{
    public readonly Hero Hero = new() { Style = style };
    public readonly List<(double Hours, string What)> Diary = [];
    public readonly Dictionary<string, double> Spent = [];
    public readonly Dictionary<string, int> LostTo = [];
    public int Rides, Lost, Fought, Tried, Bought; public long Earned, Paid;
    public double Hours => Hero.Seconds / 3600;
    public double Hard, All;
    Adventure _a = null!; int _seal; double _tired;

    Dictionary<string, double> _was = [];
    /// <summary>They play chess on the way, and win everything there early.</summary>
    public bool Board;
    void Fresh() { _a = new(Hero, quests, (ulong)(seed * 1000 + Rides), clues, diaries) { Grade = Grade.Of(level) }; if (Board) ChessRewards.Evening(_a, Rides); Rides++; }
    /// <summary>One tick; when the evening is over it ends with three minutes of easy legs and the next one begins.</summary>
    void Tick(string at)
    {
        var p = who.Next(_a);
        float speed = 7.5f * MathF.Cbrt(MathF.Max(p.Effort, 0.05f) / 0.75f) * Hero.Roll;
        bool rides = _a.Doing is Doing.Riding or Doing.Hunted;
        _a.Step(p, speed * Ride.Dt, rides ? speed * 0.008f * Ride.Dt : 0);
        Spent[at] = Spent.GetValueOrDefault(at) + Ride.Dt / 3600.0;
        foreach (var e in _a.News) if (e.What == What.Lost) { Lost++; Fought++; LostTo[e.Who] = LostTo.GetValueOrDefault(e.Who) + 1; } else if (e.What == What.Won) Fought++;
        Told(); News();
        if (Hero.Seals > _seal) { _seal = Hero.Seals; _sealed[_seal] = Hours; At.Add(string.Join(' ', new[] { Skill.Defence, Skill.Hitpoints, Skill.Agility, Skill.Slayer, Skill.Smithing, Skill.Mining, Skill.Farming, Skill.Woodcutting }.Select(s => Hero[s]))); Diary.Add((Hours, $"seal {_seal}, {Foes.List.First(f => f.Seal == _seal).Name} (style {Hero.Fights(style):0}, Defence {Hero[Skill.Defence]}, Hitpoints {Hero[Skill.Hitpoints]}, combat {Hero.Combat}, total {Hero.Total}, {Hero.Has("coins")} coins)\n             {string.Join(", ", Spent.Select(s => (s.Key, Value: s.Value - _was.GetValueOrDefault(s.Key))).Where(s => s.Value > 0.3).OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value:0.0}"))}")); _was = new(Spent); }
        if (_a.Session.Seconds > minutes * 60 && _a.Doing is Doing.Riding or Doing.Working && _a.Session.Seconds > minutes * 60)
        {
            Hard += _a.Session.Hard; All += _a.Session.Seconds;
            Hero.Seconds += 180; Spent["cool down"] = Spent.GetValueOrDefault("cool down") + 0.05;
            Fresh();
        }
    }
    // what somebody would tell about afterwards: a level, a find, a drop worth telling, a quest, an entry. How long they rode without any, by seals
    double _clock, _last; readonly List<(int Seal, double Wait)> _waits = []; public readonly Dictionary<What, int> Counted = [];
    void Told()
    {
        _clock += Ride.Dt; bool any = false;
        foreach (var e in _a.News) if (e.Worth || e.What is What.Level or What.Seal or What.QuestDone or What.Riddle or What.Casket || e.What == What.Contract && e.Count == 0) { any = true; Counted[e.What] = Counted.GetValueOrDefault(e.What) + 1; }
        if (!any) return;
        _waits.Add((Hero.Seals, _clock - _last)); _last = _clock;
    }
    public string Moments() => "  moments by seals: " + string.Join("; ", _waits.GroupBy(w => w.Seal).OrderBy(g => g.Key).Select(g => $"{g.Key}: {g.Count() / g.Sum(w => w.Wait) * 3600:0} an hour, longest wait {g.Max(w => w.Wait) / 60:0} min, over 8 min {g.Where(w => w.Wait > 480).Sum(w => w.Wait) / g.Sum(w => w.Wait):P0} of the time"))
        + "\n  they were " + string.Join(", ", Counted.OrderByDescending(c => c.Value).Select(c => $"{c.Value} {c.Key}"))
        + $"\n  log {Log.Done(Hero).Have} of {Log.All} ({Hero.Title}), {Pets.List.Count(x => Hero.Got.Contains(x.Id))} pets, diaries {diaries.All.Count(c => Diaries.Done(Hero, c))} of {diaries.All.Count}, home {string.Join(" ", Rider.Rules.Home.Rooms.Select(r => $"{r.Id} {Hero.Grade(r.Id)}"))} for {Built:N0} coins, {Shops:N0} in the shops, {Bounty.Contracts(Hero)} contracts, {Bounty.Points(Hero)} points left";

    // ---- what was never there before: a perk, a milestone, something new to make, wear or meet, a boss, a quest, a room, a pet, a rank, a parcel. Plain levels, finds and entries of the log don't count ----
    readonly int[] _knew = new int[Levels.Count]; int _tock; double _newAt; readonly HashSet<string> _offered = [];
    /// <summary>Every stretch without anything new: when it ended and how long it was, in hours, and the same for quests on offer or done.</summary>
    public readonly List<(double At, double Long, int Seal, string Doing)> Waits = [], Questless = []; double _questAt; Dictionary<string, double> _didNew = [], _didQuest = [];
    string Since(ref Dictionary<string, double> was) { var had = was; string all = string.Join(", ", Spent.Select(s => (s.Key, Value: s.Value - had.GetValueOrDefault(s.Key))).Where(s => s.Value > 0.1).OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value:0.0}")); was = new(Spent); return all; }
    static readonly HashSet<(Skill, int)> s_new = [.. from s in Enum.GetValues<Skill>() from l in Enumerable.Range(2, 98) where l == Levels.Most || Perks.Of(s, l) != null || Unlocks.Milestone(s, l) != null || Jobs.List.Any(j => j.Skill == s && j.Level == l) || Tiers.All.Any(t => t.Level == l) && s is Skill.Attack or Skill.Defence or Skill.Ranged or Skill.Magic or Skill.Agility select (s, l)];
    public readonly List<string> Offered = [];
    /// <summary>The longest stretch, in hours, when first finds for the log and errands of a diary count too.</summary>
    public double SmallWait, AnyWait; double _small, _any;
    public readonly List<int> Totals = [];
    void New(double now) { Waits.Add((now, now - _newAt, Hero.Seals, now - _newAt > 0.75 ? Since(ref _didNew) : "")); _didNew = new(Spent); _newAt = now; }
    void News()
    {
        if (++_tock % Ride.Ticks != 0 && _a.News.Count == 0) return;
        double now = Hours; bool any = false, quest = false;
        foreach (var e in _a.News) { if (e.What == What.Sent) Sent++; any |= e.What is What.Seal or What.QuestDone or What.Pet or What.Rank or What.Page or What.Built or What.Sent; quest |= e.What == What.QuestDone; }
        if (_tock % Ride.Ticks == 0)
            for (int i = 0; i < _knew.Length; i++) { int l = Levels.Of(Hero.Points[i]); if (l == _knew[i]) continue; for (int k = Math.Max(1, _knew[i]) + 1; k <= l; k++) any |= s_new.Contains(((Skill)i, k)); _knew[i] = l; }
        if (_tock % (Ride.Ticks * 60) == 0) foreach (var q in _a.Journal.Offers) if (_offered.Add(q.Id)) { any = quest = true; Offered.Add($"{now:0.0} {q.Id} ({Hero.Seals}, {Hero[Skill.Hitpoints]})"); }
        if (any || _a.News.Any(e => e.What is What.Level or What.Logged or What.Errand)) { AnyWait = Math.Max(AnyWait, now - _any); _any = now; }
        if (any) New(now); if (any || _a.News.Any(e => e.What is What.Logged or What.Errand)) { SmallWait = Math.Max(SmallWait, now - _small); _small = now; } if (now >= Totals.Count * 4) Totals.Add(Hero.Total);
        if (quest) { Questless.Add((now, now - _questAt, Hero.Seals, now - _questAt > 2 ? Since(ref _didQuest) : "")); _didQuest = new(Spent); _questAt = now; }
    }

    // ---- quests, for whoever does what people ask of them ----
    public int Asked, Sent; public double Asking;
    readonly Dictionary<string, double> _later = [], _board = [];
    /// <summary>One quest as far as it goes now. False when nobody wants anything that can be done.</summary>
    bool Quest()
    {
        var j = _a.Journal; double from = Hours;
        string? id = j.Running.Where(r => _later.GetValueOrDefault(r.Quest.Id) <= Hours).Select(r => r.Quest.Id).FirstOrDefault();
        if (id == null) { if (j.Next() is not { } q) return false; j.Begin(q); id = q.Id; }
        while (Hero.Quests[id] is >= 0 and var at)
        {
            var step = quests[id].Steps[at];
            if (!Follow(quests[id], step) && Hero.Quests[id] == at) { _later[id] = Hours + 1; break; }
        }
        if (Hero.Quests[id] < 0) Asked++;
        Asking += Hours - from; Home();
        return Hours > from + 0.1;
    }
    /// <summary>Tries a step for a while. True when they got on with it.</summary>
    bool Follow(Quest q, Step s)
    {
        void Tell(Aim aim, string what) { _a.Tell(aim, what); Told(); News(); _a.News.Clear(); }
        bool Done(int was) => Hero.Quests[q.Id] != was;
        int at = Hero.Quests[q.Id];
        switch (s.Aim)
        {
            // played beside the ride: it costs none of it, only its time has to pass, a few minutes a puzzle and half an hour a game with all that is lost before one is won
            case Aim.Solve: case Aim.Beat:
                if (!_board.TryGetValue(q.Id + at, out double ready)) _board[q.Id + at] = ready = Hours + s.Count * (s.Aim == Aim.Solve ? 0.05 : 0.5);
                if (Hours < ready) return false;
                for (int i = 0; i < s.Count && !Done(at); i++) Tell(s.Aim, s.What);
                return true;
            case Aim.Talk: case Aim.Ride: Travel(90); Tell(s.Aim, s.What); return true;
            case Aim.Climb: for (int i = 0; i < 40 && !Done(at); i++) Travel(60); return Done(at);
            case Aim.Chase: for (int i = 0; i < 60 && !Done(at); i++) Travel(60, 30); Home(); return Done(at);
            case Aim.Kill:
                var f = Foes.Of(s.What); if (f.Boss && f.Seal > Hero.Seals) return false;       // that one falls when they are ready for it
                for (int i = 0; i < 4 && !Done(at); i++) Hunt(f, 1500, f.Boss, s.Count);
                return Done(at);
            case Aim.Hold:
                var skill = Enum.Parse<Skill>(s.What);
                for (int i = 0; i < 6 && !Done(at); i++)
                    if (skill == Skill.Hunter) Track(Jobs.Of("hunt" + Tiers.For(Hero[skill])), s.Count * 2);
                    else { var able = Jobs.List.Where(x => x.Skill == skill && x.Level <= Hero[skill] && x.Id != "mine_essence").OrderByDescending(x => x.Level).ToArray(); var job = able.FirstOrDefault(x => x.In.All(y => Hero.Has(y.Item) >= 20 * y.Count)); if (job == null) { var (item, c) = able[^1].In[0]; if (!Get(item, 20 * c)) Hunt(Foes.List.First(x => Drops.Of(x.Id).Often.Any(d => d.Item == item)), 300); } else Do(job, 0, s.Count * 1.2 + 10); }
                return Done(at);
            case Aim.Make:
                for (int i = 0; i < 12 && !Done(at); i++) if (Jobs.Making(s.What) is { } make) { if (Hero[make.Skill] < make.Level) Train(make.Skill); else if (make.In.All(x => Hero.Has(x.Item) >= x.Count * s.Count)) Do(make, s.Count, 1200); else foreach (var (item, c) in make.In) if (!Get(item, c * s.Count)) return false; }
                return Done(at);
            case Aim.Bring:
                for (int i = 0; i < 12 && Hero.Has(s.What) < s.Count; i++) if (s.What == "coins") Do(Jobs.Of("steal" + Tiers.For(Hero[Skill.Thieving])), 0, 300); else if (!Get(s.What, s.Count)) { if (Foes.List.FirstOrDefault(x => !x.Boss && x.Level <= Hero.Best + 3 && Drops.Of(x.Id).Often.Any(d => d.Item == s.What)) is { } has) Hunt(has, 300); else return false; }
                if (Hero.Has(s.What) < s.Count) return false;
                Travel(90); Tell(s.Aim, s.What); return Done(at);
        }
        return false;
    }

    public readonly List<string> At = [];
    readonly double[] _sealed = new double[9];
    /// <summary>Hours between a seal and the one before it.</summary>
    public double Gap(int seal) => _sealed[seal] - _sealed[seal - 1];
    public long Built, Shops; Skill? _need;

    /// <summary>What everybody does at a bank: opens what they found, rubs a lamp, looks at the clerk's list.</summary>
    void Chores()
    {
        foreach (var f in Finds.List) while (_a.Open(f.Id)) ;
        for (int k = 0; k < 4; k++) while (Hero.Lamps[k] > 0 && Hero.Total < Levels.Most * Levels.Count && _a.Rub(k, _need is { } want && Hero[want] < 74 ? want : Enum.GetValues<Skill>().Where(s => Hero[s] < 99).MinBy(s => Hero[s]))) ;
        foreach (string o in new[] { "long", "mask", "scrolls", "flag" }) if (Bounty.May(Hero, o)) { Bounty.Buy(Hero, o); break; }
        foreach (string l in Items.Looks) if (Exchange.Left(Hero, l) > 0 && Hero.Has("coins") > 2.5 * Exchange.Ask(l)) { Shops += Exchange.Ask(l); Exchange.Buy(Hero, l); break; }
        if (Bounty.Has(Hero, "flag") && Bounty.May(Hero, "lamp")) Bounty.Buy(Hero, "lamp");
    }

    /// <summary>Once round the patches: they lie along the way, so each costs its half minute and a little more.</summary>
    static readonly string[] s_patches = ["meadow", "church", "hill", "bank_east", "graveyard"];
    bool Fields(bool all = false)
    {
        var mine = s_patches.Concat(Enumerable.Range(1, Rider.Rules.Home.Beds(Hero.Grade("garden"))).Select(Farm.Bed)).ToArray();
        int seeds = Enumerable.Range(0, 8).Sum(t => Hero.Has("seed" + t)), ready = mine.Count(m => _a.Patch(m).State == Growth.Ready), empty = mine.Count(m => _a.Patch(m).State == Growth.Empty);
        for (int t = Tiers.For(Hero[Skill.Farming]); t >= 0 && seeds < empty; t--) { int n = Math.Min(empty - seeds, Exchange.Left(Hero, "seed" + t)); if (n > 0 && Hero.Has("coins") > 3 * n * Exchange.Ask("seed" + t)) { Paid += n * Exchange.Ask("seed" + t); Exchange.Buy(Hero, "seed" + t, n); seeds += n; } }
        if (!all && ready + Math.Min(seeds, empty) < 3) return false;
        bool did = false;
        foreach (string m in mine)
        {
            Travel(25);
            if (_a.Harvest(m)) { did = true; while (_a.Doing == Doing.Working) Tick("Farming"); }
            if (_a.Seed is >= 0 and var s && _a.Plant(m, s)) { did = true; while (_a.Doing == Doing.Working) Tick("Farming"); }
        }
        Home();
        return did;
    }

    void Track(Job prey, double seconds)
    {
        Travel(40); double until = Hero.Seconds + seconds;
        while (Hero.Seconds < until) { if (_a.Doing != Doing.Hunting && !_a.Begin(prey)) break; Tick("Hunter"); if (_a.Doing != Doing.Hunting && Hero.Load > Hero.Room * 0.8f) Home(); }
        Home();
    }

    /// <summary>One errand towards the cheapest thing that is missing at home. False when it has to wait for money, a boss or a level.</summary>
    bool House(float spare = 2.5f)
    {
        // planks left over from the last thing go into the town's fence
        if (Enumerable.Range(0, 8).Any(t => Hero.Has("load" + t) > 0) && Hero.Laid.Count == 0) { Travel(70); for (int t = 0; t < 8; t++) if (_a.Begin(Jobs.Of("build" + t))) while (_a.Doing == Doing.Working) Tick("Construction"); }
        string? room = Hero.Laid.Keys.FirstOrDefault() ?? Rider.Rules.Home.Rooms.Where(r => Hero.Next(r.Id) is { } c && Hero.Seals >= c.Seals && Hero[Skill.Construction] >= c.Level && Hero.Has("coins") > spare * c.Coins).OrderBy(r => Hero.Next(r.Id)!.Value.Coins).FirstOrDefault()?.Id;
        if (room == null) return false;
        var c = Hero.Next(room)!.Value; int laid = Hero.Laid.GetValueOrDefault(room), left = c.Loads - laid;
        if (!Hero.Laid.ContainsKey(room) && Hero.Has("bar" + c.Tier) < c.Bars) return Get("bar" + c.Tier, c.Bars);
        if (Hero.Has("log" + c.Tier) < Hero.LogsEach * left) return Get("log" + c.Tier, Hero.LogsEach * left);
        Travel(40); _a.PutAway();
        while (Hero.Next(room) is { } n && n.Tier == c.Tier && (Hero.Laid.TryGetValue(room, out int has) ? n.Loads - has : n.Loads) is var want && want > 0)
        {
            int k = want; while (k > 0 && !Hero.Saw(c.Tier, k)) k--;
            if (k == 0) break;
            Travel(70);
            bool open = Hero.Laid.ContainsKey(room);
            if (!_a.Build(room)) break;
            if (!open) Built += c.Coins;
            while (_a.Doing == Doing.Working) Tick("Construction");
            if (!Hero.Laid.ContainsKey(room)) break;
            Travel(70);
        }
        Home();
        return true;
    }

    static readonly string[] s_ways = ["square", "west_wall", "south_gate", "palace", "church", "north_gate"], s_wilds = ["ditch", "graveyard", "ruins", "hill", "far_end"]; int _leg;
    void Travel(double seconds, int depth = 0)
    {
        // every way leads past something
        if (seconds >= 60 && _a.Doing != Doing.Hunted) { var by = depth > 0 ? s_wilds : s_ways; string at = by[_leg++ % by.Length]; if (_a.Riddle?.Aim is null or Aim.Kill) { _a.Arrive(""); _a.Arrive(at); Told(); } }
        _a.Leave(); _a.Depth = depth; for (double t = 0; t < seconds;) { bool rides = _a.Doing == Doing.Riding; Tick("on the road"); if (rides) t += Ride.Dt; }
    }
    void Home() { Travel(100, _a.Depth); _a.Depth = 0; _a.PutAway(); _a.Pack(); Chores(); }

    /// <summary>Works until there are so many, or for so long.</summary>
    void Do(Job j, int pieces, double seconds)
    {
        Travel(60);
        double until = Hero.Seconds + seconds; int had = Hero.Has(j.Out.Item);
        while (Hero.Seconds < until && (pieces == 0 || Hero.Has(j.Out.Item) - had < pieces))
        {
            if (_a.Doing != Doing.Working && !_a.Begin(j)) throw new InvalidOperationException($"{j.Id} at level {Hero[j.Skill]}");
            Tick(j.Skill.ToString());
            if (_a.Doing != Doing.Working) { if (Hero.Load > Hero.Room * 0.9f) { Home(); Travel(60); } else if (j.In.Any(i => Hero.Has(i.Item) < i.Count)) break; }
        }
        _a.PutAway();
    }

    bool Hunt(Foe f, double seconds, bool boss = false, int kills = 0)
    {
        int depth = f.Level < 20 || !boss && f.Level < 40 ? 0 : Math.Min(56, f.Level * 2 / 3);
        if (Bites < 4) Home();
        Hero.Style = _a.Doing == Doing.Riding ? _style : Hero.Style;
        Travel(60 + depth * 4, depth);
        double until = Hero.Seconds + seconds; bool won = false;
        int start = Hero.Killed.GetValueOrDefault(f.Id), lost = Lost;
        while (Hero.Seconds < until && !won)
        {
            if (_a.Doing == Doing.Riding) { Travel(7, depth); if (_a.Doing == Doing.Riding && !_a.Begin(f)) break; }
            bool fights = _a.Fight?.Foe == f;
            Tick(boss ? "bosses" : "fighting");
            if (_a.Doing == Doing.Down && fights && boss) break;
            if ((boss || kills > 0) && Hero.Killed.GetValueOrDefault(f.Id) >= start + Math.Max(1, kills)) won = true;
            if (Lost > lost + 1 && _a.Doing == Doing.Riding) break;        // twice is enough to know better
            if (Bites == 0 && _a.Doing == Doing.Riding && !boss) break;
        }
        while (_a.Doing is Doing.Down or Doing.Hunted or Doing.Fighting) Tick("fighting");
        Home();
        return won;
    }
    Style _style = style;
    int Bites => Items.Meals.Sum(m => Hero.Bag.GetValueOrDefault(m));

    /// <summary>One errand towards having so many of a thing: buy it, make it, fetch what it is made of, or learn how. False when only foes have it.</summary>
    bool Get(string item, int n)
    {
        int need = n - Hero.Has(item); if (need <= 0) return true;
        int buys = Math.Min(need, Exchange.Left(Hero, item));
        if (buys > 0 && Hero.Has("coins") > 3 * buys * Exchange.Ask(item)) { Paid += buys * Exchange.Ask(item); Exchange.Buy(Hero, item, buys); Bought += buys; return true; }
        if (item.StartsWith("hide") && Hero[Skill.Hunter] >= Items.Of(item).Level) { Track(Jobs.Of("hunt" + item[^1]), 900); return true; }
        if (item.StartsWith("hide") && Hero[Skill.Hunter] >= Items.Of(item).Level - 12) { Train(Skill.Hunter); return true; }
        if (Jobs.Making(item) is not { } job) return false;
        if (Hero[job.Skill] < job.Level) { Train(job.Skill); return true; }
        foreach (var (i, c) in job.In) { int all = c * (int)MathF.Ceiling(need / (float)job.Out.Count); if (Hero.Has(i) < all) return Get(i, all); }
        Do(job, need, 1200);
        return true;
    }
    /// <summary>Ten minutes of a skill at the best there is for this level, or an errand for what that needs.</summary>
    void Train(Skill s)
    {
        if (s is Skill.Attack or Skill.Strength or Skill.Defence or Skill.Hitpoints or Skill.Ranged or Skill.Magic)
        {
            _style = s switch { Skill.Ranged => Style.Ranged, Skill.Magic => Style.Magic, Skill.Attack or Skill.Strength => Style.Melee, _ => style };
            Hunt(Fit(), 720); _style = style;
            return;
        }
        if (s == Skill.Slayer) { if (Hero.Contract == null) _a.NewContract(); Hunt(Contract() ?? Fit(), 720); return; }
        if (s == Skill.Agility) { Travel(600); return; }
        if (s == Skill.Hunter) { Track(Jobs.Of("hunt" + Tiers.For(Hero[s])), 700); return; }
        if (s == Skill.Farming) { if (!Fields(true)) Travel(300); return; }
        if (s == Skill.Construction)
        {
            if (House(1.2f)) return;
            int t = Tiers.For(Math.Min(Hero[s], Hero[Skill.Woodcutting])); if (Hero.Has("log" + t) < 20) { Get("log" + t, 40); return; }
            Travel(40); _a.PutAway(); int k = 20; while (k > 0 && !Hero.Saw(t, k)) k--;
            if (k == 0) { Do(Jobs.Of("steal" + Tiers.For(Hero[Skill.Thieving])), 0, 600); return; }
            Travel(70); _a.Begin(Jobs.Of("build" + t)); while (_a.Doing == Doing.Working) Tick("Construction"); Home(); return;
        }
        var able = Jobs.List.Where(j => j.Skill == s && j.Level <= Hero[s] && j.Id != "mine_essence").OrderByDescending(j => j.Level).ThenByDescending(j => j.Teaches).ToArray();
        var job = able.FirstOrDefault(j => j.In.All(i => Hero.Has(i.Item) >= 8 * i.Count)) ?? able[0];
        if (job.Level < able[0].Level - 12) job = able.First(j => j.Level == able[0].Level && (j.In.Length == 0 || Jobs.Making(j.In[0].Item) != null));
        foreach (var (i, c) in job.In) if (Hero.Has(i) < 8 * c) { if (!Get(i, 30 * c)) Do(able.First(j => j.In.Length == 0), 0, 600); return; }
        Do(job, 0, 600);
    }
    /// <summary>The strongest that is no more than they can take. Whoever keeps losing to one goes for the next smaller.</summary>
    Foe Fit() { float own = Hero.Fights(_style); return Foes.List.Where(f => !f.Boss && f.Level <= own + 4 && Hero.Counts.GetValueOrDefault("grudge " + f.Id) < 3).MaxBy(f => f.Level) ?? Foes.List[0]; }

    /// <summary>Whom the contract asks for. One that is too much for them is swapped as soon as they have the money.</summary>
    Foe? Contract()
    {
        if (Hero.Contract is not { } c) return null;
        if (Hero.Counts.GetValueOrDefault("grudge " + c) < 3) return Foes.Of(c);
        return _a.SwapContract() ? Foes.Of(Hero.Contract!) : null;
    }
    void Scrolls()
    {
        for (int k = 3; k >= 0 && Hero.Scroll == null; k--) _a.Open(k);
        for (int i = 0; i < 3 && _a.Riddle is { } r; i++)
            switch (r.Aim)
            {
                case Aim.Ride: Travel(100); _a.Arrive(""); _a.Arrive(r.Place!); break;
                case Aim.Climb: Travel(300); break;
                case Aim.Kill: Hunt(Foes.Of(r.What), 600, false, r.Count); break;
                case Aim.Hold:
                    if (r.Place != null) { Travel(60); _a.Arrive(r.Place); }
                    Do(Jobs.List.Last(j => j.Skill.ToString() == r.What && j.In.Length == 0 && j.Level <= Hero[j.Skill] && j.Id != "mine_essence"), 0, 120); break;
            }
    }

    static readonly Slot[] s_wear = Enum.GetValues<Slot>();
    public void Play(double most, int goal = 8)
    {
        Fresh();
        int turn = 0;
        while (Hours < most && Hero.Seals < goal)
        {
            turn++;
            if (turn % 3 == 0 && Hero.Contract == null) _a.NewContract();
            var next = Foes.List.First(f => f.Seal == Hero.Seals + 1);
            if (turn % 4 == 0) Scrolls();
            if (asked && turn % 2 == 0 && Quest()) continue;
            if (turn % 3 == 1 && Fields()) continue;
            if (turn % 5 == 2 && House()) continue;
            if (turn % 10 == 9 && Hero[Skill.Construction] < Hero.Best - 4) { Train(Skill.Construction); continue; }
            // nobody only fights and mines: now and then ten minutes of whatever they know least of the rest
            if (turn % 6 == 5) { Train(new[] { Skill.Fishing, Skill.Herblore, Skill.Firemaking, Skill.Fletching, Skill.Cooking, Skill.Thieving, Skill.Prayer, Skill.Crafting, Skill.Runecraft, Skill.Hunter, Skill.Construction, Skill.Woodcutting }.MinBy(s => Hero[s])); continue; }
            // food first: what foes left, and fish when they left too little
            int meals = Items.Meals.Sum(Hero.Has);
            if (meals < 24)
            {
                bool cooked = false;
                for (int t = Tiers.For(Hero[Skill.Cooking]); t >= 0 && !cooked; t--) foreach (string raw in new[] { "raw", "fish" }) if (!cooked && Hero.Has(raw + t) > 3) { Do(Jobs.Of((raw == "raw" ? "cook" : "cookfish") + t), 0, 420); cooked = true; }
                if (cooked) { _a.Pack(); continue; }
                if (meals < 12) { Get("fish" + Tiers.For(Math.Min(Hero[Skill.Fishing], Hero[Skill.Cooking])), 24); continue; }
            }
            // gear that could be worn or nearly
            int tier = Math.Min(7, Tiers.For((int)Hero.Fights(style) + 1));
            while (Tiers.Seals(tier) > Hero.Seals) tier--;
            Tidy(tier);
            bool busy = false;
            foreach (var slot in tier > 0 ? s_wear : [])
            {
                // who has a second craft to learn for their armour lets the bike wait a tier; smiths have the metal at hand
                int t = slot >= Slot.Frame && style != Style.Melee ? tier - 1 : tier; if (t < 1) continue;
                var want = new Gear(slot, t, slot >= Slot.Frame ? Style.Melee : style);
                if (Hero.Owned.Any(o => o.Slot == slot && (slot >= Slot.Frame || o.Style == style) && o.Tier >= t)) continue;
                if (Exchange.Left(Hero, want) && Hero.Has("coins") > 2 * Exchange.Ask(want)) { Paid += Exchange.Ask(Hero, want); Exchange.Buy(Hero, want); Bought++; continue; }
                var (parts, skill) = Jobs.Recipe(want);
                if (Hero[skill] < Jobs.Makes(want)) { _need = skill; Train(skill); busy = true; break; }
                var lack = parts.Where(p => Hero.Has(p.Item) < p.Count).ToArray();
                if (lack.Length == 0) { if (!Hero.Make(want)) throw new InvalidOperationException(want.Name); continue; }
                foreach (var (item, n) in lack) if (Get(item, n)) { busy = true; break; }
                if (busy) break;
            }
            if (busy) continue;
            // ready for the gate? They try once they are near it, warm and with a drink, and again after a while when it went wrong
            float par = Fight.Par(next.Level);
            float sober = Hero.BoostLeft > 0 ? 1 + Hero.Boost : 1;
            if (Hero.Attack / sober >= par * 0.9f && Hero.Defence / sober >= par * 0.8f && Hours > _tired)
            {
                if (Hero.Potion == null) for (int t = Tiers.For(Hero[Skill.Herblore]); t >= 0; t--) if (Hero.Has("herb" + t) > 2) { Do(Jobs.Of("brew" + t), 0, 300); break; }
                if (Hero.Warm < 300) { string log = "log" + Tiers.For(Math.Min(Hero[Skill.Firemaking], Hero[Skill.Woodcutting])); while (Hero.Has(log) < 12 && Get(log, 12)) ; if (Hero.Has(log) > 3) Do(Jobs.Of("fire" + log[^1]), 0, 260); }
                Tried++; if (!Hunt(next, 1500, true)) _tired = Hours + 1;
                continue;
            }
            // shooters shoot better with arrows
            if (style == Style.Ranged && Hero.Has("arrow" + Tiers.For(Math.Min(Hero[Skill.Fletching], Hero[Skill.Woodcutting]))) < 40) { Get("arrow" + Tiers.For(Math.Min(Hero[Skill.Fletching], Hero[Skill.Woodcutting])), 200); continue; }
            Hunt(Contract() ?? Fit(), 720);
            if (turn % 6 == 0) for (int k = 2; k >= 0; k--) if (Hero.Has(new[] { "bones", "big_bones", "dragon_bones" }[k]) > 5 && Hero[Skill.Prayer] >= Jobs.Of("bury" + k).Level) { Do(Jobs.Of("bury" + k), 0, 300); break; }
        }
    }

    /// <summary>Sells what their own gear has grown out of or never asks for.</summary>
    void Tidy(int tier)
    {
        foreach (var (item, n) in Hero.Bank.ToArray())
        {
            var i = Items.Of(item); if (Exchange.Bid(item) == 0 || i.Kind is Kind.Food or Kind.Potion or Kind.Coin || item.EndsWith("bones")) continue;
            bool old = Tiers.For(i.Level) < tier, useless = style == Style.Melee && (item.StartsWith("hide") || item.StartsWith("rune") || item == "essence" || item.StartsWith("arrow"));
            if (item.StartsWith("crop") || item.StartsWith("seed") || item == "feather" || item.StartsWith("log") && i.Level >= Tiers.All[Math.Max(0, tier - 1)].Level || item.StartsWith("herb") && Hero[Skill.Herblore] >= i.Level || item.StartsWith("raw") || item.StartsWith("fish") || !old && !useless) continue;
            int spare = n - (useless ? 0 : 80); if (spare < 10) continue;       // some of the old metal is what the next levels are learned on
            Exchange.Sell(Hero, item, spare); Earned += (long)Exchange.Bid(item) * spare;
        }
    }

    /// <summary>Goes on until every skill is this good. The hours it took.</summary>
    public double Everything(int level, double most)
    {
        double from = Hours; int turn = 0;
        while (Hours < most && Enum.GetValues<Skill>().Where(s => Hero[s] < level).OrderBy(s => Hero[s]).FirstOrDefault((Skill)255) is var s && s != (Skill)255)
        {
            if (Items.Meals.Sum(Hero.Has) < 12) { int t = Tiers.For(Math.Min(Hero[Skill.Fishing], Hero[Skill.Cooking])); if (Hero.Has("fish" + t) < 8) Get("fish" + t, 24); else { Do(Jobs.Of("cookfish" + t), 0, 420); _a.Pack(); } continue; }
            // a weapon for the styles they never cared about, as good as the level allows
            foreach (var other in Enum.GetValues<Style>()) for (int t = Tiers.For(Hero[Hero.Gate(other)]); t > 0; t--) { var g = new Gear(Slot.Weapon, t, other); if (Hero.Owned.Any(o => o.Slot == Slot.Weapon && o.Style == other && o.Tier >= t)) break; if (Exchange.Left(Hero, g)) { Paid += Exchange.Ask(g); Exchange.Buy(Hero, g); break; } }
            if (asked && ++turn % 4 == 0 && Quest()) continue;
            Train(s);
        }
        return Hours - from;
    }

    /// <summary>Roughly what all quests take somebody with the levels for them: the deeds at an ordinary pace, a minute and a half on the road for each step.</summary>
    public static double Quests(IEnumerable<Quest> all) => all.Sum(q => q.Steps.Sum(s => 90.0 + s.Aim switch
    {
        Aim.Kill => s.Count * (Foes.Of(s.What).Seconds + 12), Aim.Hold => s.Count * 1.2, Aim.Climb => s.Count * 8, Aim.Chase => 60 * s.Count,
        Aim.Make => s.Count * 20.0, Aim.Bring => s.Count * 20.0, _ => 0,
    })) / 3600;
}
