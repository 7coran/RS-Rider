using System.Diagnostics;
using System.Numerics;

namespace Sapien.Engine;

/// <summary>the street crowd (../StreetCrowd) in our engine: the FPS of each row on both routes, pictures of its eight moments, or a check of what is hidden.</summary>
sealed class Street(Gpu gpu, string data, Action<string, byte[]> save)
{
    enum Fx { None, Full, Capped }
    static readonly (string name, bool players, Fx fx, Way way)[] Rows = Make();

    static (string, bool, Fx, Way)[] Make()
    {
        Way city = new() { Fill = false }, sun = city with { Sun = true }, lamps = sun with { Lamps = true }, effects = lamps with { Effects = true }, all = effects with { Interface = true };
        return
        [
            ("city", false, Fx.None, city), ("players", true, Fx.None, city), ("sun", true, Fx.None, sun), ("lamps", true, Fx.None, lamps), ("effects_full", true, Fx.Full, effects), ("effects_capped", true, Fx.Capped, effects),
            ("everything_full", true, Fx.Full, all), ("everything_capped", true, Fx.Capped, all), ("corners", true, Fx.Capped, all with { Corners = true, HalfCorners = true }), ("fine_capped", true, Fx.Capped, all with { Corners = true, Fine = true }),
            ("fly", false, Fx.None, lamps),
        ];
    }

    StreetCrowd _crowd = null!;
    Scene _scene = null!;
    Characters _players = null!;
    Renderer _renderer = null!;
    int[] _clips = [];
    readonly Meteor _meteor = new();
    bool _cast;
    float _press = float.PositiveInfinity;

