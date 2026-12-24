using System.Numerics;
using System.Text.Json;
using Rider.Rules;
using Sapien.Engine;
using Way = Sapien.Engine.Way;

namespace Rider.Game;

/// <summary>`Rider people OUT -level DIR [-who rs_man,rs_woman] [-tier 0] [-named PARTS,OF,NAMES] [-foes] [-bikes] [-saddle] [-guises [-plain | -looks] [-only rider_m,rider_f]]`: the rider on the bike and on foot, and the foes as they walk and strike, close up on bare ground. For whoever changes how they move.</summary>
static class Look
{
    sealed class Flat : Ground { public override float Height(float x, float z) => 0; public override (Vector3 At, float Yaw) Beside(Spot spot) => (spot.At, 0); }

    /// <summary>`Rider heads -level DIR`: the head of everybody in the level, small and with nothing behind it, for the chatbox. They go into the level's folder, which never goes into git. `-own FOLDER`: the player's own bodies instead, for Content/models/people. `-only romeo,reldo -to FOLDER`: just these, somewhere else.</summary>
    public static int Heads(string[] args)
    {
        (Renderer.Width, Renderer.Height) = (640, 640); string level = Town.Find(Start.Option(args, "-level"), "gielinor") ?? throw new DirectoryNotFoundException("No finished level here: -level DIR"), to = Start.Option(args, "-own") ?? Start.Option(args, "-to") ?? Path.Combine(level, "heads"); bool own = args.Contains("-own"); Directory.CreateDirectory(to);
        using var text = JsonDocument.Parse(File.ReadAllText(Path.Combine(level, "gielinor.level.json"))); string[] models = [.. text.RootElement.GetProperty("places").EnumerateArray().Where(p => p.GetProperty("kind").GetString() == "person").Select(p => p.GetProperty("data").GetProperty("model").GetString()!).Append("creatures/rs_man").Distinct()]; if (own) models = [.. Guise.All.Select(k => k.Id)]; else if (Start.Option(args, "-only")?.Split(',') is { } only) models = [.. models.Where(m => only.Any(m.EndsWith))];
        // in one long row, looking at the camera
        using var row = JsonDocument.Parse(JsonSerializer.Serialize((own ? [] : models).Select((m, i) => new { kind = "person", at = new[] { i * 30f, 0, 0 }, yaw = -22f, data = new { who = m, model = m, size = 1f } }))); using var gpu = new Gpu(false, Start.Option(args, "-card"), 0, 0);
        string packs = Path.Combine(level, "packs"); var scene = Scene.Empty(packs); scene.Close(); var folk = new Folk(scene, packs, row.RootElement, new Flat()); var renderer = new Renderer(gpu, scene, 0); var way = new Way { Sun = true, Corners = true, Fill = false }; var got = new byte[2][];
        for (int i = 0; i < models.Length; i++)
        {
            if (own) folk.Rider = models[i]; float tall = own ? folk.Body.Tall : folk.People[i].Tall; var at = new Vector3(i * 30, tall * 0.8f, 0); var from = at + new Vector3(0, tall * 0.06f, tall * 1.9f); var eye = Renderer.Camera(from, at - from, 26, 0.1f, 1);
            // once before black and once before white: what differs is not there
            for (int k = 0; k < 2; k++) { renderer.PlainLight(new(0.35f, 0.75f, 0.8f), new(1.9f), new(0.8f), new(k)); renderer.Cut(); for (int n = 0; n < 5; n++) { folk.Begin(); if (own) folk.Rides(folk.Body.Still(0), at with { Y = 0 }, -22 * MathF.PI / 180, Quaternion.Identity); folk.End(from, 1 / 60f); renderer.Draw(eye, way); } renderer.Finish(); got[k] = renderer.Read(); }
            var pixels = got[0]; int Off(int p) => Math.Max(got[1][p] - got[0][p], Math.Max(got[1][p + 1] - got[0][p + 1], got[1][p + 2] - got[0][p + 2])); int all = Math.Max(1, Off(0)); byte[] there = new byte[pixels.Length / 4]; for (int p = 0; p < there.Length; p++) there[p] = (byte)Math.Clamp(255 - 255 * Off(p * 4) / all, 0, 255); for (int p = 0; p < there.Length; p++) pixels[p * 4 + 3] = there[p];
            using var f = File.Create(Path.Combine(to, Path.GetFileName(models[i]) + ".png")); new StbImageWriteSharp.ImageWriter().WritePng(pixels, 640, 640, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, f);
        }
        Console.WriteLine($"{models.Length} heads"); return 0;
    }

