using Rider.Rules;
using Rider.Bike;
using Rider.Bike.Training;
using Sapien.Interface;

namespace Rider.Game;

/// <summary>
/// The rider's own pages (Tab): skills with what the next level brings, gear and what the next piece costs, quests with the diaries, and the collection log.
/// The handlebar or the arrows look about, Enter goes to the next page. The ride goes on behind it.
/// </summary>
sealed class PageScreen
{
    const int Columns = 4, Tabs = 6, Bounties = 4, Trainer = 5;
    static readonly string[] s_tabs = ["Skills", "Gear and bags", "Quests and diaries", "Collection log", "Bounties", "Training"];
    readonly Play _play; readonly Screen _on; readonly Element[] _tab = new Element[Tabs], _body = new Element[Tabs]; readonly int[] _at = new int[Tabs]; int _now; double _next;

    readonly (Element Tile, Label Level, Bar Part)[] _skill = new (Element, Label, Bar)[Levels.Count]; readonly Label _total, _name, _level, _left, _brings, _also; readonly Bar _part; readonly Element _sign; readonly (Label Name, Label Now, Label Next)[] _numbers = new (Label, Label, Label)[7];
    readonly (Element Row, Label Name, Label Power)[] _gear = new (Element, Label, Label)[12]; readonly Label _gearName, _gearText, _seals, _load; readonly Label[] _bag = new Label[22];
    readonly (Label Name, Label Text)[] _quest = new (Label, Label)[6]; readonly Label _questsDone, _chapter, _boon; readonly (Element Row, Label Name, Label Have)[] _chapters; readonly (Label Says, Label Have)[] _errand = new (Label, Label)[12];
    readonly (Element Row, Label Name, Label Have)[] _pages = new (Element, Label, Label)[Log.Pages.Length]; readonly Label[] _entry = new Label[60]; readonly Label _logDone, _logNext, _logName, _keys;
    readonly (Element Row, Label Name, Label Long)[] _workout, _deal; Label? _deals; readonly Label _dealName, _dealText, _dealDoes, _contract, _plan, _planText, _blocks, _pays, _form, _bests, _rides;