    public int Run(string[] args, string dir, string? only)
    {
        var rows = only == null ? Rows.ToArray() : only.Split(',').Select(name => Rows.First(r => r.name == name)).ToArray();      // in the order they were named
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        bool mesh = !args.Contains("-nomesh");
        // -earlier: as it was measured against Unity
        bool now = !args.Contains("-earlier");
        _light = now; _trees = Option("-trees");
        if (int.TryParse(Option("-people"), out int people)) _people = people;
        if (now && !args.Contains("-cpu-effects")) _skills = new();
        if (now) foreach (ref var r in rows.AsSpan()) r.way = r.way with { KeepSun = true };
        if (args.Contains("-pictures") || args.Contains("-check"))
        {
            Load(true, 0);
            if (_skills != null && args.Contains("-check")) _skills.Effects.Budget = 1e9f;         // what is hidden isn't counted, so a picture without hiding would thin its smoke more
            if (Option("-cast") is { } cast) (_cast, _press) = (true, float.Parse(cast));      // presses the spell's button at this second
            var moments = Option("-moments")?.Split(',').Select(float.Parse).ToArray() ?? StreetCrowd.Moments;
            int wrong = 0;
            foreach (var row in only == null ? rows.Where(r => r.name is "everything_full" or "everything_capped") : rows)
                foreach (float t in moments)
                {
                    _fly = row.name == "fly";
                    if (args.Contains("-fine"))
                    {
                        // the finer lighting, once for each mood: -moods "name/Hour=19;..."
                        foreach (string mood in (Option("-moods") ?? "").Split(';'))
                        {
                            _renderer.UseFine(); _renderer.Cut(); _renderer.Fine!.SteadyLamps = 0;
                            _renderer.Fine!.Mood = _renderer.Fine.Own.With(mood[(mood.IndexOf('/') + 1)..]); _renderer.Fine.ProbesNow = 6912;
                            var fine = row.way with { Mesh = mesh, Fine = true, Corners = true, HalfCorners = false };
                            // -moving: up to the moment at 60 frames a second, as in play; the street stands still otherwise
                            for (int i = int.Parse(Option("-frames") ?? "12"); i >= 0; i--) _renderer.Draw(Set(args.Contains("-moving") ? t - i / 60f : t, false, row.players, row.fx), fine);
                            _renderer.Finish();
                            save($"{row.name}_{t:00.#}{(mood.Contains('/') ? "_" + mood.Split('/')[0] : "")}.png", _renderer.Read());
                            Console.WriteLine($"{row.name} at {t} s: {string.Join(", ", Fine.Steps.Zip(_renderer.Fine.Taken, (n, ms) => $"{n} {ms:0.00}"))} ms; {_renderer.Fine.Rays.Placed} things of {_renderer.Fine.Rays.Shapes} shapes for the rays, {_renderer.Fine.Rays.Bytes >> 20} MB, {_renderer.Lamps.Count} lights");
                        }
                        continue;
                    }
                    var picture = Shot(t, row.players, row.fx, row.way with { Mesh = mesh }, out var timing);
                    if (!args.Contains("-check"))
                    {
                        save($"{row.name}_{t:00.#}.png", picture);
                        Console.WriteLine($"{row.name} at {t} s: {timing.Counts.Triangles} triangles sent, patches {Patches(timing.Counts)}, {timing.Sparks} sparks painting {timing.Painted:0.0} pictures, share {timing.Share:0.00}, {_renderer.Lamps.Count} lights, {_crowd.QuadCount} flat pieces");
                        continue;
                    }
                    var truth = Shot(t, row.players, row.fx, row.way with { Mesh = mesh, Cull = false }, out _);
                    int off = 0, most = 0;
                    for (int i = 0; i < truth.Length; i++) { int d = Math.Abs(truth[i] - picture[i]); if (d > 0) off++; most = Math.Max(most, d); }
                    Console.WriteLine($"{row.name} at {t} s: {off} of {truth.Length} values differ, by {most} at most");
                    if (off > 800) wrong++;
                }
            return wrong == 0 ? 0 : 2;
        }
        if (args.Contains("-check-day")) return CheckDay(mesh, float.Parse(Option("-from") ?? "4"), int.Parse(Option("-frames") ?? "80"));
        if (args.Contains("-check-sun")) return CheckSun(mesh, _fly = args.Contains("-fly"), args.Contains("-dash"), float.Parse(Option("-from") ?? "4"), int.Parse(Option("-frames") ?? "24"));
        if (int.TryParse(Option("-soak"), out int minutes)) return Soak(Path.Combine(dir, "soak.csv"), minutes, int.TryParse(Option("-cap"), out int cap) ? cap : 240, mesh);
        if (args.Contains("-work")) return Work(rows, Path.Combine(dir, "work.csv"), mesh, float.Parse(Option("-every") ?? "1"));
        Bench(rows, Path.Combine(dir, "street.csv"), int.TryParse(Option("-rounds"), out int n) ? n : 1, float.Parse(Option("-seconds") ?? "0"), mesh, args.Contains("-run-only"), int.TryParse(Option("-rest"), out int rest) ? rest : 0);
        return 0;
    }

    void Load(bool players, int inFlight)
    {
        var watch = Stopwatch.StartNew();
        string city = Path.Combine(data, "city");
        _scene = Scene.City(city, Path.Combine(data, "maps"), _trees);
        _crowd = new(File.ReadAllBytes($"{city}/city_ground.bytes"), File.ReadAllBytes(Path.Combine(data, "letters.bin")), _scene.StreetLamps, _people);
        _players = new(_scene, Path.Combine(data, "kit", "char_bone_new_one"), _people, true, _light);
        _clips = StreetCrowd.Clips.Select(c => _players[c]).ToArray();
        double read = watch.Elapsed.TotalSeconds;
        _renderer = new(gpu, _scene, inFlight, (_crowd.Sheet, (uint)_crowd.SheetWidth, (uint)_crowd.SheetHeight)) { Fight = _crowd, Casting = _skills?.Effects };
        _crowd.Bare = _skills != null;
        Console.WriteLine($"{_scene.Objects.Count} objects, {_scene.Triangles.Count / 3} stored triangles, {gpu.Used >> 20} MB on the card, read in {read:0.0} s, ready in {watch.Elapsed.TotalSeconds:0.0} s");
    }

    bool _light;
    string? _trees;               // -trees PACKS
    CardSkills? _skills;          // the crowd's effects on the card; -cpu-effects: worked out by the crowd itself
    int _people = StreetCrowd.Count;

