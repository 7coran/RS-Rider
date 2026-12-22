using System.Numerics;
using System.Text.Json;
using Sapien.Abilities;
using Sapien.Engine;
using Sapien.Player;
using Sapien.World;
using Solid = Sapien.World.Shape;

namespace Sapien.Game
{
    /// <summary>
    /// The slice's place (Docs/SLICE.md): the style thread's painted street as a level of the game. `Sapien highstreet DATA` cuts its collision
    /// from the same meshes into DATA/levels/HighStreet.level; the game draws the street itself, whole, in the look asked for with -look.
    /// </summary>
    static class HighStreet
    {
        public const string Name = "HighStreet";
        // rows of SURFACES in Docs/Trials/pc/scene/town_export.py
        static readonly Surface[] Made = [Surface.Stone, Surface.Stone, Surface.Stone, Surface.Stone, Surface.Stone, Surface.Wood, Surface.Wood, Surface.Stone, Surface.Stone, Surface.Metal, Surface.Square, Surface.Street, Surface.Metal, Surface.Glass, Surface.Cloth, Surface.Water, Surface.Earth, Surface.Tree, Surface.None, Surface.Metal, Surface.None, Surface.Glass];
        /// <summary>Small stuff nobody should catch on: pieces shorter than this, corner to corner, are only drawn.</summary>
        const float SmallProp = 0.45f, SmallHouse = 0.6f, SmallFar = 3f;

        public static bool Is(string? level) => level == Name;

        /// <summary>What the player wears here; -wear gear/NAME tries something else.</summary>
        public const string Worn = "gear/street_fighter";

        /// <summary>The look until the owner has picked one: lamplight at night, brushed stone, real metal.</summary>
        const string Usual = "best_night";

