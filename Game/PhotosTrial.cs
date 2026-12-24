using System.Numerics;
using System.Text.Json;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>`Rider photos`: noting a ride down, keeping it, reading it back and showing it, the photos and their files, and that the ride never notices. Without a graphics card, so with the plain shapes and with made-up pixels.</summary>
static class PhotosTrial
{
    /// <summary>A game with its stage, and nothing that draws it.</summary>
    sealed class Bench
    {
        public readonly Play P; readonly KeyLegs _legs; readonly Dolls _dolls; readonly Boxes _boxes; public readonly Scene Scene = Scene.Empty(""); public readonly Taker Taker; public readonly Land Land; float _wheel;
        public Bench(string[] args)
        {
            (P, _legs) = RouteTrial.Game(args, new("photos", 200, 75, 0.7f, 1), 5, 0); P.Guided = false; Land = new(Scene, P.Roads); _dolls = new(Scene); Scene.Close(); var moved = new Moved(Scene); int from = Scene.Objects.Count; _boxes = new(Scene, 400); Taker = new(Scene, null, moved, (from, 400)) { World = "gielinor" };
        }
        /// <summary>One frame of the ride, and of its picture.</summary>
        public void Step(bool notes = true)
        {
            const float dt = 1 / 60f; _legs.Effort = 0.7f; P.Bike.Steer(0); P.Bike.Pump(P.Time); P.Step(dt); if (P.Choices.Length > 0) P.Choose(0); Stage(); if (notes) Note(dt);
        }
        public void Stage() { var r = P.Riding; _wheel += 0.2f; _boxes.Begin(); _dolls.Bike(_boxes, r.At, r.Yaw, r.Slope, r.Lean, P.Turned, _wheel, 0, P.Hero); _boxes.End(); }
        public void Note(float dt) => Taker.Note(dt, new(0, P.Riding.At, Vector3.Normalize(P.Riding.Ahead), P.Speed, Hour.Day, null, 0));
        public void Ride(double seconds, bool notes = true) { for (double end = P.Time + seconds; P.Time < end;) Step(notes); }
    }

    [Verb("photos")]
    static int Run(string[] args)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        string home = Path.Combine(Path.GetTempPath(), $"rider-photos-{Environment.ProcessId}"), pictures = Path.Combine(home, "Pictures", "RS Rider"); Directory.CreateDirectory(home);
        try
        {
            // ---- noting down
            var b = new Bench(args); b.Ride(1); Good("a second is no replay yet", b.Taker.Last(30) is null or { Length: < 1.1 }); b.Ride(70); var (notes, bytes) = b.Taker.Holds; Good($"after 70 s it holds {notes} notes, {bytes >> 10} KB", notes is > 1100 and <= Taker.Keeps * Taker.Each);
            long had = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 600; i++) b.Note(1 / 60f); long took = GC.GetAllocatedBytesForCurrentThread() - had; Good($"600 frames of noting take {took} bytes of memory", took == 0); b.Ride(45);
            var clock = System.Diagnostics.Stopwatch.StartNew(); var take = b.Taker.Last(30)!; Good($"the last half minute: {take.Length:0.0} s, {take.Notes.Length >> 10} KB, had in {clock.Elapsed.TotalMilliseconds:0.0} ms", take.Length is > 29.5 and < 30.2);
            var last = take.At(take.Length); Good("its end is where the rider is", Vector3.Distance(last.Rider, b.P.Riding.At) < 0.5f); float leap = 0; for (double t = 0; t + 0.01 < take.Length; t += 0.01) leap = MathF.Max(leap, Vector3.Distance(take.At(t).Rider, take.At(t + 0.01).Rider)); Good($"between two notes they glide ({leap * 100:0} cm at most in a hundredth of a second)", leap < 0.5f);

