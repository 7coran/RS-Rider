using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Rider.Bike;
using Rider.Rules;
using Sapien.Engine;
using Sapien.Motion;
using Way = Sapien.Engine.Way;

namespace Rider.Game;

/// <summary>
/// For whoever works on how walking and jogging looks. `Rider steps OUT`: somebody made up walks, jogs, sprints, stops and starts on the roads of the world, without its houses, and what is told is whether their feet slide, keep to the player's
/// steps and ever jump. Fails when they do. `-body local_man`, `-do all|walk|jog|knees|sprint|stop|start`, `-seconds 25`, `-fps 60`, `-uneven`; `-old` as the engine moves people by their speed alone; `-film` pictures of it too (`-every 4`, `-size 480x360`, `-behind` instead of from the side).
/// </summary>
static class StepTrial
{
    public static int Run(string[] args)
    {
        string to = args[1]; Directory.CreateDirectory(to); bool good = true, film = args.Contains("-film"), old = args.Contains("-old"); if (Start.Option(args, "-size") is { } wide) { var size = wide.Split('x').Select(uint.Parse).ToArray(); (Renderer.Width, Renderer.Height) = (size[0], size[1]); } else (Renderer.Width, Renderer.Height) = (480, 360);
        float seconds = Start.Number(args, "-seconds", 25), fps = Start.Number(args, "-fps", 60), from = Start.Number(args, "-from", 0); int every = (int)Start.Number(args, "-every", 4);
        var clips = Clips.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "people.clips"))); using var gpu = film ? new Gpu(false, null, 0, 0) : null;
        foreach (string body in (Start.Option(args, "-body") ?? "rider_m,local_man").Split(',')) foreach (string does in (Start.Option(args, "-do") ?? "all").Split(','))
        {
            var scene = Scene.Empty(""); scene.Close(); var people = new People(scene, new(clips), 1); var dresser = new Dresser(people, scene); var guise = Guise.Of(body); var model = dresser.Wearing(body, Outfit.Plain.Pieces(guise)); people.Models.Add(model); uint[] floor = [.. new[] { 0.42f, 0.50f }.Select(c => scene.Material(Scene.Plain, Scene.Srgb(c, c, c * 0.95f), Scene.None, Scene.None, 0.1f, Scene.None))];
            people.Ready(scene.Material(Scene.Plain, Scene.Srgb(0.1f, 0.1f, 0.1f), Scene.None, Scene.None, 0.3f, Scene.None)); var boxes = new Boxes(scene, 64); people.Dress(0, model); people.Settle(); var renderer = film ? new Renderer(gpu!, scene, 0) { PlainSun = Town.Sun } : null; var way = new Way { Sun = true, Corners = true, Fill = true };
            var who = new Somebody("steps", 220, 75, 0.8f, 1, true); var (play, _) = RouteTrial.Game([.. args, "-grey", "-world", "gielinor"], who, 60, 4); foreach (var q in play.Game.Journal.All.Keys) play.Hero.Quests[q] = -1; var feet = new Feet(); play.Bike.Body = feet;
            void Once(float dt) { play.Bike.Steer(0); play.Bike.Pump(play.Time); play.Step(dt); }
            feet.Set(does, -1); for (int i = 0; i < 300; i++) Once(1 / 60f);
            var strides = new Strides(clips); var made = model.Body(default); var walked = new Walked(play, feet); int heard = 0; var sound = new StepSound(play, (_, _, _) => heard++); float t = 0, high = play.Riding.At.Y; var dice = new Random(3); var clock = new Stopwatch(); int n = 0, shown = 0; var animator = new Animator(clips); var actor = new Actor(made, 1); var rows = new Rows[64]; string name = $"{body}-{does}{(old ? "-old" : "")}", file = Path.Combine(to, name);
            using var video = film ? Process.Start(new ProcessStartInfo("ffmpeg", $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {Renderer.Width}x{Renderer.Height} -r {(fps / every).ToString(CultureInfo.InvariantCulture)} -i - -c:v libx264 -crf 17 -pix_fmt yuv420p \"{file}.mp4\"") { RedirectStandardInput = true }) : null;
            for (; t < seconds; n++)
            {
                float dt = args.Contains("-uneven") ? 1 / fps * (0.6f + 0.8f * (float)dice.NextDouble() + (dice.Next(60) == 0 ? 2 : 0)) : 1 / fps; t += dt; feet.Set(does, t); Once(dt); var r = play.Riding; float yaw = r.Yaw; var ahead = Vector3.Normalize(r.Ahead with { Y = 0 });
                var going = new Strides.Going(r.At, yaw, play.Speed * play.Hero.Roll * Play.Pace, play.Turned, play.Now.Cadence, play.Now.Knees, play.Now.Effort, r.Slope, r.Lean, r.Bend); clock.Start();
                if (old) { animator.Pose(actor, new() { At = r.At, Yaw = yaw * 180 / MathF.PI, Velocity = ahead * play.Speed, Is = Is.Grounded, Health = 1, RunSpeed = 3.6f, SprintSpeed = 6 }, dt); made.Write(actor.Turns, actor.Joints, rows); } else strides.Step(made, going, null, dt);
                clock.Stop(); if (!old) sound.Frame(strides, Surface.Cobbles, 1); walked.Frame(strides, old ? b => r.At + Vector3.Transform(actor.Joints[b], Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw)) : strides.Joint, t, dt);
                if (!film || n % every != 0 || t < from) continue;
                boxes.Begin(); people.Show(0, old ? rows.AsSpan(0, made.Rest.Length) : strides.Rows(default, 0, 0), r.At, yaw * 180 / MathF.PI); float gone = r.At.X * ahead.X + r.At.Z * ahead.Z; for (int i = -8; i < 9; i++) { float edge = MathF.Floor(gone) + i; boxes.Put(Pose.Yaw(yaw * 180 / MathF.PI, r.At + ahead * (edge + 0.5f - gone) - Vector3.UnitY * 0.05f), new(6, 0.1f, 1), floor[((int)edge & 1)]); } boxes.End();
                var right = new Vector3(ahead.Z, 0, -ahead.X); var eye = args.Contains("-behind") ? r.At - ahead * 4 + Vector3.UnitY * 1.9f : r.At + right * 3.2f + ahead * 0.5f + Vector3.UnitY * 1.0f; people.Update(eye, dt); var camera = Renderer.Camera(eye, r.At + Vector3.UnitY * 0.85f - eye, 42, 0.1f, t); if (shown++ == 0) renderer!.Cut(); renderer!.Draw(camera, way); renderer.Finish(); var p = renderer.Read(); video!.StandardInput.BaseStream.Write(p, 0, p.Length);
            }
            if (video != null) { video.StandardInput.Close(); video.WaitForExit(); }
            Console.WriteLine($"{name}: {n} pictures at {fps:0} a second, {clock.Elapsed.TotalMilliseconds / n:0.000} ms each"); walked.Tell(file); if (!old && (walked.Slides > 15 || walked.Least is > 0 and < 0.16f || heard != strides.Landed)) { Console.WriteLine("  WRONG: feet slide, fall twice or are not heard as they fall"); good = false; }
        }
        return good ? 0 : 1;
    }

    /// <summary>Somebody who jogs in front of a camera. What is told of them comes as it does from one: with every step that is over, a third of a second late, and never quite even.</summary>
    public sealed class Feet : IBody
    {
        float _want, _rate, _effort, _strides, _lift, _knees; double _steps, _time; readonly Random _dice = new(7); readonly Queue<(double At, float Strides)> _told = [];
        /// <summary>Steps really taken.</summary>
        public double Steps => _steps;
        public void Set(string does, float t)
        {
            (_want, _rate, _lift) = t < 0 ? (0.85f, 82, 0.45f) : does switch
            {
                "walk" => (0.25f, 57, 0.2f), "jog" => (0.55f, 80, 0.35f), "knees" => (0.6f, 76, 0.9f),
                "all" => t switch { < 5 => (0.24f, 56, 0.2f), < 10 => (0.55f, 80, 0.35f), < 14 => (1.5f, 95, 0.5f), < 17 => (0, 0, 0), < 22 => (0.6f, 82, 0.35f), _ => (0, 0, 0) }, _ => FilmRide.Want(does, t) is < 0.05f ? (0, 0, 0) : (FilmRide.Want(does, t), 74 + 8 * FilmRide.Want(does, t), 0.35f + 0.15f * FilmRide.Want(does, t)),
            };
        }
        public BodyNow Step(float dt)
        {
            _time += dt; _effort += (_want - _effort) * (1 - MathF.Exp(-dt / 0.45f)); _knees += (_lift - _knees) * (1 - MathF.Exp(-dt / 0.3f)); double before = Math.Floor(_steps); _steps += _rate / 30 * dt;
            if (Math.Floor(_steps) != before) _told.Enqueue((_time + 0.35, _rate * (0.96f + 0.08f * (float)_dice.NextDouble()))); if (_rate == 0 && _strides > 0 && _told.Count == 0) _told.Enqueue((_time + 0.35, 0));
            while (_told.TryPeek(out var next) && next.At <= _time) _strides = _told.Dequeue().Strides;
            return new() { Seen = true, Effort = _effort, Cadence = _strides, Knees = _knees, Delay = 0.35f };
        }
    }

    /// <summary>How feet go over the ground: what a film of a jogger is judged by. A foot counts as on the ground while its ball is within two and a half centimetres of it, whatever the steps say of it; how fast it slides is asked between coming down and lifting, how far with both.</summary>
    sealed class Walked(Play play, Feet feet)
    {
        readonly List<string> _lines = ["t,speed,cadence,rate,late,run,phase,lz,ly,lx,rz,ry,rx,hip,head,landed,standsL,standsR"]; readonly List<float> _slides = [], _late = [], _moves = [], _pushes = []; readonly Vector3[] _was = new Vector3[Bones.Length], _pace = new Vector3[Bones.Length]; readonly bool[] _stood = new bool[2]; readonly List<(float At, float Far, float Took)>[] _touch = [[], []]; readonly List<float> _drags = []; int _n, _landed; double _from; float _fastest; readonly List<float> _gaps = []; float _last = -1; string _worst = "";
        static readonly int[] Bones = [Sapien.Motion.Bone.ToeL, Sapien.Motion.Bone.ToeR, Sapien.Motion.Bone.LowerLegL, Sapien.Motion.Bone.LowerLegR, Sapien.Motion.Bone.Hips, Sapien.Motion.Bone.Head, Sapien.Motion.Bone.HandL, Sapien.Motion.Bone.HandR];
        public void Frame(Strides s, Func<int, Vector3> joint, float t, float dt)
        {
            var r = play.Riding; var back = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -r.Yaw); if (_n++ == 0) (_from, _landed) = (feet.Steps, s.Landed); Span<float> up = stackalloc float[2]; Span<Vector3> own = stackalloc Vector3[8];
            for (int i = 0; i < Bones.Length; i++)
            {
                var at = joint(Bones[i]); own[i] = Vector3.Transform(at - r.At, back); if (i < 2) { up[i] = at.Y - r.At.Y; bool stands = up[i] < 0.025f + s.Rests; if (stands && _stood[i] && t > 0.5f) _touch[i].Add((t, ((at - _was[i]) with { Y = 0 }).Length() * 100, dt)); if (!stands && _touch[i].Count > 0) { foreach (var (when, far, took) in _touch[i]) if (when > _touch[i][0].At + 0.03f && when < _touch[i][^1].At - 0.03f) _slides.Add(far / took); _drags.Add(_touch[i].Sum(x => x.Far)); _touch[i].Clear(); } _stood[i] = stands; _was[i] = at; }
                else if (t > 0.5f) { var pace = (own[i] - _was[i]) / dt; if (_moves.Count > 0 || _seenAny) { float push = (pace - _pace[i]).Length(); _moves.Add(pace.Length()); _pushes.Add(push); if (push > _fastest) (_fastest, _worst) = (push, $"bone {Bones[i]} at {t:0.00}"); } (_pace[i], _was[i]) = (pace, own[i]); if (i == Bones.Length - 1) _seenAny = true; }
                else _was[i] = own[i];
            }
            if (play.Now.Cadence > 0) _late.Add(MathF.Abs(s.Late)); if (_lines.Count > 1 && s.Landed != _seen) { if (_last > 0) _gaps.Add(t - _last); _last = t; } _seen = s.Landed;
            _lines.Add(string.Create(CultureInfo.InvariantCulture, $"{t:0.000},{play.Speed * play.Hero.Roll * Play.Pace:0.000},{play.Now.Cadence:0.0},{s.Rate * 60:0.0},{s.Late:0.000},{s.RunShare:0.00},{s.Phase:0.000},{own[0].Z:0.000},{up[0]:0.000},{own[0].X:0.000},{own[1].Z:0.000},{up[1]:0.000},{own[1].X:0.000},{own[4].Y:0.000},{own[5].Y:0.000},{s.Landed},{(s.Stands(0) ? 1 : 0)},{(s.Stands(1) ? 1 : 0)}"));
        }
        int _seen; bool _seenAny;
        public float Slides => _slides.Count == 0 ? 0 : _slides.Order().ElementAt((int)(_slides.Count * 0.99f)); public float Least => _gaps.Count == 0 ? 0 : _gaps.Min();
        public void Tell(string csv)
        {
            File.WriteAllLines(Path.ChangeExtension(csv, ".feet.csv"), _lines); string Of(List<float> all, string unit) { var v = all.Order().ToArray(); return v.Length == 0 ? "none" : $"usual {v[v.Length / 2],7:0.00}   worst {v[(int)(v.Length * 0.99f)],7:0.00}   most {v[^1],7:0.00} {unit}"; }
            Console.WriteLine($"  feet slide                         {Of(_slides, "cm/s")}\n  and in a whole step                {Of(_drags, "cm")}\n  steps beside the player's          {Of(_late, "steps")}\n  body moves                         {Of(_moves, "m/s")}\n  and changes in one picture         {Of(_pushes, "m/s")} ({_worst})\n  between two steps                  {Of(_gaps, "s")}, least {(_gaps.Count > 0 ? _gaps.Min() : 0):0.00}\n  steps shown {_seen - _landed}, taken {feet.Steps - _from:0}");
        }
    }
}
