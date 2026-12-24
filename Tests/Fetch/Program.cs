using System.Net;
using System.Security.Cryptography;
using Rider.Fetch;

// dotnet run -c Release --project Tests/Fetch: versions are packed, fetched over a server that misbehaves, broken off, swapped and removed. Real packs come from Content/models.
string root = Path.GetFullPath(Directory.Exists("Content") ? "." : "../.."), work = Path.Combine(Path.GetTempPath(), "rider-fetch-" + Environment.ProcessId); int bad = 0, good = 0; var dice = new Random(5); Directory.CreateDirectory(work);
void Must(bool so, string what) { if (so) { good++; return; } bad++; Console.WriteLine("WRONG  " + what); }
string At(params string[] p) => Path.Combine([work, .. p]);
void Put(string dir, string path, byte[] data) { string f = Path.Combine(dir, path); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllBytes(f, data); }
byte[] Noise(int n) { var b = new byte[n]; dice.NextBytes(b); return b; }
string Tree(string dir) => string.Join("\n", Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => (Path.GetRelativePath(dir, f).Replace('\\', '/'), f)).Where(f => f.Item1 != Listing.Name).OrderBy(f => f.Item1, StringComparer.Ordinal).Select(f => f.Item1 + " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f.f)))));
void Copy(string from, string to) { foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) Put(to, Path.GetRelativePath(from, f), File.ReadAllBytes(f)); }

