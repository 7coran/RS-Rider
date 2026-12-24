using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Bike.Training;

namespace Rider.Game;

using Way = Rider.Bike.Training.Way;

/// <summary>
/// `Rider film-statistics OUT`: five months of made-up rides, runs and keyboard, then a real few minutes on a made-up trainer, then every page of the statistics and the
/// summary at the end, gone through with the buttons of the bike alone. `-new` begins with nothing. Fails when a button doesn't do what it should.
/// </summary>
static class FilmStatistics
{
    /// <summary>One made-up ride with hills and pushes in it.</summary>
    static RideLog Made(DateTime at, int minutes, float ftp, float hard, Random r)
    {
        var log = new RideLog(at, ftp); double metres = 0; float height = 60, slope = 0; double pulse = 95; float push = 0;
        for (int i = 0; i < minutes * 60; i++)
        {
            if (i % 150 == 0) slope = (float)(r.NextDouble() * 0.09 - 0.04); if (i % 240 == 0) push = r.NextDouble() < 0.35 ? (float)(0.25 + r.NextDouble() * 0.5) : 0; float warm = Math.Min(1, i / 400f);
            float w = Math.Max(0, ftp * (hard * (0.6f + 0.4f * warm) + slope * 3 + (i % 240 < 50 ? push : 0)) + (float)(r.NextDouble() - 0.5) * 30); pulse += (90 + w / ftp * 75 - pulse) * 0.02; float speed = Math.Clamp(8.5f - slope * 70 + (w / ftp - 0.7f) * 4, 2.5f, 15); metres += speed; height += speed * slope;
            log.Samples.Add(new((uint)(RideLog.Seconds(at) + i), (ushort)w, (byte)(82 + r.Next(9)), (byte)pulse, speed, metres, height, float.NaN, float.NaN));
        }
        return log;
    }
    static void Past(string dir)
    {
        var r = new Random(7); var book = new Records(); var kept = new Outings(dir, new()); var today = DateTime.Today; string[] foes = ["rat", "imp", "thug", "guard"];
        for (int day = 150; day > 0; day--)
        {
            var at = today.AddDays(-day).AddHours(18).AddMinutes(r.Next(90)).ToUniversalTime(); float ftp = 188 + (150 - day) * 0.16f; double what = r.NextDouble(); if (day is > 60 and < 72) continue;
            if (what < 0.36)
            {
                var log = Made(at, 25 + r.Next(60), ftp, 0.62f + (float)r.NextDouble() * 0.2f, r); string file = $"{at.ToLocalTime():yyyy-MM-dd HH.mm} RS Rider.fit"; File.WriteAllBytes(Path.Combine(dir, file), FitFile.Write(log)); book.Rides.Add(Records.Note(log, file)); var (leg, power, lines) = Outing.Of(log, true, false);
                // the oldest ones are from before outings were kept
                if (day < 100) kept.Add(new() { Start = at, Bike = leg, Power = power, Lines = lines, File = file, Keys = r.Next(3) == 0 ? new(240, 1400, 12) : null, Earned = new() { Points = new() { ["Strength"] = 900 + r.Next(3000), ["Agility"] = 400 + r.Next(900), ["Hitpoints"] = 300 + r.Next(500), ["Mining"] = r.Next(800) }, Levels = new() { ["Strength"] = [20, 21] }, Beaten = new() { [foes[r.Next(4)]] = 1 + r.Next(6) }, Coins = r.Next(4000), Made = r.Next(20), Routes = [new("walls", "Once round the walls", 640 + r.Next(90), 2, 0, false, true, false)] } });
            }
            else if (what < 0.44) kept.Add(new() { Start = at, Foot = new(600 + r.Next(900), 1600 + r.Next(2500), 20 + r.Next(40), 79, 0), Earned = new() { Points = new() { ["Agility"] = 500 } } });
            else if (what < 0.5) kept.Add(new() { Start = at, Keys = new(900 + r.Next(900), 2600 + r.Next(2500), 20), Earned = new() { Points = new() { ["Cooking"] = 700 }, Coins = 300 } });
        }
        // what an adventure brings now and then, so that the pages have a story to tell
        string[] quests = ["Two Bowls", "Bin Day", "After You", "Big Game", "All's Well"], finds = ["Geode", "Bird's nest", "Lost pannier", "Somebody's purse"], skills = ["Strength", "Agility", "Hitpoints", "Mining"]; int nth = 0, strength = 20, other = 9; float best = 800; var story = kept.All.ToArray(); kept.All.Clear(); File.Delete(Path.Combine(dir, "outings.jsonl"));
        for (int day = 2; day > 0; day--) { var at = today.AddDays(-day).AddHours(17).ToUniversalTime(); if (story.Any(o => o.Day == today.AddDays(-day) && o.Bike != null)) continue; var (leg, power, lines) = Outing.Of(Made(at, 35 + day * 12, 214, 0.74f, r), true, false); story = [.. story.Append(new() { Start = at, Bike = leg, Power = power, Lines = lines, Earned = new() { Points = new() { ["Strength"] = 2100, ["Agility"] = 800 }, Coins = 900 } }).OrderBy(o => o.Start)]; }
        foreach (var o in story)
        {
            nth++; if (o.File != "" && o.Earned.Nothing) continue; float took = 640 + r.Next(170); var e = o.Earned with { Levels = [], Routes = [] }; if (o.Chief != Way.Keys && nth % 3 != 1) e.Levels[skills[nth % 2 == 0 ? 0 : 1 + nth % 3]] = nth % 2 == 0 ? [strength++, strength] : [other++, other];
            if (o.Bike != null && nth % 4 != 2) { e.Routes.Add(new("walls", "Once round the walls", took, 2, 0, false, true, took < best)); best = Math.Min(best, took); } if (nth % 7 == 3) e.Quests.Add(quests[nth / 7 % 5]); if (nth % 5 == 2) e.Finds.Add(finds[nth / 5 % 4]); kept.Add(o with { Earned = e });
        }
        // one evening on which everything happened
        {
            var at = today.AddDays(-2).AddHours(20).AddMinutes(12).ToUniversalTime(); var log = Made(at, 72, 212, 0.74f, new Random(3)); string file = $"{at.ToLocalTime():yyyy-MM-dd HH.mm} RS Rider.fit"; File.WriteAllBytes(Path.Combine(dir, file), FitFile.Write(log)); book.Rides.Add(Records.Note(log, file)); var (leg, power, lines) = Outing.Of(log, true, false);
            kept.Add(new() { Start = at, Bike = leg, Power = power, Lines = lines, File = file, Keys = new(200, 900, 4), Earned = new() { Points = new() { ["Strength"] = 6240, ["Agility"] = 2115, ["Mining"] = 1830, ["Hitpoints"] = 1420, ["Smithing"] = 640, ["Prayer"] = 212 }, Levels = new() { ["Mining"] = [18, 20], ["Strength"] = [31, 32] }, Beaten = new() { ["guard"] = 7, ["imp"] = 4, ["rat"] = 2 }, Coins = 5320, Made = 34,
                Quests = ["The Broken Chain"], Finds = ["Geode", "Bird's nest", "Geode"], Routes = [new("walls", "Once round the walls", 598, 1, 0, false, true, true)] } });
        }
        File.WriteAllText(Path.Combine(dir, "records.json"), System.Text.Json.JsonSerializer.Serialize(book));
    }