    public PageScreen(Stage stage, Play play)
    {
        _play = play; play.Page = Press; _on = stage.Screen(20, "Hud", "Rider"); _on.Shown = false;
        var w = Ui.Window(_on, "page", null, out _); var tabs = Ui.Box(w, "tabs");
        for (int i = 0; i < Tabs; i++) { _tab[i] = Ui.Box(tabs, "tab"); Ui.Text(_tab[i], "tab-text", s_tabs[i]); _body[i] = Ui.Box(w, "page-row"); }
        _keys = Ui.Text(w, "page-keys", "Lean or press the arrows to look about        Enter: next page        Tab: back to the road");
        Element Part(int page, string classes) => Ui.Box(_body[page], "page-part " + classes);
        (Element, Label, Label) Row(Element to, string classes = "") { var l = Ui.Box(to, "page-line " + classes); return (l, Ui.Text(l, "page-name"), Ui.Text(l, "page-value")); }

        var grid = Part(0, "grid"); Element? row = null;
        for (int i = 0; i < Levels.Count; i++)
        {
            if (i % Columns == 0) row = Ui.Box(grid, "grid-row");
            var t = Ui.Box(row, "skill"); Ui.Box(Ui.Box(t, "learn-ring"), "sign sign-" + ((Skill)i).ToString().ToLowerInvariant()); var words = Ui.Box(t, "skill-words"); var top = Ui.Box(words, "learn-top"); Ui.Text(top, "skill-name", ((Skill)i).ToString());
            _skill[i] = (t, Ui.Text(top, "learn-level"), new("bar-learn")); words.Add(_skill[i].Part);
        }
        _total = Ui.Text(Ui.Box(row, "skill skill-total"), "page-total");
        var one = Part(0, "one"); var head = Ui.Box(one, "one-head"); _sign = Ui.Box(Ui.Box(head, "one-ring"), "sign"); var title = Ui.Box(head, "one-title"); _name = Ui.Text(title, "one-name"); _level = Ui.Text(title, "one-level");
        _part = new("bar-learn one-bar"); one.Add(_part); _left = Ui.Text(one, "page-text"); Ui.Text(one, "page-head", "Next"); _brings = Ui.Text(one, "one-brings"); _also = Ui.Text(one, "page-text");
        var table = Ui.Box(one, "one-table"); var names = Ui.Box(table, "one-line"); Ui.Text(names, "one-what page-head", "What a level does"); Ui.Text(names, "one-now page-head", "Now"); Ui.Text(names, "one-next page-head", "Next");
        for (int i = 0; i < _numbers.Length; i++) { var l = Ui.Box(table, "one-line"); _numbers[i] = (Ui.Text(l, "one-what"), Ui.Text(l, "one-now"), Ui.Text(l, "one-next")); }

        var worn = Part(1, "worn");
        for (int i = 0; i < 12; i++) { if (i % 3 == 0) Ui.Text(worn, "page-head", i == 9 ? "The bike" : ((Style)(i / 3)) + ": " + Play.StyleHow((Style)(i / 3))); _gear[i] = Row(worn, "pick"); }
        var next = Part(1, "gear-next"); _gearName = Ui.Text(next, "one-name"); _gearText = Ui.Text(next, "gear-text"); _seals = Ui.Text(next, "page-text");
        var bags = Part(1, "bags"); _load = Ui.Text(bags, "page-head"); for (int i = 0; i < _bag.Length; i++) _bag[i] = Ui.Text(bags, "bag-line");

        var quests = Part(2, "quests"); Ui.Text(quests, "page-head", "Quests"); for (int i = 0; i < _quest.Length; i++) _quest[i] = (Ui.Text(quests, "quest-name"), Ui.Text(quests, "quest-text")); _questsDone = Ui.Text(quests, "page-text");
        var chapters = Part(2, "chapters"); Ui.Text(chapters, "page-head", "Diaries"); _chapters = [.. play.Game.Diaries!.All.Select(c => { var r = Row(chapters, "pick"); r.Item2.Text = $"{Low(c.Area)}, {Chapter.Kinds[c.Kind]}"; return r; })];
        var errands = Part(2, "errands"); _chapter = Ui.Text(errands, "one-name"); _boon = Ui.Text(errands, "one-brings"); for (int i = 0; i < _errand.Length; i++) { var l = Ui.Box(errands, "errand"); _errand[i] = (Ui.Text(l, "errand-says"), Ui.Text(l, "errand-have")); }

        var pages = Part(3, "log-pages"); _logDone = Ui.Text(pages, "page-head"); for (int i = 0; i < _pages.Length; i++) { _pages[i] = Row(pages, "pick"); _pages[i].Name.Text = Log.Pages[i].Name; }
        var things = Part(3, "log-things"); _logName = Ui.Text(things, "one-name"); _logNext = Ui.Text(things, "page-text"); var columns = Ui.Box(things, "log-columns");
        Element? column = null; for (int i = 0; i < _entry.Length; i++) { if (i % 20 == 0) column = Ui.Box(columns, "log-column"); _entry[i] = Ui.Text(column, "entry"); }

        var deals = Part(Bounties, "workouts"); _deal = new (Element, Label, Label)[s_stances.Length + Bounty.List.Length + Bounty.Blocks];
        for (int i = 0; i < _deal.Length; i++) { if (i == 0) Ui.Text(deals, "page-head", "What a won fight teaches"); if (i == s_stances.Length) _deals = Ui.Text(deals, "page-head"); _deal[i] = Row(deals, "pick"); }
        var deal = Part(Bounties, "plan"); _dealName = Ui.Text(deal, "one-name"); _dealText = Ui.Text(deal, "gear-text"); _dealDoes = Ui.Text(deal, "one-brings");
        var hired = Part(Bounties, "form"); Ui.Text(hired, "page-head", "Your contract"); _contract = Ui.Text(hired, "gear-text");

        var list = Part(Trainer, "workouts"); Ui.Text(list, "page-head", "Workouts"); _workout = [.. play.Training.All.Select(x => { var r = Row(list, "pick"); (r.Item2.Text, r.Item3.Text) = (x.Name, $"{x.Seconds / 60:0} min"); return r; })];
        var plan = Part(Trainer, "plan"); _plan = Ui.Text(plan, "one-name"); _planText = Ui.Text(plan, "page-text"); Ui.Text(plan, "page-head", "What you ride"); _blocks = Ui.Text(plan, "gear-text"); _pays = Ui.Text(plan, "one-brings");
        var mine = Part(Trainer, "form"); Ui.Text(mine, "page-head", "Your legs"); _form = Ui.Text(mine, "gear-text"); Ui.Text(mine, "page-head", "Best power"); _bests = Ui.Text(mine, "gear-text"); Ui.Text(mine, "page-head", "Last rides"); _rides = Ui.Text(mine, "gear-text");
    }
    static string Low(string s) => char.ToUpperInvariant(s[0]) + s[1..];

