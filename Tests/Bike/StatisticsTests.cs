using Rider.Bike;
using Rider.Bike.Training;

public static class StatisticsTests
{
    /// <summary>A time by the rider's own clock, kept as the game keeps it.</summary>
    static DateTime At(int y, int m, int d, int hour = 18, int minute = 0) => new DateTime(y, m, d, hour, minute, 0, DateTimeKind.Local).ToUniversalTime();
    static Power Watts(float five = 0, float twenty = 0, float ftp = 200, bool known = true, bool estimated = false, double kj = 100) => new(150, 160, 300, kj, 40, ftp, known, estimated, [0, 0, 0, 0, 0, five, 0, twenty, 0, 0], [1, 2, 3, 4, 5, 6, 7]);
    static Outing Ridden(DateTime start, int seconds = 600, double metres = 5000, Power? power = null, string file = "") => new() { Start = start, Bike = new(seconds, metres, 10), Power = power ?? Watts(), File = file };
    static string Folder() => Directory.CreateTempSubdirectory("rider-stats-").FullName;
    static void In(Action<string> what) { string dir = Folder(); try { what(dir); } finally { Directory.Delete(dir, true); } }
    static RideNote Note(DateTime day, string file, double metres = 9000) => new(day, 1200, metres, 80, 150, 160, 50, 180, 210, [9, 8, 7, 6, 5, 4, 3, 2, 0, 0], file);
    /// <summary>A ride of so many seconds at 200 watts and 8 m/s, with a heart from the second half on.</summary>
    static RideLog Log(DateTime start, int seconds, string? journal = null)
    {
        var log = new RideLog(start, 210, journal); for (int i = 0; i < seconds; i++) log.Step(1, i + 1, new() { Watts = 200, Cadence = 90, Heart = i >= seconds / 2 ? 140 : 0, Ftp = 210 }, 8, 8 * (i + 1), 20 + i * 0.1f); return log;
    }
    static string Lines(string dir) => Path.Combine(dir, "outings.jsonl");