    public static int People(string[] args)
    {
        string dir = args[1]; Directory.CreateDirectory(dir);
        if (Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Renderer.Width, Renderer.Height) = (size[0], size[1]); else (Renderer.Width, Renderer.Height) = (1280, 720);
        string packs = Path.Combine(Town.Find(Start.Option(args, "-level"), "gielinor") ?? throw new DirectoryNotFoundException("No finished level here: -level DIR"), "packs");
        using var gpu = new Gpu(args.Contains("-validate"), Start.Option(args, "-card"), 0, 0);
        foreach (string who in (Start.Option(args, "-who") ?? "rider_m").Split(','))
        {
            var scene = Scene.Empty(packs); scene.Close();
            uint floor = scene.Material(Scene.Plain, Scene.Srgb(0.55f, 0.53f, 0.50f), Scene.None, Scene.None, 0.1f, Scene.None);
            var dolls = new Dolls(scene); using var none = JsonDocument.Parse("[]"); var folk = new Folk(scene, packs, none.RootElement, new Flat(), who);
            var bike = new Bicycle(scene); var boxes = new Boxes(scene, 4);
            var renderer = new Renderer(gpu, scene, 0) { PlainSun = Town.Sun }; var way = new Way { Sun = true, Corners = true, Fill = true };
            int tier = int.Parse(Start.Option(args, "-tier") ?? "0"); float time = 3;
            string[]? named = Start.Option(args, "-named")?.Split(',');
            void Take(string name, Vector3 from, Vector3 at, Action put)
            {
                if (named != null && !named.Any(name.Contains)) return;
                var eye = Renderer.Camera(from, at - from, 40, 0.1f, time); renderer.Cut(); Things.Of(scene)!.Eye = from;
                for (int i = 0; i < 26; i++) { folk.Begin(); put(); folk.End(from, 1 / 60f); }
                for (int i = 0; i < 4; i++) { boxes.Begin(); folk.Begin(); put(); boxes.Put(Pose.Yaw(0, new(0, -0.05f, 0)), new(30, 0.1f, 30), floor); boxes.End(); folk.End(from, 1 / 60f); renderer.Draw(eye, way); }
                renderer.Finish(); Rides.Save(Path.Combine(dir, $"{who}-{name}.png"), renderer.Read());
            }
            void Ride(float turn, float push, float x = 0) { bike.Put(Pose.Yaw(0, default), turn, turn, tier, tier, tier); folk.Rides(Bicycle.Sit(folk.Body, turn, push, time), default, 0, Quaternion.Identity); }
            if (args.Contains("-foes"))
            {
                bike.Hide(); string[] foes = [.. Folk.Foes];
                for (int k = 0; k * 6 < foes.Length; k++) { int n = k; Take("foes" + k, new(0, 2.2f, 9.5f), new(0, 1.1f, 0), () => { for (int i = 0; i < 6 && n * 6 + i < foes.Length; i++) folk.Foe(foes[n * 6 + i], i, new(i * 1.7f - 4.2f, 0, 0), i % 2 == 0 ? 0.6f : 0, i < 2 ? 1.5f + 3 * i : 0, i is 2 or 3 ? 0.5f : 0, i == 4, time, i == 5 ? 1.4f : -1); }); }
                continue;
            }
            if (args.Contains("-bosses"))
            {
                // each at rest, going, and through both halves of a blow: seen from the rider's place and from the side
                bike.Hide(); string only = Start.Option(args, "-only") ?? "gate1,gate2,gate3,gate4,gate5,gate6,gate7,gate8"; string what = Start.Option(args, "-blows") ?? "Ease,SweepLeft,SweepRight"; float clock = 0;
                foreach (string id in only.Split(','))
                {
                    float h = Folk.Tall(id); bool rides = Bosses.Tall(id) > 0 && Bosses.Rides(id), beast = Bosses.Tall(id) == 0;
                    void Shot(string name, Bosses.Moment? m, bool side, float speed, float fallen = -1) { float up = 0; Take($"{id}-{name}", side ? new(h * 1.6f, h * 0.8f, -h * 0.9f) : new(0.6f, h * 0.75f + 0.5f, -h * 2.2f), new(0, h * 0.5f, 0), () =>
                    {
                        // whoever moves by clips has to live through the seconds before
                        if (up == 0 && beast) for (float w = fallen >= 0 ? 0 : m is { Until: < 4 } b ? 4 - b.Until - 0.5f : 0.3f; w > 0; w -= 1 / 60f) { folk.Heading = 0; folk.Fights = m is { Until: < 4 } n ? n with { Until = n.Until + w + 0.5f } : m; folk.Foe(id, 0, default, speed == 0 || m is { Until: < 4.4f } ? MathF.PI : 0, speed, 0, false, clock, -1); folk.End(default, 1 / 60f); folk.Begin(); }
                        clock += 1 / 60f; up += 1 / 60f; folk.Heading = 0; folk.Fights = m; folk.Foe(id, 0, default, m is { Until: < 4.4f } && !rides || speed == 0 ? MathF.PI : 0, speed, 0, m?.Hurt == true, clock, fallen); }); }
                    Shot("still", null, true, 0); Shot("goes", Bosses.Moment.Peace with { Until = 8 }, true, 5);
                    foreach (string b in what.Split(',')) { var blow = Enum.Parse<Blow>(b); Shot(b + "1", new(blow, 1.2f, 1, false), false, 4); Shot(b + "2", new(blow, 0.02f, 1, false), false, 4); }
                    Shot("hurt", new(Blow.Ease, 8, 0.9f, true), true, 3); Shot("dead", null, true, 0, 1.5f);
                }
                folk.Fights = null; continue;
            }
            if (args.Contains("-gear"))
            {
                // every tier of the three styles, from ahead and from behind, in the saddle and on foot; and the blows, six moments of each
                Things.Of(scene)!.Eye = new(2, 1, 2); int from = (int)Start.Number(args, "-from", 0), to = (int)Start.Number(args, "-to", 7); string only = Start.Option(args, "-only") ?? "stand,ride,sword,bow,staff";
                Outfit On(int style, int t, Outfit.Carries how, int cape = -1) => new((Style)style, t, t, t, cape, how);
                void Row(string name, Vector3 eyeAt, Vector3 look, Outfit what, Func<Puppet.Pose> pose, bool rides) => Take(name, eyeAt, look, () => { if (rides) bike.Put(Pose.Yaw(0, default), 1.57f, 0, tier, tier, tier); else bike.Hide(); folk.Wears(what); folk.Rides(pose(), default, 0, Quaternion.Identity); });
                for (int t = from; t <= to; t++) for (int s = 0; s < 3; s++)
                {
                    int st = s, ti = t; if (only.Contains("stand")) { Row($"g{s}{t}-front", new(1.3f, 1.3f, 2.9f), new(0, 0.95f, 0), On(st, ti, Outfit.Carries.Hand), () => folk.Body.Still(time), false); Row($"g{s}{t}-back", new(-1.3f, 1.6f, -2.9f), new(0, 0.95f, 0), On(st, ti, Outfit.Carries.Back, ti == 7 ? 4 + st : -1), () => folk.Body.Still(time), false); }
                    if (only.Contains("ride")) { Row($"g{s}{t}-ride", new(2.3f, 1.3f, 1.9f), new(0, 0.85f, 0), On(st, ti, Outfit.Carries.Back), () => Bicycle.Sit(folk.Body, 1.57f, 0.3f, time), true); Row($"g{s}{t}-rideback", new(-1.5f, 2.0f, -2.9f), new(0, 0.85f, 0), On(st, ti, Outfit.Carries.Back, ti == 7 ? 4 + st : -1), () => Bicycle.Sit(folk.Body, 1.57f, 0.3f, time), true); }
                }
                for (int s = 0; s < 3; s++) if (only.Contains(((string[])["sword", "bow", "staff"])[s])) for (int k = 0; k < 6; k++) foreach (bool rides in new[] { true, false })
                {
                    int st = s; float t = (st == 0 ? new[] { 0f, 0.24f, 0.37f, 0.47f, 0.24f, 0.45f } : [0.02f, 0.16f, 0.3f, 0.5f, 0.8f, 0.99f])[k]; bool across = st == 0 && k > 3; var how = st == 1 && t > Puppet.Nocked ? Outfit.Carries.Drawn : Outfit.Carries.Hand;
                    foreach (bool behind in new[] { false, true }) Row($"b{s}{k}-{(rides ? "ride" : "foot")}{(behind ? "-back" : "")}", behind ? new(1.0f, 2.0f, -3.0f) : new(2.2f, 1.4f, 2.3f), new(0, 1.0f, 0.1f), On(st, tier, how), () => folk.Body.Fights(rides ? Bicycle.Sit(folk.Body, 1.57f, 0.5f, time) : folk.Body.Walk(1.1f, 0.35f, time), (Style)st, t, across, 1, rides, time), rides);
                }
                continue;
            }
            if (args.Contains("-trophies"))
            {
                // every hat and cape in plain clothes and in armour, in the saddle and on foot, with a bell and a flag; then every bell and flag from near by and from where the game looks. -only NAME,NAME: just these
                Things.Of(scene)!.Eye = new(2, 1, 2); string[] all = [.. Outfit.Trophies, .. Bicycle.Trophies], asked = Start.Option(args, "-only")?.Split(',') ?? all; string? bell = Bicycle.Trophies.FirstOrDefault(b => b.StartsWith("bell_")), flag = Bicycle.Trophies.FirstOrDefault(b => b == "flag_painting");
                foreach (string gone in asked.Except(all)) Console.WriteLine($"{gone}: no model in Content/models");
                foreach (string what in asked.Intersect(all)) foreach (bool armour in new[] { false, true })
                {
                    bool worn = Outfit.Trophies.Contains(what), rings = what.StartsWith("bell_"); int t = armour ? 4 : -1; var on = new Outfit(Style.Melee, t, t, t, -1, Outfit.Carries.Back, what.StartsWith("hat_") ? what : null, what.StartsWith("cape_") ? what : null); string name = what + (armour ? "-armour" : "");
                    void Rides() { (bike.Bags, bike.Bell, bike.Flag) = (armour ? 2 : 0, worn ? bell : rings ? what : null, worn ? flag : rings ? null : what); bike.Put(Pose.Yaw(0, default), 1.57f, 0, 2, 2, 2); folk.Wears(on); folk.Rides(Bicycle.Sit(folk.Body, 1.57f, 0.3f, time), default, 0, Quaternion.Identity); }
                    void Stands() { bike.Hide(); folk.Wears(on); folk.Rides(folk.Body.Still(time), default, 0, Quaternion.Identity); }
                    if (worn) { Take(name + "-ride", new(-1.9f, 1.7f, 1.9f), new(0, 0.95f, 0), Rides); Take(name + "-rideback", new(-1.5f, 1.9f, -2.7f), new(0, 0.95f, 0), Rides); Take(name + "-front", new(0.8f, 1.7f, 2.3f), new(0, 1.0f, 0), Stands); Take(name + "-back", new(-0.8f, 1.7f, -2.5f), new(0, 0.95f, 0), Stands); continue; }
                    // with all the bags on and in armour it is most in the way
                    if (rings && !armour) { var at = new Vector3(-0.05f, 0.88f, 0.42f); Take(name + "-front", at + new Vector3(-0.25f, 0.15f, 0.75f), at, Rides); Take(name + "-side", at + new Vector3(-0.8f, 0.1f, 0.02f), at, Rides); Take(name + "-over", at + new Vector3(-0.25f, 0.75f, -0.05f), at, Rides); }
                    if (!rings) { Take(name + "-side", new(-2.6f, 1.4f, -0.3f), new(0, 1.0f, -0.2f), Rides); Take(name + "-ride", new(-1.9f, 1.7f, 1.9f), new(0, 1.0f, 0), Rides); }
                    Take(name + "-rideback", new(-1.5f, 1.9f, -2.7f), new(0, 0.95f, 0), Rides); if (!armour) Take(name + "-far", new(-0.6f, 2.3f, -5f), new(0, 1.0f, 0), Rides);
                }
                continue;
            }
            if (args.Contains("-bikes"))
            {
                for (int k = 0; k < 3; k++) { bike.Bags = k; void Bagged() => bike.Put(Pose.Yaw(0, default), 1.1f, 0.3f, k * 2, k * 2, k * 2, null, 0.35f); Take($"bags{k}-side", new(2.1f, 1.0f, -0.9f), new(0, 0.55f, 0), Bagged); Take($"bags{k}-back", new(-1.1f, 1.3f, -1.7f), new(0, 0.55f, 0), Bagged); }
                bike.Bags = -1;
                // the bike alone, in every tier, and close to
                for (int k = 0; k < 8; k++)
                {
                    void Alone() => bike.Put(Pose.Yaw(0, default), 1.1f, 0.3f, k, k, k);
                    Take($"bike{k}-right", new(2.1f, 0.75f, 0.3f), new(0, 0.46f, 0.07f), Alone); Take($"bike{k}-front", new(1.0f, 1.05f, 1.75f), new(0, 0.5f, 0.1f), Alone); Take($"bike{k}-back", new(-0.8f, 1.15f, -1.6f), new(0, 0.5f, 0), Alone);
                }
                continue;
            }
            if (args.Contains("-saddle"))
            {
                // the ways to be on a bike, from the side and from behind: easy, at work, sprinting on the pedals, climbing, coasting through a bend, waiting with a foot down
                foreach (string one in who == Guise.All[0].Id ? [who, Guise.All.First(g => g.Woman).Id] : new[] { who }) foreach (var (name, seat, lean) in new (string, Bicycle.Seat, float)[]
                {
                    ("easy", new() { Turn = 1.6f, Low = 0.1f, Drive = 0.25f, Hold = -1 }, 0), ("work", new() { Turn = 0.2f, Low = 0.5f, Drive = 0.5f }, 0), ("fast", new() { Turn = 3.4f, Low = 0.95f, Drive = 0.5f, Hold = 1 }, 0),
                    ("sprint", new() { Turn = 1.8f, Low = 0.8f, Drive = 1, Stand = 1, Hold = 1, Over = -0.14f }, 0), ("climb", new() { Turn = 4.7f, Low = 0.1f, Drive = 0.6f, Stand = 1, Over = 0.07f }, 0),
                    ("bend", new() { Turn = 0, Low = 0.45f, Rest = 1, Over = 0.07f, Level = 0.28f, Look = 0.45f, Knee = 1, Steer = 0.1f }, 0.4f), ("waits", new() { Turn = 1.57f, Rest = 1, Down = 1, Foot = 1, Over = -0.12f, Ground = -0.12f }, 0),
                })
                {
                    if (Start.Option(args, "-only")?.Split(',').Contains(name) == false) continue;
                    void On() { folk.Rider = one; var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -(lean + seat.Over)); bike.Put(Pose.Turned(tilt, default), seat.Turn, 0, tier, tier, tier, null, seat.Steer); folk.Wears(Outfit.Plain); folk.Rides(Bicycle.Sit(folk.Body, seat), default, 0, tilt); }
                    Take($"{one}-{name}-side", new(2.7f, 1.05f, 0.1f), new(0.2f, 0.82f, 0.05f), On); Take($"{one}-{name}-back", new(-0.9f, 1.5f, -2.5f), new(0.1f, 0.82f, 0.05f), On); Take($"{one}-{name}-front", new(-1.0f, 1.2f, 2.5f), new(0.1f, 0.82f, 0.05f), On);
                }
                continue;
            }
            if (args.Contains("-guises"))
            {
                // everybody the player can be, as they came: in the saddle, on foot, in the first and in better gear of each style; then in colours, hair and beards drawn by lot
                Things.Of(scene)!.Eye = new(2, 1, 2); var by = new Random(7); int nth = 0; if (who != Guise.All[0].Id) continue; string[]? some = Start.Option(args, "-only")?.Split(',');
                foreach (var one in Guise.All)
                {
                    folk.Rider = one.Id; var came = new Looks { Beard = one.Bearded }; nth++; if (some != null && !some.Contains(one.Id)) continue;
                    void Saddle(string name, Outfit on, Looks look) => Take($"{nth:00}-{one.Id}-{name}", new(-2.0f, 1.3f, 1.9f), new(0, 0.84f, 0.05f), () => { bike.Put(Pose.Yaw(0, default), 1.57f, 0, 0, 0, 0); folk.Wears(on, look); folk.Rides(Bicycle.Sit(folk.Body, 1.57f, 0.3f, time), default, 0, Quaternion.Identity); });
                    void Foot(string name, Outfit on, Looks look, float x = 0.9f, float z = 2.6f) => Take($"{nth:00}-{one.Id}-{name}", new(x, 1.3f, z), new(0, 0.85f, 0), () => { bike.Hide(); folk.Wears(on, look); folk.Rides(folk.Body.Still(time), default, 0, Quaternion.Identity); });
                    Saddle("ride", Outfit.Plain, came); Foot("stand", Outfit.Plain, came); if (args.Contains("-plain")) continue;
                    if (args.Contains("-looks"))
                    {
                        // every head of hair, with and without a beard, in light, middle and dark skin: the head from ahead, aside and behind; then the whole of them in each skin, and the hats over the first hair, over a beard and over none
                        var skins = new[] { 2, 4, 6 }; var hair = new[] { 5, 4, 6 };
                        void Head(string name, Outfit on, Looks look) { for (int v = 0; v < 3; v++) { float a = v * 2.2f + 0.5f, high = folk.Body.Tall * 0.9f; Take($"{one.Id}-{name}-{"abc"[v]}", new(MathF.Sin(a) * 1.05f, high + 0.12f, MathF.Cos(a) * 1.05f), new(0, high, 0), () => { bike.Hide(); folk.Wears(on, look); folk.Rides(folk.Body.Still(time), default, 0, Quaternion.Identity); }); } }
                        foreach (var (name, eye) in new[] { ("ahead", new Vector3(0.1f, 1.25f, 1.35f)), ("aside", new(0.95f, 1.05f, 0.55f)), ("over", new(0.02f, 2.0f, 0.75f)) }) Take($"{one.Id}-grip-{name}", eye, new(0, 0.97f, 0.42f), () => { bike.Put(Pose.Yaw(0, default), 1.57f, 0, 0, 0, 0); folk.Wears(Outfit.Plain, came); folk.Rides(Bicycle.Sit(folk.Body, 1.57f, 0.3f, time), default, 0, Quaternion.Identity); });
                        for (int h = 0; h < Math.Max(1, one.Styled); h++) for (int k = 0; k < 3; k++) Head($"hair{h}-skin{k}", Outfit.Plain, new() { Hair = h, Skin = skins[k], HairHue = hair[k], Beard = one.Beard && k > 0 });
                        for (int k = 0; k < 3; k++) { var look = new Looks { Hair = k, Skin = skins[k], HairHue = hair[k], Beard = one.Beard, Jersey = 2 + k, Shorts = 2 + k }; Saddle($"skin{k}-ride", Outfit.Plain, look); Foot($"skin{k}-front", Outfit.Plain, look); Foot($"skin{k}-back", Outfit.Plain, look, -1.4f, -2.2f); for (int s = 0; s < 3; s++) foreach (int t in new[] { 0, 4, 7 }) Foot($"skin{k}-gear{s}{t}", new((Style)s, t, t, t, -1, Outfit.Carries.Back), look, k == 1 ? -1.4f : 0.9f, k == 1 ? -2.2f : 2.6f); }
                        for (int s = 0; s < 3; s++) foreach (int t in new[] { 0, 4, 7 }) for (int k = 0; k < 2; k++) Head($"hat{s}{t}-{(k == 0 ? "hair" : "bald")}", new((Style)s, t, t, -1, -1, Outfit.Carries.Back), new() { Hair = k == 0 ? 0 : one.Styled - 1, Skin = 5, HairHue = 5, Beard = one.Beard });
                        foreach (string hat in Outfit.Trophies.Take(3)) for (int k = 0; k < 2; k++) Head($"{hat}-{(k == 0 ? "hair" : "bald")}", Outfit.Plain with { Hat = hat }, new() { Hair = k == 0 ? 0 : one.Styled - 1, Skin = 5, HairHue = 5, Beard = one.Beard });
                        continue;
                    }
                    for (int s = 0; s < 3; s++) foreach (int t in new[] { 0, 4 }) Saddle($"gear{s}{t}", new((Style)s, t, t, t, -1, Outfit.Carries.Back), came);
                    for (int k = 0; k < 4; k++) Foot("lot" + k, Outfit.Plain, one.Any(by) with { Hair = k % Math.Max(1, one.Styled) }, k % 2 == 0 ? 0.9f : -1.4f, k % 2 == 0 ? 2.6f : -2.2f);
                }
                continue;
            }
            Take("side", new(3.0f, 1.2f, 0.4f), new(0, 0.85f, 0.05f), () => Ride(1.57f, 0.3f));
            Take("top", new(2.2f, 1.5f, 2.2f), new(0, 0.85f, 0.05f), () => Ride(0, 0.3f));
            for (int k = 0; k < 4; k++) { float a = k * MathF.PI / 2; Take("turn" + k, new(-2.4f, 0.9f, 0.05f), new(0, 0.75f, 0.05f), () => Ride(a, 0.3f)); }
            Take("back", new(-1.2f, 1.9f, -2.9f), new(0, 0.85f, 0.05f), () => Ride(0.8f, 1));
            Take("run", new(2.6f, 1.2f, 1.6f), new(0, 0.85f, 0.05f), () => { bike.Hide(); folk.Rides(folk.Body.Walk(1.1f, 0.8f, time), default, 0, Quaternion.Identity); });
            Take("walk", new(2.6f, 1.2f, 1.6f), new(0, 0.85f, 0.05f), () => { bike.Hide(); folk.Rides(folk.Body.Walk(1.1f, 0.35f, time), default, 0, Quaternion.Identity); });
            if (folk.Body.Named) { Take("bars", new(1.1f, 1.35f, 1.15f), new(0, 0.95f, 0.15f), () => Ride(1.57f, 0.3f)); Take("feet", new(1.25f, 0.45f, 0.5f), new(0, 0.40f, 0), () => Ride(1.57f, 0.3f)); Take("saddle", new(-0.9f, 1.25f, -1.3f), new(0, 0.95f, -0.1f), () => Ride(1.57f, 0.3f)); }
            if (folk.Body.Named) for (int k = 0; k < 4; k++)
            {
                float a = 0.4f + k * MathF.PI / 2, t = 0.12f + k * 0.22f; void Show(string name, Func<Puppet.Pose> pose) => Take(name + k, new(2.2f, 1.2f, 2.2f), new(0, 0.8f, 0.05f), () => { bike.Hide(); folk.Rides(pose(), default, 0, Quaternion.Identity); });
                Show("knees", () => folk.Body.Walk(a, 1, time)); Show("aside", () => folk.Body.Aside(a, 1, time)); Show("stumble", () => folk.Body.Stumble(folk.Body.Walk(a, 0.8f, time), t));
            }
            float went = 0; if (folk.Body.Named) foreach (float speed in new[] { 1.4f, 3.2f, 6f }) Take($"runs{speed:0}", new(2.6f, 1.2f, 1.6f), new(0, 0.85f, 0.05f), () => { bike.Hide(); for (int i = 0; i < 20; i++) { went += speed / 60; folk.Strides.Step(folk.Body.Model.Body(default), new(new(0, 0, went), 0, speed, went * 2.6f, speed < 2 ? 56 : 82, 0.4f, 0.6f, 0, 0, 0), null, 1 / 60f); } folk.Walks(new() { Speed = speed }, default, 0, 0); });
            Take("still", new(1.2f, 1.2f, 2.9f), new(0, 0.85f, 0.05f), () => { bike.Hide(); folk.Rides(folk.Body.Still(time), default, 0, Quaternion.Identity); });
        }
        return 0;
    }
}