    public void Open(int tab) => (_now, _next) = (tab, 0);

    /// <summary>What the rider pressed while the pages are open: true if it was meant for them.</summary>
    public bool Press(Press press)
    {
        int most = _now switch { 0 => Levels.Count, 1 => 12, 2 => _chapters.Length, 3 => _pages.Length, Bounties => _deal.Length, _ => _workout.Length }, wide = _now == 0 ? Columns : 1;
        switch (press)
        {
            case Rider.Bike.Press.Ok when _now == Trainer: var t = _play.Training; if (t.Run != null) t.Leave(); else t.Begin(t.All[_at[Trainer]]); _play.Sheet = false; break;
            case Rider.Bike.Press.Ok when _now == Bounties && Take(_at[Bounties]): break;
            case Rider.Bike.Press.Ok: if (++_now == Trainer) _at[Trainer] = Math.Max(0, _play.Training.All.ToList().IndexOf(_play.Training.Today)); break;
            case Rider.Bike.Press.Left: _at[_now] = (_at[_now] + most - 1) % most; break;
            case Rider.Bike.Press.Right: _at[_now] = (_at[_now] + 1) % most; break;
            case Rider.Bike.Press.Up: if (_at[_now] >= wide) _at[_now] -= wide; break;
            case Rider.Bike.Press.Down or Rider.Bike.Press.UTurn: if (_at[_now] + wide < most) _at[_now] += wide; break;
            default: return false;
        }
        _next = 0;
        return true;
    }

    public void Frame()
    {
        _on.Shown = _play.Sheet; if (!_play.Sheet && _now == Trainer) _now = 0;       // Enter means something else on the last page, so it is never the one that opens
        if (!_play.Sheet || _play.Time < _next && _play.Time > _next - 1) return;
        _next = _play.Time + 0.5;
        for (int i = 0; i < Tabs; i++) { Ui.On(_tab[i], "on", i == _now); Ui.On(_body[i], "gone", i != _now); }
        _keys.Text = "Lean or press the arrows to look about        Enter: next page        Tab: back to the road";
        switch (_now) { case 0: Skills(); break; case 1: Gear(); break; case 2: Quests(); break; case 3: Collection(); break; case Bounties: Deals(); break; default: Trains(); break; }
    }

    void Skills()
    {
        var h = _play.Hero; int at = _at[0];
        for (int i = 0; i < Levels.Count; i++) { _skill[i].Level.Text = Ui.Number(h[(Skill)i]); _skill[i].Part.Set((float)Levels.Part(h.Points[i])); Ui.On(_skill[i].Tile, "on", i == at); }
        _total.Text = $"{h.Total} together";
        var s = (Skill)at; int level = h[s]; for (int i = 0; i < Levels.Count; i++) Ui.On(_sign, "sign-" + ((Skill)i).ToString().ToLowerInvariant(), i == at);
        _name.Text = s.ToString(); _level.Text = $"Level {level} of {Levels.Most}"; _part.Set((float)Levels.Part(h.Points[at]));
        _left.Text = level == Levels.Most ? $"{h.Points[at]:#,0} points" : $"{Levels.Total(level + 1) - h.Points[at]:#,0} points to level {level + 1}, about {MathF.Max(1, (float)(Levels.Minutes(level) * (1 - Levels.Part(h.Points[at])))):0} minutes of riding for it";
        var (when, what) = Unlocks.Next(h, s); _brings.Text = when > 0 ? $"Level {when}: {what}" : "Nothing left to learn";
        _also.Text = when > level + 1 ? $"Level {level + 1}: {string.Join(". ", Unlocks.At(s, level + 1).Take(2))}" : "";
        var rows = Unlocks.Numbers(h, s);
        for (int i = 0; i < _numbers.Length; i++) (_numbers[i].Name.Text, _numbers[i].Now.Text, _numbers[i].Next.Text) = i < rows.Count ? rows[i] : ("", "", "");
    }

