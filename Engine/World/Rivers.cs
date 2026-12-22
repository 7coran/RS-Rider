namespace Sapien.World;

/// <summary>Where a level's water stands over its ground. Read once from the whole level, the same wherever it is asked, and cheap to ask.</summary>
public sealed class Rivers
{
    /// <summary>Less water than this is wet stone.</summary>
    const float Least = 0.1f;
    readonly float _x, _z, _cell, _top;
    readonly int _nx, _nz;
    readonly float[] _ground;

    Rivers(LevelHead head)
    {
        (_x, _z, _cell, _top) = (head.X, head.Z, head.Cell, head.Water!.Value);
        (_nx, _nz) = (head.DistrictsX * head.DistrictCells + 1, head.DistrictsZ * head.DistrictCells + 1);
        _ground = new float[_nx * _nz];
        Array.Fill(_ground, float.MaxValue);
    }

    /// <summary>Null for a level without water.</summary>
    public static Rivers? Of(Level level)
    {
        if (level.Head.Water == null) return null;
        var r = new Rivers(level.Head);
        Parallel.For(0, level.Head.Districts.Length, () => new District(), (i, _, d) =>
        {
            level.Read(i, d);
            var corner = level.Corner(i);
            int x0 = (int)MathF.Round((corner.X - r._x) / r._cell), z0 = (int)MathF.Round((corner.Z - r._z) / r._cell);
            // the last row and column are the next district's first
            for (int z = 0; z < d.Rows; z++)
                for (int x = 0; x < d.Columns; x++)
                    if (x0 + x < r._nx && z0 + z < r._nz && (z0 + z) * r._nx + x0 + x is var at && (x < d.Columns - 1 && z < d.Rows - 1 || x0 + x == r._nx - 1 || z0 + z == r._nz - 1)) r._ground[at] = d.Heights[z * d.Columns + x];
            return d;
        }, _ => { });
        return r;
    }

    /// <summary>The water's height over or under this spot, where the ground lies deep enough below it.</summary>
    public bool Top(float x, float z, out float top)
    {
        top = _top;
        float u = (x - _x) / _cell, v = (z - _z) / _cell;
        if (!(u >= 0f && v >= 0f && u < _nx - 1 && v < _nz - 1)) return false;
        int i = (int)u, j = (int)v, at = j * _nx + i;
        (u, v) = (u - i, v - j);
        float a = _ground[at], b = _ground[at + 1], c = _ground[at + _nx], d = _ground[at + _nx + 1];
        return MathF.Max(MathF.Max(a, b), MathF.Max(c, d)) < float.MaxValue && float.Lerp(float.Lerp(a, b, u), float.Lerp(c, d, u), v) < _top - Least;
    }
}
