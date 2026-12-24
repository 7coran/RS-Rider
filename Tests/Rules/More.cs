using Rider.Rules;
namespace Rider.Tests;

/// <summary>Everything beside fighting and working: what levels bring, patches, prey, the house, finds, the log, the clerk and the diaries.</summary>
static class More
{
    static Action<bool, string> Is = null!;
    static readonly Person s_who = new("", 0.72f, 0.9f, 9);
    static Adventure With(Hero h, Diaries? d = null, ulong seed = 7) { var a = new Adventure(h, new Dictionary<string, Quest>(), seed, null, d); a.Session.Seconds = 6000; return a; }
    static int Words(string s) => s.Split(' ').Length;

    public static void Run(Action<bool, string> check, IReadOnlyDictionary<string, Quest> quests, Diaries diaries, string folder, string old)
    {
        Is = check;
        Levels_(); Perks_(); Patches(); Prey(); House(); Luck(); Clerk(); Books(quests, diaries, folder); ChessRewards.Run(check, diaries, old); Saves(old); Bags(); Road_(); Long(quests);
    }

    /// <summary>What only shows after many evenings: a full purse, the last levels, a long while without news, and quests that wait for the total level.</summary>
    static void Long(IReadOnlyDictionary<string, Quest> quests)
    {
        var rich = new Hero(); Hero.Add(rich.Bank, "coins", Hero.Pile); Hero.Add(rich.Bank, "coins", 2_000_000_000); Is(rich.Has("coins") == Hero.Pile && rich.Take("coins", 5), "a purse that is too full bursts");
        foreach (var style in Enum.GetValues<Style>())
        {
            var h = new Hero { Style = style }; foreach (var s in new[] { Skill.Attack, Skill.Strength, Skill.Ranged, Skill.Magic }) h.Points[(int)s] = Levels.Total(99);
            h.Points[(int)Skill.Defence] = Levels.Total(98); Is(h.Learns(style) == Stance.Defensive, $"{style} at 99 never learns the last of Defence");
        }
        // whoever only rides on gets a parcel within the hour, also over several short evenings
        var dull = new Hero(); foreach (var s in Enum.GetValues<Skill>()) dull.Points[(int)s] = Levels.Total(99);
        int parcels = 0; for (int ride = 0; ride < 9; ride++) { var a = With(dull, null, (ulong)ride); a.Session.Seconds = 0; for (int i = 0; i < 20 * 60 * Ride.Ticks; i++) { a.Step(new(0.6f, 85)); parcels += a.News.Count(e => e.What == What.Sent); } }
        Is(parcels is 3 or 4, $"three dull hours brought {parcels} parcels");
        var late = quests.Values.Where(q => q.Total > 0).OrderBy(q => q.Total).ToArray();
        Is(late.Length > 30 && late.Zip(late.Skip(1)).All(x => x.Second.Total - x.First.Total >= 5), "two quests wait for the same total level");
        Is(Enumerable.Range(3, 5).All(s => late.Where(q => q.Seals == s).All(q => late.All(o => o.Seals <= s || o.Total > q.Total))), "a quest of a later seal opens at a lower total");
        var one = late[0]; var can = new Hero { Seals = 8 }; foreach (string q in quests.Keys) if (q != one.Id) can.Quests[q] = -1; foreach (var s in Enum.GetValues<Skill>()) can.Points[(int)s] = Levels.Total(one.Total / Levels.Count - 1);
        var j = new Journal(can, quests); Is(!j.Open(one) && j.Later == one, "a quest opens too early, or nobody says what it waits for");
        foreach (var s in Enum.GetValues<Skill>()) can.Points[(int)s] = Levels.Total(60); Is(j.Open(one) && j.Later == null, "a quest stays shut");
    }

