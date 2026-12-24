namespace Rider.Rules;

/// <summary>The part of a rider's game that is not fighting: pieces of work, patches, prey, the house, and everything that turns up on the way.</summary>
public sealed partial class Adventure
{
    public readonly Diaries? Diaries;
    /// <summary>The patch that is being dug or picked, and the room that is being built.</summary>
    string? _patch, _site;
    public string? Site => _site;
    readonly double[] _owed = new double[Levels.Count]; readonly int[] _wait = new int[Levels.Count];
    int _tick, _minute, _seen = -1; double _grew, _way;
    /// <summary>Chance of a seed with every foe, and every pocket.</summary>
    const float Seeds = 0.12f;

    /// <summary>The hearth's lesson: the first minutes of a ride teach more. Never the last ones.</summary>
    public double RestLeft => Hero.Grade("hearth") is > 0 and var g ? Math.Max(0, (Home.RestMinutes(g) + Hero.Has(Boon.Rest)) * 60 - Session.Seconds) : 0;
    public bool Rested => RestLeft > 0;

    Edge Edge(Foe f)
    {
        var h = Hero; bool hired = h.Contract == f.Id, hand = h.Style == Style.Melee;
        return new()
        {
            Spirit = h.Gift(Skill.Attack, Gift.Spirit) * (1 + Prayers.Of(h, Helps.Spirit)), Weak = h.Gift(Skill.Attack, Gift.Weak), Opens = h.Gift(Skill.Attack, Gift.Opens),
            Great = h.Gift(Skill.Strength, Gift.Great), Finish = h.Gift(Skill.Strength, Gift.Finish),
            Bites = h.Gift(Skill.Defence, Gift.Bites) + (h.Style == Style.Ranged ? h.Gift(Skill.Ranged, Gift.Bites) : 0), Struck = h.Gift(Skill.Defence, Gift.Struck), Grab = h.Gift(Skill.Defence, Gift.Grab),
            Harder = (hired ? h.Gift(Skill.Slayer, Gift.Bounty) + (Bounty.Has(h, "mask") ? Bounty.Mask : 0) : 0) + (hand ? h.Perk(Does.Hits, Skill.Attack) + h.Perk(Does.Hits, Skill.Strength) : h.Style == Style.Ranged ? h.Perk(Does.Hits, Skill.Ranged) + h.Perk(Does.Hits, Skill.Fletching) : h.Perk(Does.Hits, Skill.Magic) + h.Perk(Does.Hits, Skill.Runecraft)),
            Breath = h.Gift(Skill.Prayer, Gift.Breath) * (1 + Prayers.Of(h, Helps.Breath)), Back = hand ? 0 : h.Gift(Hero.Of(h.Style), Gift.Back) + (h.Style == Style.Magic ? h.Perk(Does.Free) : 0),
            Ready = MathF.Min(0.9f, h.Perk(Does.Ready)), Mends = h.Perk(Does.Mends), Shield = (int)h.Perk(Does.Shield), Leech = h.Perk(Does.Leech), Double = hand ? 0 : Perks.Best(h, Does.Double, Hero.Of(h.Style)), Tough = h.Perk(Does.Tough),
            Sweeps = Prayers.Of(h, Helps.Sweeps), Over = Prayers.Of(h, Helps.Over), Grabs = Prayers.Of(h, Helps.Grabs), Smites = Prayers.Of(h, Helps.Smites),
        };
    }

    // ---- what is told ----

    /// <summary>Says what was learned since the last time, whole points only.</summary>
    void Say(int s) { _wait[s] = 0; if (_owed[s] < 1) return; int n = (int)_owed[s]; _owed[s] -= n; News.Add(new(What.Learned, ((Skill)s).ToString(), n, Skill: (Skill)s)); }
    /// <summary>All that is still owed, when a piece of work or a fight is over.</summary>
    void Settle() { for (int s = 0; s < _owed.Length; s++) if (_owed[s] >= 1 && s != (int)Skill.Agility) Say(s); }

