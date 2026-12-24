namespace Rider.Rules;

public enum Doing : byte { Riding, Working, Fighting, Hunted, Down, Hunting }
public enum What : byte { Made, Level, Ran_Out, Blow, Won, Lost, Seal, Drop, Hunted, Escaped, Caught, QuestStep, QuestDone, Contract, Enough, Full, Drank, Fell, Scroll, Riddle, Casket,
    /// <summary>Whole points of Skill, summed up: once a piece, or every few seconds.</summary>
    Learned,
    /// <summary>Something turned up (Who, an item to open), or a pet did (Who, its item).</summary>
    Find, Pet,
    /// <summary>The last prayer point is gone.</summary>
    Drained,
    /// <summary>A new entry of the collection log (Who), Count of them now. And a rank of it (Who is the title).</summary>
    Logged, Rank,
    /// <summary>An errand of a diary is done (Who is what it said), or a whole page (Who is its title).</summary>
    Errand, Page,
    /// <summary>A patch is ready to harvest (Who). A room's grade is finished (Who, Count).</summary>
    Ripe, Built,
    /// <summary>Prey was caught or got away (Who is its job).</summary>
    Bagged, Away,
    /// <summary>The foe (Who) is a superior one.</summary>
    Superior,
    /// <summary>Contract points came in (Count).</summary>
    Points,
    /// <summary>Something came along in passing (Who, Count of it), or a seed went into the ground (Count -1).</summary>
    Passed,
    /// <summary>A parcel (Who) turned up because nothing new had happened for a long while.</summary>
    Sent,
    /// <summary>Something was won at the chessboard (Who, a <see cref="Chess.Feat"/>), Count of them now. The day's puzzles are done (Count coins). And a title came with it (Who).</summary>
    Feat, Daily, Titled }
/// <param name="Worth">Worth telling: a rare thing, not the tenth hide.</param>
/// <summary>Something happened. The picture, the sound and the words over the road are made from these.</summary>
public readonly record struct Event(What What, string Who = "", int Count = 0, Told Told = Told.Nothing, Quest? Quest = null, Step? Step = null, Skill Skill = default, bool Worth = false);

/// <summary>
/// One rider's game, a tick at a time. It knows no roads and no positions: whoever draws the world says where the rider is (a place's name, how deep in the
/// Wilderness, metres ridden and climbed). The same pedalling always gives the same game.
/// </summary>
public sealed partial class Adventure
{
    public readonly Hero Hero; public readonly Journal Journal;
    public readonly Session Session = new();
    // what goes on by itself beside the ride (Aside.cs) is kept here as well, and the outside sees somebody who rides
    Doing _on; Work? _work; Fight? _fight; Chase? _chase; Hunt? _hunt;
    public Doing Doing => Aside ? Doing.Riding : _on;
    public Work? Work => Aside ? null : _work;
    public Fight? Fight => Aside ? null : _fight;
    public Chase? Chase => Aside ? null : _chase;
    public Hunt? Hunt => Aside ? null : _hunt;
    /// <summary>Wilderness depth, 0 outside of it to 56 at the far end.</summary>
    public int Depth;
    /// <summary>How hard it all is, as chosen by the rider. What a step is given is measured against it at once, so nothing behind it needs to know.</summary>
    public Grade Grade = Grade.Elite;
    /// <summary>What is left of experience, coins and luck while the game takes the turns for the rider: 1 for whoever takes them.</summary>
    public float Share = 1; public const float Led = 0.9f;
    /// <summary>The trainer holds the right power at work and the rider only turns the pedals: easier on the head, and a shallower groove.</summary>
    public bool Held;
    float Luck => Hero.Luck * Grade.Luck * Share;
    /// <summary>Eats by itself when it gets tight, for whoever wants their hands on the bars.</summary>
    public bool EatsAlone = true;
    public float Down;
    /// <summary>What the last step brought. What is called between two steps (Begin, Open, Arrive, Drink, NewContract) adds to it, and the next step clears it.</summary>
    public readonly List<Event> News = [];
    /// <summary>The riddles of this world; without them nobody drops a scroll.</summary>
    public readonly Clues? Clues;
    /// <summary>The place the rider is at, a node of the world, or nothing between two. See <see cref="Arrive"/>.</summary>
    public string Here { get; private set; } = "";
    ulong _dice; bool _toldEnough; double _calm; float _fromClimb;

