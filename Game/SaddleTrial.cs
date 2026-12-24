using System.Numerics;
using System.Text.Json;
using Rider.Rules;
using Sapien.Engine;
using Sapien.Motion;

namespace Rider.Game;

/// <summary>
/// `Rider saddle -level DIR [-who rider_m]`: everybody the player can be rides through a script on paper, in frames of many lengths, and what no body could do is told: shoes off the pedals, hands off the bars,
/// knees that bend the wrong way, anything that jumps. Draws nothing.
/// </summary>
static class SaddleTrial
{
    sealed class Flat : Ground { public override float Height(float x, float z) => 0; public override (Vector3 At, float Yaw) Beside(Spot spot) => (spot.At, 0); }
    /// <summary>Easy, a sprint, coasting through bends to both sides, a climb in a heavy gear, a stop with a foot down, and off again. The legs' numbers come twice a second.</summary>
    static (float Rpm, float Effort, float Speed, float Lean, float Slope) Script(float t)
    {
        float Rise(float from, float to, float a, float b) => a + (b - a) * Math.Clamp((t - from) / (to - from), 0, 1); float told = MathF.Floor(t * 2) / 2, lean = 0.4f * MathF.Max(0, MathF.Sin((t - 14) * 0.7f)) * (t is > 14 and < 18.4f ? 1 : 0) - 0.4f * MathF.Max(0, MathF.Sin((t - 19) * 0.7f)) * (t is > 19 and < 23.4f ? 1 : 0);
        return told switch
        {
            < 5 => (82, 0.7f, 8, 0.12f * MathF.Sin(t * MathF.PI / 2.5f), 0), < 13 => (105, 1.9f, Rise(5, 10, 8, 12), 0, 0), < 25 => (0, 0, Rise(13, 25, 12, 7), lean, 0), < 35 => (56, 1.2f, Rise(25, 28, 7, 3.5f), 0, 0.09f), < 40 => (75, 0.6f, 6, 0, 0),
            < 47 => (0, 0, Rise(40, 43, 6, 0), 0, 0), _ => (70, 0.9f, Rise(47, 52, 1.4f, 8), 0, 0),
        };
    }
    public static int Run(string[] args)
    {
        string packs = Path.Combine(Town.Find(Start.Option(args, "-level"), "gielinor") ?? throw new DirectoryNotFoundException("No finished level here: -level DIR"), "packs"); var scene = Scene.Empty(packs); scene.Close();
        using var none = JsonDocument.Parse("[]"); var flat = new Flat(); var folk = new Folk(scene, packs, none.RootElement, flat); int bad = 0; var only = Start.Option(args, "-who");
        Console.WriteLine($"{"",-14}{"frames",8} | shoe off mm | hand off mm | knee bent deg   | ankle deg       | hips, head, hands, feet: most m/s2 | cranks most rad/s2");
        foreach (var one in Guise.All.Where(g => only == null || g.Id == only))
        {
            folk.Rider = one.Id; var who = folk.Body;
            foreach (var (name, fps) in new[] { ("30", 30f), ("60", 60f), ("240", 240f), ("uneven", -60f) })
            {
                var saddle = new Saddle(); var dice = new Random(5); float turned = 0, shoe = 0, hand = 0, knee0 = 999, knee1 = 0, ankle0 = 999, ankle1 = -999, spins = 0, was = 0; var points = new Vector3[8]; var last = new Vector3[8]; var pace = new Vector3[8]; var most = new float[4]; float slow = 1 / 30f, next = 0; int seen = 0;
                for (float t = 0; t < 54;)
                {
                    float dt = fps > 0 ? 1 / fps : 1 / 60f * (0.5f + (float)dice.NextDouble() + (dice.Next(50) == 0 ? 2 : 0)); t += dt; var s = Script(t); turned += s.Rpm / 60 * MathF.Tau * dt;
                    var now = new Saddle.Ridden(turned, s.Effort, s.Speed, s.Lean, s.Speed > 1 ? MathF.Tan(s.Lean) * 9.81f / (s.Speed * s.Speed * 0.56f) : 0, s.Lean * 1.5f, s.Slope, 1); saddle.Wheels(flat, default, Vector3.UnitZ, now, dt); saddle.Step(now, dt); var seat = saddle.Seat; var pose = Bicycle.Sit(who, seat); var rows = who.Set(pose);
                    if (t > 1) spins = MathF.Max(spins, MathF.Abs(saddle.Spin - was) / dt); was = saddle.Spin;
                    points[0] = pose.Hips; points[1] = who.Moves(rows[Bone.Head], who.Joint(Bone.Head));
                    for (int k = 0; k < 2; k++)
                    {
                        int leg = Bone.Leg(1 - k), arm = Bone.Arm(1 - k); Vector3 J(int b, ReadOnlySpan<Rows> r) => who.Moves(r[b], who.Joint(b)); Vector3 hip = J(leg, rows), knee = J(leg + 1, rows), ankle = J(leg + 2, rows), wrist = J(arm + 3, rows);
                        var ball = who.Moves(rows[leg + 2], who.Joint(leg + 2) with { Y = 0 } + new Vector3(0, who.Sole * 0.08f, who.Ball * Bicycle.Ball)); points[2 + k] = wrist; points[4 + k] = ankle;
                        if (seat.Down < 0.001f || seat.Foot != k) shoe = MathF.Max(shoe, Vector3.Distance(ball, Bicycle.Tread(k, saddle.Turn)));
                        hand = MathF.Max(hand, Vector3.Distance(wrist, k == 0 ? pose.HandL : pose.HandR)); float bent = Between(knee - hip, ankle - knee); (knee0, knee1) = (MathF.Min(knee0, bent), MathF.Max(knee1, bent));
                        // forwards of the hip and the ankle's line, or it is no knee
                        if (Vector3.Dot(knee - (hip + ankle) / 2, new(0, 0, 1)) < 0 && bent > 5) bad++;
                        var toes = ball - who.Moves(rows[leg + 2], who.Joint(leg + 2) with { Y = who.Sole * 0.08f }); float foot = Between(who.Joint(leg + 2) - who.Joint(leg + 1), new(0, 0, 1)) - Between(ankle - knee, toes); (ankle0, ankle1) = (MathF.Min(ankle0, foot), MathF.Max(ankle1, foot));
                    }
                    // pushes over a thirtieth of a second in every kind of frames, so that they compare
                    if (fps > 0 && t >= next) { next = t + slow - dt / 2; var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -saddle.Lean); for (int i = 0; i < 6; i++) { points[i] = Vector3.Transform(points[i], tilt); var v = (points[i] - last[i]) * 30; int g = i < 2 ? i : i / 2 + 1; if (seen > 30) most[g] = MathF.Max(most[g], (v - pace[i]).Length() * 30); (pace[i], last[i]) = (v, points[i]); } seen++; }
                    static float Between(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1, 1)) * 180 / MathF.PI;
                }
                if (shoe > 0.004f || hand > 0.008f || most[0] > 25 || most[1] > 25 || knee0 < 5 || knee1 > 135) bad++;
                Console.WriteLine($"{one.Id,-14}{name,8} | {shoe * 1000,11:0.0} | {hand * 1000,11:0.0} | {knee0,5:0} to {knee1,-6:0} | {ankle0,5:0} to {ankle1,-6:0} | {(fps > 0 ? $"{most[0],7:0.0} {most[1],7:0.0} {most[2],7:0.0} {most[3],7:0.0}" : "      -       -       -       -")}   | {spins,6:0}");
            }
        }
        // the others of a race are built differently: at least they are there
        foreach (string model in Racer.All.Select(r => r.Model).Distinct())
        {
            var other = folk.Racer1(model); float hand = 0, least = 9; bool there = true;
            for (int k = 0; k < 24; k++) { var pose = Bicycle.Sit(other, new() { Turn = k * 0.5f, Low = k / 24f, Drive = 0.5f, Stand = k % 2 }); foreach (var row in other.Set(pose)) there &= row.X.LengthSquared() + row.Y.LengthSquared() + row.Z.LengthSquared() < 40; var (l, r) = other.Shoulders(pose); least = MathF.Min(least, (l.Y - pose.Hips.Y) / other.Tall); hand = MathF.Max(hand, MathF.Max(Vector3.Distance(l, pose.HandL), Vector3.Distance(r, pose.HandR)) - other.Arm); }
            Console.WriteLine($"{model,-24} {other.Tall:0.00} m tall, shoulders at least {least:0.00} of that above the hips, hands {MathF.Max(0, hand) * 1000:0} mm short of the bars"); if (!there || least < 0.02f) bad++;
        }
        Console.WriteLine(bad == 0 ? "all fine" : $"{bad} things no body does"); return bad == 0 ? 0 : 1;
    }
}
