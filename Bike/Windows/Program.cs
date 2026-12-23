// Tries a bike without the game: Rider.Bike.Windows.exe [-sim] [-look] [-tape FILE]
// -sim rides a make-believe trainer; -look only says what Bluetooth sees, and connects to nothing
// Finds the trainer, asks before it connects, then leads through five short minutes and says what works. Everything it hears is written to a file beside it.
using System.Diagnostics;
using System.Globalization;
using Rider.Bike;
using Rider.Bike.Signals;
using Rider.Bike.Sim;
using Rider.Bike.Windows;

var file = args.SkipWhile(a => a != "-tape").Skip(1).FirstOrDefault() ?? Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? ".", $"bike-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
using var tape = new StreamWriter(file) { AutoFlush = true };
if (OperatingSystem.IsWindows())
{
    Console.WriteLine($"This tries your bike and writes what happened into {Path.GetFileName(file)}, beside this program. The file also says what computer this is, so we know what the game has to run on:");
    foreach (var l in Computer.Lines()) { Console.WriteLine("  " + l); tape.WriteLine("computer\t" + l); }
    Console.WriteLine("Nothing is sent anywhere by itself.\n");
}
SimTrainer? sim = null; var legs = new Obedient(); using var simStop = new CancellationTokenSource();
if (args.Contains("-sim"))
{
    sim = new(SimKind.Kickr, "sim:1", legs);
    _ = Task.Run(async () => { while (!simStop.IsCancellationRequested) { sim.Step(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency); await Task.Delay(20); } });
}
var radio = new Tape(sim != null ? new SimRadio(sim) : new BlueRadio(), tape);
// gentle for a first meeting: nobody has to push more than 130 watts here
await using var link = new BikeLink(new RiderProfile { MostWatts = 130, SteepestFelt = .05f }, new BikeSettings(), radio);
var ask = BikeAsk.Road(0);
link.Start(); link.Look(true);
if (args.Contains("-look"))
{
    await Task.Delay(12000);
    Console.WriteLine(link.Trouble ?? "Bluetooth works."); foreach (var f in link.Around) Console.WriteLine($"{f.Name}  {f.Signal} dBm  {string.Join(' ', f.Services.Select(x => x.ToString()[4..8]))}");
    return 0;
}
int Close(int code) { if (sim == null) { Console.Write("Press Enter to close."); Console.ReadLine(); } return code; } // or a double-clicked window is gone before anybody has read it
using var shut = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGHUP, _ => link.DisposeAsync().AsTask().Wait(3000)); // the window closed by its cross
Console.CancelKeyPress += (_, e) => { e.Cancel = true; link.DisposeAsync().AsTask().Wait(3000); Environment.Exit(1); }; // the pedals go light first

Console.WriteLine("Turn the pedals a little so that the trainer wakes up. Close Zwift and the Wahoo app.\nLooking...");
Found? mine = null; string? said = null;
for (var i = 0; i < 300 && mine == null; i++)
{
    await Task.Delay(200);
    if (link.Trouble != said) { said = link.Trouble; if (said != null) Console.WriteLine(said); }
    if (i > 15) mine = link.Suggestion;
    if (i > 50 && mine == null && link.Around.Length > 0)
    {
        for (var k = 0; k < link.Around.Length; k++) Console.WriteLine($"  {k + 1}: {link.Around[k].Name}  ({link.Around[k].Signal} dBm)");
        Console.Write("Which one is yours? "); if (int.TryParse(Console.ReadLine(), out var n) && n >= 1 && n <= link.Around.Length) mine = link.Around[n - 1]; else return Close(1);
    }
}
if (mine == null) { Console.WriteLine("Nothing found. Is the trainer plugged in, and does the computer have Bluetooth?"); return Close(1); }
Console.Write($"Found {mine.Name}. Is this yours? (y/n) "); if (sim == null && Console.ReadLine()?.Trim().ToLowerInvariant() is not ("y" or "yes")) return Close(1);
Console.WriteLine();
foreach (var f in link.Around.Where(f => f.Services.Contains(Ids.HeartRate)).Take(1)) { Console.Write($"There is also a heart strap, {f.Name}. Yours? (y/n) "); if (sim == null && Console.ReadLine()?.Trim().ToLowerInvariant() is "y" or "yes") link.Pair(f); }
link.Pair(mine); link.Look(false);