    public Adventure(Hero hero, IReadOnlyDictionary<string, Quest> quests, ulong seed, Clues? clues = null, Diaries? diaries = null)
    {
        (Hero, Journal, _dice, Clues, Diaries) = (hero, new(hero, quests), Mix(seed), clues, diaries);
        diaries?.Give(hero);
    }

    /// <summary>Small seeds make small first throws, and a small throw is a lucky one: every ride would begin with a pet.</summary>
    static ulong Mix(ulong seed) { ulong z = seed + 0x9E3779B97F4A7C15; z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9; z = (z ^ (z >> 27)) * 0x94D049BB133111EB; return (z ^ (z >> 31)) | 1; }

    float Roll() { _dice ^= _dice << 13; _dice ^= _dice >> 7; _dice ^= _dice << 17; return (_dice >> 40) / (float)(1 << 24); }

    public bool MayFight(Foe f) => Hero.Seals >= f.Needs;
    public bool Begin(Foe f)
    {
        if (!MayFight(f) || Doing is Doing.Down or Doing.Fighting) return false;
        Leave(); Aside = ByItself;
        Take(f);
        return true;
    }
    bool _wild;
    void Take(Foe f)
    {
        float grudge = Grudge(f); _wild = Depth > 0 && !Aside;
        // now and then it isn't the usual one who turns round
        if (!f.Boss && Hero.Best >= f.Level && Roll() < Grade.Superior) { f = Foes.Better(f); News.Add(new(What.Superior, f.Id)); }
        // whoever eats by themselves also drinks by themselves, before what matters
        if (EatsAlone && (f.Boss || grudge > 0)) Drink();
        int food = 0; foreach (string m in Items.Meals) food += Hero.Bag.GetValueOrDefault(m);
        _drawn = Hero.Worn[(int)Hero.Style, (int)Slot.Weapon]?.Tier ?? 0; _ammo = Quiver();
        _fight = new(f, Hero.Style, Hero.Attack, Guard, Hero[Skill.Hitpoints], food, Bite(), (_dice = _dice * 6364136223846793005 + 1) >> 8, grudge, Hero.Warmth, Hero[Skill.Prayer], Edge(f), Grade);
        Load();
        _on = Doing.Fighting;
    }
    float Guard => Hero.Defence + Hero[Skill.Prayer] * Hero.Prayed;
    string? _ammo; int _drawn;
    string? Meal() { foreach (string m in Items.Meals) if (Hero.Bag.ContainsKey(m)) return m; return null; }
    float Bite() => Meal() is { } m ? Items.Of(m).Heals * (1 + Hero.Gift(Skill.Hitpoints, Gift.Heals) + Hero.Gift(Skill.Cooking, Gift.Heals) + Prayers.Of(Hero, Helps.Bites) + Hero.Perk(Does.Fed)) : 0;
    /// <summary>The best arrows or runes for the weapon in hand. Runes that a robe and a hat will ask for are left alone.</summary>
    string? Quiver()
    {
        if (Hero.Style == Style.Melee) return null;
        for (int t = _drawn; t >= 0; t--) if (Hero.Style == Style.Ranged ? Hero.Has("arrow" + t) > 0 : Hero.Has("rune" + t) > 120) return (Hero.Style == Style.Ranged ? "arrow" : "rune") + t;
        return null;
    }
    void Load()
    {
        if (_ammo == null) { _fight!.Ammo = 0; return; }
        _fight!.Ammo = Hero.Has(_ammo) - (Hero.Style == Style.Magic ? 120 : 0);
        _fight.Sharp = MathF.Max(0.02f, Hero.Gift(Hero.Of(Hero.Style), Gift.Sharp) - 0.02f * (_drawn - (_ammo[^1] - '0')));
    }

    /// <summary>Drinks the best potion there is: ten minutes of a little more strength, and in a fight some health at once. Nothing happens while one still works.</summary>
    public bool Drink()
    {
        if (Hero.BoostLeft > 0 || Hero.Potion is not { } p || !Hero.Drink(Chance(Does.Dose))) return false;
        News.Add(new(What.Drank, p));
        _fight?.Sip(Hero.Attack, Guard);
        return true;
    }