    bool _fly;
    const float FlyLap = 25;

    /// <summary>One loop over the roofs at about 120 m a second, turning and dipping, for what has to keep up with a fast flyer.</summary>
    static Eye Fly(float time)
    {
        static Vector3 At(float t) { float a = t / FlyLap * MathF.Tau; return new(550 * MathF.Sin(a), 95 + 25 * MathF.Sin(3 * a), 40 + 420 * MathF.Cos(a)); }
        var at = At(time);
        return Renderer.Camera(at, Vector3.Normalize(At(time + 0.5f) - at - new Vector3(0, 12, 0)), 60, StreetCrowd.Near, time);
    }

    Eye Set(float time, bool dash, bool players, Fx fx)
    {
        _crowd.At(time, dash, fx == Fx.Capped);
        if (time >= _press) { _crowd.At(_press, dash, fx == Fx.Capped); _meteor.Press(_press, _crowd); _press = float.PositiveInfinity; _crowd.At(time, dash, fx == Fx.Capped); }
        if (_cast) _meteor.Show(time, _crowd);
        _players.Follow(_crowd, _clips);
        if (!players) for (int i = 0; i < _players.Bodies.Length; i++) _players.Bodies[i].Hidden = true;
        _players.Update();
        if (_skills != null && fx != Fx.None) _skills.To(_crowd, time);
        _renderer.Lamps.Clear();
        for (int i = 0; i < _crowd.LightCount; i++)
        {
            ref var l = ref _crowd.Lights[i];
            _renderer.Lamps.Add(new() { At = new(l.X, l.Y, l.Z), Range = l.Range, Colour = new(l.R, l.G, l.B) });
        }
        if (_fly) return Fly(time);
        var c = _crowd.Camera;
        var eye = Renderer.Camera(new(c.X, c.Y, c.Z), new(c.LookX, c.LookY, c.LookZ), c.Fov, StreetCrowd.Near, time);
        if (_skills != null && fx != Fx.None) _skills.Effects.Light(eye, _renderer.Lamps, Math.Min(32, 256 - _renderer.Lamps.Count));
        return eye;
    }

    /// <summary>What each look had to draw: the camera first and second, the sun's still pieces, the sun's moving ones, near and far map.</summary>
    internal static unsafe string Patches(Counts c) => string.Join(" ", new Span<uint>(c.Hard, Renderer.Looks).ToArray());

    byte[] Shot(float time, bool players, Fx fx, Way way, out Timing timing)
    {
        _renderer.Cut();
        for (int i = way.Cull ? 3 : 0; i >= 0; i--) _renderer.Draw(Set(time - i / 60f, false, players, fx), way);       // hiding relies on the picture before
        timing = _renderer.Finish();
        return _renderer.Read();
    }