// ---- three versions
string one = At("one"), two = At("two"), out_ = At("server");
Put(one, "RS Rider.exe", Noise(3000)); Put(one, "game/Rider.exe", Noise(5000)); Put(one, "game/Rider.dll", [.. Enumerable.Repeat("the same words again. "u8.ToArray(), 90000).SelectMany(b => b)]); Put(one, "game/empty.txt", []); Put(one, "game/twice.txt", "twice"u8.ToArray()); Put(one, "game/sub/twice.txt", "twice"u8.ToArray()); Put(one, "game/gone/away.txt", "away"u8.ToArray());
for (int i = 0; i < 40; i++) Put(one, $"game/words/{i:00}.txt", System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat($"line {i} ", 500)))); for (int i = 0; i < 12; i++) Put(one, $"game/sound/{i}.ogg", Noise(300_000));
var packs = Directory.GetFiles(Path.Combine(root, "Content/models"), "*.pack", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray(); foreach (string p in packs.Where((_, i) => i % Math.Max(packs.Length / 30, 1) == 0)) Put(one, "game/models/" + Path.GetRelativePath(Path.Combine(root, "Content/models"), p).Replace('\\', '/'), File.ReadAllBytes(p));
Put(one, "game/models/broken.pack", [.. "SPAK"u8, .. Noise(9000)]);
Copy(one, two); Put(two, "game/Rider.dll", [.. Enumerable.Repeat("other words now. "u8.ToArray(), 90000).SelectMany(b => b)]); Put(two, "game/words/07.txt", "new"u8.ToArray()); Put(two, "RS Rider.exe", Noise(3100)); Directory.Delete(Path.Combine(two, "game/gone"), true); Put(two, "game/sound/new.ogg", Noise(200_000)); File.Delete(Path.Combine(two, "game/twice.txt"));
var first = Packer.Pack(one, At("p1"), "1", 100, "", null, 3, _ => { }); var second = Packer.Pack(two, At("p2"), "2", 200, "news", first, 3, _ => { });
Must(first.Units.Any(u => u.Way == Way.Squeezed), "nothing was squeezed"); var squeezed = first.Files.Where(f => first.Units[f.Unit].Way == Way.Squeezed).ToArray(); Must(first.Units.Where(u => u.Way == Way.Squeezed).Sum(u => u.Length) < squeezed.Sum(f => f.Size) * 0.7, "packs didn't get smaller");
var changed = second.Files.Where(f => first.Files.All(g => g.Sum != f.Sum)).ToArray(); long brings = second.Parcels.Where(p => p.Where.StartsWith("2/")).Sum(p => p.Size); Must(changed.Length == 4 && brings < 230_000, $"an update of {changed.Length} files brings {brings} bytes");
Must(second.Parcels.Any(p => p.Where.StartsWith("1/")), "the old parcels are not used on");
// the same version packed once more before it is out: what is new stands beside the parcels it has, under a name of its own, and a new player gets the later one
string flat = At("flat"); var later = Packer.Pack(two, At("p1b"), "1", 101, "", first, 3, _ => { }); string[] fresh = [.. Directory.GetFiles(At("p1b", "1")).Select(f => Path.GetFileName(f))];
Must(fresh.Length > 0 && fresh.All(f => !File.Exists(At("p1", "1", f))) && later.Parcels.Any(p => File.Exists(At("p1", p.Where))), $"the second go took the first one's names: {string.Join(", ", fresh)}");
foreach (string f in Directory.GetFiles(At("p1", "1")).Concat(Directory.GetFiles(At("p1b", "1"))).Append(At("p1b", Listing.Name))) { Directory.CreateDirectory(flat); File.Copy(f, Path.Combine(flat, Path.GetFileName(f))); }
using (var s = Source.Of(flat)) { var f = new Fetcher(At("late"), s); var list = Listing.Read(await s.Newest(default)); await f.Fetch(list, f.Missing(list), 2, default); Must(f.Swap() && Tree(At("late")) == Tree(two), "the second go isn't what a new player gets"); }
// the server holds what a release holds
Copy(At("p1", "1"), Path.Combine(out_, "1")); Copy(At("p2", "2"), Path.Combine(out_, "2")); void Newest(string v) { Directory.CreateDirectory(out_); File.Copy(At("p" + v, Listing.Name), Path.Combine(out_, "newest"), true); }

using var web = new Web(out_); Newest("1");
async Task<Listing> Bring(string home, int hands = 4, CancellationToken stop = default, bool swap = true, bool doubt = false) { using var source = Source.Of(web.Address); var f = new Fetcher(home, source); var list = Listing.Read(await source.Newest(stop)); await f.Fetch(list, f.Missing(list, doubt), hands, stop); if (swap) Must(f.Swap(), "it wasn't put in place"); return list; }

// ---- a new player, and the update
string a = At("a"); await Bring(a); Must(Tree(a) == Tree(one), "what was installed isn't what was packed"); Put(a, "game/mine.txt", "mine"u8.ToArray());
Newest("2"); web.Sent = 0; await Bring(a, 1); File.Delete(Path.Combine(a, "game/mine.txt")); Must(File.Exists(Path.Combine(a, "RS Rider.exe.old")) == OperatingSystem.IsWindows(), "the starter wasn't put aside"); File.Delete(Path.Combine(a, "RS Rider.exe.old")); Must(Tree(a) == Tree(two), "the update isn't the new version"); Must(web.Sent < 260_000, $"the update took {web.Sent} bytes"); Must(!Directory.Exists(Path.Combine(a, "game/gone")), "an empty folder stays");
Must(Fetcher.Installed(a)?.Version == "2", "it doesn't know its version");
// ---- nothing to do costs nothing
web.Sent = 0; await Bring(a); Must(web.Sent == 0, "the same version was fetched again");
// ---- a damaged and a missing file are mended
var hurt = Path.Combine(a, "game/sound/3.ogg"); var bytes = File.ReadAllBytes(hurt); bytes[1000] ^= 1; File.WriteAllBytes(hurt, bytes); File.Delete(Path.Combine(a, "game/words/09.txt")); using (var s = Source.Of(web.Address)) { var f = new Fetcher(a, s); var has = Fetcher.Installed(a)!; Must(f.Missing(has).Length == 1, "a missing file isn't seen"); Must(f.Missing(has, true).Length == 2, "a damaged file isn't seen"); } await Bring(a, doubt: true); Must(Tree(a) == Tree(two), "it wasn't mended");
// ---- a line that breaks all the time
string b = At("b"); web.Breaks = true; await Bring(b); web.Breaks = false; Must(Tree(b) == Tree(two), "a broken line spoilt it"); Must(web.Broken > 3, "the line never broke");
// ---- broken off, and taken up again
string c = At("c"); web.Slow = 4; using (var stop = new CancellationTokenSource(900)) try { await Bring(c, 4, stop.Token, false); Must(false, "it wasn't broken off"); } catch (OperationCanceledException) { } web.Slow = 0; int kept = Directory.GetFiles(Path.Combine(c, "new")).Length; Must(kept > 0 && Fetcher.Installed(c) == null, "nothing was kept"); long whole = web.Sent = 0; await Bring(c); Must(web.Sent < Fetcher.Cost(second, second.Files).Download, "it began anew"); Must(Tree(c) == Tree(two), "taken up again it isn't whole");
// ---- power fails while things are moved: every point of it
Newest("1"); string d = At("d"); await Bring(d); Newest("2"); await Bring(d, swap: false); int moves = Directory.GetFiles(Path.Combine(d, "new")).Length - 1;
for (int n = 0; n <= moves; n++) { string e = At("e" + n); Copy(d, e); if (File.Exists(Path.Combine(d, Listing.Name))) File.Copy(Path.Combine(d, Listing.Name), Path.Combine(e, Listing.Name), true); foreach (string file in Directory.GetFiles(Path.Combine(e, "new")).Where(f => !f.EndsWith("whole.list")).Order().Take(n)) { foreach (var f in second.Files.Where(f => f.Sum == Path.GetFileName(file))) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(e, f.Path))!); File.Copy(file, Path.Combine(e, f.Path), true); } File.Delete(file); } Must(new Fetcher(e, Source.Of(e)).Swap(), $"after {n} moves it doesn't go on"); File.Delete(Path.Combine(e, "RS Rider.exe.old")); Must(Tree(e) == Tree(two), $"after {n} moves it isn't whole"); }
// ---- a part of what waits goes missing: the old version stays, and nothing waits any more
File.Delete(Directory.GetFiles(Path.Combine(d, "new")).First(f => !f.EndsWith("whole.list"))); Must(!new Fetcher(d, Source.Of(d)).Swap() && Tree(d) == Tree(one) && new Fetcher(d, Source.Of(d)).Waiting == null, "half a version was put in place");
// ---- damaged on the server: refused, nothing changes
string parcel = Directory.GetFiles(Path.Combine(out_, "2"))[0]; var was = File.ReadAllBytes(parcel); var ill = (byte[])was.Clone(); for (int i = 0; i < ill.Length; i += 997) ill[i] ^= 5; File.WriteAllBytes(parcel, ill); try { await Bring(d, swap: false); Must(false, "damage wasn't seen"); } catch (InvalidDataException) { } Must(Tree(d).Split('\n').Count(l => !l.StartsWith("new/")) == Tree(one).Split('\n').Length, "damage changed the game"); File.WriteAllBytes(parcel, was);
// ---- lists that lie
byte[] text = second.Write(); foreach (int at in new[] { 3, 20, 60, text.Length / 2, text.Length - 2 }) { var x = (byte[])text.Clone(); x[at] ^= 9; try { Listing.Read(x); Must(false, $"a list damaged at {at} was read"); } catch (InvalidDataException) { } } try { Listing.Read(text[..(text.Length / 2)]); Must(false, "half a list was read"); } catch (InvalidDataException) { }
foreach (string wild in new[] { "../x", "a/../../x", "C:/x", "/x", "a\\b", "a//b", "a/. /b", "nul:" }) try { Listing.Read((second with { Files = [second.Files[0] with { Path = wild }] }).Write()); Must(false, "a wild path was read: " + wild); } catch (InvalidDataException) { }
// ---- from a stick: list and parcels in one folder
string stick = At("stick"); foreach (string f in Directory.GetFiles(out_, "*.bin", SearchOption.AllDirectories)) Put(stick, Path.GetFileName(f), File.ReadAllBytes(f)); File.Copy(At("p2", Listing.Name), Path.Combine(stick, Listing.Name)); string g = At("g"); using (var s = Source.Of(stick)) { var f = new Fetcher(g, s); var list = Listing.Read(await s.Newest(default)); await f.Fetch(list, f.Missing(list), 4, default); f.Swap(); Must(Tree(g) == Tree(two), "from a stick it isn't whole"); }
// ---- the version in use can't be swapped, and removing leaves what isn't ours
if (OperatingSystem.IsWindows()) using (File.Open(Path.Combine(g, "game/Rider.exe"), FileMode.Open, FileAccess.Read, FileShare.Read)) Must(new Fetcher(g, Source.Of(g)).Busy, "a running game isn't seen"); Must(!new Fetcher(g, Source.Of(g)).Busy, "nobody runs, and it says so");
Put(g, "game/mine.txt", "mine"u8.ToArray()); new Fetcher(g, Source.Of(g)).Remove(); Must(Directory.GetFiles(g, "*", SearchOption.AllDirectories) is [var last] && last.EndsWith("mine.txt"), "removing took too much or too little"); new Fetcher(b, Source.Of(b)).Remove(); Must(!Directory.Exists(b), "the folder stays after removing");