    /// <summary>Every perk is told in few words, does what it says, and the later one of a kind is never the smaller.</summary>
    static void Perks_()
    {
        Is(Perks.List.Length == 6 * Levels.Count && Perks.List.Select(p => p.Name).Distinct().Count() == Perks.List.Length, "two perks of one name");
        foreach (var p in Perks.List) { Is(p.Says != "" && Words(p.Says) <= 11, $"{p.Name}: '{p.Says}'"); Is(Words(p.Name) <= 5, p.Name + " is a long name"); }
        foreach (var kind in Perks.List.GroupBy(p => (p.Skill, p.Does))) { var all = kind.ToArray(); for (int i = 1; i < all.Length; i++) Is(kind.Key.Does is Does.Nth or Does.Pass or Does.Double ? all[i].Much < all[i - 1].Much : all[i].Much >= all[i - 1].Much, $"{all[i].Name} is less than {all[i - 1].Name}"); }
        Hero At(Skill s, int level) { var h = new Hero(); h.Points[(int)s] = Levels.Total(level); return h; }
        Is(Math.Abs(At(Skill.Agility, 99).Roll - At(Skill.Agility, 98).Roll - 0.08f) < 0.01f, "the road doesn't move"); Is(At(Skill.Agility, 9).Perk(Does.Roll) == 0 && At(Skill.Agility, 10).Perk(Does.Roll) > 0, "a perk at the wrong level");
        Is(At(Skill.Strength, 10).Room - At(Skill.Strength, 9).Room >= 1, "no more room"); var strong = At(Skill.Strength, 99); Hero.Add(strong.Bag, "ore0", 5); Is(strong.Felt < strong.Load * 0.3f, "hills are as heavy as ever");
        // in passing: one now and then, never at every wheel's turn, and ripe patches come along
        var miner = With(At(Skill.Mining, 45)); for (int i = 0; i < 100; i++) { miner.Pass("mine"); miner.Hero.Seconds += 3; } int got = miner.Hero.Bag.Where(b => b.Key.StartsWith("ore")).Sum(b => b.Value); Is(got == 2, $"{got} ores in five minutes of passing");
        var thief = With(At(Skill.Thieving, 99)); thief.Pass(""); Is(thief.Hero.Has("coins") > 100, "a master's hand finds nothing"); int had = thief.Hero.Has("coins"); thief.Pass(""); Is(thief.Hero.Has("coins") == had, "twice at once");
        var farmer = With(At(Skill.Farming, 65)); farmer.Hero.Patches["allotment"] = new(0, 1e9); Hero.Add(farmer.Hero.Bag, "seed0", 1); farmer.PassPatch("allotment");
        Is(farmer.Hero.Has("crop0") == Farm.Picks && farmer.Hero.Patches.ContainsKey("allotment") && farmer.Hero.Patches["allotment"].Grown < 1, "a ripe patch stays as it was");
        // work: warm from the start, wider, and every so many twice
        var smith = With(At(Skill.Smithing, 45)); Hero.Add(smith.Hero.Bank, "ore0", 100); Is(smith.Begin(Jobs.Of("smelt0")) && smith.Work!.Groove == 0.4f && smith.Work.Wider == 0.02f, "a cold forge");
        // fights: the first big blow is free, and spirit is there at once
        var guard = At(Skill.Defence, 10); guard.Points[(int)Skill.Attack] = Levels.Total(10); var f = With(guard); f.Begin(Foes.Of("rat")); Is(f.Fight!.Shields == 1 && f.Fight.Spirit == 0.25f, "no shield, no spirit");
        var easy = With(At(Skill.Prayer, 10)); easy.Hero.PrayerLeft = 1; for (int i = 0; i < 60 * Ride.Ticks; i++) easy.Step(new(0.5f, 80, 0)); Is(Math.Abs(easy.Hero.PrayerLeft - 3) < 0.1f, $"easy legs gave {easy.Hero.PrayerLeft - 1}");
        // nobody gets rich by free spells: they teach nothing
        var mage = With(At(Skill.Magic, 99)); Hero.Add(mage.Hero.Bag, "food0", 40); foreach (var (r, n) in Spells.Of("high_alchemy").Costs) Hero.Add(mage.Hero.Bank, r, n * 40); for (int i = 0; i < 40; i++) mage.Cast(Spells.Of("high_alchemy"), "food0");
        int left = Spells.Of("high_alchemy").Costs.Sum(c => mage.Hero.Has(c.Rune)) / Spells.Of("high_alchemy").Costs.Sum(c => c.Count); Is(left is > 20 and < 40, $"{left} of 40 spells were free");
        Console.WriteLine($"{Perks.List.Length} perks; at 99 everywhere: {string.Join(", ", Enum.GetValues<Does>().Select(d => $"{d} {Perks.List.Where(p => p.Does == d).Sum(p => p.Much):0.##}"))}");
    }

    static void Levels_()
    {
        int lines = 0;
        foreach (var s in Enum.GetValues<Skill>())
        {
            var names = new HashSet<string>();
            for (int l = 2; l <= Levels.Most; l++)
            {
                var all = Unlocks.At(s, l); lines += all.Count;
                Is(all.Count > 0, $"{s} {l} brings nothing");
                foreach (string t in all) Is(Words(t) <= (Perks.Of(s, l) != null && t == all[0] ? 16 : 9), $"{s} {l}: '{t}' is {Words(t)} words");
                Is(all.Distinct().Count() == all.Count, $"{s} {l} says something twice");
                if (Unlocks.Milestone(s, l) is { } name) Is(names.Add(name) && all.Any(t => t.Contains(name + ": ")), $"{s} {l}: {name} brings nothing");
                Is(Unlocks.At(s, Gift.Find, l) is 0 or > 4 or > 0.01f and < 0.3f, $"{s} {l}: a find in {Unlocks.At(s, Gift.Find, l)}");
                // what it says is what the rules use, and every step of a number is announced
                foreach (var n in Unlocks.Of(s))
                {
                    float was = Unlocks.At(s, n.Gift, l - 1), now = Unlocks.At(s, n.Gift, l);
                    if (was != now) Is(n.Write(was) != n.Write(now) && all.Any(t => t.EndsWith(n.Line(now))), $"{s} {l}: {n.Name} goes from {was} to {now} and nobody is told");
                }
            }
            // nobody waits long for the next big thing
            var h = new Hero(); int far = 0;
            for (int l = 1; l < Levels.Most; l++) { h.Points[(int)s] = Levels.Total(l); var (at, text) = Unlocks.Next(h, s); far = Math.Max(far, at - l); Is(at > l && text.Length > 0, $"{s} {l}: nothing to look forward to"); }
            Is(far <= 9, $"{s}: {far} levels until something big");
            h.Points[(int)s] = Levels.Total(99); Is(Unlocks.Next(h, s) == (0, "") && Unlocks.Numbers(h, s).Count >= 4, $"{s} at 99");
        }
        Console.WriteLine($"{lines} things for {Levels.Count} skills of {Levels.Most} levels");
        // the numbers in play: as many second ores, saved bars and quicker pieces as promised
        foreach (var (id, level) in new[] { ("mine4", 60), ("smelt4", 60), ("chop1", 30), ("cook2", 80) })
        {
            var j = Jobs.Of(id); var h = Checks.Equal(level, 4, Style.Melee); h.Points[(int)Skill.Prayer] = 0;       // no perks for the easy stretches: they aren't what is counted here
            foreach (var (i, n) in j.In) Hero.Add(h.Bank, i, 100_000);
            int had = j.In.Length > 0 ? h.Has(j.In[0].Item) : 0, made = 0, got = 0; double seconds = 0, plain = 0;
            var a = With(h);
            while (made < 1500) { if (a.Doing != Doing.Working) { h.Bag.Clear(); a.Begin(j); } int before = a.Work!.Made; a.Step(new(1, 0)); seconds += Ride.Dt * Work.Rate(a.Session.Worth(1), a.Work?.Groove ?? 1) * (1 + (h.Smooth - 1) * (a.Work?.Groove ?? 1)); if (a.News.Any(e => e.What == What.Made && e.Who == j.Out.Item)) { made++; got += a.News.First(e => e.What == What.Made && e.Who == j.Out.Item).Count; h.Bag.Clear(); } plain = made * j.Each; h[j.Skill].ToString(); h.Points[(int)j.Skill] = Levels.Total(level); }
            int nth = Perks.Best(h, Does.Nth, j.Skill);
            float says = j.In.Length > 0 ? h.Saves(j.Skill) : (1 + h.Seconds2(j.Skill)) * (1 + (nth > 0 ? 1f / nth : 0)) - 1, is_ = j.In.Length > 0 ? 1 - (had - h.Has(j.In[0].Item)) / (float)(made * j.In[0].Count) : got / (float)made - 1;
            Is(Math.Abs(says - is_) < 0.04f, $"{id}: {says:P0} promised, {is_:P0} happened");
            Is(Math.Abs(plain / seconds - 1 - h.Gift(j.Skill, Gift.Speed)) < 0.02, $"{id}: {h.Gift(j.Skill, Gift.Speed):P1} faster promised, {plain / seconds - 1:P1} happened");
        }
        // what was learned is told whole, never more than once a second for a skill, and it adds up
        var one = Checks.Equal(20, 2, Style.Melee); one.Stance = Stance.Accurate; var b = With(one); double start = one.Points[(int)Skill.Attack]; long told = 0; int last = -100, tick = 0; Hero.Add(one.Bag, "food2", 50);
        for (int i = 0; i < 20 * 300; i++) { tick++; if (b.Doing == Doing.Riding) b.Begin(Foes.Of("skeleton")); b.Step(s_who.Next(b)); foreach (var e in b.News) if (e.What == What.Learned && e.Skill == Skill.Attack) { told += e.Count; Is(tick - last >= 20 || b.Fight == null, "points are told too often"); last = tick; } }
        Is(Math.Abs(one.Points[(int)Skill.Attack] - start - told) < 200 && told > 0, $"told {told} of {one.Points[(int)Skill.Attack] - start:0} points");
    }

    static void Patches()
    {
        var h = Checks.Equal(30, 3, Style.Melee); var a = With(h); Hero.Add(h.Bank, "seed3", 3);
        Is(!a.Begin(Jobs.Of("reap3")) && !a.Begin(Jobs.Of("sow3")) && !a.Harvest("hill") && !a.Plant("hill", 5) && !a.Plant("home_1", 3), "a harvest without a patch");
        Is(a.Seed == 3 && a.Plant("hill", 3) && a.Patch("hill").State == Growth.Empty, "nothing to plant");
        double sown = a.Session.Seconds; while (a.Doing == Doing.Working) a.Step(s_who.Next(a)); sown = a.Session.Seconds - sown;
        Is(a.Patch("hill") is { State: Growth.Growing, Part: 0 } && h.Has("seed3") == 2 && sown is > 20 and < 45, $"planting takes {sown:0} s");
        // standing about grows nothing, riding does, and the wall clock never counts
        for (int i = 0; i < 20 * 600; i++) a.Step(new(0, 0)); Is(a.Patch("hill").Part < 0.001f, "crops grow while nobody rides");
        double rides = 0; bool ripe = false; while (!ripe && rides < 20000) { a.Step(new(0.72f, 85), 7.4f * Ride.Dt); rides += Ride.Dt; ripe |= a.News.Any(e => e is { What: What.Ripe, Who: "hill" }); }
        Is(ripe && a.Patch("hill").State == Growth.Ready && rides / 60 is > 50 and < 130, $"a crop takes {rides / 60:0} minutes of riding");
        double farming = h.Points[(int)Skill.Farming]; Is(a.Harvest("hill"), "ready, and yet no harvest");
        for (int i = 0; i < 100; i++) a.Step(s_who.Next(a)); a.Leave();
        for (int k = 0; k < 9 && a.Patch("hill").State == Growth.Ready; k++) { a.PutAway(); a.Harvest("hill"); while (a.Doing == Doing.Working) a.Step(s_who.Next(a)); }
        Is(a.Patch("hill").State == Growth.Empty && h.Has("crop3") >= 6 && h.Has("herb3") == 3 && h.Points[(int)Skill.Farming] > farming, $"a harvest of {h.Has("crop3")} and {h.Has("herb3")} herbs");
        h.Home["garden"] = 2; Is(a.Plant("home_2", 3) && a.Site == null, "no bed at home"); a.Leave(); Is(!a.Plant("home_3", 3), "a bed too many");
        Console.WriteLine($"A crop takes {rides / 60:0} minutes of riding");
    }

    static void Prey()
    {
        foreach (bool feet in new[] { false, true }) foreach (var (usual, care) in new[] { (0.62f, 0.75f), (0.72f, 0.9f), (0.82f, 0.97f) })
        {
            int caught = 0, away = 0; double push = 0, longest = 0, time = 0;      // an hour a tier, or it is luck
            for (int t = 0; t < 8; t += 7)
            {
                var h = Checks.Equal(Tiers.All[t].Level, t, Style.Melee); var a = With(h, seed: (ulong)t + 3); var who = new Person("", usual, care, 11 + t, feet); a.Session.Seconds = 600; a.Grade = Grade.Of(usual < 0.65f ? Difficulty.Medium : Difficulty.Elite);
                for (int i = 0; i < 20 * 60 * 60; i++)
                {
                    if (a.Doing != Doing.Hunting) { a.PutAway(); a.Begin(Jobs.Of("hunt" + t)); }
                    if (a.Hunt is { } x) { Is(Words(x.Call) <= 3, x.Call + " is too long to read"); push = (x.Band.Low + x.Band.High) / 2 > 0.95f ? push + Ride.Dt : 0; longest = Math.Max(longest, push); }
                    a.Step(who.Next(a)); time += Ride.Dt;
                    foreach (var e in a.News) if (e.What == What.Bagged) caught++; else if (e.What == What.Away) away++;
                }
                Is(h.Has("hide" + t) > 0 && h.Has("raw" + t) > 0 && h.Has("feather") > 0, "prey leaves nothing");
            }
            Console.WriteLine($"Hunting at {usual}{(feet ? " on foot" : "")}: {caught} caught, {away} got away, one in {time / Math.Max(1, caught):0} s, the longest push {longest:0} s");
            Is(caught > away * 2 && time / Math.Max(1, caught) < 130 && longest <= Ride.PushMost * 2, $"hunting is too hard at {usual}, on foot {feet}");
        }
        // sitting still or sprinting all the way catches nothing much
        foreach (float e in new[] { 0.5f, 1.3f }) { var h = Checks.Equal(20, 2, Style.Melee); var a = With(h); a.Begin(Jobs.Of("hunt2")); int n = 0; for (int i = 0; i < 20 * 600; i++) { a.Step(new(e, 90)); n += a.News.Count(x => x.What == What.Bagged); } Is(n <= 3, $"{n} caught at a stubborn {e}"); }
        // feathers make arrows, and arrows can still be made without
        int Arrows(int feathers) { var h = Checks.Equal(1, 0, Style.Ranged); Hero.Add(h.Bank, "log0", 1); if (feathers > 0) Hero.Add(h.Bank, "feather", feathers); var a = With(h); a.Begin(Jobs.Of("fletch0")); while (a.Doing == Doing.Working && h.Has("arrow0") == 0) a.Step(s_who.Next(a)); return h.Has("arrow0"); }
        Is(Arrows(0) == 25 && Arrows(5) == 33, $"{Arrows(0)} arrows plain, {Arrows(5)} with feathers");
    }

    static void House()
    {
        long all = 0;
        foreach (var r in Home.Rooms)
        {
            Is(r.Grades is >= 4 and <= 8, r.Name); string was = Home.Does(r.Id, 0);
            for (int g = 1; g <= r.Grades; g++) { var c = Home.Cost(r.Id, g); all += c.Coins; string does = Home.Does(r.Id, g); Is(does != was && Words(does) <= 9 && (g == 1 || c.Coins > Home.Cost(r.Id, g - 1).Coins), $"{r.Name} {g}: {does}"); was = does; }
        }
        Is(Home.Rooms.Length == 8, "rooms");
        var h = Checks.Equal(99, 7, Style.Melee); h.Seals = 8; var a = With(h);
        Is(!a.Build("shed") && !h.Build("shed") && !h.Saw(0), "a house out of nothing");
        h.Bank["coins"] = 100_000_000; for (int t = 0; t < 8; t++) { Hero.Add(h.Bank, "log" + t, 500); Hero.Add(h.Bank, "bar" + t, 100); }
        Is(!h.Saw(0, 1000), "more planks than the bike holds");
        float room = h.Room; int bites = h.Bites, trips = 0; double seconds = a.Session.Seconds;
        while (h.Grade("shed") < 6 && trips < 100)
        {
            var c = h.Next("shed")!.Value; int k = c.Loads - h.Laid.GetValueOrDefault("shed"); while (k > 0 && !h.Saw(c.Tier, k)) k--;
            a.PutAway(); Is(h.Has("load" + c.Tier) > 0, "banks take planks"); Is(a.Build("shed"), "the shed can't be built"); trips++;
            while (a.Doing == Doing.Working) a.Step(s_who.Next(a));
        }
        Is(h.Grade("shed") == 6 && h.Next("shed") == null && !a.Build("shed") && Math.Abs(h.Room - room - Home.Kilos(6)) < 0.01f, $"a shed of grade {h.Grade("shed")}, {h.Room} kg");
        Console.WriteLine($"A shed takes {trips} loads home and {(a.Session.Seconds - seconds) / 60:0} minutes of building; the whole house costs {all:N0} coins");
        h.Home["kitchen"] = 6; Is(h.Bites == bites + 6, "the kitchen packs nothing"); Hero.Add(h.Bank, "food7", 40); a.Pack(); Is(h.Bag["food7"] == h.Bites, "bites don't fit");
        // a rested ride teaches more at its start and only there
        double Learns(int hearth, double at) { var x = Checks.Equal(50, 4, Style.Melee); x.Home["hearth"] = hearth; var b = With(x); b.Session.Seconds = at; b.Begin(Jobs.Of("mine0")); double was = x.Points[(int)Skill.Mining]; for (int i = 0; i < 400; i++) b.Step(new(0.8f, 60)); return x.Points[(int)Skill.Mining] - was; }
        Is(Math.Abs(Learns(8, 0) / Learns(0, 0) - 1 - Home.Rested / (1 + Checks.Equal(50, 4, Style.Melee).Perk(Does.Learns))) < 0.001 && Learns(8, 24 * 60 + 1) == Learns(0, 24 * 60 + 1), "the hearth teaches wrongly");
        h.Home["vault"] = 6; h.Points[(int)Skill.Mining] = Levels.Total(99); Is(Exchange.Left(h, "ore0") == (int)(30 * (1 + Home.Credit(6))), "the vault changes nothing"); h.Home.Remove("trophies"); h.Seals = 0; Is(h.Next("trophies")!.Value.Seals == 1 && !h.CanBuild("trophies"), "heads without a boss");
    }

    static void Luck()
    {
        foreach (var f in Finds.List)
        {
            var h = Checks.Equal(50, 4, Style.Melee); h.Counts["log rank"] = 99; var a = With(h, seed: 5); Is(!a.Open(f.Id), "opened nothing"); Hero.Add(h.Bag, f.Id, 400); int looks = 0; long coins = 0;
            for (int i = 0; i < 400; i++) { a.News.Clear(); Is(a.Open(f.Id), f.Id + " stays shut"); var got = a.News.Where(e => e.What == What.Drop).ToArray(); Is(got.Length is >= 2 and <= 4 && got.All(e => Items.All.ContainsKey(e.Who)), $"{f.Id} holds {got.Length} things"); looks += got.Count(e => e.Who == f.Look); coins += got.Where(e => e.Who == "coins").Sum(e => e.Count); }
            Is(looks is > 5 and < 45 && Words(f.Says) <= 12, $"{looks} looks in 400 of {f.Name}");
        }
        Is(Pets.List.Length == Levels.Count + 8 && Pets.List.Select(p => p.Name).Distinct().Count() == Pets.List.Length && Pets.List.All(p => Items.Place(p.Id) == "pet"), "pets");
        // how long finds and pets keep people waiting, a rock at a time
        var waits = new List<int>(); int since = 0; var m = Checks.Equal(40, 3, Style.Melee); var w = With(m, seed: 99); double hours = 0;
        for (int i = 0; i < 20 * 3600 * 20 && waits.Count < 80; i++)
        {
            if (w.Doing != Doing.Working) { m.Bag.Clear(); w.Begin(Jobs.Of("mine3")); }
            w.Step(new(0.8f, 60)); m.Points[(int)Skill.Mining] = Levels.Total(40); hours += Ride.Dt / 3600;
            if (w.News.Any(e => e.What == What.Made)) since++;
            if (w.News.Any(e => e.What == What.Find)) { waits.Add(since); since = 0; }
        }
        float one = Unlocks.At(Skill.Mining, Gift.Find, 40); Console.WriteLine($"A geode takes {waits.Average():0} rocks of {one} promised, for the unluckiest of {waits.Count} {waits.Max()}, or {hours * 60 / waits.Count:0} minutes");
        Is(waits.Average() < one && waits.Average() > one * 0.5 && waits.Max() < one * 4, "geodes are not as promised");
        var pets = new List<double>();
        for (int k = 0; k < 40; k++)
        {
            var h = Checks.Equal(50, 4, Style.Melee); var a = With(h, seed: (ulong)k * 13 + 1); double t = 0;
            // the road's own pet: one look a second, so an hour is quickly ridden
            while (!h.Got.Contains("pet_agility") && t < 400) { for (int i = 0; i < 72000; i++) a.Step(new(0.7f, 85)); t++; h.Points[(int)Skill.Agility] = Levels.Total(50); }
            pets.Add(t); if (k == 0) Is(h.Has("pet_agility") == 1 && h.Show("pet_agility") && h.Shown["pet"] == "pet_agility", "a pet can't be shown");
        }
        pets.Sort(); Console.WriteLine($"The road's pet takes {pets.Average():0} hours at level 50 of {Pets.Hours(50):0} promised, for the unluckiest of 40 {pets[^1]:0}");
        Is(pets.Average() > Pets.Hours(50) * 0.4 && pets.Average() < Pets.Hours(50) * 1.1 && pets[^1] < Pets.Hours(50) * 4, "pets are not as rare as promised");
    }

    static void Clerk()
    {
        var h = Checks.Equal(40, 3, Style.Melee); var a = With(h);
        Is(!Bounty.Buy(h, "seeds"), "bought with nothing"); int sum = 0;
        for (int i = 1; i <= 10; i++)
        {
            a.NewContract(); var f = Foes.Of(h.Contract!); h.ContractLeft = 1; int pays = (int)(Bounty.Pays(f, i, false) * (1 + h.Perk(Does.Points))), had = Bounty.Points(h);
            while (h.Contract != null) { if (a.Doing == Doing.Riding) { h.Bag.Clear(); Hero.Add(h.Bag, "food3", 12); a.Begin(f); } a.Step(s_who.Next(a)); if (a.News.Any(e => e.What == What.Points)) break; }
            Is(Bounty.Points(h) - had == pays, $"contract {i} paid {Bounty.Points(h) - had} and not {pays}"); sum += pays;
        }
        Is(Bounty.Contracts(h) == 10 && Bounty.Pays(Foes.Of("bear"), 10, false) == 5 * Bounty.Pays(Foes.Of("bear"), 9, false) && Bounty.Pays(Foes.Of("bear"), 5, false) == 3 * Bounty.Pays(Foes.Of("bear"), 9, false), "the fifth and the tenth");
        h.Counts["bounty points"] = 1000; string no = Bounty.Fit(h)[0].Id, yes = Bounty.Fit(h)[1].Id;
        Is(Bounty.Buy(h, "block", no) && !Bounty.May(h, "block", no) && Bounty.Buy(h, "favourite", yes) && !Bounty.Buy(h, "favourite", no) && !Bounty.Buy(h, "block", "gate1") && !Bounty.Buy(h, "favourite"), "names on the clerk's list");
        int liked = 0, blocked = 0; for (int i = 0; i < 400; i++) { a.NewContract(); if (h.Contract == yes) liked++; if (h.Contract == no) blocked++; }
        float fair = 400f * Bounty.Liked / Bounty.Fit(h).Count; Is(blocked == 0 && Math.Abs(liked - fair) < 60, $"a favourite came {liked} times, a blocked one {blocked}"); Is(Bounty.Unblock(h, no) && !Bounty.Blocked(h).Any(), "a name stays on the list");
        foreach (var o in Bounty.List) if (!o.OnFoe) Is(Bounty.Buy(h, o.Id) && Bounty.Buy(h, o.Id) == o.Again, $"{o.Name} can't be bought, or twice");
        int most = 0; for (int i = 0; i < 100; i++) { a.NewContract(); most = Math.Max(most, h.ContractLeft); } Is(most > 14 && h.Lamps[0] > 0 && h.Has("hat_peg") == 1, "what was bought does nothing");
        int fishing = (int)h.Points[(int)Skill.Fishing]; h.Lamps[2] = 1; Is(a.Rub(2, Skill.Fishing) && !a.Rub(2, Skill.Fishing) && h.Points[(int)Skill.Fishing] > fishing + 1000, "a lamp stays dark");
    }

    static void Books(IReadOnlyDictionary<string, Quest> quests, Diaries diaries, string folder)
    {
        // the log: every entry once, all of them to be had, ranks in order
        var ids = Log.Pages.SelectMany(p => p.Entries).Select(e => e.Id).ToArray(); Is(ids.Distinct().Count() == ids.Length && Log.All == ids.Length - Log.Chess.Entries.Length, "an entry is there twice");
        foreach (string look in Items.Looks) Is(Log.Knows(look), look + " is in no page");
        Is(Log.Ranks.Zip(Log.Ranks.Skip(1)).All(p => p.First.Count < p.Second.Count) && Log.Ranks[^1].Count == Log.All, "ranks");
        var h = Checks.Equal(50, 4, Style.Melee); var a = With(h); foreach (string l in Items.Looks) Hero.Add(h.Bank, l, 1); float luck = h.Luck;
        for (int i = 0; i < 40; i++) a.Step(new(0.7f, 85)); Is(h.Got.Count >= Items.Looks.Length && h.Title != "" && h.Luck > luck && Log.Done(h).Have == h.Got.Count - Log.Done(h, Log.Chess).Have && h.Lamps.Sum() > 2, $"{h.Got.Count} in the log and no rank");
        h.Called = "Local Nuisance"; Is(h.Title == "Local Nuisance" && h.Titles(diaries).Count() == Log.RankOf(h), "titles");
        // the diaries: all there, each to be done to its end, and each gives something
        Is(diaries.All.Count == 16 && diaries.All.All(c => c.Errands.Length == 8 && c.Does.Length > 0 && Words(c.Does) <= 9), $"{diaries.All.Count} pages; {string.Join(", ", diaries.All.Where(c => c.Errands.Length != 8 || Words(c.Does) > 9).Select(c => c.Id))}");
        foreach (var c in diaries.All) foreach (var e in c.Errands)
        {
            if (e.Deed == Deed.Quests) Is(e.Count <= quests.Values.Sum(q => q.Points), $"{e.Says} There are only {quests.Values.Sum(q => q.Points)}");
            if (e.Deed == Deed.Log) Is(e.Count <= Log.All, e.Says); if (e.Deed == Deed.Total) Is(e.Count <= Levels.Count * 99, e.Says);
        }
        foreach (var c in diaries.All)
        {
            var x = Checks.Equal(99, 7, Style.Melee); x.Seals = 8; foreach (var q in quests.Values) x.Quests[q.Id] = -1; foreach (var r in Home.Rooms) x.Home[r.Id] = r.Grades; foreach (string id in ids) x.Got.Add(id); x.Counts["log rank"] = 99; x.Counts["chess best"] = 2000; x.Counts["chess longest"] = 20;
            var b = new Adventure(x, quests, 1, null, diaries); int lamps = x.Lamps[c.Kind]; float was = x.Has(c.Boon);
            foreach (var e in c.Errands) { Is(Diaries.State(x, c, e, 99).Of == e.Count, "state"); if (Told(e.Deed) is { } aim) b.Tell(aim, e.What, e.Count); else if (e.Deed < Deed.Level) foreach (var (y, z) in diaries.Did(x, e.Deed, e.What, e.Count) ?? []) diaries.Close(x, y); }
            for (int i = 0; i < 80; i++) b.Step(new(0.7f, 85));
            Is(Diaries.Done(x, c) && x.Lamps[c.Kind] == lamps + (c.Dark ? 0 : 1) && x.Has(c.Boon) >= was + c.By - 0.001f, $"{c.Id} can't be finished: {string.Join(", ", c.Errands.Where(e => !Diaries.State(x, c, e, 99).Done).Select(e => e.Id))}");
        }
        static Aim? Told(Deed d) => d switch { Deed.Kill => Aim.Kill, Deed.Make => Aim.Make, Deed.Hold => Aim.Hold, Deed.Ride => Aim.Ride, Deed.Climb => Aim.Climb, Deed.Chase => Aim.Chase, _ => null };
        // a better metal does as well, a world without a place does without the errand
        var y0 = new Hero(); var d0 = new Diaries([("t", "easy T\ngives Luck 0.1\na make bar2 5 Five steel bars.\nb ride moon Go to the moon.\n")], ["square"]);
        Is(d0.All[0].Errands.Length == 1 && d0.Did(y0, Deed.Make, "bar1", 9) == null && d0.Did(y0, Deed.Make, "ore4", 9) == null && d0.Did(y0, Deed.Make, "bar4", 3) == null && d0.Did(y0, Deed.Make, "bar2", 2)?.Count == 1 && d0.Close(y0, d0.All[0]) && !d0.Close(y0, d0.All[0]) && y0.Luck > 1.09f, "counting errands");
        Is(Diaries.Folder(folder, []).All.All(c => c.Errands.All(e => e.Deed != Deed.Ride)), "places that aren't there");
        foreach (string bad in new[] { "a kill rat 5 Hm", "easy T\na kill rat 5 Hm", "easy T\ngives Luck 0.1\na kill nobody 5 Hm", "easy T\ngives Luck 0.1\na room shed 9 Hm", "easy T\ngives Luck 0.1\na climb any 5 Hm\na climb any 6 Hm", "easy T\ngives Nothing 3\na climb any 5 Hm" }) try { Diaries.Read("x", bad); Is(false, $"'{bad}' is taken for a diary"); } catch (InvalidDataException) { }
        Is(!diaries.All.SelectMany(c => c.Errands).Any(e => Checks.Bikish(e.Says)), "an errand that says nothing to feet");
    }

    /// <summary>A save from before all of this, as the older game wrote it.</summary>
    static void Saves(string old)
    {
        var h = Save.Read(old); Is(h[Skill.Mining] == 40 && h[Skill.Farming] == 1 && h.Has("ore3") == 12 && h.Got.Contains("ore3") && h.Got.Contains("kill rat") && h.Got.Contains("gear Weapon 0 Melee") && h.Lamps.Length == 4, "an old save doesn't load");
        var a = With(h); for (int i = 0; i < 25; i++) a.Step(new(0.7f, 85)); Is(h.Title == Log.Ranks[0].Title || h.Got.Count < 10, "an old rider has no title");
        var k = Checks.Equal(50, 4, Style.Melee); k.Patches["hill"] = new(4, 12.25, 5); k.Home["shed"] = 3; k.Laid["hearth"] = 1; k.Diary["x y"] = 4; k.Diary["x z"] = -1; k.Lamps[2] = 3; k.Called = "Me"; k.Got.Add("pet_mining"); Hero.Add(k.Bag, "load2", 3); k.Sweep();
        var r = Save.Read(Save.Text(k)); Is(Save.Text(r) == Save.Text(k) && r.Patches["hill"] == new Plot(4, 12.25, 5) && r.Grade("shed") == 3 && r.Laid["hearth"] == 1 && r.Diary["x z"] == -1 && r.Lamps[2] == 3 && r.Title == "Me" && r.Got.Contains("pet_mining"), "a save forgets something new");
    }

    /// <summary>What an hour of nothing but riding teaches, by how it is ridden, and that it stays well behind a job.</summary>
    static void Road_()
    {
        Skill[] extra = [Skill.Strength, Skill.Hitpoints, Skill.Defence, Skill.Attack];
        // effort and slope by the second; the minutes are what a job would have needed for the same points
        (Hero Hero, double[] Minutes) Ride1(string? name, Func<int, (float Effort, float Slope)> rides, int seconds = 3600, bool quiet = true, float share = 1, Difficulty level = Difficulty.Elite, bool feet = false)
        {
            var h = new Hero(); var a = With(h); (a.Quiet, a.Share, a.Grade, a.Session.Seconds) = (quiet, share, Grade.Of(level), 0); double[] minutes = new double[Levels.Count], was = [.. h.Points];
            for (int i = 0; i < seconds * Ride.Ticks; i++)
            {
                var (e, slope) = rides(i / Ride.Ticks); float speed = 7.5f * MathF.Cbrt(MathF.Max(e, 0.05f) / 0.75f) / (1 + 12 * slope); a.Step(new(e, 85, OnFoot: feet), speed * Ride.Dt, speed * slope * Ride.Dt);
                foreach (var s in extra) { minutes[(int)s] += (h.Points[(int)s] - was[(int)s]) / Levels.Rate(h[s]); was[(int)s] = h.Points[(int)s]; }
            }
            if (name != null) Console.WriteLine($"{name}: {h.Climbed:0} m up, {string.Join(", ", extra.Prepend(Skill.Agility).Select(s => $"{s} {h[s]}"))}; {minutes.Sum() / (seconds / 60.0):P0} of a job beside Agility");
            return (h, minutes);
        }
        int Up(Hero h, Skill s) => h[s] - new Hero()[s]; float Hill(int t) => t % 600 < 210 ? 0.045f : 0;
        var easy = Ride1("An easy hour", t => (0.52f, Hill(t))); Is(Up(easy.Hero, Skill.Hitpoints) >= 2 && Up(easy.Hero, Skill.Strength) >= 1 && Up(easy.Hero, Skill.Attack) + Up(easy.Hero, Skill.Defence) == 0, "an easy hour teaches the wrong things");
        // up the hills with a push, a sprint of 15 s every seven minutes, and twice ten minutes that are held
        (float, float) Mixed(int t) => (t % 400 is >= 380 and < 395 ? 1.3f : t is >= 900 and < 1500 or >= 2400 and < 3000 ? 0.85f : Hill(t) > 0 ? 0.8f : 0.66f, Hill(t));
        var usual = Ride1("An ordinary, varied hour", Mixed); Is(extra.Count(s => Up(usual.Hero, s) >= 2) >= 3 && extra.All(s => Up(usual.Hero, s) >= 1), "an ordinary hour teaches too little"); Is(usual.Minutes.Sum() is > 60 * 0.3 and < 60 * 0.48, $"an ordinary hour is {usual.Minutes.Sum():0} minutes of a job");
        var hard = Ride1("A hard hour in the hills", t => (t % 600 < 300 ? 0.98f : t % 120 < 20 ? 1.3f : 0.7f, t % 600 < 300 ? 0.06f : 0)); Is(hard.Hero[Skill.Strength] > usual.Hero[Skill.Strength] && hard.Minutes.Sum() is > 60 * 0.3 and < 60 * 0.65, $"a hard hour is {hard.Minutes.Sum():0} minutes of a job");
        // each by its own way of riding
        double Of(Skill s, float effort, int seconds = 600, bool feet = false) => Ride1(null, _ => (effort, 0), seconds, feet: feet).Minutes[(int)s];
        Is(Of(Skill.Strength, 0.9f) == 0 && Ride1(null, _ => (0.7f, 0.05f), 600).Minutes[(int)Skill.Strength] > 0.5, "Strength doesn't come from hills alone"); Is(Of(Skill.Defence, 0.7f) == 0 && Of(Skill.Defence, 0.85f, 50) == 0 && Of(Skill.Defence, 0.85f) > 1 && Of(Skill.Defence, 0.74f, 600, true) > 1, "Defence doesn't come from holding a tempo"); Is(Of(Skill.Attack, 1.05f) == 0 && Of(Skill.Attack, 1.3f, 20) > 0.3, "Attack doesn't come from sprints");
        Is(Math.Abs(Of(Skill.Attack, 1.3f, 60) - Of(Skill.Attack, 1.3f, 40)) < 0.01, "a sprint goes on teaching for ever"); Is(Ride1(null, _ => (0, 0.05f), 600).Minutes.Sum() == 0 && Of(Skill.Hitpoints, 0.3f) == 0, "legs that hang learn");
        // nobody gets further by going at it like mad: sprints with every breath, or an hour and a half at the limit
        var mad = Ride1(null, t => (t % 40 < 20 ? 1.5f : 0.5f, 0.08f), 3600); Is(mad.Minutes.Sum() < 60 * 0.85 && mad.Minutes.Max() < 30, $"a mad hour is {mad.Minutes.Sum():0} minutes of a job"); var late = Ride1(null, t => (t < 1800 ? 1 : t % 200 < 20 ? 1.4f : 0.6f, 0), 3600); Is(late.Minutes[(int)Skill.Attack] == 0, "sprints still pay after the hard minutes are used up");
        // the adventure pays its share, auto-travel and difficulty as with everything
        double all = usual.Minutes.Sum(); Is(Math.Abs(Ride1(null, Mixed, quiet: false).Minutes.Sum() / all - Road.Afield) < 0.05, "the road in the adventure doesn't pay its share"); Is(Math.Abs(Ride1(null, Mixed, share: 0.9f).Minutes.Sum() / all - 0.9) < 0.03, "auto-travel costs the road nothing"); Is(Ride1(null, t => (0.5f, 0), level: Difficulty.Easy).Minutes[(int)Skill.Hitpoints] is > 5 and < 12, "an easy game doesn't pay by its own measure");
        var again = Ride1(null, Mixed); Is(again.Hero.Points.SequenceEqual(usual.Hero.Points), "the same riding teaches something else");
    }

    static void Bags()
    {
        var start = new Hero(); var end = Checks.Equal(99, 7, Style.Melee); foreach (var s in new[] { Slot.Frame, Slot.Wheels, Slot.Drivetrain }) end.Give(new(s, 7)); foreach (var r in Home.Rooms) end.Home[r.Id] = r.Grades;
        Console.WriteLine($"Bags hold {start.Room:0.0} kg at first and {end.Room:0.0} at the very end");
        Is(start.Room is >= 9 and <= 12 && end.Room <= 33, "bags that no legs can carry");
    }
}