    void Gear()
    {
        var h = _play.Hero;
        static (Slot Slot, Style Style) At(int i) => i >= 9 ? ((Slot)(i - 6), Style.Melee) : ((Slot)(i % 3), (Style)(i / 3));
        for (int i = 0; i < 12; i++)
        {
            var (slot, style) = At(i); var g = h.Worn[(int)style, (int)slot];
            _gear[i].Name.Text = g?.Name ?? $"No {slot.ToString().ToLowerInvariant()} yet"; _gear[i].Power.Text = g == null ? "" : $"{g.Value.Power:0}"; Ui.On(_gear[i].Row, "on", i == _at[1]); Ui.On(_gear[i].Row, "none", g == null);
        }
        {
            var (slot, style) = At(_at[1]); var g = h.Worn[(int)style, (int)slot]; int tier = g is { } has ? has.Tier + 1 : 0;
            if (tier >= Tiers.All.Length) (_gearName.Text, _gearText.Text) = (g!.Value.Name, "There is nothing better than this.");
            else
            {
                var to = new Gear(slot, tier, style); var (parts, skill) = Jobs.Recipe(to); var gate = slot switch { Slot.Weapon => Hero.Gate(style), Slot.Body or Slot.Helm => Skill.Defence, _ => Skill.Agility };
                string Tick(bool ok, string what) => (ok ? "Done: " : "Still: ") + what;
                var all = new List<string> { Tick(h[gate] >= Tiers.All[tier].Level, $"{gate} {Tiers.All[tier].Level} to wear it (you have {h[gate]})"), Tick(h[skill] >= Jobs.Makes(to), $"{skill} {Jobs.Makes(to)} to make it (you have {h[skill]})") };
                if (Tiers.Seals(tier) > 0) all.Add(Tick(h.Seals >= Tiers.Seals(tier), $"{Tiers.Seals(tier)} seals (you have {h.Seals})"));
                foreach (var (item, n) in parts) all.Add(Tick(h.Has(item) >= n, $"{n} {Items.Of(item).Name.ToLowerInvariant()} (you have {h.Has(item)})"));
                (_gearName.Text, _gearText.Text) = (to.Name, $"Power {to.Power:0}{(g is { } old ? $", {to.Power - old.Power:0} more than now" : "")}\n\n" + string.Join("\n", all));
            }
        }
        var boss = Foes.List.FirstOrDefault(f => f.Seal == h.Seals + 1);
        _seals.Text = boss == null ? "All eight seals are yours." : $"Seal {boss.Seal} of 8 is held by {boss.Name}, fighting level {boss.Level}. {boss.Weak} hurts most. Yours is {(int)h.Best}.";
        _load.Text = $"Bags: {h.Load:0.0} of {h.Room:0} kg";
        var bag = h.Bag.Where(b => b.Value > 0).OrderByDescending(b => Items.Of(b.Key).Weight * b.Value).Take(_bag.Length).ToArray();
        for (int i = 0; i < _bag.Length; i++) _bag[i].Text = i < bag.Length ? $"{bag[i].Value:#,0}  {Items.Of(bag[i].Key).Name}" : "";
    }

    void Quests()
    {
        var h = _play.Hero; var j = _play.Game.Journal; int n = 0;
        void Put(string name, string text) { if (n < _quest.Length) (_quest[n].Name.Text, _quest[n++].Text.Text) = (name, text); }
        foreach (var (q, s, _) in j.Running) Put(q.Name, s.Short);
        foreach (var q in j.Offers.Where(q => !h.Quests.ContainsKey(q.Id)).Take(3)) Put(q.Name, $"{q.Giver} has something to ask you");
        if (j.Lacks is { } l) Put(l.Quest.Name, $"Opens at {l.Skill} {l.Level}, you have {h[l.Skill]}");
        while (n < _quest.Length) Put("", "");
        _questsDone.Text = $"{h.Quests.Count(q => q.Value < 0)} of {j.All.Count} done.  {h.Metres / 1000:0.0} km, {h.Climbed:0} m up, {h.Seconds / 3600:0.0} hours, {h.Killed.Values.Sum():#,0} foes.";
        int quests = h.Quests.Count(q => q.Value < 0);
        for (int i = 0; i < _chapters.Length; i++)
        {
            var c = _play.Game.Diaries!.All[i]; int have = c.Errands.Count(e => Diaries.State(h, c, e, quests).Done); _chapters[i].Have.Text = Diaries.Done(h, c) ? "All" : $"{have}/{c.Errands.Length}";
            Ui.On(_chapters[i].Row, "on", i == _at[2]); Ui.On(_chapters[i].Row, "none", have == 0);
        }
        var page = _play.Game.Diaries!.All[_at[2]]; _chapter.Text = page.Title; _boon.Text = "All of it: " + page.Does;
        for (int i = 0; i < _errand.Length; i++)
        {
            if (i >= page.Errands.Length) { (_errand[i].Says.Text, _errand[i].Have.Text) = ("", ""); continue; }
            var (have, of, done) = Diaries.State(h, page, page.Errands[i], quests); _errand[i].Says.Text = page.Errands[i].Says; _errand[i].Have.Text = done ? "Done" : of > 1 ? $"{have}/{of}" : ""; Ui.On(_errand[i].Says, "done", done);
        }
    }