    static Deed? Deeds(Aim a) => a switch { Aim.Kill => Deed.Kill, Aim.Make => Deed.Make, Aim.Hold => Deed.Hold, Aim.Ride => Deed.Ride, Aim.Climb => Deed.Climb, Aim.Chase => Deed.Chase, _ => null };
    void Did(Deed deed, string what, int count = 1) => Ended(Diaries?.Did(Hero, deed, what, count));
    void Ended(List<(Chapter, Errand)>? done)
    {
        if (done == null) return;
        foreach (var (c, e) in done)
        {
            News.Add(new(What.Errand, e.Says, c.Kind, Worth: true));
            if (Diaries!.Close(Hero, c)) News.Add(new(What.Page, c.Title, c.Kind, Worth: true));
        }
    }

    /// <summary>One more entry of the log, and the rank it may bring.</summary>
    void Note(string entry) { if (Log.Knows(entry) && Hero.Got.Add(entry)) Noted(entry); }
    void Noted(string entry)
    {
        News.Add(new(What.Logged, entry, Log.Have(Hero), Worth: true));
        Ranks();
    }

    /// <summary>What need not be looked at twenty times a second.</summary>
    void Second(in Pedal p, float metres)
    {
        if (p.Effort > 0.05f) { _grew += Farm.Grows(Ride.Dt, metres); _way += metres; }
        if (++_tick % Ride.Ticks != 0) return;
        for (int s = 0; s < _owed.Length; s++)
        {
            if (_owed[s] < 1) continue;
            // work says it with every piece, the road three times a minute, fists every few seconds
            if (++_wait[s] >= (s == (int)Skill.Agility || Doing == Doing.Riding ? 20 : Doing == Doing.Working && Work!.Job.Skill == (Skill)s ? 60 : 3)) Say(s);
        }
        Grow(_grew); _grew = 0;
        if (p.Effort > 0.05f && ++_minute >= 60) { _minute = 0; Wait(); }
        if (_way >= 1000) { _way -= 1000; Turned(Skill.Agility, 0); }
        if (p.Effort > 0.05f && Doing == Doing.Riding) Pets1(Skill.Agility, 1);
        // new kinds of things show in how many kinds there are; the rest is caught by looking anyway now and then
        int kinds = Hero.Bag.Count + Hero.Bank.Count * 1000 + Hero.Owned.Count * 1000_000;
        if (kinds != _seen || _tick % 600 == 0) { _seen = kinds; foreach (string e in Hero.Sweep()) News.Add(new(What.Logged, e, Log.Have(Hero), Worth: true)); Ranks(); }
        if (_tick % 40 == 0 && Diaries != null) Ended(Diaries.Look(Hero, Journal.Points));
    }
    /// <summary>Ranks reached since the last look, each with its lamp.</summary>
    void Ranks()
    {
        int rank = Log.RankOf(Hero), had = Hero.Counts.GetValueOrDefault("log rank");
        for (; had < rank; had++) { Hero.Lamps[Math.Min(3, (had + 1) / 4)]++; News.Add(new(What.Rank, Log.Ranks[had].Title, had + 1, Worth: true)); }
        if (rank > 0) Hero.Counts["log rank"] = Math.Max(had, rank);
    }

    // ---- never an hour without anything new ----

    const string Dull = "dry news"; public const int DullMost = 45;
    /// <summary>What was never there before: a boss, a quest, a room, a pet, a rank, a level that has a name. Plain levels and the tenth nest are not news.</summary>
    static bool Fresh(in Event e) => e.What is What.Seal or What.QuestDone or What.Pet or What.Rank or What.Page or What.Built || e.What == What.Level && (Perks.Of(e.Skill, e.Count) != null || Unlocks.Milestone(e.Skill, e.Count) != null);
    /// <summary>Counts the riding minutes since the last news, over as many evenings as it takes. After three quarters of an hour somebody turns up with a parcel.</summary>
    void Wait()
    {
        if (Hero.Counts.GetValueOrDefault(Dull) + 1 is var minutes && minutes < DullMost) { Hero.Counts[Dull] = minutes; return; }
        Hero.Counts.Remove(Dull); Hero.Add(Hero.Bag, "find_parcel", 1); News.Add(new(What.Sent, "find_parcel", 1, Worth: true)); Note("find_parcel");
    }

    // ---- luck ----