    /// <summary>Begins or ends a prayer, also in the middle of a fight.</summary>
    public bool Pray(string id) { if (!Prayers.Switch(Hero, id)) return false; Prayed(); return true; }
    void Prayed() { if (_fight is { Over: false } f) { f.Change(Hero.Attack, Guard, Edge(f.Foe)); f.Heal = Bite(); } }

    /// <summary>A spell cast by hand. Null when it can't be.</summary>
    public (string Item, int Count)? Cast(Spell s, string on = "")
    {
        // a spell that cost nothing teaches nothing, or the quickest way to learn magic were to sit and click
        bool free = s.Costs.Length > 0 && Chance(Does.Free); double lesson = free ? 0 : Spells.Teaches(Hero, s); if (Spells.Cast(Hero, s, on, free) is not { } made) return null;
        if (lesson > 0) { News.Clear(); Learn(Skill.Magic, lesson); Say((int)Skill.Magic); }
        return made;
    }
    /// <summary>One bone, by hand and at once. An altar and the legs teach far more.</summary>
    public bool Bury(string bone)
    {
        int k = Array.IndexOf(["bones", "big_bones", "dragon_bones"], bone); if (k < 0 || !Hero.Bag.ContainsKey(bone)) return false;
        Hero.Add(Hero.Bag, bone, -1); News.Clear(); Learn(Skill.Prayer, Levels.Pays(new[] { 1, 30, 55 }[k], Hero[Skill.Prayer]) * 0.05); Say((int)Skill.Prayer); Prayers.Fill(Hero, Prayers.Bone * (1 + k)); return true;
    }

    /// <summary>Bones that find their own way: half a minute's lesson each, and nobody has to carry them.</summary>
    bool Buried(string bone, int count)
    {
        int k = Array.IndexOf(["bones", "big_bones", "dragon_bones"], bone); if (k < 0 || !Chance(Does.Buries)) return false;
        Learn(Skill.Prayer, Levels.Pays(new[] { 1, 30, 55 }[k], Hero[Skill.Prayer]) * 0.3 * count); Say((int)Skill.Prayer); Prayers.Fill(Hero, Prayers.Bone * (1 + k) * count); News.Add(new(What.Passed, bone, -count, Skill: Skill.Prayer)); return true;
    }

    /// <summary>Every fight lost to somebody makes the next against them a little easier. A boss forgets it all by falling, others a step with each defeat.</summary>
    public float Grudge(Foe f) => MathF.Min(Fight.GrudgeMost, Fight.GrudgeEach * Hero.Counts.GetValueOrDefault("grudge " + f.Id));

    public bool Begin(Job j)
    {
        if (Hero[j.Skill] < j.Level || Doing is Doing.Down or Doing.Fighting or Doing.Hunted) return false;
        if (j.Skill == Skill.Hunter) return Stalks(j);
        // seeds and harvests belong to a patch: Plant and Harvest
        if (j.Skill == Skill.Farming && _patch == null) return false;
        Leave(); Aside = ByItself;
        _work = Set(j);
        _on = Doing.Working;
        return true;
    }

    /// <summary>Rides away from whatever it was. A lost fight is only a lost fight.</summary>
    /// <summary>Somebody only wants to ride: nobody comes after them, and quests, contracts and clues wait. What is learnt is learnt all the same.</summary>
    public bool Quiet;
    /// <summary>Lets go of everything that is going on, whoever began it.</summary>
    public void Calm() { Leave(); (_chase, Down) = (null, 0); _on = Doing.Riding; _calm = 60; Aside = false; }
    public void Leave() { Settle(); if (_work is { Made: > 0 } w) Freshen(w.Job.Skill); (_work, _fight, _hunt, _patch, _site) = (null, null, null, null, null); if (_on is Doing.Working or Doing.Fighting or Doing.Hunting) _on = Doing.Riding; }

