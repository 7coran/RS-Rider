using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Engine;

namespace Sapien.Game;

/// <summary>The ground that the skills of Magic and Healing change, as plain shapes: how far it reaches, what it does, how long it still lasts.</summary>
static class ArtFigures
{
    public static void Draw(Boxes boxes, in Note t, double shown, uint pale, uint dark, uint glow)
    {
        float r = t.B.X, age = (float)((shown - t.Start) / 60.0), left = (float)((t.End - shown) / 60.0);
        var at = t.At;
        Vector3 On(float turn, float far, float high) => at + new Vector3(MathF.Sin(turn) * far, high, MathF.Cos(turn) * far);
        void Ring(float far, float high, float thick, uint tone, float spin = 0f, int parts = 24)
        {
            for (int i = 0; i < parts; i++) boxes.Stick(On((i + spin) * MathF.Tau / parts, far, high), On((i + spin + 0.6f) * MathF.Tau / parts, far, high), thick, tone);
        }
        switch (t.Skill)
        {
            case SkillIds.Fireball:
                for (int i = 0; i < 12; i++)
                {
                    float a = i * 2.4f, far = r * MathF.Sqrt((i + 0.5f) / 12f), high = 0.35f + 0.3f * MathF.Abs(MathF.Sin(age * 7f + i * 1.7f));
                    boxes.Stick(On(a, far, 0f), On(a + 0.1f, far, high), 0.16f, glow);
                }
                break;
            case SkillIds.Meteor:
                Ring(r, 0.08f, 0.08f, glow);
                Ring(r * MathF.Min(1f, age / ArtRules.MeteorSeconds), 0.08f, 0.05f, glow);
                if (left < 1f) boxes.Put(Pose.Still with { At = at + new Vector3(8f, 45f, 5f) * MathF.Max(0f, left) + Vector3.UnitY }, new(2.6f), dark);
                break;
            case SkillIds.GravityWell:
                for (int k = 0; k < 3; k++) Ring(r * (1f - (age * 0.8f + k / 3f) % 1f), 0f, 0.05f, dark, age * 3f, 16);
                boxes.Put(Pose.Still with { At = at }, new(0.7f), dark);
                break;
            case SkillIds.SlowField:
                Ring(r, 0.08f, 0.06f, pale, age * 0.3f);
                for (int i = 0; i < 10; i++) boxes.Put(Pose.Yaw(i * 30f, On(i * 2.4f, r * MathF.Sqrt((i + 0.5f) / 10f), 0.4f + (age * 0.15f + i * 0.31f) % 1f * 2f)), new(0.12f), pale);
                break;
            case SkillIds.BarrierDome:
                for (int k = 0; k < 4; k++) { float up = k * 0.36f; Ring(r * MathF.Cos(up), r * MathF.Sin(up), 0.05f, pale, k * 0.5f); }
                break;
            case SkillIds.SanctifiedGround:
                Ring(r, 0.06f, 0.1f, glow);
                Ring(r * 0.55f, 0.06f, 0.06f, glow, -age, 12);
                break;
            case SkillIds.Updraft:
                for (int k = 0; k < 5; k++) Ring(r * 0.9f, (age * 3f + k * 1.4f) % 7f, 0.04f, pale, age * 5f + k, 10);
                break;
            case SkillIds.SpiritWalk: Ring(r * 0.5f, 0.05f, 0.05f, pale, age, 8); break;
            case SkillIds.Portal:
                for (int i = 0; i < 12; i++)
                {
                    float a = (i + age * 2f) * MathF.Tau / 12f, b = a + 0.4f;
                    boxes.Stick(at + new Vector3(MathF.Sin(a) * 0.9f, 1.3f + MathF.Cos(a) * 1.3f, 0f), at + new Vector3(MathF.Sin(b) * 0.9f, 1.3f + MathF.Cos(b) * 1.3f, 0f), 0.09f, glow);
                }
                break;
        }
    }
}