            // ---- on the stage and off it
            b.Stage(); var stood = b.Taker.Stands(); b.Taker.Put(take, 3.21); var then = b.Taker.Stands(); b.Taker.Put(take, 20); b.Taker.Clear(); Good("a replay changes what stands there", !then.AsSpan().SequenceEqual(stood)); Good("and afterwards all of it stands as before", b.Taker.Stands().AsSpan().SequenceEqual(stood));
            had = GC.GetAllocatedBytesForCurrentThread(); b.Taker.Put(take, 0); long first = GC.GetAllocatedBytesForCurrentThread() - had; had = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 300; i++) b.Taker.Put(take, i / 10.0); took = GC.GetAllocatedBytesForCurrentThread() - had; Good($"showing takes no memory after its first frame ({first} bytes, then {took})", took == 0); b.Taker.Clear();

            // ---- cameras
            var cameras = new Cameras(b.Land.Free, b.Land.Height); var cuts = Enumerable.Range(0, 7).Select(i => cameras.Cut(take, i * Cameras.Cuts)).ToArray(); Good($"the director cuts: {string.Join(", ", cuts)}", cuts.Distinct().Count() >= 3 && cuts.SequenceEqual(Enumerable.Range(0, 7).Select(i => cameras.Cut(take, i * Cameras.Cuts))));
            bool sees = true; foreach (var lens in Cameras.All) for (double t = 0; t < take.Length; t += 0.25) { var a = cameras.From(lens, take, t, out _); float far = Vector3.Distance(a.Eye, take.At(t).Rider); sees &= float.IsFinite(a.Eye.X + a.Eye.Y + a.Eye.Z) && far is > 0.5f and < 40 && a.Eye.Y > b.Land.Height(a.Eye.X, a.Eye.Z) + 0.3f; } Good("no eye is lost, in the ground or in the rider", sees); bool shown = true; foreach (var lens in Cameras.All) if (lens != Lens.Roadside) for (double t = 0; t < take.Length; t += 0.25) { var a = cameras.From(lens, take, t, out _); shown &= Vector3.Dot(Vector3.Normalize(a.Look - a.Eye), Vector3.Normalize(take.At(t).Rider + Vector3.UnitY - a.Eye)) > 0.8f; } Good("and the rider is in every picture", shown);

            // ---- files
            var album = new Album(pictures, home); (take.Kind, take.Title) = ("race", "Lumbridge loop, 2nd"); album.Keep(take); Good("the album's thread is there", album.Wait(8000)); Good($"it is kept: {album.Kept.FirstOrDefault()?.Title}, {(album.Kept.Count > 0 ? new FileInfo(album.Kept[0].File).Length >> 10 : 0)} KB", album.Kept is [{ Title: "Lumbridge loop, 2nd", Seconds: > 29 }]);
            var (back, _) = Take.Open(File.ReadAllBytes(album.Kept[0].File), true); Good("and comes back the same", back.Notes.AsSpan().SequenceEqual(take.Notes) && back.Facts.AsSpan().SequenceEqual(take.Facts) && back.World == take.World && b.Taker.Knows(back));
            var whole = File.ReadAllBytes(album.Kept[0].File); int refused = 0, tried = 0; var dice = new Random(3); void Try(byte[] bad) { tried++; try { Take.Open(bad, true); } catch (InvalidDataException) { refused++; } } for (int i = 0; i < 40; i++) { var bad = (byte[])whole.Clone(); bad[dice.Next(bad.Length)] ^= (byte)(1 << dice.Next(8)); Try(bad); Try(whole[..dice.Next(whole.Length)]); } Try([]); Try(new byte[4000]); Good($"{refused} of {tried} damaged ones are refused, and nothing worse happens", refused == tried);
            File.WriteAllBytes(Path.Combine(album.Replays, "2026-01-01 10.00.00 broken.rsreplay"), whole[..(whole.Length / 2)]); File.WriteAllText(Path.Combine(album.Replays, "2026-01-01 11.00.00 empty.rsreplay"), ""); album.Dispose(); album = new(pictures, home); album.Wait(8000); Good($"a damaged one is left out of the list ({album.Kept.Count} of 3)", album.Kept.Count == 1);
            for (int i = 0; i < 26; i++) { take.When = new DateTime(2026, 5, 1).AddMinutes(i); take.Title = $"Number {i}"; album.Keep(take); } album.Wait(30000); int files = Directory.GetFiles(album.Replays, "*.rsreplay").Length; Good($"26 more are kept: {files} files, the newest is {album.Kept[0].Title}", files == Album.Reels && album.Kept.Count <= Album.Reels && album.Kept.Any(r => r.Title == "Number 25") && album.Kept.All(r => r.Title != "Number 0"));
            Take? opened = null; using (var done = new ManualResetEventSlim()) { album.Open(album.Kept[1], t => { opened = t; done.Set(); }); done.Wait(5000); } Good("one of them opens", opened?.Count == take.Count); var gone = album.Kept[1]; File.WriteAllBytes(gone.File, whole[..500]); opened = take; using (var done = new ManualResetEventSlim()) { album.Open(gone, t => { opened = t; done.Set(); }); done.Wait(5000); } Good("one that was damaged since then goes from the list", opened == null && album.Kept.All(r => r.File != gone.File)); int kept = album.Kept.Count; album.Delete(album.Kept[0]); album.Wait(5000); Good("and one can be deleted", album.Kept.Count == kept - 1);

            // ---- photos
            const int W = 1280, H = 720; var pixels = new byte[W * H * 4]; for (int i = 0; i < W * H; i++) (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2]) = ((byte)(i % W * 255 / W), (byte)(i / W * 255 / H), 90); clock.Restart(); had = GC.GetAllocatedBytesForCurrentThread();
            var photo = album.Save(pixels, W, H, "Rat King beaten: <ha/ha>", new(2026, 5, 2, 10, 11, 12)); Good($"a photo is written in {clock.ElapsedMilliseconds} ms, {new FileInfo(photo.File).Length >> 10} KB, {GC.GetAllocatedBytesForCurrentThread() - had >> 10} KB of memory: {Path.GetFileName(photo.File)}", File.Exists(photo.File)); album.Save(pixels, W, H, "Later", new(2026, 5, 3)); album.Save(pixels, W, H, "Rat King beaten: <ha/ha>", new(2026, 5, 2, 10, 11, 12)); album.Wait(5000);
            Good("newest first, and none over another", album.Photos.Count == 3 && album.Photos[0].Words == "Later" && Directory.GetFiles(pictures).Length == 3); album.Dispose(); File.WriteAllText(Path.Combine(pictures, "not a picture.jpg"), "no"); Directory.Delete(Path.Combine(album.Replays, "small"), true); album = new(pictures, home); album.Wait(5000); foreach (var p in album.Photos) album.Thumb(p); album.Large(album.Photos[0], 704, 390); album.Wait(8000);
            Good($"found again with the next start: {album.Photos.Count}, {album.Photos.Count(p => album.Thumb(p) != null)} of them pictures", album.Photos.Count == 4 && album.Photos.Count(p => album.Thumb(p) != null) == 3); var see = album.Photos.First(p => p.Words == "Later"); album.Large(see, 704, 390); album.Wait(8000); Good("one is shown large", album.Large(see, 704, 390) is { W: 704, H: 390 }); album.Delete(see); album.Wait(5000); Good("and deleted for good", !File.Exists(see.File) && album.Photos.All(p => p.File != see.File));

            // ---- by themselves
            b.Taker.Clear(); int shots = 0; var told = new List<string>(); var wants = new Old.Wants(); var photos = new Photos(b.P, wants, album, b.Taker, cameras, _ => { shots++; return true; }, told.Add); void Go(double seconds) { for (double end = b.P.Time + seconds; b.P.Time < end;) { b.Step(); photos.Step(1 / 60f); photos.Frame(1 / 60f); } }
            void Boss() { b.P.Hero.Seals = 8; if (b.P.Game.Fight == null) b.P.Game.Begin(Foes.Of("gate1")); Go(1); b.P.FellAt = b.P.Time; b.P.Game.Leave(); Go(5); } while (b.P.Game.Doing != Doing.Riding || b.P.Said != null || b.P.Choices.Length > 0) b.Step(); Go(1); kept = album.Kept.Count(r => r.Kind == "fight"); shots = 0; Boss(); album.Wait(5000); Good($"a boss beaten: {shots} photo, {album.Kept.FirstOrDefault(r => r.Kind == "fight")?.Title} kept", shots == 1 && album.Kept.Count(r => r.Kind == "fight") == kept + 1); Boss(); Good("the next one within five minutes takes no photo", shots == 1); wants.PhotosAlone = false; Go(Photos.Apart); shots = 0; Boss(); Good("and none at all when it is switched off", shots == 0); photos.Shoot(); Good("the key still takes one", shots == 1);
            b.P.Game.Begin(Foes.Of("rat")); Go(0.1); told.Clear(); bool opens = photos.Watch(); Good($"no replay in a fight: {string.Join(" ", told)}", !opens && photos.Now == null && told.Count == 1); b.P.Game.Leave(); while (!photos.May) Go(0.5); Good("but after it", photos.Watch() && photos.Now != null); Go(2); Good("it plays", photos.Now!.At > 1.5); photos.Pause(); double at = photos.Now.At; Go(1); Good("it stands", photos.Now == null || photos.Now.At == at); b.P.Game.Begin(Foes.Of("rat")); Go(0.1); Good("and a fight ends it", photos.Now == null); b.P.Game.Leave();
            var blocked = Path.Combine(home, "a file"); File.WriteAllText(blocked, ""); using (var nowhere = new Album(Path.Combine(blocked, "x"), Path.Combine(blocked, "y"))) { nowhere.Keep(take); nowhere.Wait(3000); bool threw = false; try { nowhere.Save(pixels, W, H, "x", DateTime.Now); } catch (IOException) { threw = true; } Good($"where nothing can be written it is told: {nowhere.Trouble != null}", nowhere.Trouble != null && threw); }

            // ---- the ride itself
            var (one, two) = (new Bench(args), new Bench(args)); var other = new Photos(one.P, wants, album, one.Taker, cameras, _ => true, _ => { }); for (int i = 0; i < 60 * 240; i++) { one.Step(); two.Step(false); other.Step(1 / 60f); if (i % 2400 == 2000) other.Watch(); if (i % 2400 == 2300) other.Stop(); if (other.Frame(1 / 60f) is { } s) one.Taker.Put(s.Take, s.At); else one.Taker.Clear(); }
            string State(Bench x) => $"{x.P.Hero.Metres:R} {string.Join(",", x.P.Hero.Points)} {x.P.Riding.At} {x.P.Riding.Road} {x.P.Game.Doing}"; Good($"four minutes with six replays in them end as without any: {one.P.Hero.Metres:0} m", State(one) == State(two));
            Good("who never heard of photos has them on", JsonSerializer.Deserialize<Old.Wants>("{}")!.PhotosAlone && !JsonSerializer.Deserialize<Old.Wants>(JsonSerializer.Serialize(wants))!.PhotosAlone); album.Dispose();
        }
        finally { try { Directory.Delete(home, true); } catch (IOException) { } }
        return good ? 0 : 1;
    }

    /// <summary>`Rider film-photos OUT -grey [-only ride,race,fight,album]`: replays from every eye, their bar, the album, the options, the sign, and a photo itself. With the level: -level DIR.</summary>
    [Verb("film-photos")]
    static int Film(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir); if (!args.Contains("-world")) args = [.. args, "-world", "gielinor"]; string[] only = (Start.Option(args, "-only") ?? "ride,race,fight,album").Split(','); if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]);
        string home = Path.Combine(Path.GetTempPath(), $"rider-film-photos-{Environment.ProcessId}"); Directory.CreateDirectory(home); const float dt = 1 / 30f; bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0); var who = new Somebody("film", 220, 75, 0.74f, 1); var (play, legs) = RouteTrial.Game([.. args, "-ftp", "200"], who, 90, 8); play.Guided = false; var robot = new RouteRobot(play, legs, who, 4); foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1; play.JustRide();
        foreach (var s in Enum.GetValues<Slot>()) for (int w = 0; w < (s >= Slot.Frame ? 1 : 3); w++) play.Hero.Worn[w, (int)s] = new(s, 4, (Style)w);
        var view = new View(gpu, play, 0, null, null, new Old.Wants()); var album = new Album(Path.Combine(home, "Pictures"), home); var photos = view.Photographs(album, new Old.Wants()); photos.Step(0);
        void Ride(double seconds) { view.Dry = true; for (double end = play.Time + seconds; play.Time < end;) { robot.Step(); play.Bike.Pump(play.Time); play.Step(dt); view.Frame(dt, null); photos.Step(dt); } view.Dry = false; }
        void Picture(string name) { view.Screen.Look1(view.Screen.Looked); view.Frame(1e-4f, null); view.Fresh(); view.Load(); view.Screen.Look1(view.Screen.Looked); for (int i = 0; i < view.Settles + 3; i++) { view.Frame(1e-4f, null); if (i % 10 == 0) Thread.Sleep(20); } Rides.Save(Path.Combine(dir, name + ".png"), view.Picture()); Console.WriteLine(name); }
        void Replay(string name, params double[] at) { if (!photos.Watch()) { Good($"{name}: a replay opens", false); return; } var r = photos.Now!; r.Paused = true; foreach (double t in at) foreach (var lens in Cameras.All) { (r.At, r.Lens) = (r.Take.Length * t, lens); Picture($"{name}-{t * 100:00}-{lens.ToString().ToLowerInvariant()}"); } r.Lens = null; r.Paused = false; r.At = r.Take.Length * 0.3; view.Frame(dt, null); r.Paused = true; Picture(name + "-director"); }
        void Shot(string words) { view.Frame(1e-4f, null); view.Fresh(); view.Load(); for (int i = 0; i < view.Settles; i++) view.Frame(1e-4f, null); int had = album.Photos.Count; Good($"a photo of {words}", photos.Shoot(words)); for (int i = 0; i < 6; i++) view.Frame(1e-4f, null); for (int i = 0; i < 300 && album.Photos.Count == had; i++) { Thread.Sleep(20); album.Wait(2000); } Good("is in the album", album.Photos.Count == had + 1); }

        Ride(20);
        if (only.Contains("ride")) { Ride(20); Picture("before"); Replay("ride", 0.35, 0.8); photos.Stop(); Ride(0.1); Picture("after"); Shot("On the road"); Picture("sign"); if (album.Photos.Count > 0) File.Copy(album.Photos[0].File, Path.Combine(dir, "a-photo.jpg"), true); }
        if (only.Contains("race"))
        {
            play.Hero.Seals = 8; var race = play.Routes.All.Where(r => r.Riders > 0 && play.Routes.Open(r)).MinBy(r => r.Km)!; play.Routes.Begin(race); play.Routes.Last = null; for (int i = 0; i < 400 && play.Routes.Metres < 260 && play.Routes.Last == null; i++) Ride(1); Good($"{race.Name}: {play.Routes.Metres:0} m", play.Routes.Now == RouteRide.Stage.On); Ride(2); Shot(race.Name); play.Routes.Leave(); Ride(0.2); Replay("race", 0.5, 0.9); photos.Keep(); photos.Stop();
        }
        if (only.Contains("fight"))
        {
            foreach (string foe in (Start.Option(args, "-foe") ?? "gate2,hill_giant").Split(',')) { play.Adventure(); play.Hero.Seals = 8; Ride(1); play.Game.Begin(Foes.Of(foe)); play.FoeAt = 9; Ride(9); Good($"{foe}: {play.Game.Doing}", play.Game.Fight != null); Shot(Foes.Of(foe).Name); play.Game.Leave(); Ride(0.1); for (int i = 0; i < 40 && !photos.May; i++) { play.Next(); if (play.Choices.Length > 0) play.Choose(0); Ride(0.2); } Replay(foe, 0.75); photos.Keep(); photos.Stop(); Ride(3); }
        }
        if (only.Contains("album"))
        {
            play.JustRide(); Ride(1); view.Frame(dt, null); for (int i = album.Photos.Count; i < 4; i++) { Ride(4); Shot(i % 2 == 0 ? "Mining level 41" : "Quest done, The restless ghost of somebody"); } if (album.Kept.Count == 0 && photos.Watch()) { photos.Keep(); photos.Stop(); } album.Wait(5000); foreach (var p in album.Photos) album.Thumb(p); album.Wait(5000);
            view.Frame(dt, null); photos.Album1(); Picture("album"); view.Screen.Look1(album.Photos[0]); view.Frame(0.1f, null); album.Wait(5000); Picture("album-one"); view.Screen.Look1(null); view.Screen.Escape(); view.Screen.ShowSection("Picture", "Photos"); Picture("options"); view.Screen.Escape();
            if (album.Kept.Count > 0) { photos.Watch(album.Kept[0]); for (int i = 0; i < 200 && photos.Now == null; i++) { Thread.Sleep(10); photos.Step(0.001f); } Good("a kept replay opens again", photos.Now != null); if (photos.Now is { } r) { r.At = r.Take.Length / 2; r.Paused = true; Picture("kept"); photos.Stop(); } }
        }
        album.Dispose(); try { Directory.Delete(home, true); } catch (IOException) { } return good ? 0 : 1;
    }
}