    /// <summary>What a rider carries to eat; a bag full of other people's lunch would leave no room for ore.</summary>
    public const int Bites = 12;
    /// <summary>At a bank: all goes in but the best twelve bites (<see cref="Hero.Bites"/>) and planks, which no bank wants. Loot turns into coins, and only now is it anybody's.</summary>
    public int PutAway()
    {
        int sold = 0, stay = Hero.Bites; Prayers.Fill(Hero);
        foreach (string m in Items.Meals)
        {
            int n = Hero.Bag.GetValueOrDefault(m), keeps = Math.Min(stay, n); stay -= keeps;
            if (n > keeps) { Hero.Add(Hero.Bag, m, keeps - n); Hero.Add(Hero.Bank, m, n - keeps); }
        }
        foreach (var (i, n) in Hero.Bag.ToArray())
        {
            var item = Items.Of(i);
            if (item.Kind is Kind.Food or Kind.Load) continue;
            Hero.Add(Hero.Bag, i, -n);
            if (item.Kind == Kind.Loot) sold += item.Value * n; else Hero.Add(Hero.Bank, i, n);
        }
        sold = (int)(sold * (1 + Hero.Perk(Does.Sells)));
        if (sold > 0) Hero.Add(Hero.Bank, "coins", sold);
        return sold;
    }
    /// <summary>Best food first, up to as many as they carry.</summary>
    public void Pack(int most = 0)
    {
        if (most == 0) most = Hero.Bites;
        int have = 0; foreach (string m in Items.Meals) have += Hero.Bag.GetValueOrDefault(m);
        foreach (string m in Items.Meals)
        {
            int n = Math.Min(most - have, Hero.Bank.GetValueOrDefault(m));
            if (n > 0) { Hero.Add(Hero.Bank, m, -n); Hero.Add(Hero.Bag, m, n); have += n; }
        }
    }

    public void NewContract()
    {
        var fit = Bounty.Fit(Hero);
        var f = fit[(int)(Roll() * fit.Count) % fit.Count];
        (Hero.Contract, Hero.ContractLeft) = (f.Id, (int)((6 + (int)(Roll() * 8)) * (Bounty.Has(Hero, "long") ? Bounty.Longer : 1)));
        News.Add(new(What.Contract, f.Id, Hero.ContractLeft));
    }

    /// <summary>What it costs to be given somebody else instead.</summary>
    public int SwapPrice => Hero.Contract is { } c ? (int)(60 * Math.Pow(1.06, Foes.Of(c).Level)) : 0;
    public bool SwapContract()
    {
        if (Hero.Contract == null || !Hero.Take("coins", SwapPrice)) return false;
        NewContract();
        return true;
    }

    /// <summary>The rider is at a place of the world, or between two (""). May be told as often as one likes, only coming there counts.</summary>
    public void Arrive(string place)
    {
        bool came = Here != place; Here = place;
        if (place == "") return;
        // a scroll that asks for the very place it was read at has been answered
        if (came) Tell(Aim.Ride, place); else if (Hero.Scroll != null) Follow(Aim.Ride, place, 1);
    }

    /// <summary>Opens a scroll of this kind out of the bag or the bank. Only one can be followed at a time.</summary>
    public bool Open(int kind)
    {
        if (Clues == null || Hero.Scroll != null || !Hero.Take("scroll" + kind, 1)) return false;
        Hero.Scroll = Clues.Write(kind, Hero, Roll);
        News.Add(new(What.Scroll, "scroll" + kind));
        return true;
    }
    /// <summary>What the scroll asks now. A riddle that a newer game no longer knows counts as solved.</summary>
    public Riddle? Riddle
    {
        get
        {
            while (Clues != null && Hero.Scroll is { } s)
            {
                if (s.At < s.Steps.Length && Clues.All.TryGetValue(s.Steps[s.At], out var r)) return r;
                Solved(s);
            }
            return null;
        }
    }
    void Solved(Scroll s)
    {
        if (s.At + 1 < s.Steps.Length) { Hero.Scroll = s with { At = s.At + 1, Count = 0 }; News.Add(new(What.Riddle, "scroll" + s.Kind, s.At + 1)); return; }
        Hero.Scroll = null;
        Hero.Counts["caskets"] = Hero.Counts.GetValueOrDefault("caskets") + 1;
        News.Add(new(What.Casket, "scroll" + s.Kind));
        foreach (var (item, n) in Clues.Casket(s.Kind, Roll)) { Hero.Add(Hero.Bank, item, n); News.Add(new(What.Drop, item, n, Worth: Items.Of(item).Kind == Kind.Look)); }
        Note("casket " + s.Kind); Did(Deed.Casket, "any");
    }
    void Follow(Aim aim, string what, int count)
    {
        if (Riddle is not { } r || r.Aim != aim || r.Aim != Aim.Climb && r.What != what || r.Place != null && r.Place != Here) return;
        var s = Hero.Scroll!;
        if (s.Count + count < r.Count) Hero.Scroll = s with { Count = s.Count + count }; else Solved(s);
    }

