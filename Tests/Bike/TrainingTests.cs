using Rider.Bike;
using Rider.Bike.Sim;
using Rider.Bike.Training;

public static class TrainingTests
{
    static readonly RiderProfile Rider = new() { Ftp = 200, Kilograms = 75 };

    public static void WorkoutsMakeSense()
    {
        foreach (var w in Library.All)
        {
            Check.That(w.Seconds is >= 1100 and <= 5700, $"{w.Name}: {w.Seconds / 60} minutes"); Check.That(w.Blocks[0].From <= .5f && w.Blocks[^1].To <= .5f, w.Name + " starts and ends easy"); Check.That(w.Load is > 5 and < 110, $"{w.Name}: load {w.Load}");
            Check.That(w.Blocks.All(b => b.From <= 1.5f && b.To <= 1.5f && b.Seconds > 0), w.Name + ": nothing above the usual limit");
        }
        Check.That(Library.All.Select(w => w.Name).Distinct().Count() == Library.All.Length, "names"); foreach (var p in Library.Plans) foreach (var week in p.Weeks) foreach (var n in week) Library.Get(n);
        Check.That(Library.Today(new(40, 70), 60, false).Aim == Aim.Easy, "tired gets easy"); Check.That(Library.Today(new(40, 20), 60, false).Aim == Aim.Hard, "fresh gets hard"); Check.That(Library.Today(default, 25, false).Seconds <= 1500, "fits the time");
    }

    public static void EveryWorkoutCanBeRiddenOnTheTrainer()
    {
        foreach (var w in Library.All)
        {
            // legs that turn at 88 and can do anything: what comes out has to be what was asked for
            var r = new Ride(Rider, new SimTrainer(SimKind.Kickr, "sim:1", new SimRider("0.65 at 88"))); var run = new WorkoutRun(w); double guard = 0;
            while (!run.Done && guard++ < 6000) r.Go(1, () => { run.Step(.02f, r.Link.Now); r.Wish = run.Ask(BikeAsk.Road(0)); });
            Check.That(run.Done, w.Name + " ends"); Check.That(run.Score > .7f, $"{w.Name}: kept {run.Score:0.00}"); Check.That(r.MostWattStep < 32, $"{w.Name}: steps of {r.MostWattStep} W");
        }
    }
    public static void WorkoutWaitsAndSkips()
    {
        var run = new WorkoutRun(Library.Get("Tea break")); var on = new BikeNow { Connected = true, Pedalling = true, Effort = .5f }; var off = new BikeNow { Connected = true };
        for (var i = 0; i < 100; i++) run.Step(.1f, off); Check.That(run.At == 0 && run.Waiting, "waits for the start"); for (var i = 0; i < 100; i++) run.Step(.1f, on); Check.Near(run.At, 10, .2, "goes"); for (var i = 0; i < 600; i++) run.Step(.1f, off); Check.Near(run.At, 13, .3, "stops with the rider");
        run.Skip(); Check.That(run.Index == 1, "skips"); run.Harder(.1f); run.Step(.1f, on); Check.Near(run.Target, .605, .001, "harder"); Check.That(run.Ask(BikeAsk.Road(.03f)).FixedEffort > .6f, "asks"); run.Fixed = false; Check.That(run.Ask(BikeAsk.Road(.03f)).FixedEffort == 0, "or leaves it to the rider");
    }
    public static void ReadsOtherProgramsFiles()
    {
        var z = Workout.Read("""<workout_file><name>Mine</name><workout><Warmup Duration="300" PowerLow="0.4" PowerHigh="0.75"/><IntervalsT Repeat="3" OnDuration="60" OffDuration="120" OnPower="1.1" OffPower="0.5" Cadence="95"/><SteadyState Duration="600" Power="0.9"><textevent timeoffset="0" message="Steady"/></SteadyState><FreeRide Duration="60"/><Cooldown Duration="300" PowerLow="0.7" PowerHigh="0.4"/></workout></workout_file>""", "x", 200);
        Check.That(z.Name == "Mine" && z.Blocks.Count == 10 && z.Seconds == 1800, $"{z.Blocks.Count} blocks, {z.Seconds} s"); Check.That(z.Blocks[1].Cadence == 95 && z.Blocks[7].Say == "Steady" && z.Blocks[8].Free && z.Blocks[9] is { From: .7f, To: .4f }, "what is in them");
        var e = Workout.Read("[COURSE HEADER]\nMINUTES WATTS\n[END COURSE HEADER]\n[COURSE DATA]\n0 100\n5 100\n5 200\n10 200\n[END COURSE DATA]", "erg", 200); Check.That(e.Blocks.Count == 2 && e.Blocks[1].From == 1 && e.Seconds == 600, "erg");
        foreach (var bad in new[] { "", "<", "<a/>", "<workout_file><workout><SteadyState Duration=\"NaN\" Power=\"x\"/></workout></workout_file>", "[COURSE DATA]\n1 x" }) try { Workout.Read(bad, "x", 200); Check.That(false, "refuses " + bad); } catch (FormatException) { }
    }

