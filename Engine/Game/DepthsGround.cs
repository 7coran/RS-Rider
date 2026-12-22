using System.Numerics;
using Sapien.Guild;
using Sapien.World;

namespace Sapien.Game;

/// <summary>The three ways of an expedition as something to bump into. Its doors and what stands in its chambers follow what players are told.</summary>
sealed class DepthsGround : ISolids, IDisposable
{
    /// <summary>Nothing at all: everything there is lies over it.</summary>
    sealed class Nothing : ISolids
    {
        public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit) { hit = default; return false; }
        public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit) { hit = default; return false; }
        public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into) => 0;
        public bool Ready(Vector3 at, float around) => true;
    }

    static readonly int Kinds = Enum.GetValues<Chamber>().Length;
    readonly MovingSolids _solids = new(new Nothing());
    readonly int[] _doors = new int[ChamberBytes.Size * 2], _things = new int[ChamberBytes.Size * Kinds];

    public DepthsGround()
    {
        _solids.Add(Depths.Stone().Select(b => Shape(b, Surface.Stone)), Depths.Origin, 0f);
        for (int c = 0; c < Expedition.Crews; c++)
            for (int d = 0; d < Expedition.Depth; d++)
            {
                int i = c * Expedition.Depth + d;
                for (int back = 0; back < 2; back++) _doors[i * 2 + back] = _solids.Add([Shape(Depths.Door(c, d, back == 1), Surface.Metal)], Depths.Origin, 0f);
                for (int k = 0; k < Kinds; k++) _things[i * Kinds + k] = Depths.Things(c, d, (Chamber)k) is { Count: > 0 } things ? _solids.Add(things.Select(b => Shape(b, Surface.Wood)), Depths.Origin, 0f, false) : -1;
            }
    }

    /// <summary>Once a tick, before anybody moves.</summary>
    public void Follow(in DepthsNews news)
    {
        for (int i = 0; i < ChamberBytes.Size; i++)
        {
            int c = i / Expedition.Depth, d = i % Expedition.Depth;
            _solids.Set(_doors[i * 2], !news.In(c, d));
            _solids.Set(_doors[i * 2 + 1], !news.Out(c, d));
            for (int k = 0; k < Kinds; k++) if (_things[i * Kinds + k] is >= 0 and var thing) _solids.Set(thing, news.Under && news.Asks[i] == k);
        }
    }

    static Shape Shape(Depths.Box box, Surface of)
    {
        Vector3 a = box.Low, b = box.High;
        return new(of, [new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z), new(a.X, a.Y, b.Z), new(b.X, a.Y, b.Z), new(a.X, b.Y, b.Z), new(b.X, b.Y, b.Z)],
            [0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5]);
    }

    public bool Cast(Vector3 a, Vector3 b, float radius, Vector3 way, float far, out Touch hit) => _solids.Cast(a, b, radius, way, far, out hit);
    public bool Ray(Vector3 from, Vector3 way, float far, out Touch hit) => _solids.Ray(from, way, far, out hit);
    public int Overlap(Vector3 a, Vector3 b, float radius, Span<Push> into) => _solids.Overlap(a, b, radius, into);
    public bool Ready(Vector3 at, float around) => true;
    public void Dispose() => _solids.Dispose();
}
