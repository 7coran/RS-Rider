using System.Numerics;
using Sapien.Net;
using Sapien.Player;

namespace Sapien.Online;

/// <summary>
/// The way of somebody who is told of a few times a second: where they were, how fast, and a smooth line through that. Shown a little
/// late, so that there mostly is a newer place to go to.
/// </summary>
sealed class FarPath
{
    const int Kept = 8;
    /// <summary>Of the longest pause between two words, how much is kept in mind each time; ticks of lateness to spare; seconds to coast without news.</summary>
    const float Keep = 0.85f, Spare = 1.1f, Extra = 4f, Coast = 0.6f, MostLate = 75f;
    struct Point { public int Tick; public Vector3 At, Way; }

    readonly Point[] _points = new Point[Kept];
    int _count, _pause;
    float _lateFrom, _lateTo;
    double _lateAt;
    public bool Dead, Grounded, Flies;
    public byte Turn;

    ref Point Last(int back = 0) => ref _points[(_count - 1 - back) % Kept];
    public int Tick => _count == 0 ? int.MinValue / 2 : Last().Tick;
    /// <summary>Metres a second, at the last word.</summary>
    public Vector3 Way => _count == 0 ? default : Last().Way;
    public void Forget() => _count = 0;

    /// <summary>How late they are shown. It changes slowly, so that nobody is seen to jump back or forth in time.</summary>
    public float Late(double view)
    {
        float most = (float)Math.Max(0, view - _lateAt) * 0.25f;
        return _lateFrom + Math.Clamp(_lateTo - _lateFrom, -most, most);
    }

    void Say(int tick, Vector3 at, Vector3 way) { _points[_count % Kept] = new Point { Tick = tick, At = at, Way = way }; if (++_count == 2 * Kept) _count -= Kept; }

    /// <summary>Word from a pack.</summary>
    /// <param name="near">They are told of one by one now: catch up with the present.</param>
    public void Hear(int tick, Vector3 at, Vector3 way, double view, bool near)
    {
        float late = Late(view);
        int pause = tick - Tick;
        if (_count == 0 || pause > 300 || Vector3.Distance(Last().At, at) > 6f + pause * 1.2f)
        {
            // new, or back to life elsewhere: no way led there
            Begin(tick, at, way, view);
            return;
        }
        _pause = Math.Max(pause, (int)(_pause * Keep));
        (_lateFrom, _lateAt, _lateTo) = (late, view, near || Flies ? 0f : Math.Clamp(_pause * Spare + Extra, 0f, MostLate));
        Say(tick, at, way);
    }

    public void Begin(int tick, Vector3 at, Vector3 way, double view)
    {
        (_count, _lateFrom, _lateTo, _lateAt) = (0, 0f, 0f, view);
        Say(tick, at, way);
    }

    /// <summary>Their exact place is known from now on: run the way there a quarter faster until on time.</summary>
    public void CatchUp(int tick, Vector3 at, double view)
    {
        float late = Late(view), seconds = (tick - Tick) / 60f;
        var by = at - Last().At;
        Say(tick, at, seconds > 0f && by.Length() < 90f * seconds + 1f ? by / seconds : Way);
        (_lateFrom, _lateTo, _lateAt) = (late, 0f, view);
    }

    /// <summary>Where they should be shown. False after five seconds without a word.</summary>
    public bool At(double view, out Vector3 at)
    {
        at = default;
        if (_count == 0 || view - Tick > 300) return false;
        double v = view - Late(view);
        ref var last = ref Last();
        if (v >= last.Tick)
        {
            // Flyers go a long way between two words and turn slowly: ahead of the news on the way they had, for as long as it says anything.
            // On foot they turn in a moment: no news, so ease off, never stop dead.
            if (Flies && v - last.Tick < 60) { at = last.At + last.Way * (float)((v - last.Tick) / 60); return true; }
            at = last.At + last.Way * (Coast * (1f - MathF.Exp((float)(last.Tick - v) / 60f / Coast)));
            return true;
        }
        for (int i = 1, n = Math.Min(_count, Kept); i < n; i++)
        {
            ref var a = ref Last(i);
            if (v < a.Tick) continue;
            ref var b = ref Last(i - 1);
            float span = (b.Tick - a.Tick) / 60f, u = (float)((v - a.Tick) / (b.Tick - a.Tick)), u2 = u * u, u3 = u2 * u;
            at = a.At * (2 * u3 - 3 * u2 + 1) + a.Way * (span * (u3 - 2 * u2 + u)) + b.At * (3 * u2 - 2 * u3) + b.Way * (span * (u3 - u2));
            return true;
        }
        ref var first = ref Last(Math.Min(_count, Kept) - 1);
        at = first.At + first.Way * (float)(Math.Max(v - first.Tick, -30) / 60);
        return true;
    }
}