    /// <summary>Walks on with kept sun maps, then draws the same moment with maps made afresh: the pictures have to be the same. Also counts what the sun had to draw.</summary>
    unsafe int CheckSun(bool mesh, bool fly, bool dash, float from, int frames)
    {
        Load(true, 0);
        var keep = Rows.First(r => r.name == "everything_capped").way with { Mesh = mesh, KeepSun = true };
        int wrong = 0;
        long still = 0, moving = 0;
        var eye = Set(from, dash, !fly, Fx.None).At;
        var near = Enumerable.Range(0, _scene.Still).Where(i => _scene.BoundsList[i] is { Sphere.W: > 3 and < 100, Group: not Scene.None }).OrderBy(i => { var b = _scene.BoundsList[i].Sphere; return (new System.Numerics.Vector3(b.X, b.Y, b.Z) - eye).Length(); })
            .Select(i => _scene.BoundsList[i].Group).Distinct().Take(400).ToArray();
        _renderer.Cut();
        for (int i = 0; i < frames; i++)
        {
            float t = from + i * 0.1f;
            // houses vanish, and come back somewhat higher; the renderer has the rest of the third to mend its maps, one a frame
            if (frames >= 15 && i % (frames / 3) == 0) for (int k = 0; k < 3; k++)
            {
                uint group = near[i / (frames / 3) * 3 + k];
                for (int thing = 0; thing < _scene.Still; thing++)
                {
                    if (_scene.BoundsList[thing].Group != group) continue;
                    var (to, ball) = (_scene.Objects[thing], _scene.BoundsList[thing].Sphere);
                    if (k > 0) to.ClusterCount = 0; else { to.Y.W += 3; ball.Y += 3; }
                    _renderer.Change(thing, to, ball);
                }
            }
            _renderer.Draw(Set(t, dash, !fly, Fx.Capped), keep);
            var n = _renderer.Finish().Counts;
            if (i > 0) for (int l = 0; l < Renderer.Maps; l++) { still += n.Hard[2 + l]; moving += n.Hard[2 + Renderer.Maps + l]; }
            if ((i + 1) % (frames / 3) != 0) continue;
            var kept = _renderer.Read();
            _renderer.SunChanged();
            _renderer.Draw(Set(t, dash, !fly, Fx.Capped), keep);
            var fresh = _renderer.Read();
            int off = 0, most = 0;
            for (int p = 0; p < kept.Length; p++) { int d = Math.Abs(kept[p] - fresh[p]); if (d > 0) off++; most = Math.Max(most, d); }
            var all = _renderer.Finish().Counts;
            if (off > 0) { save($"kept_{t:0.0}.png", kept); save($"fresh_{t:0.0}.png", fresh); }
            _renderer.Draw(Set(t, dash, !fly, Fx.Capped), keep with { KeepSun = false });
            var old = _renderer.Finish().Counts;
            _renderer.SunChanged();
            _renderer.Draw(Set(t, dash, !fly, Fx.Capped), keep);
            _renderer.Finish();
            Console.WriteLine($"{t:0.0} s: {off} of {kept.Length} values differ from maps made afresh, by {most} at most; patches the sun draws: {old.Hard[2] + old.Hard[3]} before");
            if (off > 800) wrong++;
        }
        Console.WriteLine($"kept, a frame 0.1 s on: {still / (frames - 1)} patches that stand still, {moving / (frames - 1)} that move");
        return wrong == 0 ? 0 : 2;
    }

    /// <summary>The sun goes over the sky as in a day of two hours, four frames a second: how often a map of its shadows is drawn anew, and how far off they are meanwhile.</summary>
    int CheckDay(bool mesh, float from, int frames)
    {
        Load(true, 0);
        var keep = Rows.First(r => r.name == "everything_capped").way with { Mesh = mesh, KeepSun = true };
        _renderer.Cut();
        int anew = 0, most = 0; long triangles = 0;
        for (int i = 0; i < frames; i++)
        {
            if (i > 0) _renderer.PlainSun = Vector3.Transform(_renderer.PlainSun, Quaternion.CreateFromAxisAngle(Vector3.Normalize(new(0.3f, 0.2f, 1)), MathF.Tau / 7200 / 4));
            _renderer.Draw(Set(from, false, true, Fx.None), keep);
            var n = _renderer.Finish().Counts;
            if (i == 0) continue;
            anew += _renderer.SunPieces; most = Math.Max(most, _renderer.SunPieces); triangles += n.Triangles;
        }
        byte[] kept = _renderer.Read();
        _renderer.SunChanged();
        _renderer.Draw(Set(from, false, true, Fx.None), keep); _renderer.Finish();
        byte[] fresh = _renderer.Read();
        int off = 0, far = 0;
        for (int p = 0; p < kept.Length; p++) { int d = Math.Abs(kept[p] - fresh[p]); if (d > 8) off++; if (d > 32) far++; }
        save("day_kept.png", kept); save("day_fresh.png", fresh);
        Console.WriteLine($"{frames} frames: {anew} pieces of maps drawn anew, {most} at most in one; {triangles / (frames - 1)} triangles a frame; at the end {100.0 * off / kept.Length:0.00}% of the picture is off by more than 8 of 255, {100.0 * far / kept.Length:0.00}% by more than 32");
        return 0;
    }

