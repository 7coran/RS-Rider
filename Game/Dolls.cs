using System.Numerics;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>The bike, whoever rides it and whoever fights them, as sticks and boxes set anew every frame. Finished models take their places one by one.</summary>
sealed class Dolls(Scene scene)
{
    readonly uint _black = Tone(scene, 0.09f, 0.09f, 0.10f, 0.4f), _frame = Tone(scene, 0.16f, 0.36f, 0.72f, 0.6f), _steel = Tone(scene, 0.72f, 0.73f, 0.75f, 0.7f), _skin = Tone(scene, 0.80f, 0.62f, 0.48f, 0.2f), _shirt = Tone(scene, 0.74f, 0.17f, 0.15f, 0.1f), _shorts = Tone(scene, 0.13f, 0.14f, 0.17f, 0.1f), _white = Tone(scene, 0.9f, 0.89f, 0.85f, 0.2f);
    readonly uint[] _coats = [Tone(scene, 0.42f, 0.36f, 0.30f), Tone(scene, 0.60f, 0.20f, 0.16f), Tone(scene, 0.24f, 0.24f, 0.28f), Tone(scene, 0.40f, 0.42f, 0.46f, 0.5f), Tone(scene, 0.28f, 0.20f, 0.42f), Tone(scene, 0.84f, 0.82f, 0.74f), Tone(scene, 0.48f, 0.34f, 0.20f), Tone(scene, 0.90f, 0.89f, 0.88f), Tone(scene, 0.38f, 0.46f, 0.30f), Tone(scene, 0.55f, 0.62f, 0.68f), Tone(scene, 0.13f, 0.13f, 0.15f, 0.5f), Tone(scene, 0.66f, 0.50f, 0.36f)];
    public uint[] Tiers => _tiers; readonly uint[] _tiers = [Tone(scene, 0.55f, 0.38f, 0.20f, 0.6f), Tone(scene, 0.45f, 0.45f, 0.46f, 0.6f), Tone(scene, 0.68f, 0.70f, 0.72f, 0.7f), Tone(scene, 0.32f, 0.34f, 0.60f, 0.7f), Tone(scene, 0.28f, 0.48f, 0.34f, 0.7f), Tone(scene, 0.28f, 0.60f, 0.70f, 0.7f), Tone(scene, 0.70f, 0.16f, 0.14f, 0.7f), Tone(scene, 0.95f, 0.45f, 0.12f, 0.7f)];
    public readonly uint Ring = Tone(scene, 1f, 0.82f, 0.30f), Danger = Tone(scene, 0.95f, 0.22f, 0.14f);
    static uint Tone(Scene s, float r, float g, float b, float shine = 0.1f) => s.Material(Scene.Plain, Scene.Srgb(r, g, b), Scene.None, Scene.None, shine, Scene.None);