/// <summary>
/// How somebody is drawn when the news about them is late: as a body that runs or flies after the place it should be at, never as a
/// picture that slides there. It speeds up, turns and brakes like a player, does not pass through walls near the camera, and fades out
/// and in again when no believable run would catch up (a respawn, a long teleport, the wrong side of a wall).
/// </summary>
struct FarBody
{
    /// <summary>Ticks a fade takes, one way.</summary>
    const int FadeTicks = 12;
    const float AirPull = 120f, GroundPull = 60f, Dt = 1f / 60f, Chest = 0.9f, Skin = 0.35f;

    public Vector3 At, Was, Way;
    public bool On;
    Vector3 _aim;
    bool _leaving;
    int _fade, _stuck;
    public readonly float Visible => _fade / (float)FadeTicks;

    /// <summary>Start where it was last drawn, moving as it moved.</summary>
    public void Begin(Vector3 at, Vector3 way, bool seen)
    {
        (At, Was, Way, _aim) = (at, at, way, at);
        (On, _leaving, _fade, _stuck) = (true, false, seen ? FadeTicks : 0, 0);
    }

    /// <summary>One tick after the place it should be at. True once it has caught up.</summary>
    /// <param name="solids">None: too far from the camera for anybody to notice a wall.</param>
    public bool Step(Vector3 aim, bool flies, bool grounded, ISolids? solids)
    {
        Was = At;
        var pace = (aim - _aim) / Dt;
        if (pace.LengthSquared() > 85f * 85f) pace = Way;
        _aim = aim;
        if (_leaving)
        {
            if (--_fade > 0) { Move(Way, flies, solids); return false; }
            (At, Was, Way, _leaving, _stuck) = (aim, aim, pace, false, 0);
            return false;
        }
        if (_fade < FadeTicks) _fade++;
        // standing still where it should
        if (_fade == FadeTicks && Vector3.DistanceSquared(aim, At) < 0.0025f && pace.LengthSquared() < 0.01f && Way.LengthSquared() < 0.05f) { Way = default; return true; }
        var gap = aim - At;
        float rise = gap.Y;
        if (!flies) (gap.Y, pace.Y) = (0f, 0f);
        float behind = gap.Length(), run = pace.Length(), pull = flies ? AirPull : GroundPull;
        float most = flies ? Math.Clamp(run * 1.25f, 35f, 75f) : Math.Clamp(run * 1.25f, 9.5f, 26f);
        if (behind > (flies ? 45f : 14f) || _stuck > 40 || !flies && MathF.Abs(rise) > 7f) { _leaving = true; return false; }
        // as fast as it can still brake from, on top of what the other one is doing
        float close = MathF.Min(behind * 4f, MathF.Sqrt(pull * behind));
        var want = pace + (behind > 1e-4f ? gap / behind * close : default);
        float w = want.Length();
        if (w > most) want *= most / w;
        var have = Way;
        if (!flies) have.Y = 0f;
        var change = want - have;
        float l = change.Length();
        have = l > pull * Dt ? have + change / l * (pull * Dt) : want;
        if (!flies)
        {
            // feet on the floor it stands on, or on the way up or down to where the news says
            float floor = solids == null ? aim.Y : solids.Ray(At + Vector3.UnitY * 1.1f, -Vector3.UnitY, 6f, out var f) ? f.Point.Y : At.Y - 5f;
            float to = grounded && MathF.Abs(aim.Y - floor) < 0.7f ? floor : MathF.Max(floor, aim.Y), up = to - At.Y;
            have.Y = MathF.Abs(up) < 0.45f && grounded ? up * 20f : Math.Clamp(up * 8f, Math.Clamp(Way.Y - 22f * Dt, -22f, 7f), 7.5f);
        }
        Way = have;
        Move(Way, flies, solids);
        float went = Vector3.Dot(At - Was, gap) / MathF.Max(behind, 1e-3f);
        _stuck = behind > 1f && went < 0.02f && run < 3f || behind > 4f && went < 0.02f ? _stuck + 1 : Math.Max(0, _stuck - 2);
        return behind < 0.12f && MathF.Abs(rise) < 0.2f && _fade == FadeTicks;
    }

    void Move(Vector3 v, bool flies, ISolids? solids)
    {
        for (int again = 0; again < 2 && solids != null; again++)
        {
            var flat = flies ? v : v with { Y = 0f };
            float l = flat.Length();
            if (l < 0.05f || !solids.Ray(At + Vector3.UnitY * Chest, flat / l, l * Dt + Skin, out var hit)) break;
            float into = Vector3.Dot(v, hit.Normal);
            if (into >= 0f) break;
            if (again == 1) { v = new Vector3(0f, flies ? 0f : v.Y, 0f); break; }
            v -= hit.Normal * into;
        }
        At += v * Dt;
        Way = v;
    }
}
