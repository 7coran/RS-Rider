using Sapien.Core;

namespace Sapien.Engine;

/// <summary>
/// What stands in the way of the lamps that never move, worked out ahead (<see cref="SettledBake.Around"/>): how far each one's light gets, in every direction. Without it a street
/// lantern shines through the houses, and on the far side the edges of the stones glow. A lamp that has a place in here says so with <see cref="Mark"/>.
/// </summary>
sealed class LampShades
{
    /// <summary>Directions across one lamp's square; and how near to it nothing throws a shade, in metres.</summary>
    public const int Side = 256; public const float Own = 0.1f;
    public required float Range; public required int Count; public required byte[] Far;
    sealed record About(int Version, int Side, int Count, float Range);

    public static void Write(string file, byte[] far, int count, float range) => Pack.Write(file, [("about", Notes.Bytes(new About(1, Side, count, range))), ("far", far)]);
    /// <summary>Null when there is none, or it was made for other lamps.</summary>
    public static LampShades? Open(string file, int count)
    {
        if (!File.Exists(file)) return null; using var p = Pack.Open(file, out string? why); if (p == null) { Log.Warn($"{file}: {why}"); return null; }
        var a = p.Note<About>(); if ((a.Version, a.Side, a.Count) != (1, Side, count)) { Log.Warn($"{file} was made for other lamps: work it out again"); return null; }
        return new() { Range = a.Range, Count = a.Count, Far = p.Read("far").ToArray() };
    }
    /// <summary>For Lamp.Closest: the lamp's number, below nothing (ClosestOf in common.glsl).</summary>
    public static float Mark(int number) => -1 - number;
}