    /// <summary>One chance in so many, better with luck, and three times as good once somebody has waited longer than they should have to.</summary>
    bool Lucky(string key, float oneIn, float luck, int by = 1)
    {
        key = "dry " + key;
        int dry = Hero.Counts.GetValueOrDefault(key) + by; bool hit = Roll() * oneIn < luck * by * (dry > oneIn ? 3 : 1);
        if (hit) Hero.Counts.Remove(key); else Hero.Counts[key] = dry;
        return hit;
    }
    /// <summary>After a piece of work: may something have turned up?</summary>
    void Turned(Skill s, double seconds)
    {
        float one = Hero.Gift(s, Gift.Find) * (s == Skill.Mining && seconds < 10 ? 3 : 1);     // essence comes by the handful
        if (one is > 0 and < 1) one = 1 / one;
        if (one > 0) { var f = Finds.Of(s); if (Lucky(f.Id + " " + s, one, Luck)) { Hero.Add(Hero.Bag, f.Id, 1); News.Add(new(What.Find, f.Id, 1, Skill: s, Worth: true)); Note(f.Id); Did(Deed.Find, "any"); } }
        if (seconds > 0) Pets1(s, seconds);
    }
    void Pets1(Skill s, double seconds) => Meets(Pets.Id(s), (float)(Pets.Hours(Hero[s]) * 3600 / (1 + Hero.Perk(Does.Pets))), Math.Max(1, (int)seconds));
    void Meets(string pet, float oneIn, int by)
    {
        if (Hero.Got.Contains(pet) || !Lucky(pet, oneIn, Luck, by)) return;
        Hero.Add(Hero.Bank, pet, 1); News.Add(new(What.Pet, pet, 1, Worth: true)); Note(pet);
    }
    void PetsAfter(Fight f, bool hired)
    {
        double s = f.Time;
        Pets1(f.Style == Style.Melee ? Hero.Learns(f.Style) switch { Stance.Accurate => Skill.Attack, Stance.Aggressive => Skill.Strength, _ => Skill.Defence } : Hero.Of(f.Style), s);
        if (f.Style != Style.Melee && Hero.Learns(f.Style) == Stance.Defensive) Pets1(Skill.Defence, s / 2);
        Pets1(Skill.Hitpoints, s / 3);
        if (hired) Pets1(Skill.Slayer, s);
        if (f.Foe.Boss) Meets("pet_" + f.Foe.Id, Pets.Kills(Hero[Skill.Slayer]), 1);
    }

    /// <summary>Opens what was found, a nest or a parcel, out of the bag or the bank; a scroll by its item works too. What was in it is in the bank and in the news.</summary>
    public bool Open(string item)
    {
        if (item.StartsWith("scroll")) return Open(item[^1] - '0');
        if (!Items.All.TryGetValue(item, out var i) || i.Kind != Kind.Find || !Hero.Take(item, 1)) return false;
        int tier = Tiers.For(item == "find_parcel" ? (int)Hero.Best : Hero[Finds.Of(item).Skill]);
        foreach (var (what, n) in Finds.Inside(item, tier, Roll)) { Hero.Add(Hero.Bank, what, n); News.Add(new(What.Drop, what, n, Worth: Items.Of(what).Kind == Kind.Look)); Note(what); }
        return true;
    }

    /// <summary>Rubs a lamp: its minutes go to one skill.</summary>
    public bool Rub(int kind, Skill s)
    {
        if (kind < 0 || kind >= Hero.Lamps.Length || Hero.Lamps[kind] == 0 || Hero[s] >= Levels.Most) return false;
        Hero.Lamps[kind]--; Gain(s, Lamps.Points(Hero, kind, s)); Say((int)s);
        return true;
    }

    // ---- a piece of work ----

