using System.Numerics;
using Sapien.Engine;
using Sapien.Interface;

namespace Sapien.Game;

/// <summary>
/// While the gear is looked through, the camera glides round to the player's front and frames them where the screen has room for a figure:
/// the very body everybody sees, in the light it stands in. Cosmetic: aim and movement go on by the real camera.
/// </summary>
sealed class Mirror(ISolids solids)
{
    /// <summary>Metres seen from the top of the picture to its bottom, how far off the camera likes to stand, and seconds the glide takes.</summary>
    const float Tall = 3.4f, Far = 4.6f, Nearest = 1.7f, Glide = 0.28f;
    float _on, _yaw, _far = Far;
    Area _figure;

    Vector3 _at, _middle;

    public bool Shown => _on > 0.3f;
    /// <summary>Somebody stands between the camera and the player: only their shadow stays.</summary>
    public bool InWay(Vector3 feet)
    {
        if (!Shown) return false;
        var way = _middle - _at;
        float t = Math.Clamp(Vector3.Dot(feet + Vector3.UnitY - _at, way) / way.LengthSquared(), 0f, 1f);
        return t < 0.9f && Vector3.DistanceSquared(feet + Vector3.UnitY, _at + way * t) < 1.7f * 1.7f;
    }

    /// <param name="figure">Where on the screen the player should stand, in panel units; nothing to go back to the game.</param>
    public Eye Look(in Eye game, Area figure, Vector2 screen, Vector3 feet, float facing, float fov, float dt)
    {
        bool want = figure.W > 0f;
        if (want && _on == 0f) (_yaw, _far) = (Front(feet, facing), Far);
        if (want) _figure = figure;
        _on = Math.Clamp(_on + (want ? dt : -dt) / Glide, 0f, 1f);
        if (_on == 0f) return game;

        var ahead = Maths.Look(_yaw, 0f);
        var right = Vector3.Cross(Vector3.UnitY, ahead);
        // the middle of the body goes to the middle of its room on the screen
        float tall = Tall * 750f / _figure.H;        // the raid tab has less room for it than the gear tab
        float unit = tall / screen.Y, side = (_figure.Middle.X - screen.X / 2f) * unit, up = (_figure.Middle.Y + 0.019f * _figure.H - screen.Y / 2f) * unit;
        var middle = feet + Vector3.UnitY * 0.98f;
        float room = solids.Ray(middle, -ahead, Far + 0.3f, out var wall) ? Math.Clamp(wall.Far - 0.3f, Nearest, Far) : Far;
        _far += (room - _far) * Math.Min(1f, dt * 10f);
        var at = middle - ahead * _far - right * side + Vector3.UnitY * up;
        float angle = 2f * MathF.Atan(tall / 2f / _far) / Maths.ToRadians;

        float t = _on * _on * (3f - 2f * _on);
        // round the body, not through it
        var from = game.At - middle; var to = at - middle;
        var way = Vector3.Lerp(from, to, t);
        float far = Maths.Lerp(from.Length(), to.Length(), t);
        if (way.LengthSquared() < 0.01f) way = right;
        at = middle + Vector3.Normalize(way) * far;
        (_at, _middle) = (at, middle);
        var look = Vector3.Lerp(game.Ahead, ahead, t);
        if (t < 1f && Vector3.Dot(game.Ahead, ahead) < 0.5f) look = Vector3.Lerp(Vector3.Normalize(middle - at), t < 0.5f ? game.Ahead : ahead, MathF.Abs(t - 0.5f) * 2f);
        return Renderer.Camera(at, look, Maths.Lerp(fov, angle, t), 0.1f, game.Time);
    }

    /// <summary>In front of the face, or beside it where a wall is too close.</summary>
    float Front(Vector3 feet, float facing)
    {
        float best = 0f, yaw = facing + 180f;
        ReadOnlySpan<float> turns = [0f, 25f, -25f, 50f, -50f];
        foreach (float turn in turns)
        {
            float far = solids.Ray(feet + Vector3.UnitY, -Maths.Look(facing + 180f + turn, 0f), Far + 0.3f, out var wall) ? wall.Far : Far + 0.3f;
            if (far > best + 0.4f) (best, yaw) = (far, facing + 180f + turn);
        }
        return yaw;
    }
}