    /// <param name="turn">Radians the cranks have turned, and the wheels.</param>
    /// <param name="push">0 to 1: how low the rider leans over it.</param>
    public void Bike(Boxes b, Vector3 at, float yaw, float slope, float lean, float turn, float wheel, float push, Hero h, uint? all = null)
    {
        var ahead = Vector3.Normalize(new(MathF.Sin(yaw), slope, MathF.Cos(yaw)));
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ahead)); var up = Vector3.Cross(ahead, right);
        (right, up) = (right * MathF.Cos(lean) - up * MathF.Sin(lean), up * MathF.Cos(lean) + right * MathF.Sin(lean));
        var pose = new Pose(right, up, ahead, at);
        Vector3 P(float x, float y, float z) => pose.Move(new(x, y, z));
        // a ghost is all of one colour
        void S(Vector3 a, Vector3 c, float thick, uint tone) => b.Stick(a, c, thick, all ?? tone);
        int Tier(Slot s) => h.Worn[0, (int)s]?.Tier ?? 0;
        uint frame = Tier(Slot.Frame) == 0 ? _frame : _tiers[Tier(Slot.Frame)], rim = Tier(Slot.Wheels) == 0 ? _black : _tiers[Tier(Slot.Wheels)];
        const float R = 0.34f;
        foreach (float z in new[] { -0.5f, 0.52f })
        {
            Vector3 W(float a, float r) => P(0, R + MathF.Cos(a) * r, z + MathF.Sin(a) * r);
            for (int i = 0; i < 16; i++) S(W(i * MathF.PI / 8 + wheel, R - 0.02f), W((i + 1) * MathF.PI / 8 + wheel, R - 0.02f), 0.035f, rim);
            for (int i = 0; i < 4; i++) S(W(i * MathF.PI / 4 + wheel, R), W(i * MathF.PI / 4 + wheel + MathF.PI, R), 0.008f, _steel);
        }
        Vector3 crank = P(0, 0.28f, -0.06f), seat = P(0, 0.93f, -0.24f), head = P(0, 0.86f, 0.36f), rear = P(0, R, -0.5f), front = P(0, R, 0.52f), bars = P(0, 0.98f, 0.42f), neck = P(0, 0.74f, 0.4f);
        S(crank, seat, 0.035f, frame); S(crank, neck, 0.05f, frame); S(P(0, 0.80f, -0.2f), head, 0.04f, frame); S(crank, rear, 0.022f, frame); S(P(0, 0.78f, -0.19f), rear, 0.018f, frame); S(neck, front, 0.03f, frame); S(neck, bars, 0.035f, _black);
        S(P(0, 0.96f, -0.36f), P(0, 0.97f, -0.12f), 0.09f, _black);
        S(P(-0.21f, 0.98f, 0.44f), P(0.21f, 0.98f, 0.44f), 0.03f, _black);
        foreach (float x in new[] { -0.21f, 0.21f }) { S(P(x, 0.98f, 0.44f), P(x, 0.98f, 0.54f), 0.03f, _black); S(P(x, 0.98f, 0.54f), P(x, 0.84f, 0.5f), 0.03f, _black); }

        // whoever rides it
        Vector3 hip = P(0, 1.0f, -0.24f), chest = P(0, 1.36f - 0.12f * push, 0.10f + 0.07f * push), skull = P(0, 1.60f - 0.14f * push, 0.24f + 0.08f * push);
        int body = h.Worn[(int)h.Style, (int)Slot.Body]?.Tier ?? -1, helm = h.Worn[(int)h.Style, (int)Slot.Helm]?.Tier ?? -1;
        uint shirt = body < 0 ? _shirt : _tiers[body];
        S(hip, chest, 0.30f, shirt);
        b.Put(pose with { At = skull }, new(0.2f, 0.26f, 0.23f), all ?? _skin);
        b.Put(pose with { At = skull + pose.Turn(new(0, 0.11f, -0.02f)) }, new(0.24f, 0.13f, 0.31f), all ?? (helm < 0 ? _white : _tiers[helm]));
        foreach (int side in new[] { -1, 1 })
        {
            float a = turn + (side > 0 ? MathF.PI : 0);
            Vector3 pedal = crank + pose.Turn(new(side * 0.12f, MathF.Cos(a) * 0.17f, MathF.Sin(a) * 0.17f)), joint = P(side * 0.1f, 0.98f, -0.22f), foot = pedal + pose.Turn(new(0, 0.07f, -0.06f));
            S(crank + pose.Turn(new(side * 0.08f, 0, 0)), pedal, 0.025f, _steel);
            var knee = Bend(joint, foot, 0.45f, 0.45f, pose.Ahead);
            S(joint, knee, 0.15f, _shorts); S(knee, foot, 0.10f, _skin); S(foot + pose.Turn(new(0, -0.03f, -0.07f)), foot + pose.Turn(new(0, -0.05f, 0.17f)), 0.085f, _white);
            Vector3 shoulder = chest + pose.Turn(new(side * 0.19f, 0.06f, 0)), hand = P(side * 0.21f, 1.0f, 0.52f), elbow = Bend(shoulder, hand, 0.3f, 0.29f, pose.Turn(new(side * 0.5f, -1, 0)));
            S(shoulder, elbow, 0.10f, shirt); S(elbow, hand, 0.075f, _skin);
        }
        // what is carried shows on the back
        if (h.Load > 1 && all == null) { float s = 0.16f + 0.28f * MathF.Min(1, h.Load / h.Room); b.Put(pose with { At = (hip + chest) / 2 + pose.Turn(new(0, 0.17f + s * 0.3f, -0.16f)) }, new(0.3f + s * 0.3f, s, s * 1.1f), _coats[6]); }
    }
    /// <summary>The same person on their feet, in step with the player.</summary>
    /// <param name="turn">Radians of the stride: once round is a step with each foot.</param>
    /// <param name="stride">0 stands, 1 runs with the thighs level.</param>
    public void Runner(Boxes b, Vector3 at, float yaw, float lean, float turn, float stride, Hero h, uint? all = null)
    {
        var ahead = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)); var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ahead)); var up = Vector3.UnitY;
        (right, up) = (right * MathF.Cos(lean) - up * MathF.Sin(lean), up * MathF.Cos(lean) + right * MathF.Sin(lean));
        var pose = new Pose(right, up, ahead, at); Vector3 P(float x, float y, float z) => pose.Move(new(x, y, z)); void S(Vector3 a, Vector3 c, float thick, uint tone) => b.Stick(a, c, thick, all ?? tone);
        int body = h.Worn[(int)h.Style, (int)Slot.Body]?.Tier ?? -1, helm = h.Worn[(int)h.Style, (int)Slot.Helm]?.Tier ?? -1; uint shirt = body < 0 ? _shirt : _tiers[body];
        float hop = 0.05f * stride * MathF.Abs(MathF.Sin(turn)); Vector3 hip = P(0, 0.93f + hop, 0), chest = P(0, 1.38f + hop, 0.09f * stride), skull = P(0, 1.68f + hop, 0.14f * stride);
        S(hip, chest, 0.30f, shirt); b.Put(pose with { At = skull }, new(0.2f, 0.26f, 0.23f), all ?? _skin); b.Put(pose with { At = skull + pose.Turn(new(0, 0.11f, -0.02f)) }, new(0.24f, 0.13f, 0.27f), all ?? (helm < 0 ? _white : _tiers[helm]));
        foreach (int side in new[] { -1, 1 })
        {
            float a = turn + (side > 0 ? MathF.PI : 0), swing = MathF.Sin(a), lift = MathF.Max(0, MathF.Cos(a));
            Vector3 joint = hip + pose.Turn(new(side * 0.1f, 0, 0)), foot = P(side * 0.1f, 0.08f + lift * 0.42f * stride + hop, (swing * 0.38f - lift * 0.12f) * stride), knee = Bend(joint, foot, 0.45f, 0.44f, pose.Ahead);
            S(joint, knee, 0.15f, _shorts); S(knee, foot, 0.10f, _skin); S(foot + pose.Turn(new(0, -0.03f, -0.07f)), foot + pose.Turn(new(0, -0.04f, 0.17f)), 0.085f, _white);
            Vector3 shoulder = chest + pose.Turn(new(side * 0.19f, 0.06f, 0)), hand = shoulder + pose.Turn(new(side * 0.03f, -0.50f + 0.26f * stride, (0.24f - swing * 0.22f) * stride + 0.02f)), elbow = Bend(shoulder, hand, 0.3f, 0.29f, pose.Turn(new(side * 0.3f, -0.2f, -1)));
            S(shoulder, elbow, 0.10f, shirt); S(elbow, hand, 0.075f, _skin);
        }
        if (h.Load > 1 && all == null) { float s = 0.16f + 0.28f * MathF.Min(1, h.Load / h.Room); b.Put(pose with { At = (hip + chest) / 2 + pose.Turn(new(0, 0.1f, -0.2f - s * 0.3f)) }, new(0.3f + s * 0.3f, s * 1.3f, s), _coats[6]); }
    }
    static Vector3 Bend(Vector3 a, Vector3 c, float ab, float bc, Vector3 towards)
    {
        var d = c - a; float l = MathF.Min(d.Length(), ab + bc - 0.002f); d = Vector3.Normalize(d);
        float x = (ab * ab - bc * bc + l * l) / (2 * l), y = MathF.Sqrt(MathF.Max(0, ab * ab - x * x));
        return a + d * x + Vector3.Normalize(towards - d * Vector3.Dot(towards, d)) * y;
    }

    enum Shape { Man, Beast, Giant, Spirit }
    static (Shape, float size, int coat) Of(string id) => id switch
    {
        "rat" => (Shape.Beast, 0.45f, 0), "imp" => (Shape.Man, 0.55f, 1), "guard" => (Shape.Man, 1, 3), "dark_wizard" => (Shape.Man, 1, 4), "skeleton" => (Shape.Man, 1, 5), "barbarian" => (Shape.Man, 1.12f, 6), "bear" => (Shape.Beast, 1.15f, 6), "unicorn" => (Shape.Beast, 1.2f, 7),
        "zombie" => (Shape.Man, 1, 8), "ghost" => (Shape.Spirit, 1, 9), "black_knight" => (Shape.Man, 1.08f, 10), "black_unicorn" => (Shape.Beast, 1.2f, 10), "hill_giant" => (Shape.Giant, 2, 11), "dark_mage" => (Shape.Man, 1.1f, 4), "champion" => (Shape.Man, 1.2f, 5), "foreman" => (Shape.Giant, 2.3f, 6),
        "gate1" => (Shape.Man, 1.35f, 4), "gate2" => (Shape.Man, 1.4f, 3), "gate3" => (Shape.Man, 1.8f, 11), "gate4" => (Shape.Man, 1.5f, 6), "gate5" => (Shape.Man, 1.6f, 1), "gate6" => (Shape.Beast, 2, 6), "gate7" => (Shape.Man, 1.5f, 9), "gate8" => (Shape.Spirit, 2.6f, 9), _ => (Shape.Man, 1, 2),
    };
    public static float Tall(string id) { var (s, size, _) = Of(id); return size * (s == Shape.Beast ? 1.25f : 1.9f); }

    /// <param name="stride">Radians of its step.</param>
    /// <param name="strike">0 to 1: how far it has drawn back for the blow, then through it.</param>
    public void Foe(Boxes b, string id, Vector3 at, float yaw, float stride, float strike, bool hurt)
    {
        var (shape, k, coat) = Of(id);
        uint tone = hurt ? _white : _coats[coat];
        var pose = Pose.Yaw(yaw * 180 / MathF.PI, at + Vector3.UnitY * (shape == Shape.Spirit ? 0.35f + 0.12f * MathF.Sin(stride * 0.5f) : 0));
        Vector3 P(float x, float y, float z) => pose.Move(new Vector3(x, y, z) * k);
        void S(Vector3 a, Vector3 c, float thick, uint t) => b.Stick(a, c, thick * k, t);
        float s = MathF.Sin(stride);
        if (shape == Shape.Beast)
        {
            S(P(0, 0.75f, -0.55f), P(0, 0.8f + strike * 0.2f, 0.45f), 0.48f, tone);
            S(P(0, 0.85f + strike * 0.2f, 0.45f), P(0, 1.1f + strike * 0.25f, 0.75f), 0.26f, tone); S(P(0, 1.08f + strike * 0.25f, 0.7f), P(0, 1.0f + strike * 0.2f, 1.1f), 0.24f, tone);
            foreach (int x in new[] { -1, 1 }) { S(P(x * 0.17f, 0.7f, 0.4f), P(x * 0.17f, 0.02f + strike * 0.4f, 0.4f + x * s * 0.3f + strike * 0.3f), 0.13f, tone); S(P(x * 0.17f, 0.7f, -0.45f), P(x * 0.17f, 0.02f, -0.45f - x * s * 0.3f), 0.15f, tone); S(P(x * 0.09f, 1.2f + strike * 0.25f, 0.78f), P(x * 0.11f, 1.34f + strike * 0.25f, 0.74f), 0.08f, tone); }
            S(P(0, 0.8f, -0.55f), P(0.12f * s, 0.6f, id == "rat" ? -1.5f : -0.95f), 0.06f, id == "rat" ? _skin : tone);
            if (id.EndsWith("unicorn")) S(P(0, 1.22f, 0.9f), P(0, 1.7f, 1.2f), 0.05f, _coats[7]);
            return;
        }
        uint face = id is "skeleton" or "champion" or "ghost" or "gate8" or "imp" ? tone : id == "zombie" ? _coats[8] : _skin;
        float wide = shape == Shape.Giant ? 0.42f : 0.32f;
        S(P(0, 0.86f, 0), P(0, 1.42f, 0.04f), wide, tone); b.Put(pose with { At = P(0, 1.64f, 0.05f) }, new Vector3(0.22f, 0.28f, 0.24f) * k, face);
        if (id is "dark_wizard" or "dark_mage" or "gate1") { b.Put(pose with { At = P(0, 1.82f, 0.05f) }, new Vector3(0.42f, 0.05f, 0.42f) * k, tone); S(P(0, 1.8f, 0.05f), P(0, 2.15f, -0.05f), 0.16f, tone); }
        foreach (int x in new[] { -1, 1 })
        {
            if (shape != Shape.Spirit) { Vector3 hip = P(x * 0.11f, 0.88f, 0), foot = P(x * 0.12f, 0.05f + 0.12f * MathF.Max(0, x * MathF.Cos(stride)), x * s * 0.36f), knee = Bend(hip, foot, 0.44f * k, 0.44f * k, pose.Ahead); S(hip, knee, 0.15f, tone); S(knee, foot, 0.12f, _coats[2]); }
            Vector3 arm = P(x * 0.24f, 1.36f, 0.02f), hand = x > 0 ? P(0.3f, 1.0f + strike * 0.95f, 0.25f - strike * 0.35f) : P(-0.32f, 0.95f, 0.18f - s * 0.2f);
            S(arm, hand, 0.11f, tone);
            if (x > 0) S(hand, hand + pose.Turn(Vector3.Normalize(new Vector3(0, 0.6f + strike, 0.8f - strike)) * 0.85f * k), 0.05f, id is "barbarian" or "hill_giant" or "foreman" ? _coats[6] : _steel);
        }
        if (shape == Shape.Spirit) for (int i = 0; i < 4; i++) S(P((i - 1.5f) * 0.14f, 0.9f, 0), P((i - 1.5f) * 0.18f + 0.08f * MathF.Sin(stride + i), 0.25f, -0.25f), 0.14f, tone);
    }

    /// <summary>A ring of posts on the road that can be ridden at: where to go next.</summary>
    public void Beacon(Boxes b, Vector3 at, float time)
    {
        for (int i = 0; i < 12; i++)
        {
            float a = i * MathF.PI / 6 + time * 0.5f; var p = at + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * 2.2f + Vector3.UnitY * (0.25f + 0.1f * MathF.Sin(time * 2 + i));
            b.Put(Pose.Yaw(a * 180 / MathF.PI, p), new(0.35f, 0.12f, 0.08f), Ring);
        }
    }
}