    // ---------- the store
    public static void OutingsComeBackAsTheyWere() => In(dir =>
    {
        var all = new Outings(dir, new()); var o = new Outing
        {
            Start = At(2026, 12, 23), Bike = new(1800, 15000.5, 120.5f, 88, 141, 170), Foot = new(600, 1500, 5, 160), Keys = new(60, 300, 0), Power = Watts(210, 190), File = "a.fit", Lines = new(9, [200, 210], [90, 91], [0, 140], [1.5f, 2]),
            Earned = new() { Points = { ["Mining"] = 50 }, Levels = { ["Mining"] = [3, 5] }, Beaten = { ["rat"] = 2 }, Coins = 70, Made = 4, Finds = { "Rune" }, Quests = { "Five a day" }, Routes = { new("north", "North road", 301.5f, 2, 0, false, true, true) } }
        };
        all.Add(o); all.Add(Ridden(At(2026, 12, 1))); Check.That(all.All[0].Day == new DateTime(2026, 12, 1), "oldest first at once"); Check.That(File.ReadAllLines(Lines(dir)).Length == 2, "a line each");
        var back = new Outings(dir, new()).All; Check.That(back.Count == 2 && back[0].Day == new DateTime(2026, 12, 1), "oldest first when read"); var b = back[1];
        Check.That(b.Start == o.Start && b.Start.Kind == DateTimeKind.Utc && b.Bike == o.Bike && b.Foot == o.Foot && b.Keys == o.Keys && b.File == "a.fit", "the three ways"); Check.That(b.Power is { Weighted: 160, Known: true, Estimated: false, Bests: [_, _, _, _, _, 210, _, 190, _, _], Zones: [1, 2, 3, 4, 5, 6, 7] }, "power");
        Check.That(b.Lines is { Every: 9, Watts: [200, 210], Cadence: [90, 91], Heart: [0, 140], Height: [1.5f, 2] }, "lines"); var e = b.Earned; Check.That(e.Points["Mining"] == 50 && e.Levels["Mining"] is [3, 5] && e.Beaten["rat"] == 2 && e is { Coins: 70, Made: 4, Finds: ["Rune"], Quests: ["Five a day"], Routes: [{ Medal: 2, Best: true, Seconds: 301.5f }] } && !e.Nothing, "what it brought");
        Check.That(back[0].Foot == null && back[0].Keys == null && back[0].Earned.Nothing, "nothing stays nothing"); var none = new Outings(null, new()); none.Add(o); Check.That(none.All.Count == 1, "kept in memory without a folder");
    });
    public static void DamagedLinesCostNothingElse() => In(dir =>
    {
        var records = new Records(); records.Rides.Add(Note(At(2026, 12, 2), "b.fit")); var all = new Outings(dir, records); all.All.Clear();
        foreach (var (d, f) in new[] { (1, "a.fit"), (2, "b.fit"), (3, "c.fit") }) all.Add(Ridden(At(2026, 12, d), file: f)); var good = File.ReadAllLines(Lines(dir));
        foreach (string bad in new[] { "", "null", "{}", "[1]", "\0\0\0", good[1][..^20], good[1].Replace("\"Earned\":{", "\"Earned\":null,\"x\":{"), good[1].Replace("\"Bike\":", "\"Bikf\":"), good[1].Replace("\"Power\":", "\"Powfr\":"), good[1].Replace("\"Zones\"", "\"Zonfs\"") })
        {
            File.WriteAllLines(Lines(dir), [good[0], bad, good[2]]); var back = new Outings(dir, records).All; Check.That(back.Select(o => o.File).SequenceEqual(["a.fit", "b.fit", "c.fit"]), $"after \"{bad}\": " + string.Join(' ', back.Select(o => o.File))); Check.That(back[1].Bike!.Metres == 9000, "the ride comes from the records: " + bad);
        }
        // the name of the file lost, everything else there: one ride, not two
        records.Rides[0] = Note(At(2026, 12, 2), "b.fit", 5000) with { Seconds = 600 }; File.WriteAllLines(Lines(dir), [good[0], good[1].Replace("\"File\":\"b", "\"Filf\":\"b"), good[2]]); Check.That(new Outings(dir, records).All is [_, { File: "b.fit", Bike.Metres: 5000 }, _], "the name comes back");
        // cut off in the middle of the last line, as a power cut does: the next one starts on its own line
        File.WriteAllText(Lines(dir), good[0] + "\n" + good[1][..50]); new Outings(dir, new()).Add(Ridden(At(2026, 12, 4), file: "d.fit")); Check.That(new Outings(dir, new()).All.Select(o => o.File).SequenceEqual(["a.fit", "d.fit"]), "after a cut line"); Check.That(new Outings(dir, records).All.Count == 3, "and the cut one is in the records");
    });
    public static void OldRidesAppearOnce() => In(dir =>
    {
        var records = new Records(); records.Rides.AddRange([Note(At(2026, 11, 1), "old.fit"), Note(At(2026, 10, 1), ""), Note(At(2026, 11, 20), "new.fit")]);
        var all = new Outings(dir, records); Check.That(all.All.Count == 3 && all.All[0].Day == new DateTime(2026, 10, 1), "all three"); Check.That(all.All[1] is { Foot: null, Keys: null, Lines: null, Bike: { Seconds: 1200, Metres: 9000, Climbed: 80, Cadence: 0, Heart: 0, TopHeart: 0 }, Power: { Top: 0, Known: false, Zones: [], Kilojoules: 180, Load: 50, Ftp: 210 } }, "only what the note knows");
        Check.That(!File.Exists(Lines(dir)), "nothing written for them"); File.WriteAllText(Lines(dir), ""); new Outings(dir, new()).Add(Ridden(At(2026, 11, 20), file: "new.fit")); Check.That(new Outings(dir, records).All is [{ File: "" }, { File: "old.fit" }, { File: "new.fit", Bike.Metres: 5000 }], "the one with a line of its own isn't there twice");
    });
    public static void LookingFillsInWhatTheFileKnows() => In(dir =>
    {
        // 240 seconds at 200 watts of 210: zone 4 is 90 to 105 percent. The heart is there for the second half only
        var log = Log(At(2026, 12, 5), 240); var records = new Records(); records.Rides.Add(Records.Note(log, "x RS Rider.fit") with { Climbed = 23.75f }); File.WriteAllBytes(Path.Combine(dir, "x RS Rider.fit"), FitFile.Write(log));
        var all = new Outings(dir, records); var o = all.All[0]; var w = all.Whole(o); Check.That(all.All is [var kept] && ReferenceEquals(kept, w), "it stays filled in"); Check.That(w.Bike is { Seconds: 240, Metres: 1920, Climbed: 23.75f, Cadence: 90, Heart: 140, TopHeart: 140 }, "" + w.Bike); Check.That(w.Power is { Top: 200, Known: false, Zones: [0, 0, 0, 240, 0, 0, 0] }, string.Join(' ', w.Power!.Zones));
        Check.That(w.Lines is { Every: 2, Watts.Length: 120 } l && l.Watts.All(x => x == 200) && l.Heart[0] == 0 && l.Heart[^1] == 140, "lines"); Check.That(Total.Of([o], Way.Bike) == Total.Of([w], Way.Bike), "no total changes because somebody looks"); Check.That(ReferenceEquals(all.Whole(w), w), "read once");
        var gone = Ridden(At(2026, 12, 6), file: "gone.fit"); Check.That(ReferenceEquals(all.Whole(gone), gone), "no file"); var sly = Ridden(At(2026, 12, 6), file: Path.Combine("..", "x RS Rider.fit")); Check.That(ReferenceEquals(all.Whole(sly), sly), "nor one of another folder"); File.WriteAllText(Path.Combine(dir, "bad.fit"), "bad"); var bad = Ridden(At(2026, 12, 6), file: "bad.fit"); Check.That(ReferenceEquals(all.Whole(bad), bad), "nor a damaged one");
    });
    public static void FilesMakeTheRecordsAgain() => In(dir =>
    {
        foreach (var (d, s) in new[] { (5, 240), (6, 300) }) File.WriteAllBytes(Path.Combine(dir, $"2026-12-0{d} 18.00 RS Rider.fit"), FitFile.Write(Log(At(2026, 12, d), s))); File.WriteAllText(Path.Combine(dir, "2026-12-07 18.00 RS Rider.fit"), "damaged"); File.WriteAllBytes(Path.Combine(dir, "somebody else's.fit"), FitFile.Write(Log(At(2026, 12, 8), 200)));
        var r = new Records(); Check.That(Outings.Find(dir, r) == 2 && r.Rides is [{ Seconds: 240, Metres: 1920 }, { Seconds: 300, Metres: 2400 }], "both sound ones"); Check.That(Outings.Find(dir, r) == 0 && r.Rides.Count == 2, "and not again"); Check.That(new Outings(dir, r).All.Count == 2, "as outings");
        // an old note that never said which file was its own
        r = new(); r.Rides.Add(Note(At(2026, 12, 5), "")); Outings.Find(dir, r); Check.That(r.Rides is [{ File: "2026-12-05 18.00 RS Rider.fit", Metres: 9000 }, { Metres: 2400 }], "one ride, one note");
    });
    public static void JournalKnowsWhenItBegan() => In(dir =>
    {
        // the first second worth keeping comes 5 seconds after the start, in the next minute: the file would get another name
        string j = Path.Combine(dir, "j"); var start = new DateTime(2026, 12, 22, 18, 0, 58, 500, DateTimeKind.Utc); var log = new RideLog(start, 200, j); for (int i = 5; i < 40; i++) log.Step(1, i, new() { Watts = 100, Cadence = 80, Ftp = 200 }, 5, i * 5, 0); log.Dispose();
        var back = RideLog.Recover(j)!; Check.That(back.Samples.Count == 35 && back.Start == new DateTime(2026, 12, 22, 18, 0, 58, DateTimeKind.Utc), "start " + back.Start);
        var d = File.ReadAllBytes(j); d.AsSpan(12, 4).Clear(); File.WriteAllBytes(j, d); Check.That(RideLog.Recover(j)!.Start == new DateTime(2026, 12, 22, 18, 1, 3, DateTimeKind.Utc), "a journal from before begins with its first second");
    });

