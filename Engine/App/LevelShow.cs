using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Core;

namespace Sapien.Engine;

/// <summary>
/// `Sapien stream OUT -packs PACKS -level levels/NAME -from x,y,z[;x,y,z...] [-to x,y,z] [-mb 1536] [-under] [-arrangement 3] [-fine [-mood Hour=22]]`: pictures of a level as it loads round the camera, from each
/// place once everything is there. -under: a level without sun. With -check the same pictures are taken of the level loaded whole (small levels only), and must be the same, but for a pixel or two.
/// -heaviest 20: the models that cost the most triangles from each place.
/// -arrangement: it begins with every place in its first and changes to this one before the pictures, somewhere else in the world, as the game does it from run to run.
/// </summary>
static class LevelShow
{
    /// <summary>Where two surfaces cross in one pixel at the same depth to the last bit, the one drawn first stays, and the order differs: four pixels are let off.</summary>
    const int Ties = 12;

    /// <summary>Every place in arrangement <paramref name="k"/>, or in its last when it has fewer.</summary>
    static HashSet<string> Rooms(string packs, string level, int k)
    {
        using var pack = Pack.Open($"{packs}/{level}.pack", out string? why) ?? throw new InvalidDataException($"{level}: {why}");
        var about = LevelNote.Of(pack);
        var all = MemoryMarshal.Cast<byte, LevelNote.Item>(pack.Read("items")).ToArray().Where(i => i.When >= 0).Select(i => about.Names[i.When]).Distinct();
        return [.. all.GroupBy(w => w[..w.LastIndexOf(':')], (room, w) => $"{room}:{Math.Min(k, w.Max(x => int.Parse(x.AsSpan(x.LastIndexOf(':') + 1))))}")];
    }