    /// <summary>
    /// What a frame asks of the card and the processor along the run, every so many seconds, whatever machine this is: it shows where the slowest frames come from
    /// without the card they are slow on. Clusters are told for each look, as in Patches.
    /// </summary>
    unsafe int Work((string name, bool players, Fx fx, Way way)[] rows, string file, bool mesh, float every)
    {
        Load(true, 0);
        File.WriteAllText(file, "row,time,triangles," + string.Join(",", Enumerable.Range(0, Renderer.Looks).Select(l => "clusters_" + l)) + ",sun_pieces,sun_mended,sparks,painted,share,lights,flats,own_scene_us,own_draw_us,own_memory\n");
        foreach (var row in rows)
            for (float t = 0.05f; t < (row.name == "fly" ? FlyLap : StreetCrowd.Dash); t += every)
            {
                _fly = row.name == "fly";
                var way = row.way with { Mesh = mesh };
                _renderer.Cut();
                for (int i = 3; i > 0; i--) { _renderer.Draw(Set(t - i / 240f, true, row.players, row.fx), way); _renderer.Finish(); }
                long memory = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                var eye = Set(t, true, row.players, row.fx);
                long between = Stopwatch.GetTimestamp();
                _renderer.Draw(eye, way);
                double scene = Stopwatch.GetElapsedTime(start, between).TotalMicroseconds, draw = Stopwatch.GetElapsedTime(between).TotalMicroseconds;
                memory = GC.GetAllocatedBytesForCurrentThread() - memory;
                var k = _renderer.Finish();
                string line = FormattableString.Invariant($"{row.name},{t:0.00},{k.Counts.Triangles},{Patches(k.Counts).Replace(' ', ',')},{_renderer.SunPieces},{_renderer.SunMended},{k.Sparks},{k.Painted:0.00},{k.Share:0.00},{_renderer.Lamps.Count},{_crowd.QuadCount},{scene:0},{draw:0},{memory}");
                File.AppendAllText(file, line + "\n");
                Console.WriteLine(line);
            }
        return 0;
    }

    void Bench((string name, bool players, Fx fx, Way way)[] rows, string file, int rounds, float seconds, bool mesh, bool runOnly, int rest)
    {
        Load(true, 2);
        if (!File.Exists(file)) File.WriteAllText(file, "row,route,round,frames,fps,fps_1pct_low,processor_fps,card_fps,triangles,sparks,lights,flat_pieces," + string.Join(",", Renderer.Steps.Select(s => s.Replace(' ', '_') + "_us")) + "," + SlowFrames.Columns(Renderer.Steps) + "," + Fine.Columns + "\n");
        var frames = new List<double>(500000);
        for (int round = 1; round <= rounds; round++)
            foreach (var row in rows)
                foreach (bool dash in runOnly || row.name == "fly" ? new[] { true } : new[] { false, true })
                {
                    var way = row.way with { Mesh = mesh };
                    bool fly = _fly = row.name == "fly";
                    float lap = seconds > 0 ? seconds : fly ? FlyLap : dash ? StreetCrowd.Dash : StreetCrowd.Walk, warm = seconds > 0 ? 0 : 1.5f;
                    if (rest > 0) Thread.Sleep(rest * 1000);           // the last row waited for the card to finish, so nothing is drawn here and it cools
                    frames.Clear();
                    GC.Collect();
                    int cleaned = GC.CollectionCount(0), timed = 0;
                    double own = 0, card = 0, triangles = 0, sparks = 0, lights = 0, flats = 0;
                    var steps = new double[Renderer.Steps.Length]; var slow = new SlowFrames(steps.Length);
                    _renderer.Cut();
                    long begin = Stopwatch.GetTimestamp(), before = begin;
                    while (true)
                    {
                        float now = (float)Stopwatch.GetElapsedTime(begin).TotalSeconds - warm;
                        if (now >= lap && frames.Count > 2) break;
                        var ready = _renderer.Ready();
                        long start = Stopwatch.GetTimestamp();         // from here on it is this frame's own work, not waiting for the card
                        _renderer.Draw(Set(MathF.Max(now, 0), dash, row.players, row.fx), way);
                        long after = Stopwatch.GetTimestamp();
                        if (now >= 0)
                        {
                            if (frames.Count == 0) _renderer.Fine?.Restart();
                            frames.Add(Stopwatch.GetElapsedTime(before, after).TotalSeconds);
                            own += Stopwatch.GetElapsedTime(start, after).TotalSeconds;
                            if (ready is { } k) { card += k.Gpu; triangles += k.Counts.Triangles; sparks += k.Sparks; for (int i = 0; i < steps.Length; i++) steps[i] += k.Steps[i]; slow.Add(k.Steps); timed++; }
                            lights += _renderer.Lamps.Count; flats += _crowd.QuadCount;
                        }
                        before = after;
                    }
                    _renderer.Finish();
                    frames.Sort();
                    int n = frames.Count;
                    double fps = n / frames.Sum(), low = Slowest(frames);
                    string route = fly ? "fly" : dash ? "run" : "walk";
                    File.AppendAllText(file, $"{row.name},{route},{round},{n},{fps:0},{low:0},{n / own:0},{1000 * timed / card:0},{triangles / timed:0},{sparks / timed:0},{lights / n:0},{flats / n:0},{string.Join(",", steps.Select(s => (s / timed * 1000).ToString("0")))},{slow.Means()},{Fine.Means(way.Fine ? _renderer.Fine : null)}\n");
                    Console.WriteLine($"{row.name}, {route}: {fps:0} FPS, slowest 1% {low:0}, slowest frame {1 / frames[^1]:0}; processor alone {n / own:0}, card alone {1000 * timed / card:0}; memory cleaned {GC.CollectionCount(0) - cleaned} times");
                }
    }

