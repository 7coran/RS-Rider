using System.Numerics;
using Sapien.Combat;
using Sapien.Engine;
using Sapien.Player;

namespace Sapien.Game;

/// <summary>What a summoner called up, in plain shapes until there are models: hounds that gallop, and the risen and the colossus as walking figures.</summary>
static class ThrallFigures
{
    public static void Draw(Boxes boxes, List<BodyNews> all, uint pale, uint dark, double shown, bool bells)
    {
        foreach (var o in all)
            if (o.Mode == Player.MotorMode.Beast) Beast(boxes, in o, pale, dark, shown);
            else if (o.Kind == BodyKind.Hound) Hound(boxes, in o, pale, dark, shown);
            else if (o.Kind == BodyKind.Bell) { if (bells) GiantFigures.Bell(boxes, in o, pale, dark, shown); }
            else if (o.Kind == BodyKind.Rock) OreScreen.Rock(boxes, in o, pale, dark);
            else if (o.Kind is not (BodyKind.Person or BodyKind.Giant)) Upright(boxes, in o, ThrallRules.Of(o.Kind).Size, pale, dark, shown);
    }

    /// <summary>A player in the body of one of their own.</summary>
    public static void Beast(Boxes boxes, in BodyNews o, uint pale, uint dark, double shown)
    {
        if (o.Kind == BodyKind.Hound) Hound(boxes, in o, pale, dark, shown); else Upright(boxes, in o, ThrallRules.Of(o.Kind).Size, pale, dark, shown);
    }

    /// <summary>Spirit Steed: long legs, an arched neck, a tail that streams.</summary>
    public static void Steed(Boxes boxes, Vector3 feet, float yaw, Vector3 velocity, uint pale, uint glow, double shown)
    {
        Vector3 P(float x, float y, float z) => feet + Maths.Turn(yaw, new Vector3(x, y, z));
        float speed = new Vector2(velocity.X, velocity.Z).Length(), pace = MathF.Min(1f, speed / 9f), t = (float)(shown / 60.0 * (6.0 + speed * 0.6)), rock = MathF.Sin(t) * 0.09f * pace;
        boxes.Stick(P(0f, 1.18f + rock, -0.72f), P(0f, 1.2f - rock, 0.62f), 0.46f, pale);
        boxes.Stick(P(0f, 1.3f - rock, 0.6f), P(0f, 1.86f - rock, 1.02f), 0.25f, pale);
        boxes.Stick(P(0f, 1.92f - rock, 0.96f), P(0f, 1.66f - rock, 1.46f), 0.2f, pale);
        for (int i = 0; i < 4; i++) boxes.Stick(P(0f, 1.5f - rock + i * 0.14f, 0.62f + i * 0.1f), P(0f, 1.5f - rock + i * 0.14f, 0.42f + i * 0.1f - 0.22f * pace), 0.07f, glow);
        boxes.Stick(P(0f, 1.3f + rock, -0.72f), P(0f, 1.25f - 0.45f * (1f - pace), -1.15f - 0.45f * pace), 0.1f, glow);
        for (int i = 0; i < 4; i++)
        {
            float x = i % 2 == 0 ? 0.17f : -0.17f, z = i < 2 ? 0.52f : -0.58f, turn = t + (i < 2 ? 0f : 2.5f) + i % 2 * 0.7f, swing = MathF.Sin(turn) * 0.55f * pace, lift = MathF.Max(0f, MathF.Cos(turn)) * 0.3f * pace;
            boxes.Stick(P(x, 1.05f, z), P(x, 0.58f + lift * 0.5f, z + swing * 0.5f), 0.13f, pale);
            boxes.Stick(P(x, 0.58f + lift * 0.5f, z + swing * 0.5f), P(x, 0.05f + lift, z + swing), 0.085f, glow);
        }
    }

    /// <summary>Carrion Wings: crows at both shoulders, beating.</summary>
    public static void Crows(Boxes boxes, Vector3 feet, float yaw, int many, uint dark, double shown)
    {
        for (int i = 0; i < many; i++)
        {
            float side = i % 2 == 0 ? 1f : -1f, row = i / 2, t = (float)(shown / 60.0 * 15.0) + i * 1.3f, beat = MathF.Sin(t) * 0.24f;
            var at = feet + Maths.Turn(yaw, new Vector3(side * (0.38f + row * 0.34f), 2.12f + row * 0.13f + MathF.Cos(t) * 0.05f, -0.1f - row * 0.16f));
            Vector3 P(float x, float y, float z) => at + Maths.Turn(yaw, new Vector3(x, y, z));
            boxes.Stick(P(0f, 0f, -0.16f), P(0f, 0.04f, 0.17f), 0.1f, dark);
            boxes.Stick(P(0f, 0.04f, 0f), P(0.36f, 0.04f + beat, -0.05f), 0.05f, dark);
            boxes.Stick(P(0f, 0.04f, 0f), P(-0.36f, 0.04f + beat, -0.05f), 0.05f, dark);
        }
    }