    public static int Run(Gpu gpu, string packs, string level, string from, string to, long megabytes, bool check, float fly, bool mesh, bool under, double minutes, int arrangement, bool fine, string? mood, int heaviest, Action<string, byte[]> save)
    {
        static Vector3 V(string s) { var p = s.Split(','); return new(float.Parse(p[0]), float.Parse(p[1]), float.Parse(p[2])); }
        var eyes = from.Split(';').Select(V).ToArray();
        var target = V(to);
        var scene = Scene.Empty(packs);
        var watch = Stopwatch.StartNew();
        // far from the world's zero, so that a place that is forgotten somewhere shows
        Vector3 origin = arrangement > 0 ? new(64, -180, 32) : default;
        for (int i = 0; i < eyes.Length; i++) eyes[i] += origin;
        target += origin;
        var chosen = arrangement > 0 ? Rooms(packs, level, arrangement) : null;
        using var stream = new Stream(gpu, scene, packs, [new(level, origin, Changes: chosen != null)], megabytes << 20);
        if (chosen != null) scene.LevelLamps = new(stream.LampsOf(0).Where(l => LevelNote.There(l.When, chosen)));
        scene.Stream = stream;
        scene.Close();
        if (under) scene.Below = Scene.Underground; else scene.SunReach = 1600;      // as the city has it
        var renderer = new Renderer(gpu, scene, 1);
        if (fine) { renderer.UseFine(); renderer.Fine!.Mood = renderer.Fine.Own.With(mood); }
        Log.Say($"Ready to load after {watch.Elapsed.TotalSeconds:0.00} s, {gpu.Used >> 20} MB on the card");
        var way = new Way { Sun = !under, Lamps = scene.LevelLamps!.Count > 0, Corners = true, Fill = true, Mesh = mesh, KeepSun = false, Fine = fine, Parts = Fine.Everything };
        var keeps = way with { KeepSun = !under, Fine = false };
        if (chosen != null) { renderer.Load(Renderer.Camera(eyes[0], target - eyes[0], 60, 0.1f, 0), way, 400); stream.Arrange(0, chosen); }
        var pictures = new List<byte[]>();
        var sent = new List<uint>();
        int wrong = 0;
        for (int i = 0; i < eyes.Length; i++)
        {
            watch.Restart();
            Eye eye = Renderer.Camera(eyes[i], target - eyes[i], 60, 0.1f, 0);
            ulong before = renderer.FrameCount;
            bool there = renderer.Load(eye, keeps, 400);
            ulong frames = renderer.FrameCount - before;
            double took = watch.Elapsed.TotalSeconds;
            // what was hidden in the last picture is found in the next
            void Still(in Way w) { for (int k = 0; k < 3; k++) renderer.Draw(eye, w); }
            if (check && !under)
            {
                // the kept shadows were mended box by box while things came: they must be what drawing them all at once gives.
                // (Not what the whole level gives: far off only simple shapes are here to throw them.)
                Still(keeps);
                byte[] mended = renderer.Read();
                renderer.SunChanged(); Still(keeps);
                byte[] fresh = renderer.Read();
                int off = 0;
                for (int k = 0; k < fresh.Length; k++) if (fresh[k] != mended[k]) off++;
                Log.Say($"{i}: {off} values differ between kept shadows and fresh ones");
                if (off > Ties) wrong++;
            }
            Still(keeps);
            uint kept = renderer.Finish().Counts.Triangles;
            Still(way);
            if (fine)
            {
                var rays = renderer.Fine!.Rays.Coming!;
                do renderer.Draw(eye, way); while (rays.Wanted > 0);
                for (int k = 0; k < 40; k++) renderer.Draw(eye, way);
                Log.Say($"Rays: {rays.LivePlaces} places, {rays.LiveTrees} shapes of {rays.LiveTriangles} triangles, {rays.TreeBytes >> 20} MB");
            }
            var t = renderer.Finish();
            pictures.Add(renderer.Read());
            sent.Add(t.Counts.Triangles);
            save($"level{i}.png", pictures[^1]);
            Log.Say($"{i}: there after {took:0.00} s and {frames} frames, its shapes after {renderer.ShapesAfter:0.00} s{(there ? "" : ", NOT ALL OF IT")}; {t.Counts.Triangles} triangles sent, {kept} with kept shadows{(t.Counts.Overflow != 0 ? ", LISTS WERE FULL" : "")}; {stream.State}{(renderer.Pictures is { } maps ? "; " + maps.State : "")}");
            if (heaviest > 0 && stream.Standing.Count > 0)
            {
                var places = stream.Standing.Values.SelectMany(p => p).ToArray();
                var shapes = places.GroupBy(p => p.Triangles).Select(g => (places: g.Count(), triangles: (long)g.First().TriangleCount)).ToArray();
                Log.Say($"For rays: {places.Length} places, {shapes.Length} shapes of {shapes.Sum(s => s.triangles)} triangles, {shapes.Sum(s => s.places * s.triangles)} with every place counted");
                foreach (var g in places.GroupBy(p => (p.At.At - eyes[i]).Length() switch { < 25 => 25, < 50 => 50, < 100 => 100, < 200 => 200, < 400 => 400, _ => 9999 }).OrderBy(g => g.Key))
                    Log.Say($"  within {g.Key} m: {g.Count()} places, {g.DistinctBy(p => p.Triangles).Sum(p => (long)p.TriangleCount)} triangles");
            }
            if (heaviest > 0) foreach (string row in stream.Heaviest(eyes[i], target - eyes[i], heaviest)) Log.Say(row);
        }
        if (fly > 0)
        {
            // a flight past all places without waiting anywhere, so that things come and go while others are still on their way
            var frames = new List<double>();
            double metres = 0;
            for (int i = 0; i < eyes.Length; i++)
            {
                Vector3 a = eyes[i], b = eyes[(i + 1) % eyes.Length];
                int steps = Math.Max((int)((b - a).Length() / fly), 1);
                metres += (b - a).Length();
                for (int k = 0; k < steps; k++)
                {
                    long start = Stopwatch.GetTimestamp();
                    var at = Vector3.Lerp(a, b, k / (float)steps);
                    renderer.Draw(Renderer.Camera(at, b - a, 60, 0.1f, 0), way);
                    frames.Add(Stopwatch.GetElapsedTime(start).TotalSeconds);
                }
            }
            frames.Sort();
            Log.Say($"Flew {metres:0} m in {frames.Count} frames, {stream.Switched} switches; {stream.State}{(renderer.Pictures is { } maps ? "; " + maps.State : "")}");
            Eye back = Renderer.Camera(eyes[0], target - eyes[0], 60, 0.1f, 0);
            watch.Restart();
            renderer.Load(back, way, 120);
            for (int k = 0; k < 3; k++) renderer.Draw(back, way);
            byte[] again = renderer.Read();
            int off = 0;
            for (int k = 0; k < again.Length; k++) if (again[k] != pictures[0][k]) off++;
            save("level0_again.png", again);
            Log.Say($"Back at the first place after {watch.Elapsed.TotalSeconds:0.0} s: {off} values differ from the first time; {stream.State}{(renderer.Pictures is { } more ? "; " + more.State : "")}");
        }
        if (minutes > 0) return Long(renderer, stream, eyes, target, way, pictures[0], minutes, gpu);
        if (!check) return 0;

        var all = Scene.Empty(packs);
        all.PutLevel(packs, level, chosen, origin: origin);
        all.Close();
        all.Below = scene.Below; all.SunReach = scene.SunReach;
        var other = new Renderer(gpu, all, 1);
        for (int i = 0; i < eyes.Length; i++)
        {
            Eye eye = Renderer.Camera(eyes[i], target - eyes[i], 60, 0.1f, 0);
            other.Cut();
            for (int k = 0; k < 4; k++) other.Draw(eye, way);
            var t = other.Finish();
            byte[] whole = other.Read();
            save($"whole{i}.png", whole);
            int off = 0, most = 0;
            for (int k = 0; k < whole.Length; k++) if (whole[k] != pictures[i][k]) { off++; most = Math.Max(most, Math.Abs(whole[k] - pictures[i][k])); }
            Log.Say($"{i}: loaded whole {t.Counts.Triangles} triangles sent{(t.Counts.Overflow != 0 ? ", LISTS WERE FULL" : "")}; {off} of {whole.Length} values differ, by {most} at most");
            if (off > Ties || t.Counts.Triangles != sent[i]) wrong++;
        }
        return wrong;
    }

