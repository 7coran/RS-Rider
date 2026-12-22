using System.Numerics;
using static Sapien.Engine.Layer.Is;

namespace Sapien.Engine;

/// <summary>The street crowd's five skills as effects on the card, cast at the same moments. Plain looks, to measure and to start from.</summary>
sealed class CardSkills
{
    public readonly Effects Effects = new();
    readonly int _shot, _bolt, _blow, _nova, _flames, _blessing, _halo;
    double _until = double.NaN;

    public CardSkills()
    {
        static Vector4 C(float r, float g, float b, float a = 0) => new(r, g, b, a);
        var smoke = new Layer { From = C(0.07f, 0.068f, 0.066f, 0.17f), Mid = C(0.03f, 0.03f, 0.03f, 0.07f), Spot = new(0, 0, 0.3f), Way = new(0, 0.45f, 0.6f), Burst = 0.25f, Life = 1.1f, SizeFrom = 0.12f, SizeTo = 0.65f, Soft = 1, Count = 2, Flags = Loose };
        var dust = new Layer { From = C(0.108f, 0.099f, 0.087f, 0.3f), Mid = C(0.03f, 0.027f, 0.024f, 0.08f), Scatter = new(0.2f, 0.1f, 0.2f), Way = new(0, 0.3f, 0), Burst = 0.4f, Life = 1.4f, SizeFrom = 0.15f, SizeTo = 0.65f, Soft = 1, Speed = 90, Count = 3, Flags = Loose | AtTarget };
        Layer Streak(Vector4 c) => new() { From = c, Mid = c, To = c, Life = 1, SizeFrom = 0.028f, SizeTo = 0.028f, Stretch = 0.039f, Soft = 0.5f, Speed = 90, Count = 1, Flags = Flies | Whole };
        Layer Flash(Vector4 c) => new() { From = c, Mid = c * 0.5f, Life = 0.07f, SizeFrom = 0.22f, SizeTo = 0.22f, Soft = 1, Count = 1, Flags = Whole };
        Layer Burst(Vector4 c) => new() { From = c, Mid = c * 0.5f, Way = new(0, 2.6f, -1.5f), Burst = 5, Life = 0.55f, Vary = 0.4f, Fall = 9.8f, SizeFrom = 0.012f, SizeTo = 0.012f, Stretch = 0.035f, Soft = 0.4f, Speed = 90, Count = 9, Flags = Loose | AtTarget };
        _shot = Effects.Add([Streak(C(9, 5.5f, 2)), Flash(C(12, 7, 2.5f)), smoke, Burst(C(8, 4, 1)), dust], new(9, 5, 1.8f), 7, 0.07f, 0.1f);
        _bolt = Effects.Add([Streak(C(1.2f, 3.2f, 9)), Flash(C(2, 5, 14)), smoke, Burst(C(0.8f, 3, 8)), dust], new(1.5f, 4, 11), 7, 0.07f, 0.1f);
        _blow = Effects.Add([
            new() { From = C(1.2f, 1.7f, 2.4f), Mid = C(0.6f, 0.85f, 1.2f), Spot = new(0, 1.55f, 0), Ring = 1.35f, Climb = -0.7f, TurnFrom = -1.2f, TurnTo = 1.2f, Spin = 1.5f, Life = 0.2f, BornOver = 0.22f, SizeFrom = 0.09f, SizeTo = 0.07f, Stretch = 0.12f, Soft = 0.8f, Count = 14, Flags = Whole },
            new() { From = C(9, 5, 1.6f), Mid = C(4.5f, 2.5f, 0.8f), Spot = new(0, 1.15f, 1.3f), Way = new(0, 1.8f, 0), Burst = 4.5f, Life = 0.6f, Vary = 0.3f, Wait = 0.22f, Fall = 9.8f, SizeFrom = 0.012f, SizeTo = 0.012f, Stretch = 0.04f, Soft = 0.4f, Count = 16, Flags = Loose }]);
        _nova = Effects.Add([
            new() { From = C(1.2f, 3.4f, 7), Mid = C(0.3f, 0.85f, 1.75f), Spot = new(0, 0.15f, 0), Scatter = new(0.05f, 0.05f, 0.05f), Ring = 0.6f, Outward = 8, Drag = 2.4f, TurnTo = MathF.Tau, Way = new(0, 0.5f, 0), Burst = 0.4f, Life = 1.3f, SizeFrom = 0.03f, SizeTo = 0.03f, Stretch = 0.25f, Soft = 0.6f, Count = 36 },
            new() { From = C(0.11f, 0.147f, 0.19f, 0.35f), Mid = C(0.028f, 0.037f, 0.048f, 0.09f), Spot = new(0, 0.25f, 0), Ring = 0.6f, Outward = 8, Drag = 2.4f, TurnTo = MathF.Tau, Life = 1.3f, SizeFrom = 0.35f, SizeTo = 0.85f, Soft = 1, Count = 18 },
            new() { From = C(0.5f, 1.3f, 2.6f), Mid = C(0.125f, 0.325f, 0.65f), Spot = new(0, 0.5f, 0), Life = 1.3f, SizeFrom = 1.6f, SizeTo = 1.6f, Soft = 1, Count = 1, Flags = Whole }], new(2, 5, 11));
        _flames = Effects.Add([
            new() { Mid = C(2.6f, 0.73f, 0.12f, 0.35f), Spot = new(0, 0.2f, 0), Ring = 0.45f, Scatter = new(0.35f, 0, 0.35f), Way = new(0, 3.5f, 0), Spin = 3.8f, TurnTo = MathF.Tau, Life = 0.65f, BornOver = 0.65f, SizeFrom = 0.22f, SizeTo = 0.47f, Soft = 1, Count = 30, Flags = Loose },
            new() { Mid = C(0.05f, 0.045f, 0.04f, 0.3f), Spot = new(0, 1.8f, 0), Ring = 0.45f, Scatter = new(0.35f, 0, 0.35f), Way = new(0, 2.5f, 0), Spin = 3.8f, TurnTo = MathF.Tau, Life = 0.65f, BornOver = 0.65f, SizeFrom = 0.4f, SizeTo = 0.9f, Soft = 1, Count = 10, Flags = Loose }], new(9, 4, 1.2f), 7, 1.3f, 1.2f);
        _blessing = Effects.Add([
            new() { Mid = C(3, 2.4f, 0.8f), Spot = new(0, 0.06f, 0), Ring = 1.5f, TurnTo = MathF.Tau, Spin = 1.5f, Life = 1.3f, SizeFrom = 0.05f, SizeTo = 0.05f, Stretch = 0.2f, Soft = 0.8f, Count = 20, Flags = Whole },
            new() { From = C(1.2f, 1, 0.35f), Mid = C(1.2f, 1, 0.35f), Ring = 1.05f, TurnTo = MathF.Tau, Spin = 1.5f, Way = new(0, 2, 0), Life = 1.1f, BornOver = 0.4f, SizeFrom = 0.05f, SizeTo = 0.05f, Stretch = 0.12f, Soft = 1, Count = 20, Flags = Loose },
            new() { From = C(0.45f, 0.38f, 0.14f), Mid = C(0.11f, 0.095f, 0.035f), Spot = new(0, 0.4f, 0), Climb = 1.5f, Life = 1.3f, SizeFrom = 0.95f, SizeTo = 0.95f, Soft = 1, Count = 4 }]);
        _halo = Effects.Add([new() { Mid = C(1.6f, 1.6f, 1.2f), Spot = new(0, 0.4f, 0), Ring = 0.75f, TurnTo = MathF.Tau, Spin = 1.6f, Way = new(0, 0.55f, 0), Life = 2.8f, BornOver = 2.8f, SizeFrom = 0.045f, SizeTo = 0.045f, Soft = 1, Count = 8, Flags = Follows }]);
    }

    /// <summary>Casts what the crowd casts between the last call and now.</summary>
    /// <param name="body">The first fighter's place in Scene.Moving.</param>
    public void To(StreetCrowd crowd, float time, uint body = 0)
    {
        Effects.Clock(time);
        double from = _until;
        if (!(time >= from && time - from < 1))
        {
            Effects.Clear();
            from = time - 7;
            for (int i = 0; i < crowd.People; i += 3) { var p = crowd.Fighters[i]; Effects.Cast(_halo, time - 3, new(p.X, p.Y, p.Z), new(p.X, p.Y, p.Z + 1), p.Y - 1, 1, 36000, body + (uint)i); }
        }
        _until = time;
        crowd.Casts(from, time, (skill, start, magic, at, to, floor) =>
            Effects.Cast(skill switch { 1 => magic ? _bolt : _shot, 2 => _blow, 3 => _nova, 4 => _flames, _ => _blessing }, start, at, to, floor));
    }
}