    void Piece(Work w)
    {
        var job = w.Job; var skill = job.Skill; float each = job.Each;
        float saves = Hero.Saves(skill); bool free = saves > 0 && Roll() < saves;
        if (!free) foreach (var (i, n) in job.In) Hero.Take(i, n);
        if (skill == Skill.Prayer) Prayers.Fill(Hero, job.In.Length == 0 ? Prayers.Altar : Prayers.Bone * (1 + job.Id[^1] - '0'));
        if (skill == Skill.Firemaking) Hero.Warm = Math.Min(Hero.WarmMost, Hero.Warm + Hero.Gift(skill, Gift.Warms));
        int count = job.Out.Count; string item = job.Out.Item; bool banked = false;
        if (item == "coins") count = _site != null ? 0 : (int)(count * (1 + Hero.Gift(skill, Gift.Purse) + Hero.Perk(Does.Coins))) * (Doubles(skill) ? 2 : 1);
        else
        {
            if (skill == Skill.Fletching)
            {
                count += (int)Hero.Gift(skill, Gift.Arrows) - job.Out.Count;
                // feathers make straighter arrows out of the same log, so fewer end up in the fire
                if (Hero.Take("feather", 5)) count += 8;
            }
            float twice = Hero.Seconds2(skill);
            if (twice > 0 && Roll() < twice || free && job.In.Length == 0) count *= 2;
            if (Doubles(skill)) count *= 2;
            if (_patch == null && Chance(Does.Chain, skill)) item = item.StartsWith("ore") ? "bar" + item[3..] : item.StartsWith("fish") ? "dish" + item[4..] : item;
            if (Chance(Does.Bank, skill)) banked = true;
            else count = Math.Max(1, Math.Min(count, (int)((Hero.Room - Hero.Load) / Math.Max(0.001f, Items.Of(item).Weight))));
        }
        Say((int)skill);
        if (count > 0) { Hero.Add(banked ? Hero.Bank : Hero.Bag, item, count); News.Add(new(What.Made, item, count)); Note(item); Tell(Aim.Make, item, count); if (item != job.Out.Item) { Note(job.Out.Item); Tell(Aim.Make, job.Out.Item, count); } }
        if (skill == Skill.Thieving && Roll() < Seeds) { string seed = "seed" + Tiers.For(Math.Min(Hero[Skill.Farming], job.Level)); Hero.Add(Hero.Bag, seed, 1); News.Add(new(What.Drop, seed, 1)); }
        Turned(skill, each);
        if (_patch != null) Dug(job); else if (_site != null) Laid();
    }

    // ---- patches ----

    /// <summary>How a patch stands. Any place's name will do; beds at home are <see cref="Farm.Bed"/>.</summary>
    public Patch Patch(string patch)
    {
        if (!Hero.Patches.TryGetValue(patch, out var p)) return default;
        double part = p.Grown / Farm.Needs(p.Tier);
        return new(part >= 1 ? Growth.Ready : Growth.Growing, p.Tier, (float)Math.Min(1, part));
    }
    /// <summary>The best seed there is for this rider, or -1.</summary>
    public int Seed { get { for (int t = Tiers.For(Hero[Skill.Farming]); t >= 0; t--) if (Hero.Has("seed" + t) > 0) return t; return -1; } }
    static bool Homely(string patch) => patch.StartsWith("home_");
    bool Mine(string patch) => !Homely(patch) || Enumerable.Range(1, Home.Beds(Hero.Grade("garden"))).Any(i => Farm.Bed(i) == patch);
    public bool Plant(string patch, int tier) => tier is >= 0 and < 8 && patch != "" && Mine(patch) && !Hero.Patches.ContainsKey(patch) && Hero.Has("seed" + tier) > 0 && Dig("sow" + tier, patch);
    public bool Harvest(string patch) => Patch(patch) is { State: Growth.Ready } p && Dig("reap" + p.Tier, patch);
    bool Dig(string job, string patch) { if (Doing != Doing.Riding) return false; Leave(); _patch = patch; if (Begin2(Jobs.Of(job))) return true; _patch = null; return false; }
    /// <summary>Begins work that belongs to somewhere, and remembers where.</summary>
    bool Begin2(Job j) { var (patch, site) = (_patch, _site); if (Hero[j.Skill] < j.Level) return false; Leave(); (_patch, _site) = (patch, site); Aside = ByItself; _work = Set(j); _on = Doing.Working; return true; }
    /// <summary>What was worked at last.</summary>
    public Job? Last { get; private set; }
    Work Set(Job j) => new(Last = j, Ways.Of(j), Hero[j.Skill]) { Most = Aside ? Deepest : Held ? 0.75f : 1, Groove = Hero.Perk(Does.Start, j.Skill), Wider = Hero.Perk(Does.Wide, j.Skill) };