        /// <summary>One time of day of one style, such as painted_day.</summary>
        public static StyleTime Look(string data, string? name)
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "style", "looks.json")));
            var all = StyleTime.Read(json.RootElement.GetProperty("looks"));
            return all.FirstOrDefault(l => l.Name == (name ?? (all.Any(l => l.Name == Usual) ? Usual : "painted_day"))) ?? throw new ArgumentException($"-look knows {string.Join(", ", all.Select(l => l.Name))}");
        }

        /// <summary>The street without the people who only stand there.</summary>
        public static Scene Open(string data, StyleTime look)
        {
            string folder = Path.Combine(data, "style");
            // a new copy of the street's files comes without them, while the collision still has them
            if (HighStreetPlan.Close(folder, true)) Core.Log.Warn($"{folder}/places.json lacks the houses and carts that close the street: Sapien highstreet {data}");
            using var places = JsonDocument.Parse(File.ReadAllText($"{folder}/places.json"));
            string[] people = [.. places.RootElement.EnumerateArray().Where(p => p[8].GetString()!.StartsWith("body:")).Select(p => p[1].GetString()!).Distinct()];
            return Scene.Street(folder, Path.Combine(data, "maps"), look.Kind, "", people);
        }

        /// <summary>The gunner with five skills and the dash instead of everything there is, and a pistol to change to.</summary>
        public static PlayerKit Kit(PlayerKit kit)
        {
            ref var l = ref kit.Loadout;
            for (int i = 0; i < StartingKit.DashKey + 4; i++) if (i != StartingKit.DashKey) l.SetSlot(i, 0);
            // the mouse, Q, E, F and 1, and the slide under the left hand
            (int key, ushort skill)[] keys = [(0, SkillIds.Attack), (1, SkillIds.FragGrenade), (2, SkillIds.PiercingRound), (4, SkillIds.DeployCover), (5, SkillIds.ConcussionShell), (12, SkillIds.Slide)];
            foreach (var (key, skill) in keys) l.SetSlot(key, skill);
            l.SetWeapons(1, WeaponKind.Pistol, WeaponKind.Unarmed);
            l.Rules = LoadoutRules.ComputeRules(in l);
            return kit;
        }

        static bool s_back;
        static double s_last = -9, s_seen, s_there;
        static readonly Vector2 Gate = new(-27f, -9f);
        static readonly Vector2[] Way = [new(-6f, -10.5f), new(6f, -14.2f), new(13f, -10f), new(28f, -8.8f), new(50f, -8.8f), new(66f, -9f), new(80f, -9f), new(88f, -9f)];

        /// <summary>The slice played by itself: runs up the street and stops to fight whoever is in sight. For pictures, films and FPS.</summary>
        public static Wish Walk(double t, GameView view)
        {
            var w = new Wish();
            if (t < 1.5) return w;
            var feet = view.Me.Feet;
            if (view.Nearest() is { } at && Vector3.Distance(at, feet) < 32f)
            {
                // an ordinary hand: a moment to see somebody, then never quite on them
                if (t - s_last > 0.5) s_seen = t;
                s_last = t;
                float off = Vector3.Distance(at, view.Camera.At) * 0.028f;
                Script.Turn(ref w, view, at + new Vector3(MathF.Sin((float)t * 2.3f), 0.5f * MathF.Sin((float)t * 3.1f), MathF.Cos((float)t * 1.9f)) * off);
                w.Move = new(t % 3 < 1.5 ? 0.7f : -0.7f, 0f);
                w.Aim = Vector3.Distance(at, feet) > 9f && t % 6 < 4;
                w.Fire = t - s_seen > 0.4 && t % 0.9 < 0.5;
                return w;
            }
            // what fell lies within a few steps: over to it, a look at it, and take it in hand if it is better
            int near = view.Items.Goods.Nearest(feet, out float away);
            if (near >= 0 && away < 14f)
            {
                var lies = view.Items.Goods.Piles[near].At;
                Script.Turn(ref w, view, lies + Vector3.UnitY * 0.5f);
                if (away > 1.8f) { w.Move = new(0f, 1f); s_there = t; return w; }
                bool chosen = t - s_there > 1.6 && t % 0.6 < 0.1;
                w.Swap = chosen && view.Screens.Windows.Bags is { CanTakeUp: true, FindIsBetter: true };
                w.Interact = chosen && !w.Swap;
                return w;
            }
            // at the cathedral: back for whoever is left, and to the gate when nobody is
            if (feet.X > Way[^1].X - 3f) s_back = true;
            if (feet.X < Gate.X + 2f) s_back = false;
            var next = s_back ? Way.LastOrDefault(p => p.X < feet.X - 1f, Gate) : Way.FirstOrDefault(p => p.X > feet.X + 1f, Way[^1]);
            Script.Turn(ref w, view, new(next.X, view.Camera.At.Y, next.Y));
            if (Vector2.Distance(next, new(feet.X, feet.Z)) > 1.5f) (w.Move, w.Sprint) = (new(0f, 1f), true);
            return w;
        }

        public static int Make(string data)
        {
            var b = new LevelBuilder(Name);
            int all = 0;
            var things = new List<(string, Vector3[], int[])>();
            HighStreetPlan.Close(Path.Combine(data, "style"));
            foreach (var (name, tag, pose, at_, corners_, what_) in Scene.StreetPieces(Path.Combine(data, "style"), "painted"))
            {
                if (tag.Contains(':') || name.StartsWith("festive") || name.StartsWith("sign") || name.Contains("lantern") || name == "litter") continue;
                var (at, corners, what) = tag == "house" || name is "ground" or "cathedral" or "fountain" ? (at_, corners_, what_) : Plainer(at_, corners_, what_, name is "barrel" or "sack");
                var shapes = Large(at, corners, what, name == "cathedral" ? SmallFar : tag == "house" ? SmallHouse : name == "ground" ? 0 : SmallProp);
                int n = shapes.Sum(s => s.Corners.Length / 3);
                all += n;
                if (name != "ground") foreach (var s in shapes) things.Add((name, [.. s.Points.Select(p => pose.At + pose.Right * p.X + pose.Up * p.Y + pose.Ahead * p.Z)], s.Corners));
                if (n > 0) b.Add(name, tag == "house" ? "house" : "prop", shapes, new Matrix4x4(pose.Right.X, pose.Right.Y, pose.Right.Z, 0, pose.Up.X, pose.Up.Y, pose.Up.Z, 0, pose.Ahead.X, pose.Ahead.Y, pose.Ahead.Z, 0, pose.At.X, pose.At.Y, pose.At.Z, 1));
            }
            b.Add("edge", "edge", [HighStreetPlan.Edge()], Matrix4x4.Identity);
            b.Add("fillings", "edge", [.. HighStreetPlan.Fillings()], Matrix4x4.Identity);
            b.Head.Places = [new("Cathedral", "Landmark", "", "", "", new(93f, 0f, -9f), 270f, 8f), new("High Street", "spawn", "", "", "", new(-27f, 0f, -9f), 90f, 4f), new("The Fountain", "Square", "", "", "", new(9.5f, 0f, -12.5f), 90f, 8f)];
            b.Head.Spawns = [new("High Street", "arrive", new(-27f, 0f, -9f), 90f)];
            Directory.CreateDirectory(Path.Combine(data, "levels"));
            b.Write(Path.Combine(data, "levels", Name + ".level"));
            var plan = HighStreetPlan.Of(things);
            HighStreetPlan.Write(plan, Path.Combine(data, "levels", Name + ".plan.json"));
            Console.WriteLine($"\n{plan.solid.Length} boxes in the way, {plan.solid.Count(s => s.hi[1] > 1.2f)} of them cover");
            Console.WriteLine($"{Name}: {all} triangles to bump into");
            return 0;
        }

        /// <summary>What is finely made is bumped into as a plain drum round it: the whole thing, or each part of it with many triangles.</summary>
        static (Vector3[], int[], uint[]) Plainer(Vector3[] at, int[] corners, uint[] what, bool whole)
        {
            const int Fine = 200, Round = 12, High = 6;
            var same = new Dictionary<(int, int, int), int>(); var root = new List<int>(); var of = new int[at.Length];
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int i = 0; i < at.Length; i++)
            {
                var key = ((int)MathF.Round(at[i].X * 500), (int)MathF.Round(at[i].Y * 500), (int)MathF.Round(at[i].Z * 500));
                if (!same.TryGetValue(key, out of[i])) { same[key] = of[i] = root.Count; root.Add(root.Count); }
            }
            for (int i = 0; i < corners.Length; i += 3) { int a = Find(of[corners[i]]); root[Find(of[corners[i + 1]])] = a; root[Find(of[corners[i + 2]])] = a; }
            var points = new List<Vector3>(at); var made = new List<int>(); var kinds = new List<uint>(what);
            foreach (var part in Enumerable.Range(0, corners.Length / 3).GroupBy(t => whole ? 0 : Find(of[corners[t * 3]])))
            {
                int[] c = [.. part.SelectMany(t => new[] { corners[t * 3], corners[t * 3 + 1], corners[t * 3 + 2] })];
                if (!whole && c.Length < Fine * 3) { made.AddRange(c); continue; }
                Vector3 low = new(float.MaxValue), high = new(float.MinValue);
                foreach (int i in c) (low, high) = (Vector3.Min(low, at[i]), Vector3.Max(high, at[i]));
                var middle = (low + high) / 2;
                var far = new float[High + 1, Round];
                foreach (int i in c)
                {
                    var p = at[i] - middle;
                    int h = (int)MathF.Round((at[i].Y - low.Y) / MathF.Max(high.Y - low.Y, 1e-4f) * High), r = (int)MathF.Round(MathF.Atan2(p.Z, p.X) / MathF.Tau * Round + Round) % Round;
                    far[h, r] = MathF.Max(far[h, r], MathF.Sqrt(p.X * p.X + p.Z * p.Z));
                }
                int first = points.Count;
                for (int h = 0; h <= High; h++)
                    for (int r = 0; r < Round; r++)
                    {
                        float wide = far[h, r] > 0 ? far[h, r] : MathF.Max(far[h, (r + 1) % Round], far[h, (r + Round - 1) % Round]), turn = r * MathF.Tau / Round;
                        points.Add(new(middle.X + wide * MathF.Cos(turn), low.Y + (high.Y - low.Y) * h / High, middle.Z + wide * MathF.Sin(turn)));
                        kinds.Add(what[c[0]]);
                    }
                for (int h = 0; h < High; h++)
                    for (int r = 0; r < Round; r++)
                    {
                        int a = first + h * Round + r, b = first + h * Round + (r + 1) % Round;
                        made.AddRange([a, a + Round, b, b, a + Round, b + Round]);
                    }
                for (int r = 1; r < Round - 1; r++) made.AddRange([first, first + r, first + r + 1, first + High * Round, first + High * Round + r + 1, first + High * Round + r]);
            }
            return ([.. points], [.. made], [.. kinds]);
        }

        // what hangs together, by surface, without the crumbs
        static List<Solid> Large(Vector3[] at, int[] corners, uint[] what, float least)
        {
            var same = new Dictionary<(int, int, int), int>(); var root = new List<int>(); var of = new int[at.Length];
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int i = 0; i < at.Length; i++)
            {
                var key = ((int)MathF.Round(at[i].X * 500), (int)MathF.Round(at[i].Y * 500), (int)MathF.Round(at[i].Z * 500));
                if (!same.TryGetValue(key, out of[i])) { same[key] = of[i] = root.Count; root.Add(root.Count); }
            }
            for (int i = 0; i < corners.Length; i += 3) { int a = Find(of[corners[i]]); root[Find(of[corners[i + 1]])] = a; root[Find(of[corners[i + 2]])] = a; }
            var low = new Vector3[root.Count]; var high = new Vector3[root.Count];
            Array.Fill(low, new(float.MaxValue)); Array.Fill(high, new(float.MinValue));
            for (int i = 0; i < at.Length; i++) { int r = Find(of[i]); (low[r], high[r]) = (Vector3.Min(low[r], at[i]), Vector3.Max(high[r], at[i])); }
            var by = new Dictionary<Surface, List<int>>();
            for (int i = 0; i < corners.Length; i += 3)
            {
                int r = Find(of[corners[i]]);
                var made = Made[what[corners[i]] >> 8 & 255];
                if (made == Surface.None || Vector3.Distance(low[r], high[r]) < least) continue;
                if (!by.TryGetValue(made, out var list)) by[made] = list = [];
                list.Add(corners[i]); list.Add(corners[i + 1]); list.Add(corners[i + 2]);
            }
            return [.. by.Select(k => { var number = new Dictionary<int, int>(); var points = new List<Vector3>(); var c = new int[k.Value.Count]; for (int i = 0; i < c.Length; i++) { if (!number.TryGetValue(k.Value[i], out c[i])) { number[k.Value[i]] = c[i] = points.Count; points.Add(at[k.Value[i]]); } } return new Solid(k.Key, [.. points], c); })];
        }
    }
}