    static float Pace(in BodyNews o) => MathF.Min(1f, new Vector2(o.Velocity.X, o.Velocity.Z).Length() / 5f);

    static void Hound(Boxes boxes, in BodyNews o, uint pale, uint dark, double shown)
    {
        var turn = o;
        Vector3 P(float x, float y, float z) => turn.Feet + Maths.Turn(turn.Yaw, new Vector3(x, y, z));
        if (o.Dead) { boxes.Stick(P(0f, 0.12f, -0.45f), P(0f, 0.12f, 0.5f), 0.26f, dark); return; }
        float pace = Pace(in o), t = (float)(shown / 60.0 * 14.0 + o.Id), rock = MathF.Sin(t) * 0.07f * pace;
        boxes.Stick(P(0f, 0.62f + rock, -0.42f), P(0f, 0.66f - rock, 0.42f), 0.27f, dark);
        boxes.Stick(P(0f, 0.7f - rock, 0.4f), P(0f, 0.88f - rock, 0.66f), 0.15f, dark);
        boxes.Stick(P(0f, 0.9f - rock, 0.6f), P(0f, 0.82f - rock, 0.95f), 0.14f, pale);
        boxes.Stick(P(0f, 0.68f + rock, -0.42f), P(0f, 0.85f, -0.85f), 0.05f, dark);
        for (int i = 0; i < 4; i++)
        {
            float x = i % 2 == 0 ? 0.13f : -0.13f, z = i < 2 ? 0.36f : -0.36f, swing = MathF.Sin(t + (i < 2 ? 0f : 2.2f) + (i % 2) * 0.6f) * 0.32f * pace;
            boxes.Stick(P(x, 0.55f, z), P(x, 0.3f, z + swing * 0.4f - 0.05f), 0.08f, dark);
            boxes.Stick(P(x, 0.3f, z + swing * 0.4f - 0.05f), P(x, 0.03f + MathF.Max(0f, MathF.Cos(t + (i < 2 ? 0f : 2.2f))) * 0.12f * pace, z + swing), 0.06f, pale);
        }
    }

    static void Upright(Boxes boxes, in BodyNews o, float size, uint pale, uint dark, double shown)
    {
        var turn = o;
        Vector3 P(float x, float y, float z) => turn.Feet + Maths.Turn(turn.Yaw, new Vector3(x, y, z) * size);
        if (o.Dead) { boxes.Stick(P(0f, 0.12f, -0.8f), P(0f, 0.12f, 0.8f), 0.3f * size, pale); return; }
        float pace = Pace(in o), t = (float)(shown / 60.0 * 9.0 / MathF.Sqrt(size) + o.Id), lean = 0.12f + 0.15f * pace;
        boxes.Stick(P(0f, 0.95f, 0f), P(0f, 1.42f, lean), 0.3f * size, pale);
        boxes.Stick(P(0f, 1.5f, lean + 0.02f), P(0f, 1.74f, lean + 0.06f), 0.2f * size, pale);
        for (int s = -1; s <= 1; s += 2)
        {
            float swing = MathF.Sin(t) * s * 0.4f * pace;
            boxes.Stick(P(0.1f * s, 0.92f, 0f), P(0.11f * s, 0.5f, swing * 0.5f + 0.06f), 0.12f * size, dark);
            boxes.Stick(P(0.11f * s, 0.5f, swing * 0.5f + 0.06f), P(0.11f * s, 0.04f, swing), 0.1f * size, pale);
            boxes.Stick(P(0.22f * s, 1.4f, lean), P(0.28f * s, 1.05f, lean - swing * 0.4f), 0.09f * size, pale);
            boxes.Stick(P(0.28f * s, 1.05f, lean - swing * 0.4f), P(0.24f * s, 0.8f, lean + 0.2f - swing * 0.6f), 0.08f * size, dark);
        }
    }
}