async Task<bool> Stage(string what, int seconds, BikeAsk wish, Func<BikeNow, bool>? until = null)
{
    Console.WriteLine($"\n{what}"); ask = wish; var clock = Stopwatch.StartNew(); long shown = -1;
    while (clock.Elapsed.TotalSeconds < seconds)
    {
        link.Ask(ask); await Task.Delay(20); var b = link.Now;
        if (until != null && until(b)) { Console.WriteLine(); return true; }
        if (clock.ElapsedMilliseconds / 250 is var q && q != shown) { shown = q; Console.Write(string.Create(CultureInfo.InvariantCulture, $"\r{b.Watts,4:0} W  {b.Cadence,3:0} rpm  heart {(b.Heart > 0 ? b.Heart.ToString("0") : "-"),3}  slope {b.FeltSlope * 100,4:0.0}%  {(b.FixedWatts > 0 ? $"holding {b.FixedWatts:0} W" : ""),-15} {(b.Easing == Easing.None ? "" : b.Easing.ToString()),-12} {seconds - clock.Elapsed.TotalSeconds,3:0} s ")); }
    }
    Console.WriteLine(); return false;
}
var report = new List<string>(); void Say(string s) { report.Add(s); tape.WriteLine("report\t" + s); }

if (!await Stage("Connecting...", 40, ask, b => b.Connected)) { Console.WriteLine(link.Devices[0].Words); return Close(1); }
foreach (var d in link.Devices) Say($"{d.Name}, firmware {(d.Firmware.Length > 0 ? d.Firmware : "unknown")}: {d.Words} It has: {d.Can}");
await Stage("1. Pedal easily on the flat, in a gear you like.", 40, BikeAsk.Road(0));
var flat = link.Now; Say($"Flat: {flat.Watts:0} W, {flat.Cadence:0} rpm, a signal every {flat.Delay:0.00} s"); if (flat.Cadence is 0 or 80) Say("Cadence may be missing: older firmware does not tell it.");
await Stage("2. A gentle hill comes. Keep pedalling and feel whether it gets heavier.", 40, BikeAsk.Road(.08f));
var hill = link.Now; Say($"Hill: told {hill.FeltSlope * 100:0.0}%, {hill.Watts:0} W at {hill.Cadence:0} rpm");
await Stage("3. Flat again. Pedal easily.", 20, BikeAsk.Road(0));
var fixedToo = link.Now.Live.HasFlag(Parts.FixedPower);
if (fixedToo) { await Stage("4. Now it holds 100 watts by itself, whatever gear you are in. Keep an even cadence.", 45, new BikeAsk { FixedEffort = 100 / link.Now.Ftp, Test = true }); Say($"Fixed: asked 100 W, got {link.Now.Watts:0} W at {link.Now.Cadence:0} rpm"); }
var feats = new Feats(); var delays = new List<double>(); var last = Stopwatch.StartNew();
void Watch(BikeNow b) { feats.Step((float)last.Elapsed.TotalSeconds, b); last.Restart(); }
await Stage("5. Pedal easily. When it says STOP, stop your legs at once. Three times.", 12, BikeAsk.Road(0));
for (var i = 0; i < 3; i++)
{
    await Stage("   Pedal...", 8 + i * 2, BikeAsk.Road(0), b => { Watch(b); return false; });
    if (feats.CoastingFor > 0) { Say("The legs were already still when it said STOP."); continue; }
    legs.Still = true; var since = Stopwatch.StartNew(); if (await Stage("   STOP!", 6, BikeAsk.Road(0), b => { Watch(b); return feats.CoastingFor > 0; })) delays.Add(since.Elapsed.TotalSeconds);
    legs.Still = false;
}
Say(delays.Count > 0 ? $"Stopping was noticed after {string.Join(", ", delays.Select(d => d.ToString("0.0", CultureInfo.InvariantCulture)))} s (the time you took to stop is in it)" : "Stopping was not noticed.");
await Stage("Done. The pedals are light again.", 3, BikeAsk.Road(0));
Console.WriteLine("\nWhat was found:"); foreach (var r in report) Console.WriteLine("  " + r);
Console.WriteLine($"\nEverything is in {file}");
simStop.Cancel();
return Close(0);

/// <summary>The make-believe rider of -sim: pedals evenly and stops when told to.</summary>
sealed class Obedient : IPedals
{
    public volatile bool Still; readonly SimRider rides = new("0.5 at 85"), rests = new("rest");
    public void Step(float dt, float ftp, out float watts, out float cadence, out float heart) => (Still ? rests : rides).Step(dt, ftp, out watts, out cadence, out heart);
}
