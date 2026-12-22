using Rider.Rules;
namespace Rider.Tests;

/// <summary>Plays the whole game, ride by ride, by the real rules. What it says about hours is what the numbers really give, not what they were meant to.</summary>
sealed class Pace(Person who, IReadOnlyDictionary<string, Quest> quests, Clues clues, float minutes, int seed, Style style = Style.Melee)
{
    public readonly Hero Hero = new() { Style = style };
    public readonly List<(double Hours, string What)> Diary = [];
    public readonly Dictionary<string, double> Spent = [];
    public readonly Dictionary<string, int> LostTo = [];
    public int Rides, Lost, Fought, Tried, Bought; public long Earned, Paid;
    public double Hours => Hero.Seconds / 3600;
    public double Hard, All;
    Adventure _a = null!; int _seal; double _tired; string _at = "";

    void Fresh() { _a = new(Hero, quests, (ulong)(seed * 1000 + Rides), clues); Rides++; }
    /// <summary>One tick; when the evening is over it ends with three minutes of easy legs and the next one begins.</summary>
    void Tick(string at)
    {
        var p = who.Next(_a);
        float speed = 7.5f * MathF.Cbrt(MathF.Max(p.Effort, 0.05f) / 0.75f) * Hero.Roll;
        bool rides = _a.Doing is Doing.Riding or Doing.Hunted;
        _a.Step(p, speed * Ride.Dt, rides ? speed * 0.008f * Ride.Dt : 0);
        Spent[at] = Spent.GetValueOrDefault(at) + Ride.Dt / 3600.0;
        foreach (var e in _a.News) if (e.What == What.Lost) { Lost++; Fought++; LostTo[e.Who] = LostTo.GetValueOrDefault(e.Who) + 1; } else if (e.What == What.Won) Fought++;
        if (Hero.Seals > _seal) { _seal = Hero.Seals; Diary.Add((Hours, $"seal {_seal}, {Foes.List.First(f => f.Seal == _seal).Name} (style {Hero.Fights(style):0}, Defence {Hero[Skill.Defence]}, Hitpoints {Hero[Skill.Hitpoints]}, combat {Hero.Combat}, total {Hero.Total}, {Hero.Has("coins")} coins)")); }
        if (_a.Session.Seconds > minutes * 60 && _a.Doing is Doing.Riding or Doing.Working && _a.Session.Seconds > minutes * 60)
        {
            Hard += _a.Session.Hard; All += _a.Session.Seconds;
            Hero.Seconds += 180; Spent["cool down"] = Spent.GetValueOrDefault("cool down") + 0.05;
            Fresh();
        }
    }
    void Travel(double seconds, int depth = 0) { _a.Leave(); _a.Depth = depth; for (double t = 0; t < seconds;) { bool rides = _a.Doing == Doing.Riding; Tick("on the road"); if (rides) t += Ride.Dt; } }
    void Home() { Travel(100, _a.Depth); _a.Depth = 0; _a.PutAway(); _a.Pack(); }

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
        // whoever learns three things with one sword learns what is furthest behind; armour may lag a little
        Hero.Style = _a.Doing == Doing.Riding ? _style : Hero.Style;
        int d = Hero[Skill.Defence] + 2;
        Hero.Stance = _style != Style.Melee ? d < Hero[Hero.Of(_style)] ? Stance.Defensive : Stance.Accurate
            : d < Math.Min(Hero[Skill.Attack], Hero[Skill.Strength]) ? Stance.Defensive : Hero[Skill.Attack] <= Hero[Skill.Strength] ? Stance.Accurate : Stance.Aggressive;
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
            // nobody only fights and mines: now and then ten minutes of whatever they know least of the rest
            if (turn % 10 == 5) { Train(new[] { Skill.Fishing, Skill.Herblore, Skill.Firemaking, Skill.Fletching, Skill.Cooking, Skill.Thieving, Skill.Prayer, Skill.Crafting, Skill.Runecraft }.MinBy(s => Hero[s])); continue; }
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
                if (Exchange.Left(Hero, want) && Hero.Has("coins") > 2 * Exchange.Ask(want)) { Paid += Exchange.Ask(want); Exchange.Buy(Hero, want); Bought++; continue; }
                var (parts, skill) = Jobs.Recipe(want);
                if (Hero[skill] < Tiers.All[t].Level) { Train(skill); busy = true; break; }
                var lack = parts.Where(p => Hero.Has(p.Item) < p.Count).ToArray();
                if (lack.Length == 0) { if (!Hero.Make(want)) throw new InvalidOperationException(want.Name); continue; }
                foreach (var (item, n) in lack) if (Get(item, n)) { busy = true; break; }
                if (busy) break;
            }
            if (busy) continue;
            // ready for the gate? They try once they are near it, warm and with a drink, and again after a while when it went wrong
            float par = Fight.Par(next.Level);
            if (Hero.Attack >= par * 0.9f && Hero.Defence >= par * 0.8f && Hours > _tired)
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
            if (item.StartsWith("herb") && Hero[Skill.Herblore] >= i.Level || item.StartsWith("raw") || item.StartsWith("fish") || !old && !useless) continue;
            int spare = n - (useless ? 0 : 80); if (spare < 10) continue;       // some of the old metal is what the next levels are learned on
            Exchange.Sell(Hero, item, spare); Earned += (long)Exchange.Bid(item) * spare;
        }
    }

    /// <summary>Goes on until every skill is this good. The hours it took.</summary>
    public double Everything(int level, double most)
    {
        double from = Hours;
        while (Hours < most && Enum.GetValues<Skill>().Where(s => Hero[s] < level).OrderBy(s => Hero[s]).FirstOrDefault((Skill)255) is var s && s != (Skill)255)
        {
            if (Items.Meals.Sum(Hero.Has) < 12) { int t = Tiers.For(Math.Min(Hero[Skill.Fishing], Hero[Skill.Cooking])); if (Hero.Has("fish" + t) < 8) Get("fish" + t, 24); else { Do(Jobs.Of("cookfish" + t), 0, 420); _a.Pack(); } continue; }
            // a weapon for the styles they never cared about, as good as the level allows
            foreach (var other in Enum.GetValues<Style>()) for (int t = Tiers.For(Hero[Hero.Gate(other)]); t > 0; t--) { var g = new Gear(Slot.Weapon, t, other); if (Hero.Owned.Any(o => o.Slot == Slot.Weapon && o.Style == other && o.Tier >= t)) break; if (Exchange.Left(Hero, g)) { Paid += Exchange.Ask(g); Exchange.Buy(Hero, g); break; } }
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
