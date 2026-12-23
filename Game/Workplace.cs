using System.Numerics;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>
/// What somebody works at, where the finished level has only scenery that never changes: two rocks, two trees, two fishing spots or a fire, of the very kind that is worked. Each piece
/// got uses one of them up; the other is worked while it comes back. Models: tools/models/things.py.
/// </summary>
sealed class Workplace(Scene scene, Ground land)
{
    /// <summary>Seconds a used-up one stays so.</summary>
    const float Back = 6;
    sealed record Kind(Things.Made Whole, Things.Made Used, float Off);
    readonly Things? _things = Things.Of(scene); readonly Dictionary<string, Kind> _kinds = []; readonly Things.Thing?[] _place = new Things.Thing?[2]; readonly float[] _used = [0, 0];
    Things.Made? _arch, _torn; Things.Thing? _finish; Pose _end; double _since = -1; Track? _track;
    Work? _work; int _made, _turn; readonly Pose[] _at = new Pose[2]; Kind? _now;

    /// <summary>Reads all there is; before the first picture.</summary>
    public void Open()
    {
        if (_things == null) return;
        for (int t = 0; t < 8; t++) { Add("mine" + t, "ore" + t, 2.3f); Add("chop" + t, "log" + t, 3.4f); }
        Add("fish", "fishing", 2.8f); Add("fire", "campfire", 2.2f);
        if (_kinds.Count > 0) for (int i = 0; i < 2; i++) _place[i] = _things.Place([.. _kinds.Values.SelectMany(k => new[] { k.Whole, k.Used })]);
        if (_things.Has("things/arch")) _finish = _things.Place(_arch = _things.Get("things/arch"), _torn = _things.Get("things/arch_used"));
        void Add(string job, string model, float off) { if (_things.Has($"things/{model}")) _kinds[job] = new(_things.Get($"things/{model}"), _things.Get($"things/{model}_used"), off); }
    }

    static string Word(Job job) => job.Id.StartsWith("fish") ? "fish" : job.Id.StartsWith("fire") ? "fire" : job.Id;

    /// <param name="towards">Where the work is, seen from the rider; anything where they simply look ahead.</param>
    public void Frame(Work? work, Vector3 rider, Vector3 towards, float dt)
    {
        if (work != _work)
        {
            _work = work; _now = work == null ? null : _kinds.GetValueOrDefault(Word(work.Job)); foreach (var p in _place) p?.Hide(); if (_now == null) return;
            (_made, _turn, _used[0], _used[1]) = (work!.Made, 0, 0, 0); towards = Vector3.Normalize(towards with { Y = 0 } + new Vector3(0, 0, 1e-4f)); var aside = new Vector3(towards.Z, 0, -towards.X);
            for (int i = 0; i < 2; i++)
            {
                // beside each other, and as near as walls allow
                var way = Vector3.Normalize(towards + aside * (i == 0 ? -0.42f : 0.62f)); float off = _now.Off * (i == 0 ? 1 : 1.25f), free = land.Free(rider + Vector3.UnitY * 0.8f, rider + way * off + Vector3.UnitY * 0.8f); var at = rider + way * off * MathF.Max(free, 0.6f);
                _at[i] = Pose.Yaw(MathF.Atan2(-way.X, -way.Z) * 180 / MathF.PI + (i == 0 ? 0 : 70), at with { Y = land.Height(at.X, at.Z) });
            }
        }
        if (_now == null) return;
        if (work!.Made != _made) { _made = work.Made; _used[_turn] = Back; _turn ^= 1; }
        for (int i = 0; i < 2; i++)
        {
            if (Word(work.Job) == "fire" && i == 1) break;
            _used[i] = MathF.Max(0, _used[i] - dt);
            // it comes back within the last half second
            float grown = _used[i] is > 0 and < 0.5f ? 1 - _used[i] * 2 : 1; bool used = _used[i] >= 0.5f; var at = _at[i]; float s = used ? 1 : grown * grown * (3 - 2 * grown);
            _place[i]!.Put(used ? _now.Used : _now.Whole, new(at.Right * s, at.Up * s, at.Ahead * s, at.At));
        }
    }

    /// <summary>The arch where a route ends: there while it is ridden, and for a while afterwards with its ribbon torn.</summary>
    public void Finish(RouteRide? r, double time)
    {
        if (_finish == null) return;
        if (r is { Now: not RouteRide.Stage.None, Track: { } track })
        {
            if (track != _track || _since >= 0) { _track = track; _since = -1; var (at, ahead) = track.At(track.Length); _end = Pose.Yaw(MathF.Atan2(-ahead.X, -ahead.Z) * 180 / MathF.PI, at with { Y = MathF.Abs(land.Height(at.X, at.Z) - at.Y) < 0.8f ? land.Height(at.X, at.Z) : at.Y }); }
            // a round comes past here every lap: only the last one has the ribbon
            if (time % 1 < 0.02) Console.WriteLine($"DBG arch {_end.At} up {_end.Up} left {track.Length - r.Metres} parts {_arch!.Parts.Length} lo {_arch.Lo} hi {_arch.Hi}");
            _finish.Put(track.Length - r.Metres < 400 ? _arch! : _torn!, _end);
        }
        else if (_track != null) { if (_since < 0) _since = time; if (time - _since > 25) { _finish.Hide(); _track = null; _since = -1; } else _finish.Put(_torn!, _end); }
    }
}
