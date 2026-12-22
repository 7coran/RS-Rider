namespace Rider.Rules;

public enum Doing : byte { Riding, Working, Fighting, Hunted, Down }
public enum What : byte { Made, Level, Ran_Out, Blow, Won, Lost, Seal, Drop, Hunted, Escaped, Caught, QuestStep, QuestDone, Contract, Enough, Full }
/// <summary>Something happened. The picture, the sound and the words over the road are made from these.</summary>
public readonly record struct Event(What What, string Who = "", int Count = 0, Told Told = Told.Nothing, Quest? Quest = null, Step? Step = null, Skill Skill = default);

/// <summary>
/// One rider's game, a tick at a time. It knows no roads and no positions: whoever draws the world says where the rider is (a place's name, how deep in the
/// Wilderness, metres ridden and climbed). The same pedalling always gives the same game.
/// </summary>
public sealed class Adventure
{
    public readonly Hero Hero; public readonly Journal Journal;
    public readonly Session Session = new();
    public Doing Doing { get; private set; }
    public Work? Work { get; private set; }
    public Fight? Fight { get; private set; }
    public Chase? Chase { get; private set; }
    /// <summary>Wilderness depth, 0 outside of it to 56 at the far end.</summary>
    public int Depth;
    /// <summary>0.85, 1 or 1.1, as chosen by the rider.</summary>
    public float Hard = 1;
    /// <summary>Eats by itself when it gets tight, for whoever wants their hands on the bars.</summary>
    public bool EatsAlone = true;
    public float Down;
    public readonly List<Event> News = [];
    ulong _dice; bool _toldEnough; double _calm; float _fromClimb;

    public Adventure(Hero hero, IReadOnlyDictionary<string, Quest> quests, ulong seed) => (Hero, Journal, _dice) = (hero, new(hero, quests), seed * 2 + 1);

    float Roll() { _dice ^= _dice << 13; _dice ^= _dice >> 7; _dice ^= _dice << 17; return (_dice >> 40) / (float)(1 << 24); }

    public bool MayFight(Foe f) => Hero.Seals >= f.Needs;
    public bool Begin(Foe f)
    {
        if (!MayFight(f) || Doing is Doing.Down or Doing.Fighting) return false;
        Leave();
        Take(f);
        return true;
    }
    void Take(Foe f)
    {
        int best = -1, food = 0;
        for (int t = 7; t >= 0 && best < 0; t--) if ((food = Hero.Bag.GetValueOrDefault("food" + t)) > 0) best = t;
        _food = "food" + Math.Max(best, 0);
        Fight = new(f, Hero.Style, Hero.Attack, Hero.Defence + Hero[Skill.Prayer] * 0.15f, Hero[Skill.Hitpoints], food, Items.Of(_food).Heals, (_dice = _dice * 6364136223846793005 + 1) >> 8, Grudge(f));
        Doing = Doing.Fighting;
    }
    string _food = "food0";
    /// <summary>Every fight lost to a boss makes the next a little easier, until it falls.</summary>
    public float Grudge(Foe f) => f.Boss ? MathF.Min(Fight.GrudgeMost, Fight.GrudgeEach * Hero.Counts.GetValueOrDefault("grudge " + f.Id)) : 0;

    public bool Begin(Job j)
    {
        if (Hero[j.Skill] < j.Level || Doing is Doing.Down or Doing.Fighting or Doing.Hunted) return false;
        Work = new(j, Ways.Of(j.Skill), Hard);
        Doing = Doing.Working;
        return true;
    }

    /// <summary>Rides away from whatever it was. A lost fight is only a lost fight.</summary>
    public void Leave() { (Work, Fight) = (null, null); if (Doing is Doing.Working or Doing.Fighting) Doing = Doing.Riding; }

    /// <summary>At a bank: all but food goes in. Loot turns into coins, and only now is it anybody's.</summary>
    public int PutAway()
    {
        int sold = 0;
        foreach (var (i, n) in Hero.Bag.ToArray())
        {
            var item = Items.Of(i);
            if (item.Kind == Kind.Food) continue;
            Hero.Add(Hero.Bag, i, -n);
            if (item.Kind == Kind.Loot) sold += item.Value * n; else Hero.Add(Hero.Bank, i, n);
        }
        if (sold > 0) Hero.Add(Hero.Bank, "coins", sold);
        return sold;
    }
    /// <summary>Best food first, up to twelve pieces.</summary>
    public void Pack(int most = 12)
    {
        for (int t = 7; t >= 0; t--)
        {
            int have = 0; for (int k = 0; k < 8; k++) have += Hero.Bag.GetValueOrDefault("food" + k);
            int n = Math.Min(most - have, Hero.Bank.GetValueOrDefault("food" + t));
            if (n > 0) { Hero.Add(Hero.Bank, "food" + t, -n); Hero.Add(Hero.Bag, "food" + t, n); }
        }
    }