    /// <summary>For talking, arriving and choosing; everything else tells the quests by itself.</summary>
    public void Tell(Aim aim, string what, int count = 1)
    {
        // the board is played by hand, so it counts for whoever only wants to ride, too
        bool board = aim is Aim.Solve or Aim.Beat; if (Quiet && !board) return;
        foreach (var (q, s, whole) in Journal.Did(aim, what, count))
        {
            // a move is made between two steps, and the next one would clear away what it brought before anybody heard
            (board ? _late : News).Add(new(whole ? What.QuestDone : What.QuestStep, q.Id, 0, Told.Nothing, q, s));
            if (!whole) Beaten(q);
        }
        if (Hero.Scroll != null) Follow(aim, what, count);
        if (Deeds(aim) is { } deed) Did(deed, what, count);
    }
    /// <summary>What the chessboard brought since the last step.</summary>
    readonly List<Event> _late = [];
    /// <summary>Somebody who was beaten before the quest asked for it doesn't have to be beaten again.</summary>
    void Beaten(Quest q)
    {
        if (q.Steps[Hero.Quests[q.Id]] is { Aim: Aim.Beat, Count: 1, What: not "any" } next && Hero.Counts.GetValueOrDefault("chess beat " + next.What) > 0) Tell(Aim.Beat, next.What);
    }
    void Learn(Skill s, double points)
    {
        if (points <= 0) return;
        points *= Grade.Pays * Share * _alone; points *= 1 + (Rested ? Home.Rested : 0) + Hero.Perk(Does.Learns);
        Gain(s, points);
    }
    void Gain(Skill s, double points)
    {
        if (Hero[s] < Levels.Most) _owed[(int)s] += points;
        int up = Hero.Learn(s, points); if (up <= 0) return; News.Add(new(What.Level, s.ToString(), Hero[s], Skill: s)); if (Hero[s] == Levels.Most) News.Add(new(What.Drop, "cape_" + s, 1, Worth: true));
    }

    public void Step(in Pedal legs, float metres = 0, float climbed = 0)
    {
        foreach (var e in News) if (Fresh(e)) { Hero.Counts.Remove(Dull); break; }
        // what the chessboard told between two steps would be wiped away here, so it waited
        News.Clear(); News.AddRange(_late); _late.Clear(); News.AddRange(_board); _board.Clear();
        Session.Step(legs); var p = legs with { Effort = legs.Effort / Grade.Asks };
        Hero.Seconds += Ride.Dt; Hero.Metres += metres; Hero.Climbed += climbed;
        if (Hero.Warm > 0) Hero.Warm -= Ride.Dt;
        if (Hero.Fresh > 0) Hero.Fresh -= Ride.Dt;
        if (p.Effort is > 0.05f and < 0.65f && Hero.Perk(Does.Eases) is > 0 and var eased) Prayers.Fill(Hero, eased / 60 * Ride.Dt);
        if (Hero.BoostLeft > 0) Hero.BoostLeft -= Ride.Dt * (1 - Prayers.Of(Hero, Helps.Lasts));
        if (Session.Enough && !_toldEnough) { _toldEnough = true; News.Add(new(What.Enough)); }
        float worth = Session.Worth(p.Effort);
        // the road itself teaches Agility, hills twice over
        if (Doing != Doing.Down) Learn(Skill.Agility, Levels.Rate(Hero[Skill.Agility]) / 60 * worth * Ride.Dt * (Doing == Doing.Riding ? 0.5f : 0) + climbed * Levels.Rate(Hero[Skill.Agility]) / 60 * 2);
        if (Doing == Doing.Riding) Rode(p, climbed, worth);
        _fromClimb += climbed;
        if (_fromClimb >= 1) { int m = (int)_fromClimb; _fromClimb -= m; Tell(Aim.Climb, "any", m); }
        Second(p, metres);
        if (Aside) { Beside(worth); return; }
        switch (_on)
        {
            case Doing.Hunting: Stalking(p, worth); break;
            case Doing.Riding when Depth > 0 && !Quiet && !Along: Prowl(); break;
            case Doing.Working: Toil(p, worth); break;
            case Doing.Fighting: Battle(p, worth); break;
            case Doing.Hunted:
                _chase!.Step(p, worth);
                if (_chase.Won == true) { _on = Doing.Riding; _calm = 90; News.Add(new(What.Escaped)); Learn(Skill.Agility, Levels.Rate(Hero[Skill.Agility]) * 2); Tell(Aim.Chase, "hunter"); }
                else if (_chase.Won == false) { News.Add(new(What.Caught)); Take(Hunter()); }
                break;
            case Doing.Down: Down -= Ride.Dt; if (Down <= 0) { _on = Doing.Riding; _calm = 60; } break;
        }
    }