namespace Sapien.Engine
{
    sealed partial class Scene
    {
        /// <summary>What stands in a style's street, each thing in its plainest shape: for collision.</summary>
        public static IEnumerable<(string name, string tag, Pose pose, Vector3[] at, int[] corners, uint[] what)> StreetPieces(string folder, string style)
        {
            using var places = JsonDocument.Parse(File.ReadAllText($"{folder}/places.json"));
            foreach (var file in places.RootElement.EnumerateArray().Where(p => p.GetArrayLength() < 10 && !p[1].GetString()!.Contains('.')).GroupBy(p => p[0].GetString()!))
            {
                bool Stands(string mesh, string tag) => StyleTime.Styles.FirstOrDefault(s => mesh.StartsWith(s + "_")) is { } own ? own == style : style != "painted" || tag != "house";
                var kept = file.Where(p => Stands(p[1].GetString()!, p[8].GetString()!)).ToArray();
                var read = ReadStreet($"{folder}/{file.Key}.bytes", [.. kept.Select(p => p[1].GetString()!)]);
                foreach (var p in kept)
                {
                    float F(int i) => p[i].GetSingle();
                    var plain = read[p[1].GetString()!][^1];
                    yield return (p[1].GetString()!, p[8].GetString()!, Pose.Yaw(F(6), new(F(3), F(4), F(5))).Scaled(F(7)), plain.Mesh.At, plain.Mesh.Tris, plain.What);
                }
            }
        }
    }
}