    public void NewContract()
    {
        int own = Math.Max(Hero[Skill.Strength], Math.Max(Hero[Skill.Ranged], Hero[Skill.Magic]));
        var fit = Foes.List.Where(f => !f.Boss && f.Level <= own + 3 && f.Level >= own * 0.6f - 4).ToArray();
        var f = fit[(int)(Roll() * fit.Length) % fit.Length];
        (Hero.Contract, Hero.ContractLeft) = (f.Id, 6 + (int)(Roll() * 8));
        News.Add(new(What.Contract, f.Id, Hero.ContractLeft));
    }

    /// <summary>For talking, arriving and choosing; everything else tells the quests by itself.</summary>
    public void Tell(Aim aim, string what, int count = 1)
    {
        foreach (var (q, s, whole) in Journal.Did(aim, what, count)) News.Add(new(whole ? What.QuestDone : What.QuestStep, q.Id, 0, Told.Nothing, q, s));
    }
    void Learn(Skill s, double points) { int up = Hero.Learn(s, points); if (up > 0) News.Add(new(What.Level, s.ToString(), Hero[s], Skill: s)); }

    public void Step(in Pedal p, float metres = 0, float climbed = 0)
    {
        News.Clear();
        Session.Step(p);
        Hero.Seconds += Ride.Dt; Hero.Metres += metres; Hero.Climbed += climbed;
        if (Session.Enough && !_toldEnough) { _toldEnough = true; News.Add(new(What.Enough)); }
        float worth = Session.Worth(p.Effort);
        // the road itself teaches Agility, hills twice over
        if (Doing != Doing.Down) Learn(Skill.Agility, Levels.Rate(Hero[Skill.Agility]) / 60 * worth * Ride.Dt * (Doing == Doing.Riding ? 0.7f : 0) + climbed * Levels.Rate(Hero[Skill.Agility]) / 60 * 3);
        _fromClimb += climbed;
        if (_fromClimb >= 1) { int m = (int)_fromClimb; _fromClimb -= m; Tell(Aim.Climb, "any", m); }
        switch (Doing)
        {
            case Doing.Riding when Depth > 0: Prowl(); break;
            case Doing.Working: Toil(p, worth); break;
            case Doing.Fighting: Battle(p, worth); break;
            case Doing.Hunted:
                Chase!.Step(p, worth);
                if (Chase.Won == true) { Doing = Doing.Riding; _calm = 90; News.Add(new(What.Escaped)); Learn(Skill.Agility, Levels.Rate(Hero[Skill.Agility]) * 2); Tell(Aim.Chase, "hunter"); }
                else if (Chase.Won == false) { News.Add(new(What.Caught)); Take(Hunter()); }
                break;
            case Doing.Down: Down -= Ride.Dt; if (Down <= 0) { Doing = Doing.Riding; _calm = 60; } break;
        }
    }

    /// <summary>Who hunts here: the deeper and the richer the bag, the sooner they come.</summary>
    void Prowl()
    {
        _calm -= Ride.Dt;
        if (_calm > 0) return;
        float a_minute = 0.12f + Depth * 0.006f + MathF.Min(0.4f, Hero.Load / Hero.Room * 0.4f);
        if (Roll() > a_minute / 60 * Ride.Dt) return;
        Chase = new(0.82f + Depth * 0.004f, MathF.Min(1, Hero.Load / Hero.Room));
        Doing = Doing.Hunted;
        News.Add(new(What.Hunted, Hunter().Id));
    }
    Foe Hunter() { int level = Depth + 10; return Foes.List.Where(f => !f.Boss && f.Level <= level).MaxBy(f => f.Level)!; }

    void Toil(in Pedal p, float worth)
    {
        var w = Work!; var job = w.Job;
        bool supplied = true;
        foreach (var (i, n) in job.In) supplied &= Hero.Has(i) >= n;
        bool full = job.Out.Count > 0 && Hero.Load + Items.Of(job.Out.Item).Weight * job.Out.Count > Hero.Room;
        double before = w.Points; bool was = w.In;
        bool made = w.Step(p, worth * (1 + (Hero.Smooth - 1) * w.Groove), supplied && !full);
        Learn(job.Skill, w.Points - before);
        if (w.In && (int)w.Time != (int)(w.Time - Ride.Dt)) Tell(Aim.Hold, job.Skill.ToString());
        if (!supplied || full) { News.Add(new(full ? What.Full : What.Ran_Out, job.Id)); Leave(); return; }
        if (!made) return;
        foreach (var (i, n) in job.In) Hero.Take(i, n);
        if (job.Out.Count > 0) { Hero.Add(Hero.Bag, job.Out.Item, job.Out.Count); News.Add(new(What.Made, job.Out.Item, job.Out.Count)); Tell(Aim.Make, job.Out.Item, job.Out.Count); }
    }