    /// <summary>Who hunts here: the deeper and the richer the bag, the sooner they come.</summary>
    void Prowl()
    {
        _calm -= Ride.Dt;
        if (_calm > 0) return;
        float a_minute = 0.12f + Depth * 0.006f + MathF.Min(0.4f, Hero.Load / Hero.Room * 0.4f);
        if (Roll() > a_minute * (1 - Hero.Perk(Does.Calm)) / 60 * Ride.Dt) return;
        _chase = new(0.82f + Depth * 0.004f, MathF.Min(1, Hero.Load / Hero.Room), true, Hero.Gift(Skill.Agility, Gift.Lead) + Hero.Has(Boon.Lead));
        _on = Doing.Hunted;
        News.Add(new(What.Hunted, Hunter().Id));
    }
    Foe Hunter() { int level = Depth + 10; return Foes.List.Where(f => !f.Boss && f.Level <= level).MaxBy(f => f.Level)!; }

    void Toil(in Pedal p, float worth)
    {
        var w = _work!; var job = w.Job;
        bool supplied = true;
        foreach (var (i, n) in job.In) supplied &= Hero.Has(i) >= n;
        // what goes into it leaves the bags: whoever carries nothing but ore can still smelt
        bool full = job.Out.Count > 0 && Hero.Load - job.In.Sum(i => Items.Of(i.Item).Weight * i.Count) + Items.Of(job.Out.Item).Weight * job.Out.Count > Hero.Room;
        double before = w.Points; bool was = w.In;
        // the stretches that let go: for some they are the best part of it
        if (w.Way.At(w.Time) is { High: <= 0.72f }) worth *= 1 + Hero.Perk(Does.Rests);
        bool made = w.Step(p, worth * (1 + (Hero.Smooth - 1) * w.Groove), supplied && !full, 1 + Hero.Gift(job.Skill, Gift.Speed) + Hero.Has(Boon.Speed) + Hero.Perk(Does.Quick, job.Skill));
        if (Perks.Also(Hero, job.Skill) is { } also) Learn(also.Skill, (w.Points - before) * also.Share * Levels.Pays(Math.Min(job.Level, Hero[also.Skill]), Hero[also.Skill]) / Levels.Pays(job.Level, Hero[job.Skill]) / job.Teaches);
        Learn(job.Skill, (w.Points - before) * (job.Skill == Skill.Prayer ? 1 + Hero.Gift(Skill.Prayer, Gift.Bones) + Home.Pews(Hero.Grade("chapel")) : 1));
        if (w.In && (int)w.Time != (int)(w.Time - Ride.Dt)) Tell(Aim.Hold, job.Skill.ToString());
        if (!supplied || full) { News.Add(new(full ? What.Full : What.Ran_Out, job.Id)); Leave(); return; }
        if (!made) return;
        Piece(w);
    }

