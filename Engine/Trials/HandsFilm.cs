using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.FirstPerson;

namespace Sapien.Engine;

/// <summary>
/// Films the first person view from a short script, with the game's own rules for shots and reloads and a clock of its own, so a slow
/// machine gives the same film as a fast one:  Sapien hands OUT -data DATA -script FILE [-fps 60] [-from 2 -to 4] [-street SECOND]: outside, in the street battle from that second on
/// Every frame goes to OUT/frames.rgb (1920 by 1080, three bytes a pixel) or, with -moments 1,2.5, into pictures; sounds and shots with their times to OUT/sounds.json.
/// One line of a script is TIME WHAT [NUMBERS], in Engine/FirstPerson/films:
///   take Rifle|Pistol|Bow|Prize | away | lower | inspect | reload | rounds N | fire SECONDS (0 = one press) | draw SECONDS [1 = into the sky] | aim 0/1 | sprint 0/1 | grenade SECONDS (held up so long, then thrown) | slide SECONDS
///   move STRAFE FORWARD | look YAW PITCH SECONDS (degrees, added to where it looks) | jump | stand X Z YAW | end
/// </summary>
sealed class HandsFilm
{
    /// <summary>Whether hands and weapon are seen at all, whole and in a sane light: the same place with the rifle and after it is put away, in both lightings (check.sh).</summary>
    public static int Check(Gpu gpu, string data, string into, Action<string, byte[]> save, bool mesh)
    {
        int bad = 0;
        foreach (bool fine in new[] { false, true })
        {
            var seen = new List<byte[]>();
            new HandsFilm("FirstPerson/films/check.txt").Play(gpu, data, into, (name, picture) => { seen.Add(picture); save((fine ? "fine_" : "plain_") + name, picture); }, 60, 0, 1e9f, [0.6f, 1.5f], mesh, -1, fine, null);
            // where the rifle's body and the right hand are: the lower right of the middle
            int w = (int)Renderer.Width, h = (int)Renderer.Height, all = 0, changed = 0, white = 0; double light = 0;
            for (int y = h * 78 / 100; y < h * 96 / 100; y++)
                for (int x = w * 63 / 100; x < w * 82 / 100; x++)
                {
                    int i = (y * w + x) * 4, a = seen[0][i] + seen[0][i + 1] + seen[0][i + 2];
                    all++; light += a / 765.0;
                    if (Math.Abs(seen[0][i] - seen[1][i]) + Math.Abs(seen[0][i + 1] - seen[1][i + 1]) + Math.Abs(seen[0][i + 2] - seen[1][i + 2]) > 24) changed++;
                    if (a > 660) white++;
                }
            bool good = changed > all * 0.6 && white < all * 0.05 && light / all is > 0.03 and < 0.6;
            Console.WriteLine($"{(fine ? "finer" : "plain")} lighting: {100.0 * changed / all:0} % of the place is weapon and hand, {100.0 * white / all:0} % white, brightness {light / all:0.00}: {(good ? "good" : "BAD, look at the pictures in " + into)}");
            if (!good) bad = 1;
        }
        return bad;
    }

    sealed record Line(float Time, string What, string Text, float[] N);

    const int Sub = 4;                  // steps of the pose per frame of 1/60 s
    const float Run = 6.2f, Sprint = 9.5f, Fov = 75, AimFov = 48;

    readonly List<Line> _lines = [];
    readonly List<string> _sounds = [];

    public HandsFilm(string script)
    {
        foreach (string raw in File.ReadAllLines(script))
        {
            string[] a = raw.Split('#')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (a.Length < 2) continue;
            _lines.Add(new(float.Parse(a[0]), a[1], a.Length > 2 ? a[2] : "", a.Skip(2).Where(s => float.TryParse(s, out _)).Select(float.Parse).ToArray()));
        }
        _lines.Sort((x, y) => x.Time.CompareTo(y.Time));
    }