    void Collection()
    {
        var h = _play.Hero; var (have, all) = Log.Done(h); int rank = Log.RankOf(h);
        _logDone.Text = $"{have} of {all}" + (rank > 0 ? ", " + Log.Ranks[rank - 1].Title : "");
        for (int i = 0; i < _pages.Length; i++) { var (n, of) = Log.Done(h, Log.Pages[i]); _pages[i].Have.Text = $"{n}/{of}"; Ui.On(_pages[i].Row, "on", i == _at[3]); Ui.On(_pages[i].Row, "none", n == 0); }
        var page = Log.Pages[_at[3]]; var first = page.Entries.FirstOrDefault(e => !h.Got.Contains(e.Id)); _logName.Text = page.Name; _logNext.Text = first == null ? "Complete" : $"Still missing, for one: {first.Name}. {first.How}";
        // what has been found stands first; a long page shows as much as fits
        var list = page.Entries.OrderBy(e => !h.Got.Contains(e.Id)).Take(_entry.Length).ToArray();
        for (int i = 0; i < _entry.Length; i++) { _entry[i].Text = i < list.Length ? list[i].Name : ""; Ui.On(_entry[i], "got", i < list.Length && h.Got.Contains(list[i].Id)); }
    }

    static readonly (Stance Stance, string Name, string Says)[] s_stances =
    [
        (Stance.Balanced, "Whatever is behind", "Each fight teaches the one of Attack, Strength and Defence that is furthest behind. You never have to think about it."), (Stance.Accurate, "Attack", "Swords teach Attack: more damage, and better swords to hold."),
        (Stance.Aggressive, "Strength", "Swords teach Strength: harder hits."), (Stance.Defensive, "Defence", "Swords teach Defence. Bows and staffs teach half of it: smaller bites, and better armour to wear."),
    ];
    string? Unwanted(int i) => Bounty.Blocked(_play.Hero).ElementAtOrDefault(i - s_stances.Length - Bounty.List.Length);
    /// <summary>Enter on the bounty page.</summary>
    /// <returns>False when there is nothing to take here, and Enter goes on to the next page.</returns>
    bool Take(int i)
    {
        var h = _play.Hero; int offer = i - s_stances.Length; _next = 0;
        if (offer < 0) { if (h.Stance == s_stances[i].Stance) return false; h.Stance = s_stances[i].Stance; return true; }
        if (offer >= Bounty.List.Length) return Unwanted(i) is { } foe && Bounty.Unblock(h, foe);
        var o = Bounty.List[offer]; if (!Bounty.Buy(h, o.Id, o.OnFoe ? h.Contract : null)) return false;
        _play.Note($"{o.Name}: yours", 1); _play.Keep(); return true;
    }