    /// <summary>How much better a fight teaches than work does, for the three skills it has to be shared out to.</summary>
    const double Paid = 2.4;
    void Battle(in Pedal p, float worth)
    {
        var f = _fight!; float had = f.Dealt; if (Prayers.Drain(Hero, Ride.Dt)) { Prayed(); News.Add(new(What.Drained)); } int food = f.Food, shot = f.Ammo;
        var told = f.Step(p with { Eat = p.Eat || (EatsAlone || Aside) && f.Health < f.MaxHealth * 0.45f }, worth);
        if (f.Food < food) { if (Meal() is { } m) Hero.Add(Hero.Bag, m, -1); f.Heal = Bite(); }
        if (f.Ammo < shot) { Hero.Take(_ammo!, 1); if (f.Ammo == 0) { _ammo = Quiver(); Load(); } }
        // points for what was dealt: a foe met as an equal pays its own level's rate for the time it stands. A sword arm has three skills to
        // learn and a bow or a staff two, so those learn theirs at nine tenths of the pace
        double points = (f.Dealt - had) / f.Foe.Health * f.Foe.Seconds / 60 * Paid;
        void Teach(Skill s, double share) => Learn(s, points * share * Levels.Pays(f.Foe.Level, Hero[s]));
        if (f.Style == Style.Melee) Teach(Hero.Learns(f.Style) switch { Stance.Accurate => Skill.Attack, Stance.Aggressive => Skill.Strength, _ => Skill.Defence }, 1.06);
        else if (Hero.Learns(f.Style) != Stance.Defensive) Teach(Hero.Of(f.Style), 0.9);
        else { Teach(Hero.Of(f.Style), 0.45); Teach(Skill.Defence, 0.45); }
        Teach(Skill.Hitpoints, 1 / 3.0);
        if (Hero.Contract == f.Foe.Id) Teach(Skill.Slayer, 0.5);
        if (told != Told.Nothing) News.Add(new(What.Blow, f.Foe.Id, 0, told));
        if (!f.Over) return;
        Settle(); _fight = null;
        if (f.Won) { _on = Doing.Riding; _calm = 45; Spoils(f); if (Hero.Load > Hero.Room) News.Add(new(What.Full, f.Foe.Id)); Freshen(Skill.Agility); return; }
        News.Add(new(What.Lost, f.Foe.Id));
        Hero.Add(Hero.Counts, "grudge " + f.Foe.Id, 1);
        // gear stays, points stay, and outside the Wilderness everything does. What counts is where it began: a fight rolls on over any line
        if (_wild) { int gone = Hero.Fall(); if (gone > 0) News.Add(new(What.Fell, f.Foe.Id, gone)); }
        _on = Doing.Down; Down = Hero.Gift(Skill.Hitpoints, Gift.Down);       // twenty seconds of easy legs, less for the tough
    }

