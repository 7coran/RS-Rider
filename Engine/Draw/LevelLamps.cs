using System.Numerics;
using Sapien.Core;

namespace Sapien.Engine;

/// <summary>
/// The lamps of a level, any number of them, of which each frame takes the ones that matter most: in sight, wide and near. When there is no room for all, the
/// last ones fade before they are left out, so that none goes on or off in front of the camera.
/// </summary>
sealed class LevelLamps
{
    struct One { public Lamp Lamp; public int Room; }

    readonly One[] _all;
    readonly float[] _worth;
    readonly int[] _order;
    readonly string[] _rooms;
    readonly float[] _burns;        // by room; the first stands for lamps of no room

    public int Count => _all.Length;

    /// <summary>Metres from the eye at which a map of all their light takes over from the single lamps (<see cref="Far"/>); 0 in a level whose rooms can go dark, which has no such map.</summary>
    public float End => _rooms.Length == 1 && _all.Length > Few ? 120 : 0;       // inside the cells of lampgrid.comp, or every spot further off would go through all lamps
    const int Few = 100;

    /// <summary>
    /// The light of all lamps from above, for FarLamps in common.glsl: from a tower a city shows far more lamps than a picture can work out one by one.
    /// Width, height, the corner's x and z, metres a cell; then for each cell red, green, blue and the height of the lamps there, as halves.
    /// </summary>
    public uint[]? Far()
    {
        if (End <= 0) return null;
        const float under = 3;        // what they light mostly lies this far below or beside them
        float cell = 2, wide = _all.Max(l => l.Lamp.Range);
        var lo = new Vector2(_all.Min(l => l.Lamp.At.X), _all.Min(l => l.Lamp.At.Z)) - new Vector2(wide);
        var size = new Vector2(_all.Max(l => l.Lamp.At.X), _all.Max(l => l.Lamp.At.Z)) + new Vector2(wide) - lo;
        while (size.X * size.Y / (cell * cell) > 2_000_000) cell *= 1.5f;
        int w = (int)(size.X / cell) + 2, h = (int)(size.Y / cell) + 2;
        var light = new Vector4[w * h];
        foreach (var one in _all)
        {
            var l = one.Lamp; float r2 = l.Range * l.Range, bright = l.Colour.X + l.Colour.Y + l.Colour.Z;
            Vector2 at = (new Vector2(l.At.X, l.At.Z) - lo) / cell; float reach = l.Range / cell;
            for (int z = Math.Max((int)(at.Y - reach), 0); z <= Math.Min((int)(at.Y + reach), h - 1); z++)
                for (int x = Math.Max((int)(at.X - reach), 0); x <= Math.Min((int)(at.X + reach), w - 1); x++)
                {
                    float d2 = (new Vector2(x + 0.5f, z + 0.5f) - at).LengthSquared() * cell * cell + under * under, q = 1 - d2 * d2 / (r2 * r2);
                    if (q > 0) light[z * w + x] += new Vector4(l.Colour, l.At.Y * bright) * (q * q / d2);
                }
        }
        var map = new uint[5 + w * h * 2];
        (map[0], map[1], map[2], map[3], map[4]) = ((uint)w, (uint)h, BitConverter.SingleToUInt32Bits(lo.X), BitConverter.SingleToUInt32Bits(lo.Y), BitConverter.SingleToUInt32Bits(cell));
        static uint Two(float a, float b) => BitConverter.HalfToUInt16Bits((Half)a) | (uint)BitConverter.HalfToUInt16Bits((Half)b) << 16;
        for (int i = 0; i < light.Length; i++)
        {
            var c = light[i]; float bright = c.X + c.Y + c.Z;
            if (bright > 0) (map[5 + i * 2], map[6 + i * 2]) = (Two(c.X, c.Y), Two(c.Z, c.W / bright));
        }
        return map;
    }

    public LevelLamps(IEnumerable<LevelLamp> lamps)
    {
        var all = lamps.ToArray();
        _rooms = ["", .. all.Select(l => l.In).OfType<string>().Distinct().Where(r => r != "")];
        _all = [.. all.Select(l => new One
        {
            Lamp = new() { At = new(l.At), Range = l.Range, Colour = new Vector3(l.Colour) * l.Power, Closest = 0.25f },
            Room = Math.Max(Array.IndexOf(_rooms, l.In), 0),
        })];
        (_worth, _order) = (new float[_all.Length], new int[_all.Length]);
        _burns = [.. _rooms.Select(_ => 1f)];
    }

    /// <summary>How brightly a room's lamps burn: 0 is out, 1 is as the level says.</summary>
    public void Burn(string room, float share) { int i = Array.IndexOf(_rooms, room); if (i > 0) _burns[i] = share; }

    /// <summary>Puts the ones that matter for this picture behind those already in <paramref name="into"/>, which holds <paramref name="had"/>; how many there are then.</summary>
    /// <param name="around">Metres: those this near count although nothing they light is in the picture, for light that bounces.</param>
    public int Add(in Eye eye, Span<Lamp> into, int had, float around = 0)
    {
        int seen = 0, room = into.Length - had; float end = End;
        float wide = MathF.Sqrt(1 + eye.Fx * eye.Fx), high = MathF.Sqrt(1 + eye.Fy * eye.Fy);
        for (int i = 0; i < _all.Length; i++)
        {
            ref var l = ref _all[i].Lamp;
            if (_burns[_all[i].Room] <= 0) continue;
            Vector3 d = l.At - eye.At;
            if (end > 0 && d.LengthSquared() >= end * end) continue;
            float x = MathF.Abs(Vector3.Dot(d, eye.Right)) * eye.Fx, y = MathF.Abs(Vector3.Dot(d, eye.Up)) * eye.Fy, z = Vector3.Dot(d, eye.Ahead), r = l.Range;
            if (d.LengthSquared() > (r + around) * (r + around) && (z < -r || x - z > r * wide || y - z > r * high)) continue;
            // smallest first when sorted
            _worth[seen] = d.LengthSquared() / (r * r); _order[seen++] = i;
        }
        if (room <= 0) return had;
        float last = float.PositiveInfinity;
        if (seen > room)
        {
            Array.Sort(_worth, _order, 0, seen);
            last = _worth[room]; seen = room;
        }
        for (int k = 0; k < seen; k++)
        {
            var one = _all[_order[k]];
            float share = _burns[one.Room] * (float.IsInfinity(last) ? 1 : Math.Clamp((1 - _worth[k] / last) * 4, 0, 1));
            if (end > 0) share *= Math.Clamp((1 - (one.Lamp.At - eye.At).LengthSquared() / (end * end)) * 4, 0, 1);       // the map comes up as they go
            one.Lamp.Colour *= share;
            into[had++] = one.Lamp;
        }
        return had;
    }
}