    /// <summary>Routes ridden again and again and getting faster, things found, and a hero who has learnt something: for the made-up rides that have none of it.</summary>
    static void Deeds(Play play)
    {
        var r = new Random(11); var all = play.Training.Ledger.Outings.All; var h = play.Hero; foreach (var (skill, points) in new[] { (Rules.Skill.Strength, 41000), (Rules.Skill.Agility, 23000), (Rules.Skill.Hitpoints, 19000), (Rules.Skill.Mining, 9000), (Rules.Skill.Attack, 12000), (Rules.Skill.Cooking, 5200) }) h.Points[(int)skill] = Math.Max(h.Points[(int)skill], points); h.Seals = Math.Max(h.Seals, 3); var routes = play.Routes.All.Where(play.Routes.Open).OrderBy(a => a.Km).Take(9).ToArray(); var tells = routes.Select(a => play.Routes.Tell(a)).ToArray(); string[] finds = [Rules.Items.Of("bell_rat").Name, Rules.Items.Of("hat_horns").Name, Rules.Items.Of("hat_skull").Name, Rules.Items.Of("flag_ghost").Name];
        int n = 0; for (int i = 0; i < all.Count; i++)
        {
            var o = all[i]; if (o.Bike == null || o.Earned.Nothing) continue; n++; int k = Math.Min(r.Next(routes.Length), r.Next(routes.Length)); var (_, easy, silver, gold) = tells[k]; float goal = (k % 4) switch { 0 => gold * 0.95f, 1 or 3 => (gold + silver) / 2, _ => silver * 1.02f }, late = (o.Day - DateTime.Today).Days / -100f, s = goal * (1 + late * 0.13f + (float)r.NextDouble() * 0.06f); int medal = s <= gold ? 3 : s <= silver ? 2 : 1; string id = routes[k].Id;
            bool best = play.Routes.Book.Add(play.Routes.Lay(routes[k]), Gait.Wheels, new(s, o.Day, 0)) == 1; Rules.Hero.Add(h.Counts, "route " + id, 1); h.Counts["medal " + id] = Math.Max(medal, play.Routes.Medal(id));
            all[i] = o with { Earned = o.Earned with { Routes = [new(id, routes[k].Name, s, medal, 0, false, true, best)], Finds = n % 9 == 4 ? [finds[n / 9 % finds.Length]] : [] } };
        }
        // a record of this week, so that something gleams
        if (all.FindLastIndex(o => o.Power is { Estimated: false }) is >= 0 and var last) { var b = all[last].Power!.Bests; (b[4], b[5], b[6]) = (Math.Max(b[4], 246), 221, Math.Max(b[6], 204)); }
        h.Counts["route prizes"] = RoutePrizes.List.Count(p => p.Medals <= RoutePrizes.Medals(h)); foreach (string got in Rules.Log.Pages.SelectMany(p => p.Entries.Take(5)).Select(e => e.Id)) h.Got.Add(got);
    }
    /// <summary>A few months of adventure, for the page of a lifetime.</summary>
    static void Lived(Play play)
    {
        var h = play.Hero; int i = 0; foreach (var s in Enum.GetValues<Rules.Skill>()) { int level = new[] { 46, 31, 38, 41, 47, 27, 24, 52, 0, 36, 33, 29, 1, 34, 0, 44, 30, 22, 0, 12, 0, 8, 19 }[i++]; if (level > 0) h.Points[(int)s] = Math.Max(h.Points[(int)s], Rules.Levels.Total(level) + 0.7 * (Rules.Levels.Total(level + 1) - Rules.Levels.Total(level))); }
        foreach (string q in play.Game.Journal.All.Keys.Take(23)) h.Quests[q] = -1; foreach (var f in Rules.Foes.List.Take(14)) h.Killed[f.Id] = 9 + f.Id.Length * 3; foreach (var e in Rules.Log.Pages.SelectMany(p => p.Entries).Where((_, k) => k % 4 == 0)) h.Got.Add(e.Id);
        foreach (var r in play.Routes.All.Take(7)) h.Counts["medal " + r.Id] = 1 + r.Id.Length % 3; h.Counts["route prizes"] = 2; h.Seals = 3; Rules.Hero.Add(h.Bank, "coins", 48_350); h.Seconds += 151_000;
    }