    void Spoils(Fight f)
    {
        var foe = f.Foe; int t = Tiers.For(foe.Level); string n = t.ToString();
        int times = (f.Finished ? 2 : 1) + (Chance(Does.Twice) ? 1 : 0) + (foe.Superior ? 1 : 0);
        Hero.Killed[foe.Id] = Hero.Killed.GetValueOrDefault(foe.Id) + 1;
        News.Add(new(What.Won, foe.Id, foe.Superior ? 1 : 0));
        bool hired = Hero.Contract == foe.Id; float luck = Luck * (foe.Superior ? 6 : 1) + (hired ? Hero.Gift(Skill.Slayer, Gift.Luck) : 0);
        void Drop(string item, int count, bool worth = false) { if (count <= 0) return; Hero.Add(Hero.Bag, item, count); News.Add(new(What.Drop, item, count, Worth: worth)); }
        var table = Drops.Of(foe.Id);
        Drop("coins", (int)(10 * Math.Pow(1.055, foe.Level) * (0.6f + Roll()) * times * Grade.Pays * Share * (foe.Superior ? 4 : 1) * table.Purse * (1 + Hero.Gift(Skill.Magic, Gift.Coins) + Hero.Has(Boon.Coins) + Hero.Perk(Does.Coins) + (hired ? Hero.Gift(Skill.Slayer, Gift.Coins) : 0))));
        foreach (var d in table.Often) if (Roll() < d.Chance) { string item = Known(d.Item); if (Buried(item, d.Count * times)) continue; Drop(item, d.Count * times); }
        for (int more = foe.Superior ? 2 : Lucky("seldom", Drops.Now, Grade.Luck * Share, times) ? 1 : 0; more > 0; more--)
        {
            float all = 0; foreach (var d in table.Seldom) all += d.Chance;
            float at = Roll() * all;
            foreach (var d in table.Seldom) if ((at -= d.Chance) < 0) { Drop(d.Item, d.Count, true); break; }
        }
        // whoever rides harder now and then gets what the next tier is made of
        if (foe.Superior || foe.Boss && Grade.Better && Roll() < 0.35f * Grade.Luck)
        {
            var better = Drops.Better(foe); var d = better[(int)(Roll() * better.Length) % better.Length]; Drop(d.Item, d.Count, true);
            if (foe.Superior) { Learn(Skill.Slayer, Levels.Pays(foe.Level, Hero[Skill.Slayer]) * 2); Hero.Add(Hero.Counts, "superiors", 1); if (Clues != null) Drop("scroll" + Math.Min(3, Clues.Kind(foe.Level) + 1), 1, true); }
        }
        // the rare one: three times as likely once somebody has waited longer than they should have to
        int dry = Hero.Counts.GetValueOrDefault("dry " + foe.Id) + 1;
        if (Roll() * table.OneIn < luck * (dry > table.OneIn ? 3 : 1))
        {
            Hero.Counts.Remove("dry " + foe.Id);
            if (table.Wear is { } worn) Prize(worn); else Drop(table.Rare!, 1, true);
        }
        else Hero.Counts["dry " + foe.Id] = dry;
        if (Depth > 0 && Roll() < 0.12f * times * (1 + Hero.Has(Boon.Relics))) { Drop("relic" + n, 1, true); Did(Deed.Make, "relic" + n); }
        if (Roll() < Seeds * times) Drop("seed" + Math.Min(t, Tiers.For(Hero[Skill.Farming])), 1);
        if (Clues != null && Roll() < (foe.Boss ? 0.2f : 1f / 25) * (hired && Bounty.Has(Hero, "scrolls") ? Bounty.Scrolls : 1) * (1 + Hero.Perk(Does.Clues))) Drop("scroll" + Clues.Kind(foe.Level), 1, true);
        if (Hero.Contract == foe.Id && --Hero.ContractLeft <= 0)
        {
            Learn(Skill.Slayer, Levels.Pays(foe.Level, Hero[Skill.Slayer]) * 6);
            Hero.Contract = null; News.Add(new(What.Contract, foe.Id, 0));
            Hero.Add(Hero.Counts, "contracts", 1);
            int points = (int)(Bounty.Pays(foe, Bounty.Contracts(Hero), Bounty.Has(Hero, "long")) * (1 + Hero.Perk(Does.Points))); Hero.Add(Hero.Counts, "bounty points", points); News.Add(new(What.Points, foe.Id, points));
            Did(Deed.Contract, "any");
        }
        if (!foe.Boss && Hero.Counts.GetValueOrDefault("grudge " + foe.Id) > 0) Hero.Add(Hero.Counts, "grudge " + foe.Id, -1);
        if (foe.Boss)
        {
            Hero.Counts.Remove("grudge " + foe.Id);
            if (Hero.Seals < foe.Seal) { Hero.Seals = foe.Seal; Hero.WearBest(); Hero.Lamps[Math.Min(3, foe.Seal / 2)]++; News.Add(new(What.Seal, foe.Id, foe.Seal)); }
            // the first time always, and then the weapon they won with; later one time in five and any of the three
            if (Hero.Killed[foe.Id] == 1 || Roll() < 0.2f * Grade.Luck)
                Prize(new(Hero.Killed[foe.Id] == 1 ? Slot.Weapon : (Slot)(int)(Roll() * 3), Math.Min(foe.Seal, 7), f.Style, true));
        }
        PetsAfter(f, hired);
        Tell(Aim.Kill, foe.Id);

        // meat of a kind this rider can cook, or a good fighter who cooks badly would starve
        string Known(string item) => item.StartsWith("raw") ? "raw" + Math.Min(item[^1] - '0', Tiers.For(Hero[Skill.Cooking])) : item;
        // a second one of the same is somebody else's: it goes for its metal
        void Prize(Gear g)
        {
            if (Hero.Owned.Contains(g)) { Drop("coins", Exchange.Ask(g) / 3); return; }
            Hero.Give(g); News.Add(new(What.Drop, g.Name, 1, Worth: true));
        }
    }

    /// <summary>Brings a quest what it asks for, when somebody is where it is asked for.</summary>
    public void HandIn(string who)
    {
        foreach (var (q, s, _) in Journal.Running.ToArray()) if (s.Aim == Aim.Bring && q.Giver == who) Tell(Aim.Bring, s.What);
    }
}
