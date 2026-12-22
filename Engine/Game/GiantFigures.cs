using System.Numerics;
using Sapien.Combat;
using Sapien.Courses;
using Sapien.Engine;
using Sapien.Online;

namespace Sapien.Game;

/// <summary>The giant of an event in plain shapes, wherever its own are not packed (EventBodies): itself, its bells and chains. And, always, where it is about to hit the ground.</summary>
static class GiantFigures
{
    /// <summary>A bell on its gallows, which nobody can hit or climb.</summary>
    public static void Bell(Boxes boxes, in BodyNews o, uint pale, uint dark, double shown)
    {
        float swing = MathF.Sin((float)shown * 0.03f + o.Id) * 0.15f;
        Vector3 at = o.Feet, top = at + Vector3.UnitY * 1.9f;
        boxes.Stick(at + new Vector3(swing, 0f, 0f), at + new Vector3(swing * 0.4f, 0.6f, 0f), 0.68f, pale);
        boxes.Stick(at + new Vector3(swing * 0.4f, 0.6f, 0f), top, 0.12f, dark);
        boxes.Stick(top, top + Vector3.UnitX * 2f, 0.12f, dark);
        boxes.Stick(top + Vector3.UnitX * 2f, at with { Y = at.Y - 8.5f } + Vector3.UnitX * 2f, 0.16f, dark);
    }

    public static void Giant(Boxes boxes, in BodyNews o, bool open, uint pale, uint dark, uint glow, double shown)
    {
        var turn = o;
        Vector3 P(float x, float y, float z) => turn.Feet + Maths.Turn(turn.Yaw, new Vector3(x, y, z));
        if (o.Dead) { boxes.Stick(P(0f, 1.2f, -3f), P(0f, 1.2f, 3f), 1.5f, dark); boxes.Stick(P(0f, 0.9f, 3.6f), P(0f, 0.9f, 4.4f), 0.8f, pale); return; }
        float breath = MathF.Sin((float)shown * 0.02f) * 0.08f;
        if (open)
        {
            boxes.Stick(P(0f, 2f, 0f), P(0f, 3.8f + breath, 0.1f), 1.45f, dark);
            boxes.Stick(P(0f, 2.3f, 1.25f), P(0f, 2.9f, 1.25f), 0.6f, glow);
            boxes.Stick(P(0f, 4.9f + breath, 0.5f), P(0f, 5.4f + breath, 0.5f), 0.75f, pale);
            for (int s = -1; s <= 1; s += 2)
            {
                boxes.Stick(P(0.9f * s, 1.4f, 0f), P(1.1f * s, 0.6f, 1.6f), 0.7f, dark); boxes.Stick(P(1.1f * s, 0.6f, 1.6f), P(1.1f * s, 0.4f, -1.2f), 0.55f, dark);
                boxes.Stick(P(1.7f * s, 3.9f, 0f), P(2.4f * s, 2f, 1f), 0.5f, pale); boxes.Stick(P(2.4f * s, 2f, 1f), P(2.2f * s, 0.4f, 2.2f), 0.45f, dark);
            }
            return;
        }
        float up = o.WindingUp ? 2.4f : 0f;
        boxes.Stick(P(0f, 4.8f, 0f), P(0f, 7f + breath, 0f), 1.5f, pale);
        boxes.Stick(P(0f, 8.4f + breath, 0.2f), P(0f, 8.8f + breath, 0.2f), 0.8f, dark);
        for (int s = -1; s <= 1; s += 2)
        {
            boxes.Stick(P(0.8f * s, 4.2f, 0f), P(1f * s, 0.6f, 0f), 0.75f, dark);
            boxes.Stick(P(1.8f * s, 7f, 0f), P(2.7f * s, 5.2f + up, 0.6f), 0.55f, pale); boxes.Stick(P(2.7f * s, 5.2f + up, 0.6f), P(2.6f * s, 3.2f + up * 2f, 1.4f), 0.6f, dark);
        }
    }

    /// <summary>Its rings and what is about to come down, on the ground.</summary>
    public static void Ground(Boxes boxes, in EventNews e, double tick, uint edge, uint goal, uint danger, bool chains)
    {
        ref readonly var g = ref e.Giant;
        if (g.Body == 0) return;
        if (!g.Open)
            for (int r = 0; r < RingPlaces.Size; r++)
            {
                uint of = g.Done[0] >= 100 ? edge : goal;
                Ring(boxes, g.Rings[r], Online.Giant.RingRadius, 14, 0.5f, of);
                if (!chains) continue;
                var chain = e.Middle + Vector3.UnitY * 6f;
                boxes.Stick(g.Rings[r] + Vector3.UnitY * 0.2f, Vector3.Lerp(g.Rings[r], chain, 0.9f), 0.09f, of);
            }
        for (int i = 0; i < GiantSlams.Size; i++)
        {
            float left = g.Slams[i].Lands == 0 ? -1f : (float)(g.Slams[i].Lands - tick) / 72f;
            if (left < 0f) continue;
            // the inner ring meets the outer one when it lands
            Ring(boxes, g.Slams[i].At, Online.Giant.SlamRadius, 24, 0.35f, danger);
            Ring(boxes, g.Slams[i].At, Online.Giant.SlamRadius * (1f - Math.Clamp(left, 0f, 1f)), 16, 0.35f, danger);
        }
        float far = Online.Giant.WaveFrom + Online.Giant.WaveSpeed * (float)(tick - g.Wave) / 60f;
        if (g.Wave != 0 && far < Online.Giant.WaveTo) Ring(boxes, e.Middle, MathF.Max(far, Online.Giant.WaveFrom), 64, tick < g.Wave ? 0.3f : 0.7f, danger);
    }

    static void Ring(Boxes boxes, Vector3 at, float wide, int posts, float high, uint of)
    {
        Vector3 last = at + new Vector3(0f, high, wide);
        for (int i = 1; i <= posts; i++) { var p = at + Maths.Turn(i * 360f / posts, new Vector3(0f, high, wide)); boxes.Stick(last, p, 0.08f, of); last = p; }
    }
}
