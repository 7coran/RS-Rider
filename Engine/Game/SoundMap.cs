using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Dungeon;
using Sapien.Interface;
using Sapien.Senses;

namespace Sapien.Game;

/// <summary>
/// Sound Map: gunfire and quick steps nearby as marks on the compass. It says which way and nothing else, only of what this player could
/// have heard, and never of the own party. Walking slowly makes no mark.
/// </summary>
sealed class SoundMap
{
    /// <summary>Slower than this over the ground is quiet (m/s).</summary>
    const float Quiet = 4f;

    struct Heard { public int Who; public Vector3 At; public bool Shot; public int Until; }
    readonly List<Heard> _heard = new();

    public static bool Knows(OwnPlayer me) => me.Kit.Loadout.HasPassive(SkillIds.SoundMap);

    void Put(OwnPlayer me, int who, Vector3 at, bool shot)
    {
        var way = at - me.Feet;
        if (who == me.Id || SenseRules.SoundDistance(way.X, way.Y, way.Z) > SenseRules.SoundMapReach) return;
        int until = me.Tick + SenseRules.Ticks(SenseRules.SoundMapSeconds);
        for (int i = 0; i < _heard.Count; i++)
        {
            if (_heard[i].Who != who) continue;
            // a step does not cover up the shot before it
            if (shot || !_heard[i].Shot || _heard[i].Until <= me.Tick) _heard[i] = new() { Who = who, At = at, Shot = shot, Until = until };
            return;
        }
        _heard.Add(new() { Who = who, At = at, Shot = shot, Until = until });
    }

    /// <summary>Something happened: was it a gun?</summary>
    public void Hear(in Note n, OwnPlayer me, List<BodyNews> others)
    {
        if (n.Kind != NoteKind.Round || !Knows(me)) return;
        foreach (var o in others) if (o.Id == n.By) { Put(me, o.Id, o.Feet, true); return; }
    }

    /// <summary>Marks for the compass, after a look at who runs about.</summary>
    /// <param name="friend">Whose noise is nothing to be told of.</param>
    public void Mark(OwnPlayer me, List<BodyNews> others, Func<int, bool> friend, List<CompassMark> marks)
    {
        if (!Knows(me)) { _heard.Clear(); return; }
        foreach (var o in others)
            if (!o.Dead && o.Grounded && (o.Side == Side.Monsters || o.Kind == BodyKind.Person) && new Vector2(o.Velocity.X, o.Velocity.Z).LengthSquared() > Quiet * Quiet) Put(me, o.Id, o.Feet, false);
        for (int i = _heard.Count - 1; i >= 0; i--)
        {
            var h = _heard[i];
            if (h.Until <= me.Tick || friend(h.Who)) { _heard.RemoveAt(i); continue; }
            var way = h.At - me.Feet;
            marks.Add(new() { Way = SenseRules.Sixteenth(way.X, way.Z) * 22.5f, Tint = h.Shot ? 0xFF6A4CFF : 0xD9D4C8FF, Icon = h.Shot ? MapIcon.Shot : MapIcon.Step });
        }
    }
}
