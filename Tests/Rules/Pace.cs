using Rider.Rules;
namespace Rider.Tests;

/// <summary>Plays the whole game, ride by ride, by the real rules. What it says about hours is what the numbers really give, not what they were meant to.</summary>
sealed class Pace(Person who, IReadOnlyDictionary<string, Quest> quests, float minutes, int seed)
{
    public readonly Hero Hero = new();
    public readonly List<(double Hours, string What)> Diary = [];
    public readonly Dictionary<string, double> Spent = [];
    public int Rides, Lost, Tried;
    public double Hours => Hero.Seconds / 3600;
    public double Hard, All;
    Adventure _a = null!; int _seal; double _tired;

    void Fresh() { _a = new(Hero, quests, (ulong)(seed * 1000 + Rides)); Rides++; }
    /// <summary>One tick; when the evening is over it ends with three minutes of easy legs and the next one begins.</summary>
    void Tick(string at)
    {
        var p = who.Next(_a);
        float speed = 7.5f * MathF.Cbrt(MathF.Max(p.Effort, 0.05f) / 0.75f) * Hero.Roll;
        bool rides = _a.Doing is Doing.Riding or Doing.Hunted;
        _a.Step(p, speed * Ride.Dt, rides ? speed * 0.008f * Ride.Dt : 0);
        Spent[at] = Spent.GetValueOrDefault(at) + Ride.Dt / 3600.0;
        foreach (var e in _a.News) if (e.What == What.Lost) Lost++;
        if (Hero.Seals > _seal) { _seal = Hero.Seals; Diary.Add((Hours, $"seal {_seal}, {Foes.List.First(f => f.Seal == _seal).Name} (levels {Hero[Hero.Of(Hero.Style)]}/{Hero[Skill.Defence]}/{Hero[Skill.Hitpoints]}, total {Hero.Total})")); }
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

    bool Hunt(Foe f, double seconds, bool boss = false)
    {
        int depth = f.Level < 20 || !boss && f.Level < 40 ? 0 : Math.Min(56, f.Level * 2 / 3);
        if (Hero.Bag.Where(i => i.Key.StartsWith("food")).Sum(i => i.Value) < 4) Home();
        Travel(60 + depth * 4, depth);
        double until = Hero.Seconds + seconds; bool won = false;
        int start = Hero.Killed.GetValueOrDefault(f.Id);
        while (Hero.Seconds < until && !won)
        {
            if (_a.Doing == Doing.Riding) { Travel(7, depth); if (_a.Doing == Doing.Riding && !_a.Begin(f)) break; }
            bool fights = _a.Fight?.Foe == f;
            Tick(boss ? "bosses" : "fighting");
            if (_a.Doing == Doing.Down && fights && boss) break;
            if (boss && Hero.Killed.GetValueOrDefault(f.Id) > start) won = true;
            if (Hero.Bag.Where(i => i.Key.StartsWith("food")).Sum(i => i.Value) == 0 && _a.Doing == Doing.Riding && !boss) break;
        }
        while (_a.Doing is Doing.Down or Doing.Hunted or Doing.Fighting) Tick("fighting");
        Home();
        return won;
    }

    static Job Best(Hero h, string kind) { for (int t = 7; t >= 0; t--) { var j = Jobs.Of(kind + t); if (h[j.Skill] >= j.Level) return j; } return Jobs.Of(kind + 0); }

    public void Play(double most, int goal = 8)
    {
        Fresh();
        int turn = 0;
        while (Hours < most && Hero.Seals < goal)
        {
            turn++;
            Hero.Style = Style.Melee;
            if (turn % 3 == 0 && Hero.Contract == null) _a.NewContract();
            var next = Foes.List.First(f => f.Seal == Hero.Seals + 1);
            // food first
            int meals = Enumerable.Range(0, 8).Sum(t => Hero.Has("food" + t));
            if (meals < 24)
            {
                bool cooked = false;
                for (int t = Tiers.For(Hero[Skill.Cooking]); t >= 0 && !cooked; t--) if (Hero.Has("raw" + t) > 3) { Do(Jobs.Of("cook" + t), 0, 420); cooked = true; }
                if (cooked) { _a.Pack(); continue; }
            }
            // gear that could be worn or nearly
            int tier = Math.Min(7, Tiers.For(Math.Max(Hero[Skill.Strength], 1) + 1));
            while (Tiers.Seals(tier) > Hero.Seals) tier--;
            Gear? lack = null;
            for (int t = tier; t > 0 && lack == null; t = 0) foreach (var slot in Enum.GetValues<Slot>()) { var g = new Gear(slot, t); if (!Hero.Owned.Any(o => o.Slot == slot && (slot >= Slot.Frame || o.Style == Style.Melee) && o.Tier >= t)) { lack = g; break; } }
            if (lack is { } want)
            {
                int level = Tiers.All[want.Tier].Level;
                if (Hero[Skill.Mining] < level) { Do(Best(Hero, "mine"), 0, 600); continue; }
                if (Hero[Skill.Smithing] < level) { var s = Best(Hero, "smelt"); if (Hero.Has(s.In[0].Item) < 8) { Do(Jobs.Of("mine" + s.Id[^1]), 24, 900); continue; } Do(s, 0, 600); continue; }
                bool did = false;
                foreach (var (item, n) in Jobs.Recipe(want).In)
                {
                    int need = n - Hero.Has(item); if (need <= 0) continue;
                    did = true;
                    if (item.StartsWith("bar")) { int ore = need * 2 - Hero.Has("ore" + want.Tier); if (ore > 0) Do(Jobs.Of("mine" + want.Tier), ore, 1200); else Do(Jobs.Of("smelt" + want.Tier), need, 1200); }
                    else if (Hero[Skill.Woodcutting] < level) Do(Best(Hero, "chop"), 0, 600); else Do(Jobs.Of("chop" + want.Tier), need, 1200);
                    break;
                }
                if (!did && !Hero.Make(want)) throw new InvalidOperationException(want.Name);
                continue;
            }
            // ready for the gate? They try once they are near it, and again after a while when it went wrong
            float par = Fight.Par(next.Level);
            if (Hero.Attack >= par * 0.9f && Hero.Defence >= par * 0.8f && Hours > _tired) { Tried++; if (!Hunt(next, 1500, true)) _tired = Hours + 1; continue; }
            int own = Hero[Skill.Strength];
            var foe = Hero.Contract is { } c ? Foes.Of(c) : Foes.List.Where(f => !f.Boss && f.Level <= own + 4).MaxBy(f => f.Level)!;
            Hunt(foe, 720);
            if (turn % 6 == 0) { for (int k = 2; k >= 0; k--) if (Hero.Has(new[] { "bones", "big_bones", "dragon_bones" }[k]) > 5 && Hero[Skill.Prayer] >= Jobs.Of("bury" + k).Level) { Do(Jobs.Of("bury" + k), 0, 300); break; } }
        }
    }
}