    void Battle(in Pedal p, float worth)
    {
        var f = Fight!; float had = f.Dealt; int food = f.Food;
        var told = f.Step(p with { Eat = p.Eat || EatsAlone && f.Health < f.MaxHealth * 0.45f }, worth);
        if (f.Food < food) Hero.Add(Hero.Bag, _food, -1);
        // points for what was dealt: a foe met as an equal pays its own level's rate for the time it stands
        double points = (f.Dealt - had) / f.Foe.Health * f.Foe.Seconds / 60 * Levels.Rate(f.Foe.Level) * 1.25;
        Learn(Hero.Of(f.Style), points); Learn(Skill.Defence, points * 0.55); Learn(Skill.Hitpoints, points * 0.4);
        if (Hero.Contract == f.Foe.Id) Learn(Skill.Slayer, points * 0.9);
        if (told != Told.Nothing) News.Add(new(What.Blow, f.Foe.Id, 0, told));
        if (!f.Over) return;
        Fight = null;
        if (f.Won) { Doing = Doing.Riding; _calm = 45; Spoils(f); return; }
        News.Add(new(What.Lost, f.Foe.Id));
        if (f.Foe.Boss) Hero.Counts["grudge " + f.Foe.Id] = Hero.Counts.GetValueOrDefault("grudge " + f.Foe.Id) + 1;
        // gear stays, points stay. Only what was carried home from the Wilderness and not yet banked is gone
        if (Depth > 0) foreach (var (i, n) in Hero.Bag.ToArray()) if (Items.Of(i).Kind is Kind.Loot or Kind.Raw or Kind.Made) Hero.Add(Hero.Bag, i, -n);
        Doing = Doing.Down; Down = 20;       // twenty seconds of easy legs
    }

    void Spoils(Fight f)
    {
        var foe = f.Foe; int t = Tiers.For(foe.Level); string n = t.ToString();
        int times = f.Finished ? 2 : 1;
        Hero.Killed[foe.Id] = Hero.Killed.GetValueOrDefault(foe.Id) + 1;
        News.Add(new(What.Won, foe.Id));
        void Drop(string item, int count) { if (count <= 0) return; Hero.Add(Hero.Bag, item, count); News.Add(new(What.Drop, item, count)); }
        Drop("coins", (int)(10 * Math.Pow(1.055, foe.Level) * (0.6f + Roll()) * times));
        Drop(foe.Level >= 46 ? "dragon_bones" : foe.Level >= 30 ? "big_bones" : "bones", 1);
        // meat of a kind this rider can cook, or a good fighter who cooks badly would starve
        Drop("raw" + Math.Min(t, Tiers.For(Hero[Skill.Cooking])), Roll() < 0.8f ? 2 * times : 0);
        Drop("hide" + n, Roll() < 0.7f ? times : 0);
        Drop("essence", Roll() < 0.4f ? 6 * times : 0);
        if (Depth > 0 && Roll() < 0.12f * times) Drop("relic" + n, 1);
        if (Hero.Contract == foe.Id && --Hero.ContractLeft <= 0)
        {
            Learn(Skill.Slayer, Levels.Rate(foe.Level) * 6);
            Hero.Contract = null; News.Add(new(What.Contract, foe.Id, 0));
        }
        if (foe.Boss)
        {
            Hero.Counts.Remove("grudge " + foe.Id);
            if (Hero.Seals < foe.Seal) { Hero.Seals = foe.Seal; Hero.WearBest(); News.Add(new(What.Seal, foe.Id, foe.Seal)); }
            // the first time always, later one time in five
            if (Hero.Killed[foe.Id] == 1 || Roll() < 0.2f)
            {
                var g = new Gear((Slot)(int)(Roll() * 3), Math.Min(foe.Seal, 7), f.Style, true);
                Hero.Give(g); News.Add(new(What.Drop, g.Name, 1));
            }
        }
        Tell(Aim.Kill, foe.Id);
    }

    /// <summary>Brings a quest what it asks for, when somebody is where it is asked for.</summary>
    public void HandIn(string who)
    {
        foreach (var (q, s, _) in Journal.Running.ToArray()) if (s.Aim == Aim.Bring && q.Giver == who) Tell(Aim.Bring, s.What);
    }
}
