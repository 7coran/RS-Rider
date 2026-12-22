using System.Numerics;

namespace Sapien.Online;

/// <summary>
/// One server's land where a place is cut in two directions, as streets cut a city: a rectangle that may reach on without end. All plots of a place
/// are cut along the same two directions, square to each other.
/// </summary>
/// <param name="Along">The direction, of length 1, in which <paramref name="From"/> X to <paramref name="To"/> X is measured, from the world's middle; Y is measured to the left of it.</param>
public readonly record struct Plot(Vector2 Along, Vector2 From, Vector2 To)
{
    /// <summary>Metres from a place to this land; 0 on it.</summary>
    public float Off(Vector3 p)
    {
        var at = new Vector2(p.X * Along.X + p.Z * Along.Y, p.Z * Along.X - p.X * Along.Y);
        return Vector2.Max(Vector2.Max(From - at, at - To), Vector2.Zero).Length();
    }

    /// <summary>For <see cref="Host.Beside"/>: on the neighbour's land, how far from ours; elsewhere, below 0, how far from theirs.</summary>
    public static float Beyond(in Plot ours, in Plot theirs, Vector3 p) => theirs.Off(p) is var off and > 0f ? -off : ours.Off(p);

    /// <summary>The land between the cuts, in both directions; the cuts in rising order. Place 0 is before the first one.</summary>
    public static Plot Of(Vector2 along, ReadOnlySpan<float> cuts, ReadOnlySpan<float> across, int x, int y) => new(along,
        new(x == 0 ? float.NegativeInfinity : cuts[x - 1], y == 0 ? float.NegativeInfinity : across[y - 1]),
        new(x == cuts.Length ? float.PositiveInfinity : cuts[x], y == across.Length ? float.PositiveInfinity : across[y]));
}
