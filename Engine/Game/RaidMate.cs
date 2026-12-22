using System.Numerics;
using Sapien.Combat;
using Sapien.Dungeon;
using Sapien.Loot;
using Sapien.Net;
using Sapien.Online;
using Sapien.Player;

namespace Sapien.Game;

/// <summary>
/// A second player in a dungeon without a person (<see cref="Meeting"/>): goes in by the gate, keeps near its friend, shoots what comes close.
/// It knows only what its own line tells it; where its friend went when out of sight is asked of the server, as over voice.
/// </summary>
sealed class RaidMate(DungeonPlace place, Link link, Func<Vector3?> friend) : IDisposable
{
    const float Close = 4f, Reach = 22f;
    readonly DungeonPath _path = new();
    DungeonNav? _nav;
    int? _seed;
    int _planned = int.MinValue / 2, _stuck;
    Vector3 _was;
    RaidGoods _mine;
    RaidScene _run;

    /// <summary>What it stands on; its line has to walk on the same.</summary>
    public required TwoGrounds Ground { get; init; }
    public bool Inside => _mine.Inside;
    public bool Out => _mine.Runs > 0;
    /// <summary>The most creatures it saw at once, the ticks inside, and those with its friend in sight.</summary>
    public int Creatures, Ticks, Together;

    static Vector3 Down(Vector3 at) => at - DungeonPlace.Origin;

    public PlayerInput Hands(int tick)
    {
        link.Raided(ref _mine, ref _run);
        Ground.Follow(in _run, tick);
        var input = default(PlayerInput);
        var me = link.Mine.Position;
        input.SetYaw(link.Mine.Motor.ViewYaw);
        if (_mine.RideTick != 0 || Out) return input;
        if (!Inside)
        {
            if (Belongings.Distance(me, place.Layout.Gate) > 3f) Walk(ref input, me, place.Layout.Gate);
            else if (tick % 60 == 0) input.Interact.Set();
            return input;
        }
        Ticks++;
        Vector3? foe = null;
        float near = Reach;
        int seen = 0;
        bool with = false;
        foreach (int id in link.InSight)
        {
            if (!link.Get(id, out var o)) continue;
            if (o.Player) { with |= !o.Is(Seen.Dead) && o.Feet.Y < DungeonPlace.Ceiling; continue; }
            if (!FoeWire.Read(in o, out _) || o.Is(Seen.Dead)) continue;
            seen++;
            var chest = o.Feet + Vector3.UnitY * 1.1f;
            var eye = me + Vector3.UnitY * PlayerSim.HeadHeight;
            float far = Vector3.Distance(eye, chest);
            if (far < near && !Ground.Ray(eye, (chest - eye) / far, far, out _)) (near, foe) = (far, chest);
        }
        Creatures = Math.Max(Creatures, seen);
        if (with) Together++;
        if (foe is { } at)
        {
            var eye = me + Vector3.UnitY * PlayerSim.HeadHeight;
            var d = at - eye;
            input.SetYaw(MathF.Atan2(d.X, d.Z) * Maths.ToDegrees);
            input.SetPitch(-MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()) * Maths.ToDegrees);
            input.SetAimOrigin(eye);
            input.Held = Buttons.Shooter | Buttons.Aim | (tick % 60 < 40 ? Buttons.Fire : 0);
            if (tick % 60 == 0) input.Fire.Set();
            return input;
        }
        if (friend() is { Y: < DungeonPlace.Ceiling } to && Vector3.Distance(to, me) > Close) Follow(ref input, tick, me, to);
        return input;
    }

    void Follow(ref PlayerInput input, int tick, Vector3 me, Vector3 to)
    {
        if (_nav == null || _seed != _run.Seed)
        {
            _seed = _run.Seed;
            _nav = new DungeonNav(new DungeonMap(place.Plan.Arranged(place.Arrangement(_run.Seed))), 0.45f, 1.9f);
        }
        if (tick - _planned > 90)
        {
            if (Vector3.Distance(_was, me) < 0.8f) _stuck++; else _stuck = 0;
            (_planned, _was) = (tick, me);
            Vector3 a = Down(me), b = Down(to);
            if (_nav.Near(ref a, 3f) < 0 || _nav.Near(ref b, 2.4f) < 0 || !_nav.Find(a, b, WayRules.Any, _path)) return;
        }
        while (!_path.Done && Belongings.Distance(_path.At[_path.Next], Down(me)) < 0.9f) _path.Next++;
        Walk(ref input, me, _path.Done ? to : _path.At[_path.Next] + DungeonPlace.Origin);
        if (_stuck > 0 && tick % 40 == 0) input.Jump.Set();
    }

    static void Walk(ref PlayerInput input, Vector3 me, Vector3 to)
    {
        var d = to - me;
        input.SetYaw(MathF.Atan2(d.X, d.Z) * Maths.ToDegrees);
        input.SetMove(Vector2.UnitY);
    }

    public void Dispose() => Ground.Dispose();
}