Directory.Delete(work, true); Console.WriteLine($"{good} right, {bad} wrong"); return bad == 0 ? 0 : 1;

/// <summary>A release server: the newest list, parcels in pieces, and bad days.</summary>
sealed class Web : IDisposable
{
    readonly HttpListener _on = new(); public readonly string Address; public long Sent; public bool Breaks; public int Slow, Broken; int _asked;
    public Web(string dir)
    {
        int port = 20000 + Environment.ProcessId % 30000; Address = $"http://127.0.0.1:{port}/"; _on.Prefixes.Add(Address); _on.Start();
        Task.Run(async () => { while (true) { HttpListenerContext c; try { c = await _on.GetContextAsync(); } catch (Exception) { return; } _ = Task.Run(async () => { try { await Answer(c, dir); } catch (Exception) { } }); } });
    }
    async Task Answer(HttpListenerContext c, string dir)
    {
        string path = c.Request.Url!.AbsolutePath; var to = c.Response; int n = Interlocked.Increment(ref _asked);
        if (path.StartsWith("/latest/")) { var list = File.ReadAllBytes(Path.Combine(dir, "newest")); to.ContentLength64 = list.Length; await to.OutputStream.WriteAsync(list); to.Close(); return; }
        if (Breaks && n % 3 == 0) { Interlocked.Increment(ref Broken); to.StatusCode = 503; to.Close(); return; }
        var data = File.ReadAllBytes(Path.Combine(dir, path["/download/".Length..])); var range = c.Request.Headers["Range"]!["bytes=".Length..].Split('-').Select(long.Parse).ToArray(); int size = (int)(range[1] - range[0] + 1); to.StatusCode = 206; to.ContentLength64 = size;
        if (Breaks && n % 3 == 1 && size > 50000) { Interlocked.Increment(ref Broken); await to.OutputStream.WriteAsync(data.AsMemory((int)range[0], size / 2)); await to.OutputStream.FlushAsync(); await Task.Delay(50); to.Abort(); return; }
        for (int at = 0; at < size; at += 65536) { if (Slow > 0) await Task.Delay(Slow * 10); await to.OutputStream.WriteAsync(data.AsMemory((int)range[0] + at, Math.Min(65536, size - at))); } Interlocked.Add(ref Sent, size); to.Close();
    }
    public void Dispose() => _on.Close();
}
