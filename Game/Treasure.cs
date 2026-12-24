using System.Numerics;
using Rider.Rules;
using Sapien.Engine;

namespace Rider.Game;

/// <summary>What the game itself puts beside the road, where the finished level has nothing: the notice board of whoever gives out contracts, and the chest that comes with a solved riddle or a beaten boss.</summary>
sealed class Treasure(Scene scene, Ground land)
{
    /// <summary>Seconds until the lid goes up for somebody who stands there, and until all of it is gone again.</summary>
    const float Opens = 0.7f, Stays = 9;
    readonly Things? _things = Things.Of(scene); Things.Made? _shut, _full; Things.Thing? _chest; Pose _at; double _since = -100;

    /// <summary>Reads all there is; before the first picture.</summary>
    public void Open(Roads roads)
    {
        if (_things == null || !_things.Has("things/chest_full")) return;
        _chest = _things.Place(_shut = _things.Get("things/chest"), _full = _things.Get("things/chest_full"));
        var board = _things.Get("things/board");
        foreach (var s in roads.Spots.Where(s => s.Kind == "contract"))
        {
            // off the roads and with nothing between, as near as that gets to whoever gives them out; it faces those who ride past
            var clerk = land.Beside(s).At; var eye = s.At + Vector3.UnitY; Vector3? best = null;
            for (int i = 0; i < 48; i++)
            {
                float turn = i % 16 * MathF.Tau / 16, far = 2.4f + i / 16 * 0.8f; var to = new Vector3(MathF.Sin(turn), 0, MathF.Cos(turn)) * far; var at = s.At + to; if (land.Free(eye, eye + to * 1.3f) < 1) continue;
                var (road, along) = roads.On(at); var way = roads.All[road].Where(along).At - at; if (new Vector2(way.X, way.Z).Length() < 2.1f) continue;
                if (best is not { } b || Vector3.DistanceSquared(at, clerk) < Vector3.DistanceSquared(b, clerk)) best = at;
            }
            if (best is not { } stands) continue;
            var back = s.At - stands; var place = _things.Place(board); place.Still = true; place.Put(board, Pose.Yaw(MathF.Atan2(back.X, back.Z) * 180 / MathF.PI, stands with { Y = land.Height(stands.X, stands.Z) }));
        }
    }

    /// <param name="given">When a chest was last earned, in the game's time.</param>
    public void Frame(double given, double time, Vector3 rider, Vector3 ahead, float speed, float dt)
    {
        if (_chest == null) return;
        if (given > _since)
        {
            // far enough ahead to be seen by somebody who rides on, and beside the way
            _since = given; var way = Vector3.Normalize(ahead with { Y = 0 }); var side = new Vector3(way.Z, 0, -way.X); var eye = rider + Vector3.UnitY * 0.8f; var to = way * (3 + speed * 1.6f) + side * 1.5f; float far = to.Length(), free = far * land.Free(eye, eye + to);
            var at = rider + to / far * MathF.Max(1.2f, MathF.Min(far, free - 0.5f)); at.Y = land.Height(at.X, at.Z); var back = rider - at; _at = Pose.Yaw(MathF.Atan2(back.X, back.Z) * 180 / MathF.PI, at);
        }
        float t = (float)(time - _since); if (t < 0 || t > Stays) { _chest.Hide(); return; }
        // it grows out of the ground and sinks back into it
        float s = MathF.Min(1, MathF.Min(t / 0.25f, (Stays - t) / 0.4f)); s = MathF.Max(0.01f, s * s * (3 - 2 * s));
        _chest.Put(t > Opens ? _full! : _shut!, new(_at.Right * s, _at.Up * s, _at.Ahead * s, _at.At));
    }
}
