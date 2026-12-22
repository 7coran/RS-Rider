using System.Numerics;

namespace Sapien.World;

/// <summary>One solid shape of a model, in the model's own space: closed, or a plain sheet. Triangles are clockwise seen from outside, three corners each.</summary>
public sealed record Shape(Surface Surface, Vector3[] Points, int[] Corners);

/// <summary>
/// Makes a level file out of models' collision shapes: put every model that stands in the level, then write. For levels without a
/// ready-made file, such as a house or a dungeon.
/// </summary>
public sealed class LevelBuilder
{
    /// <summary>A piece counts its corners in 16 bits.</summary>
    const int Most = 65535;

    readonly int _square;
    readonly List<Building> _buildings = [];
    readonly List<(int building, Surface surface, Vector3[] points, ushort[] corners)> _pieces = [];

    /// <summary>Names, spawns and travel go straight in here; the ground's place and the districts are filled in by <see cref="Write"/>.</summary>
    public LevelHead Head { get; } = new();

    public LevelBuilder(string name, int square = 128) { Head.Name = name; _square = square; }

    /// <summary>Stands a model in the level. <paramref name="placed"/> turns its space into the level's; mirrored ones are fine. <paramref name="when"/>: see <see cref="Building.When"/>.</summary>
    public void Add(string name, string kind, IEnumerable<Shape> shapes, Matrix4x4 placed, string type = "", string when = "")
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        bool mirrored = placed.GetDeterminant() < 0;
        int building = _buildings.Count;
        foreach (var s in shapes)
        {
            var at = Array.ConvertAll(s.Points, p => Vector3.Transform(p, placed));
            foreach (var p in at) { low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
            var number = new Dictionary<int, ushort>(); var points = new List<Vector3>(); var corners = new List<ushort>();
            for (int i = 0; i < s.Corners.Length; i += 3)
            {
                if (points.Count + 3 > Most || corners.Count + 3 > Most * 3) Cut();
                for (int k = 0; k < 3; k++)
                {
                    int c = s.Corners[i + (mirrored ? 2 - k : k)];
                    if (!number.TryGetValue(c, out ushort n)) { number[c] = n = (ushort)points.Count; points.Add(at[c]); }
                    corners.Add(n);
                }
            }
            Cut();
            void Cut()
            {
                if (corners.Count > 0) _pieces.Add((building, s.Surface, points.ToArray(), corners.ToArray()));
                number.Clear(); points.Clear(); corners.Clear();
            }
        }
        if (low.X > high.X) low = high = placed.Translation;
        var ahead = Vector3.TransformNormal(Vector3.UnitZ, placed);
        _buildings.Add(new(name, kind, type, "", false, placed.Translation, MathF.Atan2(ahead.X, ahead.Z) * 180 / MathF.PI, high - low, when));
    }

    public void Write(string path)
    {
        if (_pieces.Count == 0) throw new InvalidDataException($"level {Head.Name} has nothing solid in it");
        // A piece belongs to the square of its own middle, so a model of any length is spread over the squares it crosses.
        var middle = _pieces.ConvertAll(p => { Vector3 low = p.points[0], high = low; foreach (var q in p.points) { low = Vector3.Min(low, q); high = Vector3.Max(high, q); } return (low + high) / 2; });
        int Square(float v) => (int)MathF.Floor(v / _square);
        int x0 = middle.Min(m => Square(m.X)), z0 = middle.Min(m => Square(m.Z)), x1 = middle.Max(m => Square(m.X)), z1 = middle.Max(m => Square(m.Z));
        (Head.X, Head.Z, Head.Cell, Head.DistrictCells, Head.DistrictsX, Head.DistrictsZ) = (x0 * _square, z0 * _square, _square, 1, x1 - x0 + 1, z1 - z0 + 1);
        Head.Buildings = _buildings.ToArray();
        var by = new List<int>[Head.DistrictsX * Head.DistrictsZ];
        for (int i = 0; i < by.Length; i++) by[i] = [];
        for (int i = 0; i < _pieces.Count; i++) by[(Square(middle[i].Z) - z0) * Head.DistrictsX + Square(middle[i].X) - x0].Add(i);
        Level.Write(path, Head, i => new District
        {
            // no ground: the models are all there is to stand on
            Pieces = by[i].Count, Vertices = by[i].Sum(p => _pieces[p].points.Length), Triangles = by[i].Sum(p => _pieces[p].corners.Length / 3),
            Piece = by[i].Select(p => new Piece { Building = _pieces[p].building, Surface = _pieces[p].surface, Flags = Piece.Solid, Vertices = (ushort)_pieces[p].points.Length, Triangles = checked((ushort)(_pieces[p].corners.Length / 3)) }).ToArray(),
            Vertex = by[i].SelectMany(p => _pieces[p].points).ToArray(), Corner = by[i].SelectMany(p => _pieces[p].corners).ToArray(),
        });
    }
}
