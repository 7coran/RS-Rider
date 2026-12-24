using Rider.Fetch;

// pack FOLDER TO -version 2026.12.24 [-news "one line"] [-before OLD.list] [-hands 3]: the folder "RS Rider" as list and parcels, ready to be put on the server or beside the setup program.
// pack put TO FOLDER [-from ADDRESS]: what a player's computer does with it, without a window; for checking.
string? Option(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
int hands = int.Parse(Option("-hands") ?? Math.Max(Environment.ProcessorCount - 1, 1).ToString()); var clock = System.Diagnostics.Stopwatch.StartNew();
if (args is ["put", var from, var home, ..])
{
    using var source = Source.Of(from); var fetcher = new Fetcher(home, source); var list = Listing.Read(await source.Newest(default)); var missing = fetcher.Missing(list); var (download, room) = Fetcher.Cost(list, missing); Console.WriteLine($"{list.Version}: {missing.Length} of {list.Files.Length} files, {download / 1e6:0.0} MB to fetch, {room / 1e6:0.0} MB to write");
    await fetcher.Fetch(list, missing, hands, default); bool there = fetcher.Swap(); int wrong = new Fetcher(home, source).Missing(list, true).Length; Console.WriteLine($"in place {there}, {wrong} files wrong, {clock.Elapsed.TotalSeconds:0} s, {System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64 >> 20} MB of memory at most"); return there && wrong == 0 ? 0 : 1;
}
if (args.Length < 2 || Option("-version") is not { } version) { Console.WriteLine("pack FOLDER TO -version V [-news LINE] [-before OLD.list] [-hands N] | pack put FROM FOLDER"); return 1; }
var before = Option("-before") is { } old ? Listing.Read(File.ReadAllBytes(old)) : null; long build = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60; if (before != null && build <= before.Build) build = before.Build + 1;
var made = Packer.Pack(args[0], args[1], version, build, Option("-news") ?? "", before, hands, s => Console.WriteLine($"{clock.Elapsed.TotalSeconds,5:0} s  {s}")); var fresh = made.Parcels.Where(p => p.Where.StartsWith(version + "/", StringComparison.Ordinal)).Sum(p => p.Size);
Console.WriteLine($"{version}: {made.Files.Length} files, {made.Files.Sum(f => f.Size) / 1e6:0} MB; a new player downloads {Fetcher.Cost(made, made.Files).Download / 1e6:0} MB in {made.Units.Length} units; new parcels {fresh / 1e6:0} MB; {clock.Elapsed.TotalSeconds:0} s, {System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64 >> 20} MB of memory at most");
if (before != null) { var had = before.Files.ToDictionary(f => f.Path, f => f.Sum); Console.WriteLine($"who has {before.Version} downloads {Fetcher.Cost(made, made.Files.Where(f => had.GetValueOrDefault(f.Path) != f.Sum)).Download / 1e6:0.0} MB"); }
return 0;