    /// <summary>
    /// Plays on for a long time: flights at full speed, jumps to anywhere, waits. What the program and the card hold must be level, and the first place must
    /// look the same every time somebody comes back to it.
    /// </summary>
    static int Long(Renderer renderer, Stream stream, Vector3[] eyes, Vector3 target, Way way, byte[] first, double minutes, Gpu gpu)
    {
        var random = new Random(1);
        var watch = Stopwatch.StartNew();
        Vector3 lo = eyes.Aggregate(Vector3.Min), hi = eyes.Aggregate(Vector3.Max);
        long own = 0, card = 0; int wrong = 0;
        for (int round = 1; watch.Elapsed.TotalMinutes < minutes; round++)
        {
            for (int leg = 0; leg < 12; leg++)
            {
                Vector3 Any() => lo + (hi - lo) * new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle());
                Vector3 a = Any(), b = Any();
                if (leg % 3 == 0) renderer.Cut();       // a jump, nothing of it loaded
                int steps = random.Next(5, 40);
                for (int k = 0; k < steps; k++) renderer.Draw(Renderer.Camera(Vector3.Lerp(a, b, k / (float)steps), b - a, 60, 0.1f, 0), way);
            }
            Eye back = Renderer.Camera(eyes[0], target - eyes[0], 60, 0.1f, 0);
            stream.Exact = true;
            bool there = renderer.Load(back, way, 120);
            // pictures of the last place count for another half a second, and share the room as long
            if (renderer.Pictures?.Coarser > 0) { for (int k = 0; k < 130; k++) renderer.Draw(back, way); there &= renderer.Load(back, way, 120); }
            for (int k = 0; k < 3; k++) renderer.Draw(back, way);
            byte[] now = renderer.Read();
            stream.Exact = false;
            int off = 0;
            for (int k = 0; k < now.Length; k++) if (now[k] != first[k]) off++;
            // short of room, which of two equal things gave way first depends on what came before
            if (off > (stream.Squeeze > 1 ? now.Length / 200 : 0) || !there) wrong++;
            GC.Collect();
            using var me = Process.GetCurrentProcess();
            long mine = GC.GetTotalMemory(true) >> 20, held = (long)(gpu.Used >> 20);
            if (round == 2) (own, card) = (mine, held);
            Log.Say($"round {round}, {watch.Elapsed.TotalMinutes:0.0} min, frame {renderer.FrameCount}: {off} values differ at the first place{(there ? "" : ", NOT ALL THERE")}; {mine} MB of objects, {me.WorkingSet64 >> 20} MB of the machine, {held} MB on the card; {stream.Switched} switches; {stream.State}{(renderer.Pictures is { } maps ? "; " + maps.State : "")}");
            if (round > 2 && (mine > own * 1.1 + 16 || held > card * 1.1 + 16)) { Log.Fail("What is held grows"); return 1; }
        }
        return wrong;
    }
}