    void Dug(Job job)
    {
        string patch = _patch!; int tier = job.Id[^1] - '0'; string n = tier.ToString();
        if (job.In.Length > 0) { Hero.Patches[patch] = new(tier, 0); Did(Deed.Plant, n); Leave(); return; }
        var p = Hero.Patches[patch]; int left = p.Left - 1;
        if (left % Farm.HerbEvery == 0) { Hero.Add(Hero.Bag, "herb" + n, 1); News.Add(new(What.Made, "herb" + n, 1)); Note("herb" + n); Tell(Aim.Make, "herb" + n); }
        if (left > 0) { Hero.Patches[patch] = p with { Left = left }; return; }
        Hero.Patches.Remove(patch);
        if (Roll() < Hero.Gift(Skill.Farming, Gift.Seed)) { Hero.Add(Hero.Bag, "seed" + n, 1); News.Add(new(What.Drop, "seed" + n, 1)); }
        Learn(Skill.Farming, Levels.Pays(job.Level, Hero[Skill.Farming]) * Farm.Teaches);
        Did(Deed.Harvest, n); Leave();
    }
    void Grow(double by)
    {
        if (Hero.Patches.Count == 0 || by <= 0) return;
        float faster = 1 + Hero.Gift(Skill.Farming, Gift.Grow) + Hero.Has(Boon.Grow) + Hero.Perk(Does.Grows);
        foreach (var (at, p) in Hero.Patches.ToArray())
        {
            double needs = Farm.Needs(p.Tier); if (p.Grown >= needs) continue;
            double now = p.Grown + by * (faster + (Homely(at) ? Home.Soil(Hero.Grade("garden")) : 0));
            Hero.Patches[at] = p with { Grown = now }; if (now >= needs) News.Add(new(What.Ripe, at, p.Tier));
        }
    }

    // ---- prey ----

    bool Stalks(Job prey)
    {
        Leave(); Aside = ByItself; _hunt = new(Last = prey, Hero[Skill.Hunter], Hero.Gift(Skill.Hunter, Gift.Stalk)) { Wider = Hero.Perk(Does.Wide, Skill.Hunter) }; _on = Doing.Hunting;
        return true;
    }
    void Stalking(in Pedal p, float worth)
    {
        var h = _hunt!; double before = h.Points; string n = h.Prey.Id[^1..];
        h.Step(p, worth);
        Learn(Skill.Hunter, h.Points - before);
        if (h.In && _tick % Ride.Ticks == 0) Tell(Aim.Hold, "Hunter");
        if (h.News is not { } caught) return;
        Say((int)Skill.Hunter);
        if (!caught) { News.Add(new(What.Away, h.Prey.Id)); return; }
        News.Add(new(What.Bagged, h.Prey.Id, h.Caught, Skill: Skill.Hunter));
        int times = (Roll() < Hero.Seconds2(Skill.Hunter) ? 2 : 1) * (Doubles(Skill.Hunter) ? 2 : 1);
        foreach (var (item, count) in new[] { (h.Prey.Out.Item, h.Prey.Out.Count * times), ("raw" + n, 2 * times), ("feather", 6 * times) })
        {
            int fits = Math.Min(count, (int)((Hero.Room - Hero.Load) / Math.Max(0.001f, Items.Of(item).Weight))); if (fits <= 0) continue;
            Hero.Add(Hero.Bag, item, fits); News.Add(new(What.Made, item, fits)); Note(item); Tell(Aim.Make, item, fits);
        }
        Note("prey " + n); Did(Deed.Hunt, n); Turned(Skill.Hunter, h.Prey.Each);
        if (Hero.Load > Hero.Room - Items.Of(h.Prey.Out.Item).Weight) { News.Add(new(What.Full, h.Prey.Id)); Leave(); }
    }

    // ---- the house ----

    /// <summary>Works on a room: pays for its next grade if that isn't done yet, then lays the planks that are on the bike. False when something is missing.</summary>
    public bool Build(string room)
    {
        if (Doing != Doing.Riding || !Hero.Laid.ContainsKey(room) && !Hero.CanBuild(room)) return false;
        var c = Hero.Next(room)!.Value;
        if (Hero.Has("load" + c.Tier) == 0) return false;
        if (!Hero.Laid.ContainsKey(room)) Hero.Build(room);
        _site = room; if (Begin2(Jobs.Of("build" + c.Tier))) return true;
        _site = null; return false;
    }
    void Laid()
    {
        string room = _site!; var c = Hero.Next(room)!.Value;
        if (!Hero.Lay(room)) return;
        int grade = Hero.Grade(room);
        Learn(Skill.Construction, Levels.Pays(c.Level, Hero[Skill.Construction]) * 14);
        News.Add(new(What.Built, room, grade, Worth: true)); Note($"home {room} {grade}"); Did(Deed.Build, "any"); Leave();
    }
}