    // ---------- adding up
    public static void WaysAreNeverAddedTogether()
    {
        Outing[] all = [new() { Start = At(2026, 12, 1), Bike = new(100, 1000, 10), Foot = new(200, 300, 5), Keys = new(4000, 90000, 700), Power = Watts(kj: 20) }, new() { Start = At(2026, 12, 2), Foot = new(50, 70, 1) }, new() { Start = At(2026, 12, 3), Keys = new(10, 99, 0) }, new() { Start = At(2026, 12, 4), Bike = new(30, 200, 0), Power = Watts(kj: 5) }];
        Check.That(Total.Of(all, Way.Bike) == new Total(2, 130, 1200, 10, 25), "" + Total.Of(all, Way.Bike)); Check.That(Total.Of(all, Way.Foot) == new Total(2, 250, 370, 6, 0), "" + Total.Of(all, Way.Foot)); Check.That(Total.Of(all, Way.Keys) == new Total(2, 4010, 90099, 700, 0), "" + Total.Of(all, Way.Keys)); Check.That(Total.Of([], Way.Bike) == default, "nothing");
        Check.That(all.Select(o => o.Chief).SequenceEqual([Way.Foot, Way.Foot, Way.Keys, Way.Bike]) && all[0].Main.Metres == 300 && new Outing().Main == new Went(0, 0, 0), "what it mostly was, the keyboard last");
    }
    public static void WeeksAndMonths()
    {
        // 1 January 2027 is a Friday: its week began on Monday 28 December
        var today = new DateTime(2027, 1, 1); Check.That(Statistics.Monday(today) == new DateTime(2026, 12, 28) && Statistics.Monday(new(2027, 1, 3, 23, 59, 0)) == new DateTime(2026, 12, 28) && Statistics.Monday(new(2027, 1, 4)) == new DateTime(2027, 1, 4), "mondays"); Check.That(Statistics.First(new(2026, 12, 31, 23, 0, 0)) == new DateTime(2026, 12, 1), "first of the month");
        Outing[] all = [Ridden(At(2026, 11, 30, 0, 0), metres: 1, power: Watts(ftp: 180)), Ridden(At(2026, 12, 20, 23, 59), metres: 2, power: Watts(ftp: 190)), Ridden(At(2026, 12, 21, 0, 0), metres: 4, power: Watts(ftp: 999, known: false)), Ridden(At(2026, 12, 27, 23, 59), metres: 8, power: Watts(ftp: 200)), Ridden(At(2026, 12, 28, 0, 0), metres: 16, power: Watts(ftp: 210)), Ridden(At(2026, 12, 31, 23, 59), metres: 32, power: Watts(ftp: 220)), Ridden(At(2027, 1, 1, 0, 0), metres: 64, power: Watts(ftp: 230))];
        var weeks = Statistics.Spans(all, Way.Bike, today, false, 6); Check.That(weeks.Select(w => w.From).SequenceEqual([new(2026, 11, 23), new(2026, 11, 30), new(2026, 12, 7), new(2026, 12, 14), new(2026, 12, 21), new(2026, 12, 28)]), "from"); Check.That(weeks.Select(w => w.Sum.Metres).SequenceEqual([0, 1, 0, 2, 12, 112]), string.Join(' ', weeks.Select(w => w.Sum.Metres))); Check.That(weeks.Select(w => w.Ftp).SequenceEqual([0, 180, 180, 190, 200, 230]), "a guess is no one-hour power: " + string.Join(' ', weeks.Select(w => w.Ftp))); Check.That(weeks[5].Sum.Count == 3 && weeks[0].Sum == default, "counted");
        var months = Statistics.Spans(all, Way.Bike, today, true, 3); Check.That(months.Select(m => (m.From.Month, m.Sum.Metres, m.Ftp)).SequenceEqual([(11, 1, 180), (12, 62, 220), (1, 64, 230)]), string.Join(' ', months)); Check.That(Statistics.Spans(all, Way.Foot, today, true, 3).All(m => m.Sum == default), "none of it on foot");
        // a leap year's February, seen from 31 March
        var leap = Statistics.Spans([Ridden(At(2028, 2, 29, 23, 30), metres: 5), Ridden(At(2028, 3, 1, 0, 10), metres: 7)], Way.Bike, new(2028, 3, 31), true, 2); Check.That(leap[0].Sum.Metres == 5 && leap[1].Sum.Metres == 7, "leap");
    }
    public static void DaysAreTheRidersOwn()
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/usr/share/zoneinfo/Pacific/Auckland")) return; string? was = Environment.GetEnvironmentVariable("TZ");
        try
        {
            // New Zealand's summer is 13 hours ahead, New York's winter 5 behind
            void In(string zone) { Environment.SetEnvironmentVariable("TZ", zone); TimeZoneInfo.ClearCachedData(); } var o = Ridden(new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc)); var early = Ridden(new DateTime(2027, 2, 1, 4, 0, 0, DateTimeKind.Utc));
            In("Pacific/Auckland"); Check.That(o.Day == new DateTime(2027, 1, 1) && Statistics.Spans([o], Way.Bike, new(2027, 1, 1), true, 2)[1].Sum.Count == 1, "already January: " + o.Day); In("America/New_York"); Check.That(o.Day == new DateTime(2026, 12, 31) && early.Day == new DateTime(2027, 1, 31) && Statistics.Spans([o], Way.Bike, new(2027, 1, 1), true, 2)[0].Sum.Count == 1, "still December: " + o.Day);
            var r = new Records(); r.Rides.Add(Note(early.Start, "")); Check.That(r.FormOn(new(2027, 1, 31)).Tired > 0 && r.WeeksInARow(new(2027, 1, 31)) == 1, "form counts the same days");
        }
        finally { Environment.SetEnvironmentVariable("TZ", was); TimeZoneInfo.ClearCachedData(); }
    }
    public static void SoFarHoldsLikeAgainstLike()
    {
        // 31 March against February: all of it, and nothing of March twice
        Outing[] all = [Ridden(At(2027, 1, 31), metres: 1), Ridden(At(2027, 2, 1), metres: 2), Ridden(At(2027, 2, 28, 23, 59), metres: 4), Ridden(At(2027, 3, 1, 0, 0), metres: 8), Ridden(At(2027, 3, 3), metres: 16), Ridden(At(2027, 3, 31, 23, 0), metres: 32)];
        var (now, before) = Statistics.SoFar(all, Way.Bike, new(2027, 3, 31), true); Check.That(now.Metres == 56 && before.Metres == 6, $"31st: {now.Metres} {before.Metres}"); (now, before) = Statistics.SoFar(all, Way.Bike, new(2027, 3, 2), true); Check.That(now.Metres == 8 && before.Metres == 2, $"2nd: {now.Metres} {before.Metres}");
        // Wednesday 3 March against Monday to Wednesday of the week before; the Sunday isn't in it
        all = [Ridden(At(2027, 2, 22), metres: 1), Ridden(At(2027, 2, 24, 23, 59), metres: 2), Ridden(At(2027, 2, 25, 0, 0), metres: 4), Ridden(At(2027, 2, 28), metres: 8), Ridden(At(2027, 3, 1), metres: 16), Ridden(At(2027, 3, 3), metres: 32)]; (now, before) = Statistics.SoFar(all, Way.Bike, new DateTime(2027, 3, 3, 12, 0, 0), false); Check.That(now.Metres == 48 && before.Metres == 3, $"week: {now.Metres} {before.Metres}");
        (now, before) = Statistics.SoFar([Ridden(At(2026, 12, 31), metres: 3), Ridden(At(2027, 1, 31), metres: 5)], Way.Bike, new(2027, 1, 31), true); Check.That(now.Metres == 5 && before.Metres == 3, "over new year");
    }
    public static void TheOneBefore()
    {
        Outing foot = new() { Start = At(2026, 12, 3), Foot = new(900, 2000, 0) }, shortOne = Ridden(At(2026, 12, 4), 299), one = Ridden(At(2026, 12, 1), 300), two = Ridden(At(2026, 12, 2), 400), now = Ridden(At(2026, 12, 5)); Outing[] all = [one, two, foot, shortOne, now, Ridden(At(2026, 12, 6))];
        Check.That(Statistics.Before(all, now) == two && Statistics.Before(all, two) == one && Statistics.Before(all, one) == null && Statistics.Before(all, foot) == null, "same way, long enough, earlier");
    }

    // ---------- bests, form and words
    public static void BestsAndFitter()
    {
        Outing[] all = [Ridden(At(2026, 12, 1), power: Watts(200, 100)), Ridden(At(2026, 12, 2), power: Watts(250, 100)), Ridden(At(2026, 12, 3), power: Watts(900, 900, estimated: true)), new() { Start = At(2026, 12, 4), Foot = new(600, 1000, 0) }];
        Check.That(Statistics.Best(all, 5) == (250, new DateTime(2026, 12, 2)), "only what was measured"); Check.That(Statistics.Best(all, 7) == (100, new DateTime(2026, 12, 1)), "the first of equals"); Check.That(Statistics.Best(all, 9) == (0, default(DateTime)), "none for an hour");
        // six weeks up to 23 December begin on 12 November, the six before on 1 October. 220 to 200 is +10 %, 212 to 200 is +6 %: together +8 %
        var today = new DateTime(2026, 12, 23); Outing Was(int m, int d, float five, float twenty) => Ridden(At(2026, m, d), power: Watts(five, twenty)); all = [Was(9, 30, 500, 500), Was(10, 1, 200, 150), Was(11, 11, 180, 200), Was(11, 12, 220, 0), Was(12, 23, 100, 212)];
        Check.Near(Statistics.Fitter(all, today) ?? 9, 0.08, 0.0001, "fitter"); Check.That(Statistics.Fitter(all[..4], today) == null && Statistics.Fitter(all[3..], today) == null && Statistics.Fitter([], today) == null, "no answer without all four");
    }
    public static void LongestAndBestWeek()
    {
        Outing[] all = [Ridden(At(2026, 12, 27), metres: 9000), Ridden(At(2026, 12, 28), 700, 6000), Ridden(At(2027, 1, 3), 300, 7000), new() { Start = At(2027, 1, 5), Keys = new(9000, 99000, 0) }];
        Check.That(Statistics.BestWeek(all, Way.Bike, w => w.Metres) == (new DateTime(2026, 12, 28), 13000), "" + Statistics.BestWeek(all, Way.Bike, w => w.Metres)); Check.That(Statistics.Longest(all, Way.Bike, w => w.Metres) == all[0] && Statistics.Longest(all, Way.Bike, w => w.Seconds) == all[1], "longest"); Check.That(Statistics.BestWeek(all, Way.Foot, w => w.Metres) == default && Statistics.Longest(all, Way.Foot, w => w.Metres) == null, "none on foot"); Check.That(Statistics.Longest(all, Way.Bike, w => w.Heart) == null, "nobody told the pulse");
    }
    public static void FormInWords()
    {
        string Is(float built, float tired, int rides = 4) => Statistics.Words(new(built, tired), rides).Is; Check.That(Is(50, 90, 3) == "Getting to know you", "three rides say nothing");
        Check.That(Is(50, 70.1f) == "Tired" && Is(50, 70) == "Training hard" && Is(50, 58.1f) == "Training hard" && Is(50, 58) == "In balance" && Is(50, 42) == "In balance" && Is(50, 41) == "Fresh", "by freshness"); Check.That(Is(8.5f, 0) == "Fresh" && Is(0, 0) == "In balance", "at the edges"); Check.That(Is(7.9f, -1) == "Rested", "hardly any riding");
    }

    // ---------- out of a ride's log
    public static void LinesAreMeans()
    {
        RideLog Of(int n) { var log = new RideLog(At(2026, 12, 1), 200); for (int i = 0; i < n; i++) log.Samples.Add(new((uint)i, (ushort)(i * 10), (byte)(i % 2 == 0 ? 80 : 90), (byte)(i == 1 ? 150 : 0), 5, i * 5, i, 0, 0)); return log; }
        Check.That(Training(0) == null && Training(1) == null, "too short"); Check.That(Training(200) is { Every: 1, Watts.Length: 200 }, "one each"); var l = Training(201)!; Check.That(l is { Every: 2, Watts.Length: 101 }, "in twos"); Check.That(l.Watts[..2] is [5, 25] && l.Watts[100] == 2000 && l.Cadence[0] == 85 && l.Cadence[100] == 80 && l.Height[0] == 0.5f && l.Height[100] == 200, "means, and the last one alone"); Check.That(l.Heart[0] == 150 && l.Heart[1] == 0, "a second without a pulse isn't a pulse of 0"); Check.That(Training(3700) is { Every: 19, Watts.Length: 195 }, "an hour");
        Lines? Training(int n) => Rider.Bike.Training.Lines.Of(Of(n));
    }
    public static void ZonesCountSeconds()
    {
        // of 200 watts: 100 is 50 %, 140 70 %, 170 85 %, 200 100 %, 230 115 %, 280 140 %, 400 200 %. Rolling isn't training
        var log = new RideLog(At(2026, 12, 1), 200); uint t = 0; foreach (var (w, n) in new[] { (100, 1), (140, 2), (170, 3), (200, 4), (230, 5), (280, 6), (400, 7), (0, 8) }) for (int i = 0; i < n; i++) log.Samples.Add(new(++t, (ushort)w, 0, 0, 5, t * 5, 0, 0, 0));
        var (leg, p, line) = Outing.Of(log, true, true); var drawn = Statistics.Settled(Statistics.Zoned(line!, 200).Zone, line!.Every).Seconds; Check.That(p.Zones.Zip(drawn).All(z => Math.Abs(z.First - z.Second) < line.Every) && p.Zones.Sum() is >= 28 and <= 36, string.Join(' ', p.Zones)); Check.That(p is { Top: 400, Known: true, Estimated: true, Ftp: 200 } && leg is { Seconds: 36, Metres: 180, Cadence: 0, Heart: 0, TopHeart: 0 }, "" + leg); Check.Near(p.Kilojoules, 7.32, 0.001, "work"); // 100 + 280 + 510 + 800 + 1150 + 1680 + 2800 joules
        Check.That(Outing.Of(new RideLog(At(2026, 12, 1), 0) { Samples = { new(1, 100, 0, 0, 5, 5, 0, 0, 0) } }, false, false).Item2.Zones.Sum() == 0, "no zones without a one-hour power");
    }
    public static void CalmLines()
    {
        Check.That(Statistics.Calm([0, 300, 0, 0], 15) is [150, 100, 100, 0], "watts: neighbours count, and so does standing still"); Check.That(Statistics.Calm([0, 120, 140, 0, 100], 15, true) is [0, 130, 130, 0, 100], "a pulse nobody told is none"); Check.That(Statistics.Calm([], 5) is [], "nothing");
        // the colour of a point is that of its height
        var l = new Lines(15, [100, 300, 100, 100], new int[4], new int[4], new float[4]); var (zone, _) = Statistics.Zoned(l, 200); Check.That(Statistics.Calm(l.Watts, l.Every).Select(w => Zones.Of(w / 200)).SequenceEqual(zone), "height and colour agree");
    }
    public static void ZonesDontFlicker()
    {
        var (zone, seconds) = Statistics.Settled([2, 2, 1, 2, 1, 1, 0, 2, 5, 2, 3, 3], 10); Check.That(zone is [2, 2, 2, 2, 1, 1, 0, 2, 5, 2, 3, 3], string.Join(' ', zone)); Check.That(seconds is [20, 60, 20, 0, 10, 0, 0], string.Join(' ', seconds)); Check.That(Statistics.Settled([1, 2, 1], 20).Zone is [1, 2, 1], "twenty seconds count");
    }

    public static void FeatsFallAndStand()
    {
        Outing Went(int day, float five, double metres = 5000, RouteDone? r = null, bool estimated = false) => Ridden(At(2026, 12, day), metres: metres, power: Watts(five, 100, estimated: estimated)) with { Earned = new() { Routes = r == null ? [] : [r] } };
        var walls = new RouteDone("walls", "The walls", 600, 1, 0, false, true, true); Outing[] all = [Went(1, 200), Went(2, 210), Went(3, 220, r: walls), Went(4, 230), Went(5, 230.5f), Went(6, 900, 6000, estimated: true), Went(7, 240), Went(8, 235, r: walls with { Seconds = 580 }), Went(9, 100, r: walls with { Best = false, Place = 1 })]; var f = Statistics.Feats(all);
        Check.That(!f.ContainsKey(all[1].Start), "nobody has records on the second day"); Check.That(f[all[3].Start] is [{ Span: 5, Much: 230, Stands: false }], "a best that fell later"); Check.That(!f.ContainsKey(all[4].Start), "half a watt is none"); Check.That(f[all[5].Start] is [{ Span: -1, Much: 6000, Stands: true }], "guessed watts are none, the metres are");
        Check.That(f[all[6].Start] is [{ Span: 5, Much: 240, Stands: true }], "still the best"); Check.That(f[all[2].Start] is [{ Span: -2, Stands: false }] && f[all[7].Start] is [{ Span: -2, Much: 580, Stands: true }], "a route's times"); Check.That(f[all[8].Start] is [{ Span: -3, Stands: true }], "a race won stays won"); Check.That(Statistics.Feats([]).Count == 0, "none");
    }

    /// <summary>A group keeps the wind off: its metres and its speed are held against those of other groups only, the watts against everybody's.</summary>
    public static void AGroupIsHeldAgainstGroups()
    {
        Outing Went(int day, double metres, bool group = false, float five = 200, int with = 600) => Ridden(At(2026, 12, day), 600, metres, power: Watts(five, 100)) with { Physics = group ? 2 : 1, Group = group ? new(with, with / 2, .3f) : null };
        Outing[] all = [Went(1, 5000), Went(2, 5000), Went(3, 5000), Went(4, 9000, true), Went(5, 5500), Went(6, 9000, true, 250), Went(7, 9000, true), Went(8, 9500, true), Went(9, 6000, true, with: 59)]; var f = Statistics.Feats(all);
        Check.That(!f.ContainsKey(all[3].Start), "the first group ride breaks nobody's distance"); Check.That(f[all[4].Start] is [{ Span: -1, Much: 5500, Route: "", Stands: false }], "alone it is still a best after it"); Check.That(f[all[5].Start] is [{ Span: 5, Much: 250 }], "watts count wherever they are ridden"); Check.That(f[all[7].Start] is [{ Span: -1, Much: 9500, Route: "in a group", Stands: true }], "the farthest in a group"); Check.That(!all[8].Grouped && f[all[8].Start] is [{ Much: 6000, Route: "" }], "less than a tenth of it makes no group ride");
        Check.Near(Statistics.Similar(all, all[4]).Speed, 5000 / 600.0, 1e-6, "alone against alone"); Check.Near(Statistics.Similar(all, all[7]).Speed, 15, 1e-6, "groups against groups"); Check.That(Statistics.Similar(all, all[5]) is { Count: 5, Speed: 0, Watts: > 0 }, "one group ride is no usual speed yet, the watts are compared as ever");
    }
    public static void OldLinesWereRiddenByTheFirstRules()
    {
        var o = System.Text.Json.JsonSerializer.Deserialize<Outing>("{\"Start\":\"2026-12-01T10:00:00Z\",\"Bike\":{\"Seconds\":600,\"Metres\":5000,\"Climbed\":3}}")!; Check.That(o is { Physics: 1, Group: null, Grouped: false }, "an old line");
        var back = System.Text.Json.JsonSerializer.Deserialize<Outing>(System.Text.Json.JsonSerializer.Serialize(o with { Physics = 2, Group = new(500, 400, .31f) }))!; Check.That(back is { Physics: 2, Grouped: true, Group: { Seconds: 500, Sheltered: 400, Saved: .31f } }, "a new one");
    }

    // ---------- the page of progress
    public static void AheadOnlyWhenItIsFair()
    {
        Outing Xp(int m, int d, double xp) => new() { Start = At(2026, m, d), Keys = new(60, 1, 0), Earned = new() { Points = { ["Mining"] = xp, ["Magic"] = 1 } } }; var wednesday = new DateTime(2026, 12, 23);
        Outing[] all = [Xp(12, 14, 9), Xp(12, 16, 19), Xp(12, 17, 99), Xp(12, 21, 49)]; Check.That(Statistics.Ahead(all, Statistics.Points, wednesday, false) == (50, 30, true), "this week to Wednesday, last week to Wednesday"); Check.That(!Statistics.Ahead(all[1..], Statistics.Points, wednesday, false).Fair, "last week began on its Wednesday");
        Check.That(!Statistics.Ahead(all, Statistics.Points, wednesday, true).Fair && !Statistics.Ahead([], Statistics.Points, wednesday, true).Fair, "no month before"); Check.That(Statistics.Ahead([Ridden(At(2026, 12, 1)), .. all], Statistics.Points, wednesday, false) == (50, 30, true), "rides from before experience was kept");
    }
    public static void WhatIsCommon()
    {
        Check.That(Statistics.Common([]) == 0 && Statistics.Common([5, 0]) == 0, "one is no habit"); Check.That(Statistics.Common([3, 0, 9, 4]) == 4, "the middle one, without gaps"); Check.That(Statistics.Common([99, 99, 99, 99, 99, 1, 1, 1, 1, 1, 1, 1, 1]) == 1, "the last eight");
        Check.That(Statistics.Tick(10, 5) == 2 && Statistics.Tick(11, 5) == 2 && Statistics.Tick(12, 5) == 5 && Statistics.Tick(23, 4) == 5 && Statistics.Tick(25, 4) == 10 && Statistics.Tick(0, 4) == 1, "steps"); Check.Near(Statistics.Tick(0.5, 5), 0.1, 1e-9, "small steps");
    }

    public static void EasiestIsTheNearest()
    {
        Check.That(Statistics.Easiest([500, 300, 200], [480, 295, 0]) == 1, "5 of 300 is less than 20 of 500, and what wasn't ridden lately isn't near"); Check.That(Statistics.Easiest([300, 200], [296, 197]) == 0, "by share, not by watts");
        Check.That(Statistics.Easiest([300.4f, 200], [300, 200]) == -1 && Statistics.Easiest([300], [0]) == -1 && Statistics.Easiest([], []) == -1, "nothing behind its best");
    }

    // ---------- a lifetime held against the world
    public static void EverestAndFarPlaces()
    {
        Check.That(Statistics.Everests(0) == (0, 0) && Statistics.Everests(8848.9).Times == 0 && Statistics.Everests(8849) == (1, 0) && Statistics.Everests(-5) == (0, 0), "never rounded up"); Check.Near(Statistics.Everests(8849 * 2.25).Share, 0.25, 0.0001, "on the third way up");
        Check.That(Statistics.Far(10) is { Past.Km: 0, Next.Name: "a marathon" }, "nothing passed yet"); Check.That(Statistics.Far(1434) is { Past.Name: "London to Rome by air", Next.Name: "London to Moscow by air" }, "reached is passed"); Check.That(Statistics.Far(1e6) is { Past.Name: "the way to the Moon", Next.Km: 0 }, "nothing farther");
    }
}