    public int Play(Gpu gpu, string data, string into, Action<string, byte[]> save, float fps, float from, float to, float[] moments, bool mesh, float street, bool fine, string? mood)
    {
        bool outside = street >= 0;
        string city = Path.Combine(data, "city"), maps = Path.Combine(data, "maps");
        var scene = outside ? Scene.City(city, maps) : new Scene(Path.Combine(data, "kit"), maps);
        StreetCrowd? crowd = outside ? new(File.ReadAllBytes($"{city}/city_ground.bytes"), File.ReadAllBytes(Path.Combine(data, "letters.bin")), scene.StreetLamps) : null;
        var people = crowd == null ? null : new Characters(scene, Path.Combine(data, "kit", "char_bone_new_one"), StreetCrowd.Count, true, true);
        var clips = people == null ? [] : StreetCrowd.Clips.Select(c => people[c]).ToArray();
        var hands = new HandsView(scene, Path.Combine(data, "firstperson"));
        var rig = hands.Rig;
        var renderer = new Renderer(gpu, scene, 1) { Fight = crowd };
        if (fine) { renderer.UseFine(); renderer.Fine!.Mood = new Mood().With(mood); }
        int lamps = renderer.Lamps.Count;
        var way = Session.Everything with { Mesh = mesh, Fill = !outside, HalfCorners = outside, KeepSun = outside && moments.Length == 0, Fine = fine };

        GunSpec? spec = null;
        GunState gun = GunRules.Fresh;
        var kick = new ViewKick();
        var weight = new ViewWeight();
        float t = 0, dt = 1 / (fps * MathF.Max(1, MathF.Round(Sub * 60 / fps))), end = MathF.Min(_lines[^1].Time, to);
        int per = (int)MathF.Round(1 / (fps * dt)), next = 0, tick = 0, frames = 0, still = 0;
        float fov = Fov, fireUntil = -1, strafe = 0, forward = 0, vs = 0, sideNow = 0, forwardNow = 0, height = 0, aimWas = 0, aimNow = 0, tickTime = 0, bowAim = 0, face = 0, drawFrom = 0, grenade = -1, low = 0, slide = -1, drawLength = 0, lastYaw = 0, lastPitch = 0;
        bool aim = false, sprint = false, pressed = false, reload = false, drawing = false, sky = false;
        var looks = new List<(float from, float length, float yaw, float pitch)>();
        var at = new Vector3(0, 0, 4);
        if (crowd != null) { crowd.At(street, false, true); var c = crowd.Camera; (at, face) = (new(c.X, 0, c.Z), MathF.Atan2(c.LookX, c.LookZ) * 180 / MathF.PI); }
        rig.Sounded = name => _sounds.Add($"[{t:0.0000},\"{name}\"]");
        var luck = new Random(3);
        using var film = moments.Length > 0 ? null : File.Create(Path.Combine(into, "frames.rgb"));
        var rgb = new byte[Renderer.Width * Renderer.Height * 3];
        var watch = Stopwatch.StartNew();
        double said = 0;

        while (t < end)
        {
            // several steps of the game to a picture; what flashes and smokes is asked for once, with the last one
            int fired = 0;
            ViewFrame f = default;
            BowFrame b = default;
            Eye eye = default;
            for (int s = 0; s < per; s++)
            {
                for (; next < _lines.Count && _lines[next].Time <= t + 1e-5f; next++)
                {
                    var l = _lines[next];
                    switch (l.What)
                    {
                        case "take":
                            var held = Enum.Parse<Held>(l.Text);
                            rig.Take(held);
                            spec = held switch { Held.Rifle => GunRules.Spec(WeaponKind.Rifle), Held.Pistol => GunRules.Spec(WeaponKind.Pistol), Held.Prize => GunRules.Spec(WeaponKind.Bellringer), _ => null };
                            gun = GunRules.Fresh;
                            break;
                        case "orc": rig.Orc = l.N[0] > 0; break;      // before "take"
                        case "away": rig.PutAway(); break;
                        case "lower": rig.Lower(); break;
                        case "inspect": rig.Inspect(); break;
                        case "reload": reload = true; break;
                        case "rounds": gun.SetUsed(0, spec!.Magazine - (int)l.N[0]); break;
                        case "fire": pressed = true; fireUntil = t + l.N[0]; break;
                        case "draw": (drawing, drawFrom, drawLength, sky) = (true, t, l.N[0], l.N.Length > 1); break;
                        case "aim": aim = l.N[0] > 0; break;
                        case "sprint": sprint = l.N[0] > 0; break;
                        case "move": (strafe, forward) = (l.N[0], l.N[1]); break;
                        case "look": looks.Add((t, l.N[2], l.N[0], l.N[1])); break;
                        case "grenade": grenade = t + l.N[0]; break;
                        case "slide": slide = t + l.N[0]; break;
                        case "jump": (vs, height) = (5.2f, 0.001f); break;
                        case "stand": (at, face) = (new Vector3(l.N[0], 0, l.N[1]) + (outside ? at : default), l.N[2] + (outside ? face : 0)); break;
                        case "end": break;
                        default: throw new InvalidDataException("Unknown word in the script: " + l.What);
                    }
                }
                float yaw = face, pitch = 0;
                foreach (var l in looks)
                {
                    float e = Ease.Smooth(MathF.Pow(Ease.Clamp01((t - l.from) / l.length), 0.8f));        // a hand on a mouse starts fast and brakes
                    yaw += l.yaw * e; pitch += l.pitch * e;
                }
                tickTime += dt;
                int shots = 0;
                bool held_ = t < fireUntil || pressed;
                if (spec == null) { bowAim = Math.Clamp(bowAim + (aim ? dt : -dt) / 0.20f, 0, 1); tickTime = 0; }
                else if (tickTime >= 1 / 60f - 1e-5f)
                {
                    tickTime -= 1 / 60f;
                    tick++;
                    aimWas = aimNow;
                    var input = new GunInput { Held = t < fireUntil, Pressed = pressed, Reload = reload, Aim = aim, Shooter = true, Haste = 1 };
                    if (GunRules.Step(ref gun, spec, 0, in input, tick))
                    {
                        shots = 1;
                        float share = gun.Aim / (float)spec.AimTicks;
                        GunRules.Kick(spec, tick, gun.Run, share, true, out float up, out float right);
                        kick.Add(-up, right);
                        GunRules.Weight(spec, tick, gun.Run, share, true, out float tip, out float widen);
                        weight.Add(tip, widen);
                        string name = rig.Holding == Held.Pistol ? "PistolShot" : rig.Holding == Held.Prize ? "PrizeShot" : "RifleShot";
                        _sounds.Add($"[{t:0.0000},\"{name}\"]");
                    }
                    pressed = reload = false;
                    aimNow = gun.Aim / (float)spec.AimTicks;
                }
                kick.Step(dt); weight.Step(dt);
                float blend = spec == null ? bowAim : aimWas + (aimNow - aimWas) * Ease.Clamp01(tickTime * 60);
                sideNow += (strafe * Run - sideNow) * (1 - MathF.Exp(-9 * dt));
                forwardNow += (forward * (sprint ? Sprint : Run) - forwardNow) * (1 - MathF.Exp(-9 * dt));
                if (height > 0) { vs -= 14 * dt; height = MathF.Max(0, height + vs * dt); }
                float y = yaw + kick.Yaw, p = pitch + kick.Pitch;
                bool reloading = gun.ReloadEnd != 0 && spec != null, loosed = drawing && t >= drawFrom + drawLength;
                if (loosed) { drawing = false; kick.Add(-0.5f, 0.12f); _sounds.Add($"[{t:0.0000},\"BowShot\"]"); }
                float length = spec == null ? 0 : gun.EmptyReload ? spec.EmptyReloadTicks : spec.ReloadTicks;
                f = new()
                {
                    Dt = dt, Aim = reloading ? 0 : blend, LookYaw = y - lastYaw, LookPitch = p - lastPitch, Strafe = sideNow / Run, Speed = new Vector2(sideNow, forwardNow).Length() / Run,
                    VerticalSpeed = vs, Grounded = height <= 0, Sprinting = sprint && forwardNow > 6.4f, Shots = shots, TriggerHeld = held_, Dry = spec != null && GunRules.Rounds(in gun, spec, 0) == 0,
                    ReloadTime = reloading ? (tick + Ease.Clamp01(tickTime * 60) - (gun.ReloadEnd - length)) / 60 : -1, ReloadEmpty = gun.EmptyReload, Grenade = t < grenade, Sliding = t < slide,
                };
                b = new() { Drawing = drawing, Pull = drawing ? Ease.Smooth((t - drawFrom) / drawLength) : 0, Sky = sky, Loosed = loosed };
                (lastYaw, lastPitch) = (y, p);
                float a = y * MathF.PI / 180, q = (p + weight.Tip) * MathF.PI / 180;
                at += new Vector3(MathF.Sin(a) * forwardNow + MathF.Cos(a) * sideNow, 0, MathF.Cos(a) * forwardNow - MathF.Sin(a) * sideNow) * dt;
                low += ((t < slide ? 0.75f : 0) - low) * (1 - MathF.Exp(-14 * dt));
                float want = Fov + (AimFov - Fov) * Ease.Smooth(blend) + (f.Sprinting ? 4 * (1 - blend) : 0);
                fov += (want - fov) * (1 - MathF.Exp(-30 * dt));
                eye = Renderer.Camera(at + Vector3.UnitY * ((crowd?.Ground(at.X, at.Z) ?? 0) + Game.EyeHeight + height - low), new(MathF.Sin(a) * MathF.Cos(q), -MathF.Sin(q), MathF.Cos(a) * MathF.Cos(q)), fov + weight.Widen, Game.Near, t);
                fired += shots;
                renderer.Sparks.Clear();
                renderer.Lamps.RemoveRange(lamps, renderer.Lamps.Count - lamps);
                if (loosed) hands.Loose(in eye, eye.Ahead * 55 + eye.Up * 0.8f, 1.2f);
                hands.Step(in f, in b, in eye, renderer);
                t += dt;
            }
            frames++;
            if (t < from) continue;
            if (moments.Length > 0 && (still >= moments.Length || t < moments[still])) { if (still >= moments.Length) break; continue; }
            if (crowd != null)
            {
                crowd.At(street + t, false, true);
                people!.Follow(crowd, clips);
                for (int i = 0; i < people.Bodies.Length; i++) if (((people.Bodies[i].At.At - eye.At) with { Y = 0 }).Length() < 1.4f) people.Bodies[i].Hidden = true;      // nobody stands in the camera
                people.Update();
                for (int i = 0; i < crowd.LightCount && renderer.Lamps.Count < 250; i++) { var l = crowd.Lights[i]; renderer.Lamps.Add(new() { At = new(l.X, l.Y, l.Z), Range = l.Range, Colour = new(l.R, l.G, l.B) }); }
            }
            var sparks = renderer.Sparks.ToArray();
            renderer.Draw(eye, way);
            if (film == null) { renderer.Sparks.AddRange(sparks); renderer.Draw(eye, way); save($"t{moments[still++]:00.00}.png", renderer.Read()); continue; }
            if (watch.Elapsed.TotalSeconds - said > 120) { said = watch.Elapsed.TotalSeconds; Console.WriteLine($"{t:0.00} s after {said:0} s: " + string.Join(", ", Renderer.Steps.Zip(renderer.Finish().Steps, (n, ms) => $"{n} {ms:0}"))); }
            var pixels = renderer.Read();
            for (int i = 0, o = 0; i < pixels.Length; i += 4) { rgb[o++] = pixels[i]; rgb[o++] = pixels[i + 1]; rgb[o++] = pixels[i + 2]; }
            film.Write(rgb);
        }
        File.WriteAllText(Path.Combine(into, "sounds.json"), $"{{\"from\":{from},\"fps\":{fps},\"length\":{t:0.000},\"sounds\":[{string.Join(",", _sounds)}]}}");
        Console.WriteLine($"{frames} frames of {t:0.0} s, {watch.Elapsed.TotalSeconds:0} s");
        return 0;
    }
}