    public static void RampTestFindsIt()
    {
        // legs with a true one-hour power of 250 and 18 kJ above it, while the game still thinks 112
        var legs = new Limited(250, 18000); var t = new SimTrainer(SimKind.Kickr, "sim:1", legs); legs.On = t; var r = new Ride(new RiderProfile { Kilograms = 75 }, t); var test = new RampTest(75); r.Wish = test.Ask(r.Link.Now);
        for (var i = 0; i < 2400 && !test.Done; i++) r.Go(1, () => { test.Step(.02f, r.Link.Now); r.Wish = test.Ask(r.Link.Now); });
        Check.That(test.Done, "ends by itself"); Check.Near(test.Found, 250, 25, $"after {test.Seconds / 60:0} minutes"); Check.That(!t.Now.Fixed || t.Now.Watts < 200, "and lets go: " + t.Now);
    }
    /// <summary>Legs that hold any power until they are empty, then stop.</summary>
    sealed class Limited(float ftp, float joules) : IPedals
    {
        public SimTrainer? On; float left = joules, time; readonly float most = joules; bool gone;
        public void Step(float dt, float _, out float w, out float c, out float h) { time += dt; var now = On!.Now.Fixed ? On.Now.Watts : 90; left = Math.Min(most, left - (now - ftp) * dt); if (left <= 0) gone = true; w = gone ? 0 : now; c = gone ? 0 : 88 + 2 * MathF.Sin(time); h = 0; }
    }

