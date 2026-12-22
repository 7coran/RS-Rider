using System.Numerics;
using Sapien.Combat;
using Sapien.Player;

namespace Sapien.Online;

/// <summary>
/// Ground where not knowing who is behind the next wall is the game. Whoever stands there is in nobody's packs, and a player is told of them
/// only when they are near enough to be heard, could be seen from there or around the next corner in a moment, or are of their party or their own beasts.
/// So no changed program can show the others through walls.
/// </summary>
public sealed partial class Host
{
    /// <summary>All ground below this height is secret; nowhere until it is set.</summary>
    public float SecretBelow { get; init; } = float.NegativeInfinity;

    /// <summary>Metres within which somebody is told of through walls: as far as steps are heard.</summary>
    const float StepsHeard = 25f;
    /// <summary>Ticks for which somebody who went out of sight is still told of.</summary>
    const int Remembered = 60;
    /// <summary>Seconds a player may run on before the server's next look, with the time on the line there and back.</summary>
    const float Ahead = 0.35f;

    readonly bool[] _deep;
    /// <summary>Everybody who stands on secret ground.</summary>
    readonly List<int> _deepNow = [];

    /// <summary>What this player may not know is taken out of <paramref name="key"/>; gives how many.</summary>
    int Veil(Guest g, int count, float[] key)
    {
        int me = SpotOf(g.Body.Id);
        bool below = _deep[me];
        int gone = 0;
        var seen = below ? g.LastInSight ??= new int[_most] : null;
        Span<Vector3> eyes = stackalloc Vector3[4];
        if (below) Eyes(g.Body, eyes);
        foreach (int spot in _deepNow)
        {
            if (spot >= count || float.IsPositiveInfinity(key[spot]) || spot == me || _who[spot] is not { } who || who.Mind is Thralls.Thrall t && t.Owner == g.Body) continue;
            if (below && (Vector3.DistanceSquared(_feet[spot], g.Body.Feet) < StepsHeard * StepsHeard || Sees(eyes, who))) { seen![spot] = Tick; continue; }
            if (below && seen![spot] != 0 && Tick - seen[spot] < Remembered) continue;
            key[spot] = float.PositiveInfinity;
            gone++;
        }
        return gone;
    }

    /// <summary>From where they look now, a step to either side, and where they will be soon.</summary>
    void Eyes(Body me, Span<Vector3> eyes)
    {
        var head = me.Feet + Vector3.UnitY * PlayerSim.HeadHeight;
        ref var m = ref me.Seat.State.Motor;
        var side = Maths.Turn(m.ViewYaw, Vector3.UnitX);
        eyes[0] = head;
        eyes[1] = Until(head, side * 1.2f);
        eyes[2] = Until(head, side * -1.2f);
        eyes[3] = Until(head, m.Velocity * Ahead);
    }

    /// <summary>As far that way as there is no wall.</summary>
    Vector3 Until(Vector3 from, Vector3 way)
    {
        float far = way.Length();
        if (far < 0.05f) return from;
        way /= far;
        return Fight.Solids.Ray(from, way, far, out var wall) ? from + way * MathF.Max(0f, wall.Far - 0.1f) : from + way * far;
    }

    /// <summary>
    /// From where they stand now every time, from the places beside and ahead in turn: with all of it at once a dozen runners cost as much as
    /// half a thousand people in the city. Whoever is in plain sight is found at once, whoever is about to be within three looks.
    /// </summary>
    bool Sees(ReadOnlySpan<Vector3> eyes, Body who)
    {
        int turn = Tick / Rounds + who.Id;
        var middle = who.Centre;
        var head = middle + Vector3.UnitY * 0.7f;
        if (Fight.Clear(eyes[0], middle) || Fight.Clear(eyes[0], head)) return true;
        var to = middle - eyes[0];
        var side = new Vector3(to.Z, 0f, -to.X);
        side *= ((turn & 1) == 0 ? 0.5f : -0.5f) / MathF.Max(0.1f, side.Length());
        var other = eyes[1 + turn % (eyes.Length - 1)];
        return Fight.Clear(eyes[0], middle + side) || Fight.Clear(other, middle) || Fight.Clear(other, middle + _velocity[SpotOf(who.Id)] * Ahead);
    }
}
