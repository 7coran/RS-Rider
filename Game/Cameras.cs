using System.Numerics;

namespace Rider.Game;

enum Lens : byte { Behind, Side, Front, Roadside }
readonly record struct Aim3(Vector3 Eye, Vector3 Look, float Wide);

/// <summary>Where to look at a take from. Knows only places: walls through <paramref name="free"/> (0 to 1 of the way from the first point to the second before something stands there), the ground through <paramref name="height"/>.</summary>
sealed class Cameras(Func<Vector3, Vector3, float> free, Func<float, float, float> height)
{
    public static readonly Lens[] All = Enum.GetValues<Lens>();
    /// <summary>Seconds from one cut to the next, and what the director shows in turn.</summary>
    public const double Cuts = 4.5; static readonly Lens[] s_turns = [Lens.Side, Lens.Front, Lens.Behind, Lens.Roadside];
    const float Head = 1.0f;

    /// <summary>One lens at a second of a take, nearer where something is in the way; <paramref name="good"/> is how much of the way it could keep, 0 to 1.</summary>
    public Aim3 From(Lens lens, Take take, double at, out float good)
    {
        // which side it stands on, and whether both of a fight fit in, is settled for the whole cut: nothing flips while one looks
        double half = Math.Min((Math.Floor(at / Cuts) + 0.5) * Cuts, take.Length); bool both = Fights(take, at); float hand = 1;
        if (lens is Lens.Side or Lens.Front)
        {
            float Room(bool two, float h) { Place(lens, take, half, two, h, out float r); return r; }
            float right = both ? Room(true, 1) : 0, left = both ? Room(true, -1) : 0; both = both && Fights(take, half) && MathF.Max(right, left) > 0.85f; if (!both) (right, left) = (Room(false, 1), Room(false, -1)); hand = left > right + 0.1f ? -1 : 1;
        }
        return Place(lens, take, at, both, hand, out good);
    }
    static bool Fights(Take take, double at) => take.At(at) is { Foe: { } foe } f && Vector3.Distance(foe, f.Rider) < 14;
    Aim3 Place(Lens lens, Take take, double at, bool both, float hand, out float good)
    {
        var f = take.At(at); var ahead = Way(take, at); var side = new Vector3(ahead.Z, 0, -ahead.X) * hand; var who = f.Rider + Vector3.UnitY * Head; var foe = f.Foe ?? f.Rider; float tall = MathF.Max(1.2f, f.FoeTall), far = both ? Vector3.Distance(foe, f.Rider) : 0;
        // a fight is looked at with both of them in the picture
        var mid = both ? Vector3.Lerp(who, foe + Vector3.UnitY * tall * 0.55f, 0.5f) : who; Vector3 look = mid, from = mid, eye; float wide = 50;
        switch (lens)
        {
            case Lens.Behind: from = who; eye = who - ahead * (4.6f + far * 0.15f) + Vector3.UnitY * 1.25f + side * (both ? 1.1f : 0.4f); look = both ? mid : who + ahead * 2 - Vector3.UnitY * 0.55f; break;
            case Lens.Front: eye = both ? mid + ahead * (2.2f + far * 0.35f) + side * (2.4f + far * 0.55f) + Vector3.UnitY * 0.7f : who + ahead * 3.9f + side * 1.3f + Vector3.UnitY * 0.35f; break;
            case Lens.Side: eye = mid + side * (3.9f + far * 0.75f) + ahead * 0.5f + Vector3.UnitY * 0.25f; if (!both) look = who - Vector3.UnitY * 0.35f; break;
            default:
                // it stands beside the road, a little further than where they are half way to the next cut, and lets them come past
                double passes = Math.Min((Math.Floor(at / Cuts) + 0.6) * Cuts, take.Length); var way = Way(take, passes); var beside = new Vector3(way.Z, 0, -way.X); var stands = take.At(passes).Rider + Vector3.UnitY * 1.5f;
                eye = stands + beside * (3.2f * MathF.Max(0.3f, free(stands, stands + beside * 3.4f) - 0.06f)); wide = 44; break;
        }
        if (lens == Lens.Roadside) good = Vector3.Distance(eye, who) is > 1.6f and < 22 && free(who, eye) >= 0.98f ? 1 : 0.2f;
        else { good = MathF.Min(1, free(from, from + (eye - from) * 1.08f) * 1.08f); if (good < 1) { float kept = MathF.Max(0.3f, good - 0.1f); eye = from + (eye - from) * kept; if (lens == Lens.Behind) eye.Y += (1 - kept) * 0.9f; } }
        eye.Y = MathF.Max(eye.Y, height(eye.X, eye.Z) + 0.35f); return new(eye, look, wide);
    }
    /// <summary>The way they go, met over some moments, so that no camera nods with every pedal stroke.</summary>
    static Vector3 Way(Take take, double at) { Vector3 sum = default; for (int i = -4; i <= 4; i++) sum += take.At(Math.Clamp(at + i * 0.12, 0, take.Length)).Ahead * (5 - Math.Abs(i)); sum.Y = 0; return sum.LengthSquared() > 1e-4f ? Vector3.Normalize(sum) : Vector3.UnitZ; }

    /// <summary>What a director shows at this second: the next lens in turn that sees something for as long as it is on. The same take always has the same cuts.</summary>
    public Lens Cut(Take take, double at)
    {
        int turn = (int)(at / Cuts); Lens best = Lens.Behind; float most = -1;
        for (int i = 0; i < s_turns.Length; i++)
        {
            var lens = s_turns[(turn + i) % s_turns.Length]; float worst = 1; for (int k = 0; k <= 4; k++) { From(lens, take, Math.Min((turn + k / 4.0) * Cuts, take.Length), out float good); worst = MathF.Min(worst, good); }
            if (worst > 0.72f) return lens; if (worst > most) (most, best) = (worst, lens);
        }
        return best;
    }
}