    static RideLog Hour(string? journal = null, int seconds = 3700)
    {
        var log = new RideLog(new DateTime(2026, 12, 22, 18, 0, 0, DateTimeKind.Utc), 200, journal); var s = new SimRider("0.8 at 88 for 5 min, then 1.3 at 100 for 1 min, repeat"); double d = 0; var v = 0f;
        for (var i = 0; i < seconds * 20; i++) { s.Step(.05f, 200, out var w, out var c, out var h); v = RideModel.Step(v, .05f, w, 84, BikeAsk.Road(0)); d += v * .05; log.Step(.05f, i * .05, new() { Watts = w, Cadence = c, Heart = h, Ftp = 200 }, v, d, 50 + 20 * MathF.Sin(i / 6000f), (float)d % 900, (float)d % 700); if (i == seconds * 10) log.Lap(); }
        return log;
    }
    public static void RidesAreSummedUp()
    {
        var log = Hour(); var s = log.Sum(); Check.Near(s.Seconds, 3700, 3, "seconds"); Check.Near(s.Watts, 176, 4, "watts"); Check.That(s.Weighted > s.Watts && s.Weighted < 200, "weighted " + s.Weighted); Check.Near(s.Load, 80, 12, "load"); Check.Near(s.Kilojoules, 650, 25, "work"); Check.That(log.Laps.Count == 2, "laps");
        var b = log.Bests(); Check.Near(b[3], 259, 6, "best minute"); Check.Near(b[9], 176, 4, "best hour"); for (var i = 1; i < b.Length; i++) Check.That(b[i] <= b[i - 1] + .01f, "longer is never more");
    }
    public static void ActivityFileIsWritten()
    {
        var f = FitFile.Write(Hour()); Check.That(FitFile.Crc(f) == 0, "check sum over all is zero"); Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "rider")); File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "rider", "hour.fit"), f);
        // and some with pauses, for tools/ridefiles/check.py: other people's readers have the last word
        foreach (var (name, pace, foot) in new[] { ("ride", 9f, false), ("run", 2.8f, true), ("walk", 1.4f, true) })
        {
            var log = new RideLog(new DateTime(2026, 12, 23, 18, 0, 0, DateTimeKind.Utc), foot ? 0 : 200); double d = 0;
            for (var i = 0; i < 900; i++) { var v = pace + MathF.Sin(i / 40f) * .3f; d += v; log.Step(1, i + (i < 200 ? 0 : i < 600 ? 90 : 700), new() { Watts = foot ? 0 : 180 + i % 50, Cadence = 80 + i % 9, Heart = 130 + i / 60, Ftp = 200 }, v, d, 40 + 12 * MathF.Sin(i / 90f)); if (i is 199 or 450) log.Lap(); }
            Check.That(log.Samples.Count == 900 && log.Laps.Count == 3, name); File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "rider", name + ".fit"), FitFile.Write(log, foot));
        }
    }
    public static void ActivityFileIsReadBack()
    {
        foreach (var foot in new[] { false, true })
        {
            var log = Hour(); var file = FitFile.Write(log, foot); if (foot) { var bare = new RideLog(log.Start, 0); bare.Samples.AddRange(log.Samples.Select(s => s with { Watts = 0 })); bare.Laps.AddRange(log.Laps.Skip(1)); log = bare; } // no watts on foot
            var back = FitFile.Read(file)!; Check.That(back.Samples.Count == log.Samples.Count && back.Ftp == log.Ftp, $"{back.Samples.Count} of {log.Samples.Count}, ftp {back.Ftp}"); Check.That(RideLog.Seconds(back.Start) == log.Samples[0].Time, "start"); Check.That(back.Laps.SequenceEqual(log.Laps) && back.Laps.Count == 2, "laps");
            for (var i = 0; i < log.Samples.Count; i++)
            {
                Sample a = log.Samples[i], b = back.Samples[i]; Check.That((a.Time, a.Watts, a.Cadence, a.Heart) == (b.Time, b.Watts, b.Cadence, b.Heart), $"{a} is not {b}"); Check.Near(b.Speed, a.Speed, .0011, "speed"); Check.Near(b.Distance, a.Distance, .0101, "distance"); Check.Near(b.Height, a.Height, .201, "height");
                Check.That(float.IsNaN(b.North) && float.IsNaN(b.East), "no place");
            }
            RideSum s = log.Sum(), t = back.Sum(); Check.Near(t.Metres, s.Metres, .02, "metres"); Check.Near(t.Climbed, s.Climbed, 1.5, "climbed"); Check.That(t with { Metres = s.Metres, Climbed = s.Climbed } == s, $"{t} is not {s}"); Check.That(back.Bests().SequenceEqual(log.Bests()), "bests");
        }
    }
    public static void PausesAndLapsAreReadBack()
    {
        var log = new RideLog(new DateTime(2026, 12, 22, 18, 0, 0, DateTimeKind.Utc), 210.5f); double d = 0;
        for (var i = 0; i < 100; i++) { d += 8; log.Step(1, i < 60 ? i : i + 900, new() { Watts = 200, Cadence = 90, Ftp = 210.5f }, 8, d, 3); if (i is 19 or 59 or 99) log.Lap(); }
        var back = FitFile.Read(FitFile.Write(log))!; Check.That(back.Samples.Count == 100 && back.Samples[60].Time - back.Samples[59].Time == 901, "the pause"); Check.That(back.Bests().SequenceEqual(log.Bests()) && back.Bests()[3] == 200 && back.Bests()[4] == 0, "breaks a stretch"); Check.That(back.Samples.All(s => s.Heart == 0), "no heart is 0"); Check.That(back.Laps is [0, 20, 60], "laps " + string.Join(' ', back.Laps)); Check.That(back.Ftp == 210, "ftp in whole watts");
    }
    /// <summary>A file with this in it, its length and check sums right.</summary>
    static byte[] Fit(params byte[] rows)
    {
        byte[] f = [14, 0x20, 0, 0, .. BitConverter.GetBytes(rows.Length), .. ".FIT"u8, 0, 0, .. rows, 0, 0]; BitConverter.GetBytes(FitFile.Crc(f.AsSpan(0, 12))).CopyTo(f, 12); BitConverter.GetBytes(FitFile.Crc(f.AsSpan(0, f.Length - 2))).CopyTo(f, f.Length - 2); return f;
    }
    public static void ActivityFileSaysWhatIsInIt()
    {
        // numbers the other way round, a text, a list and another maker's field in between, an unknown message, and two rows with the time packed into their heads
        byte[] kind = [0x61, 0, 1, 0, 20, 5, 7, 2, 0x84, 99, 3, 7, 253, 4, 0x86, 98, 4, 0x84, 4, 1, 2, 1, 0, 2, 0], other = [0x42, 0, 0, 0xEE, 0xEE, 1, 0, 2, 0x84], tail = [(byte)'a', (byte)'b', 0];
        var r = FitFile.Read(Fit([.. kind, .. other, 1, 1, 4, .. tail, 0, 1, 0, 30, 1, 2, 3, 4, 90, 7, 7, 2, 5, 5, 0x80 | 1 << 5 | 31, 0xFF, 0xFF, .. tail, 255, 255, 255, 255, 1, 2, 3, 4, 0xFF, 7, 7, 0x80 | 1 << 5 | 1, 0, 9, .. tail, 255, 255, 255, 255, 1, 2, 3, 4, 91, 7, 7]))!;
        Check.That(r.Samples.Select(s => (s.Time - 65536, (int)s.Watts, (int)s.Cadence)).SequenceEqual([(30u, 260, 90), (31u, 0, 0), (33u, 9, 91)]), string.Join(", ", r.Samples)); Check.That(r.Laps is [0] && r.Ftp == 0, "nothing said about laps and ftp");
        Check.That(FitFile.Read(Fit()) == null && FitFile.Read(Fit(kind)) == null, "nothing ridden"); Check.That(FitFile.Read(Fit(3, 1, 2)) == null, "a row of no kind"); Check.That(FitFile.Read(Fit([.. kind, 1, 1])) == null, "a row cut off"); Check.That(FitFile.Read(Fit(0x40, 0, 0, 20, 0, 255, 1)) == null, "a kind cut off");
    }
    public static void DamagedActivityFilesAreRefused()
    {
        var f = FitFile.Write(Hour(null, 120)); var dice = new Random(5); Check.That(FitFile.Read(f) != null && FitFile.Read([]) == null && FitFile.Read(null!) == null, "the whole file only");
        for (var n = 0; n < f.Length; n++) { Check.That(FitFile.Read(f[..n]) == null, $"cut at {n}"); if (n > 16) FitFile.Read(Fit(f[14..n])); } // the second is cut too, but its sums are right
        Check.That(FitFile.Read([.. f, 0]) == null, "something behind it");
        for (var i = 0; i < 600; i++)
        {
            var bad = f.ToArray(); bad[dice.Next(f.Length)] ^= (byte)dice.Next(1, 256); Check.That(FitFile.Read(bad) == null, "one wrong byte");
            for (var k = 0; k < 4; k++) bad[dice.Next(14, i % 2 == 0 ? 120 : f.Length)] = (byte)dice.Next(256);
            if (FitFile.Read(Fit(bad[14..^2])) is { } r) { r.Sum(); r.Bests(); } // sums right, rows wrong: anything but a crash
        }
    }
    public static void CrashLosesSecondsNotTheRide()
    {
        var p = Path.Combine(Path.GetTempPath(), "rider", "crash" + Environment.ProcessId + ".journal"); var log = Hour(p, 600); // never closed, as in a crash
        var cut = p + "2"; using (var from = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var to = File.Create(cut)) from.CopyTo(to);
        var back = RideLog.Recover(cut)!; Check.That(back.Samples.Count >= log.Samples.Count - 10, $"{back.Samples.Count} of {log.Samples.Count}"); Check.That(back.Samples[^1] == log.Samples[back.Samples.Count - 1], "to the last digit");
        var d = File.ReadAllBytes(cut); File.WriteAllBytes(cut, d[..(d.Length - 13)]); Check.That(RideLog.Recover(cut)!.Samples.Count == back.Samples.Count - 1, "a row cut in half is left out"); d[16 + 36 * 100 + 5] ^= 1; File.WriteAllBytes(cut, d); Check.That(RideLog.Recover(cut)!.Samples.Count == 100, "damage ends it");
        File.WriteAllBytes(cut, [1, 2, 3]); Check.That(RideLog.Recover(cut) == null, "no journal"); log.Saved(); Check.That(!File.Exists(p), "gone once saved"); File.Delete(cut);
    }
    public static void RecordsAreKept()
    {
        var r = new Records(); var log = Hour(); var n = Records.Note(log); Check.That(r.Add(n).Count == 0, "the first ride is no news"); Check.That(r.Add(n with { Bests = [.. n.Bests.Select((b, i) => i == 5 ? b + 10 : b)] }) is [{ Seconds: 300 }], "one record");
        Check.That(float.IsNaN(r.Stretch("North road", 100)) && r.Stretch("North road", 110) == 0 && r.Stretch("North road", 95) == 5, "stretches");
        r = new(); var day = new DateTime(2026, 1, 5); for (var i = 0; i < 60; i++) if (i % 2 == 0) r.Add(n with { Day = day.AddDays(i) }); var f = r.FormOn(day.AddDays(59)); Check.That(f.Built is > 20 and < 40 && f.Tired > f.Built, $"form {f}"); Check.That(r.FormOn(day.AddDays(75)).Freshness > 0, "rest makes fresh"); Check.That(r.WeeksInARow(day.AddDays(59)) == 9, "weeks " + r.WeeksInARow(day.AddDays(59)));
    }
}