    /// <summary>
    /// The stability run: the whole scene for as long as asked, held to a frame rate a player would have, so the card does not cook. One line a
    /// minute with FPS, hitches and memory; a crash leaves the lines before it and the reason in the console.
    /// </summary>
    int Soak(string file, int minutes, int cap, bool mesh)
    {
        Load(true, 2);
        File.WriteAllText(file, "minute,fps,fps_1pct_low,worst_ms,hitches_over_33ms,memory_cleaned,managed_mb,process_mb\n");
        var way = Rows.First(r => r.name == "everything_full").way with { Mesh = mesh };
        var frames = new List<double>(100000);
        using var self = Process.GetCurrentProcess();
        long begin = Stopwatch.GetTimestamp(), before = begin, step = Stopwatch.Frequency / cap, due = begin;
        for (int minute = 1; minute <= minutes; minute++)
        {
            frames.Clear();
            int cleaned = GC.CollectionCount(0);
            while (Stopwatch.GetElapsedTime(begin).TotalMinutes < minute)
            {
                float now = (float)Stopwatch.GetElapsedTime(begin).TotalSeconds;
                _renderer.Ready();
                _renderer.Draw(Set(now, minute % 2 == 0, true, Fx.Full), way);
                due = Math.Max(due + step, Stopwatch.GetTimestamp() - step);
                while (due - Stopwatch.GetTimestamp() is var left && left > 0) { if (left > Stopwatch.Frequency / 500) Thread.Sleep(1); else Thread.SpinWait(50); }
                long after = Stopwatch.GetTimestamp();
                frames.Add(Stopwatch.GetElapsedTime(before, after).TotalSeconds);
                before = after;
            }
            if (frames.Count == 0) continue;
            frames.Sort();
            self.Refresh();
            string line = $"{minute},{frames.Count / frames.Sum():0},{Slowest(frames):0},{frames[^1] * 1000:0.0},{frames.Count(f => f > 0.033)},{GC.CollectionCount(0) - cleaned},{GC.GetTotalMemory(false) >> 20},{self.WorkingSet64 >> 20}";
            File.AppendAllText(file, line + "\n");
            Console.WriteLine(line);
        }
        _renderer.Finish();
        return 0;
    }

    /// <summary>The mean of the worst hundredth, sorted ascending, as the Unity trial reports it (NaveTrial).</summary>
    public static double Slowest(List<double> frames)
    {
        int n = Math.Max(1, frames.Count / 100);
        return n / frames.Skip(frames.Count - n).Sum();
    }
}