    void Deals()
    {
        var h = _play.Hero; int at = _at[Bounties], points = Bounty.Points(h); _deals!.Text = $"For contract points, you have {points}";
        string? hired = h.Contract is { } c ? Foes.Of(c).Name : null;
        for (int i = 0; i < _deal.Length; i++)
        {
            int k = i - s_stances.Length; string name, value; bool dim = false;
            if (k < 0) (name, value) = (s_stances[i].Name, h.Stance == s_stances[i].Stance ? "Chosen" : "");
            else if (k < Bounty.List.Length) { var o = Bounty.List[k]; bool has = !o.Again && Bounty.Has(h, o.Id); (name, value) = (o.Name, has ? "Yours" : $"{o.Price}"); dim = !has && !Bounty.May(h, o.Id, h.Contract); }
            else { name = Unwanted(i) is { } no ? $"Never: {Foes.Of(no).Name}" : ""; value = ""; }
            (_deal[i].Name.Text, _deal[i].Long.Text) = (name, value); Ui.On(_deal[i].Row, "on", i == at); Ui.On(_deal[i].Row, "none", dim);
        }
        int n = at - s_stances.Length; bool can = false;
        if (n < 0) { (_dealName.Text, _dealText.Text) = (s_stances[at].Name, s_stances[at].Says); can = h.Stance != s_stances[at].Stance; _dealDoes.Text = can ? "" : "This is how you fight now."; }
        else if (n < Bounty.List.Length)
        {
            var o = Bounty.List[n]; can = Bounty.May(h, o.Id, h.Contract);
            (_dealName.Text, _dealText.Text) = (o.Name, o.Does + (o.OnFoe ? hired == null ? "\n\nIt is about the foe of your contract, and you have none now." : $"\n\nIt would be about your contract's foe: {hired}." : ""));
            _dealDoes.Text = !o.Again && Bounty.Has(h, o.Id) ? "Yours for good." : points < o.Price ? $"{o.Price - points} points to go." : $"Costs {o.Price} of your {points} points.";
        }
        else (_dealName.Text, _dealText.Text, _dealDoes.Text, can) = Unwanted(at) is { } foe ? (Foes.Of(foe).Name, "Never named in a contract. Take it off the list for nothing.", "", true) : ("Nobody", "Who gets a restraining order stands here.", "", false);
        int next = Bounty.Contracts(h) + 1;
        _contract.Text = (hired != null ? $"{h.ContractLeft} more of {hired}. It pays {Bounty.Pays(Foes.Of(h.Contract!), next, Bounty.Has(h, "long"))} points." : "None. The bounty clerk has one for you.") + $"\n\nFinished: {Bounty.Contracts(h)}. Every fifth pays three times, every tenth five times.";
        _keys.Text = $"Enter: {(can ? n < 0 ? "fight like this" : "take it" : "next page")}        Lean or press the arrows to look about        Tab: back to the road";
    }

    void Trains()
    {
        var t = _play.Training; var w = t.All[_at[Trainer]]; var now = _play.Now; float ftp = _play.Bike.Rider.FtpInUse; var today = t.Today;
        for (int i = 0; i < _workout.Length; i++) Ui.On(_workout[i].Row, "on", i == _at[Trainer]);
        _plan.Text = w.Name; _planText.Text = w.About + (w == today ? " Today's idea for you." : ""); _blocks.Text = string.Join("\n", Training.Told(w, ftp, now.OnFoot));
        _pays.Text = $"Ridden as asked it is worth {w.Seconds / 60 * Training.Pays:0} minutes of lessons in {string.Join(" and ", Training.Lessons)}, on top of the ride.";
        var form = t.Records.FormOn(DateTime.Today); int weeks = t.Records.WeeksInARow(DateTime.Today);
        _form.Text = $"One hour: {(_play.Bike.Rider.Ftp > 0 ? "about" : "a careful guess is")} {ftp:0} watts" + (t.Records.Rides.Count == 0 ? "" : $"\nBuilt up {form.Built:0}, tired {form.Tired:0}: {(form.Freshness < -20 ? "take it easy" : form.Freshness > 8 ? "fresh" : "in training")}") + (weeks > 1 ? $"\n{weeks} weeks in a row" : "");
        var best = t.Records.Best(); var told = new[] { 5, 60, 300, 1200, 3600 }.Select(s => (s, W: best[Array.IndexOf(Records.Spans, s)])).Where(b => b.W > 0).Select(b => $"{Training.Span(b.s)}: {b.W:0} watts"); _bests.Text = best.Max() > 0 ? string.Join("\n", told) : "After your first ride on the trainer.";
        _rides.Text = t.Records.Rides.Count == 0 ? "Each ride on the trainer becomes a file here, for Strava and the like." : string.Join("\n", t.Records.Rides.TakeLast(4).Reverse().Select(r => $"{r.Day.ToLocalTime():d MMM}: {r.Seconds / 60} min, {r.Metres / 1000:0.0} km, {r.Watts:0} watts"));
        _keys.Text = (t.Run != null ? "Enter: stop the workout" : "Enter: ride it") + "        Lean or press the arrows to choose        Tab: back to the road";
    }
}