    public static int Run(string[] args)
    {
        string dir = args[1], rides = Path.Combine(Path.GetTempPath(), $"rider-statistics-{Environment.ProcessId}"); Directory.CreateDirectory(dir); Directory.CreateDirectory(rides); bool bare = args.Contains("-new"); if (!bare) Past(rides);
        var legs = new SimRider("0.8 at 88"); var radio = new SimRadio(new SimTrainer(SimKind.Kickr, "sim:1", legs) { Rolls = 75, Ratio = 2.27f }, new SimTrainer(SimKind.HeartStrap, "sim:2", legs)); using var gpu = new Sapien.Engine.Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0);
        var play = Start.Game([.. args, "-ftp", "212"], null, null, null, rides, radio); play.Bike.Pair(new("sim:1", "KICKR", [], -50)); play.Bike.Pair(new("sim:2", "Strap", [], -50)); play.Bike.Settings.Checked = true; if (!bare) Deeds(play); var view = new View(gpu, play, 0, null, null, Old.Asked.Wants(args)); var screen = view.Screen;
        // somebody who has played for a while, and is close to a level
        if (!bare) foreach (var (skill, level, on) in new[] { (Rules.Skill.Strength, 32, 0.62), (Rules.Skill.Agility, 24, 0.93), (Rules.Skill.Mining, 20, 0.35), (Rules.Skill.Hitpoints, 27, 0.5), (Rules.Skill.Smithing, 14, 0.7), (Rules.Skill.Prayer, 9, 0.2), (Rules.Skill.Cooking, 17, 0.8) }) play.Hero.Points[(int)skill] = Rules.Levels.Total(level) + on * (Rules.Levels.Total(level + 1) - Rules.Levels.Total(level));
        double t = 0; const float dt = 1 / 30f; List<string> wrong = []; bool finished = false; screen.Finished = () => finished = true; int had = play.Training.Ledger.Outings.All.Count;
        void Go(double seconds) { for (double end = t + seconds; t < end;) { t += dt; radio.Step(t); play.Bike.Pump(t); play.Step(dt); if (play.Said != null) play.Bike.Press(Bike.Press.Ok); } }
        void Wait(int frames) { for (int i = 0; i < frames; i++) { t += dt; radio.Step(t); play.Bike.Pump(t); play.Step(dt); view.Frame(0.05f, null); } }
        void Picture(string name) { Wait(4); Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        void Press(params Press[] all) { foreach (var p in all) { play.Bike.Press(p); Wait(3); } }
        void Must(bool so, string what) { if (!so) wrong.Add(what); }

        void Cases(string name) { foreach (var (n, what) in new[] { (3, "adventure"), (4, "power"), (5, "rides"), (6, "routes") }) { screen.AllStatistics(3); Wait(2); Press([.. Enumerable.Repeat(Bike.Press.Right, n), Bike.Press.Ok]); Picture($"{name}-{what}"); } }
        if (bare) { screen.AllStatistics(0); foreach (string page in new[] { "now", "history", "progress", "records", "lifetime" }) { Picture("new-" + page); Press(Bike.Press.Map); } if (Start.Option(args, "-only") is null or "records") Cases("new-records"); screen.ToggleStatistics(); }
        Go(20); Must(!screen.Sums(), "A summary came after twenty seconds"); Go(double.Parse(Start.Option(args, "-seconds") ?? "700")); Must(play.Training.Now is { Bike: not null, Power.Known: true }, "Nothing was counted");
        screen.ToggleStatistics(); Picture("now"); Must(play.Reading, "The window doesn't have the bars");
        // each page by itself, `-only history` for one of them
        string? only = Start.Option(args, "-only"); void Page(string name, int page, Action rest) { if (only != null && only != name) return; screen.AllStatistics(page); Wait(2); Picture(name); rest(); }
        void Right(int n) => Press([.. Enumerable.Repeat(Bike.Press.Right, n), Bike.Press.Ok]);      // from the page's own tab so many places on, and pressed
        if (!bare)
        {
            if (only is null or "outing")
            {
                var past = play.Training.Ledger.Outings.All; void One(string name, Outing o) { screen.ShowOuting(o); Picture(name); } One("ride", past.Last(o => o.Bike != null && o.File != "" && o.Earned.Quests.Count == 0)); One("rich", past.Last(o => o.Earned.Quests.Count > 0)); One("foot", past.Last(o => o.Chief == Way.Foot)); One("keys", past.Last(o => o.Chief == Way.Keys));
                var one = past.Last(o => o.Power != null); one = one with { Start = one.Start.AddMinutes(1), File = "", Keys = null }; One("group", one with { Physics = Bike.Pack.Physics.Version, Group = new(one.Bike!.Seconds, one.Bike.Seconds * 9 / 10, .31f) }); One("estimated", one with { Power = play.Training.Ledger.Outings.Whole(one).Power! with { Estimated = true, Known = false }, Earned = new() }); One("nofile", one with { Lines = null, Power = one.Power! with { Zones = [] } }); screen.AllStatistics(0);
            }
            Page("history", 1, () => { Press([.. Enumerable.Repeat(Bike.Press.Down, 16)]); Wait(20); Picture("history-past"); Press(Bike.Press.Ok); Picture("history-ride"); Press(Bike.Press.Ok); Picture("history-before"); Press(Bike.Press.Back); Picture("history-back"); });
            Page("progress", 2, () => { Right(9); Picture("progress-strength"); Right(1); Picture("progress-xp"); Right(1); Picture("progress-xp-months"); Press(Bike.Press.Left, Bike.Press.Left, Bike.Press.Left, Bike.Press.Left, Bike.Press.Ok); Picture("progress-months"); Right(5); Picture("progress-foot"); Press(Bike.Press.Right, Bike.Press.Right, Bike.Press.Right); Picture("progress-bar"); });
            Page("records", 3, () => { Cases("records"); screen.AllStatistics(3); Wait(2); Right(6); Press(Bike.Press.Right, Bike.Press.Right, Bike.Press.Right, Bike.Press.Ok); Picture("records-route"); });
            // the hero of this film is new: after everything that checks what a ride earned
            if (only is null or "lifetime") Lived(play); Page("lifetime", 4, () => { });
        }
        else { if (only is null or "history") { screen.AllStatistics(1); Wait(2); Picture("first-history"); } if (only is null or "records") Cases("first-records"); if (only is null or "lifetime") { screen.AllStatistics(4); Wait(2); Picture("first-lifetime"); } screen.AllStatistics(0); }
        Press(Bike.Press.Back); Must(screen.Pane == Old.Pane.None && !play.Reading, "Back didn't shut the statistics"); Must(screen.Sums(), "No summary came"); Wait(40); Picture("summary"); Press(Bike.Press.Right, Bike.Press.Ok); Must(screen.Pane == Old.Pane.None && !finished, "Ride on didn't go on");
        Must(screen.Sums(), "No second summary came"); play.JustRide(); Must(!screen.Sums(), "The summary came twice"); Wait(2); screen.Escape(); Wait(2); Must(screen.Pane == Old.Pane.Summary, "Leaving a mere ride shows no summary"); Wait(40); Picture("summary-just"); Press(Bike.Press.Ok); Must(finished, "Save and finish did nothing"); play.Training.End(); Must(play.Training.Ledger.Outings.All.Count == had + 1, "The ride isn't in the history");
        Directory.Delete(rides, true); foreach (string w in wrong) Console.WriteLine("WRONG: " + w); return wrong.Count == 0 ? 0 : 1;
    }
}
