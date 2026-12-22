using System.Numerics;
using Sapien.Combat;
using Sapien.Dungeon;
using Sapien.Loot;
using Sapien.Mobs;
using Sapien.Zone;

namespace Sapien.Game;

/// <summary>
/// The extraction dungeon on a server: its run (<see cref="RaidZone"/>), its creatures (<see cref="FoeGround"/>) and what passes between
/// them: who is inside and how well they show, doors, lamps, what a night is like and what the dead leave behind.
/// </summary>
sealed class Underworld : IFoePlace
{
    /// <summary>Within how many metres somebody notices a lamp go out.</summary>
    const float LampNoticed = 14f;

    readonly DungeonPlace _place;
    readonly TwoGrounds _solids;
    bool _roll;
    ulong _out;

    public readonly RaidZone Zone;
    public readonly FoeGround Ground;
    /// <summary>Its creatures, once their ways through the run's arrangement have been worked out (a second or so).</summary>
    public FoeStage? Foes => Ground.Foes;
    /// <summary>No creatures at all: for a script that only wants to walk.</summary>
    public bool Quiet;

    public Underworld(DungeonPlace place, TwoGrounds solids, Fight fight, ulong seed, bool nights = true)
    {
        (_place, _solids) = (place, solids);
        Ground = new(fight, this, solids.Below, DungeonPlace.Origin, seed);
        Zone = new RaidZone(place.Layout, fight, seed, nights) { Began = () => _roll = true, Arranged = Arrange, Noise = (who, at, carries) => Ground.Hear(Ground.SeatOf(who?.Body), at, carries) };
        Arrange(Zone.Arrangement());
        solids.Follow(in Zone.Scene, 0);
        fight.Struck += (by, a, b, radius, damage) => Zone.Struck(by?.Goods?.Raid, a, b, radius, damage);
    }

    void Arrange(int[] numbers) => Ground.Arrange(_place.Plan.Arranged(numbers));

    /// <summary>The body of a creature, by its number on the stage.</summary>
    public Body? BodyOf(int foe) => Ground.BodyOf(foe);

    // ---------------------------------------------------------------- what its creatures are told

    /// <summary>Their part in the run, if they are on it.</summary>
    Raider? Inside(Body who) => who.Goods?.Raid is { Mine.Inside: true } raid && Zone.Raiders.Contains(raid) ? raid : null;

    void IFoePlace.Visitors(List<Body> into) { foreach (var r in Zone.Raiders) if (Inside(r.Body) == r) into.Add(r.Body); }
    FoeGuest IFoePlace.Of(Body who) => Inside(who) is { } r ? new() { Here = !r.Riding, Friend = r.PassesForCrew, Lantern = r.Mine.Lantern, Loud = r.StepsCarry } : default;
    bool IFoePlace.Holds(Vector3 at) => at.Y < DungeonPlace.Ceiling;
    float IFoePlace.Light(Vector3 at, ReadOnlySpan<Vector3> lanterns) => _place.Layout.Exposure(at, in Zone.Scene, lanterns, _solids);
    bool IFoePlace.Turned(Body by) => by.Goods!.Raid.Turns();
    bool IFoePlace.Tells(Body who) => who.Goods?.Raid is { Mine.Inside: true };
    void IFoePlace.Died(Body creature, MobKind kind, Vector3 at) => Zone.Drop(creature.Worth == LootSource.Boss ? RaidSource.Guardian : RaidSource.Creature, at, kind);

    // ---------------------------------------------------------------- a tick

    /// <summary>After the players and what they own, before the fight is settled.</summary>
    public void Step(int tick)
    {
        Zone.Step(tick);
        _solids.Follow(in Zone.Scene, tick);
        if (Ground.Arrived()) _roll = Zone.PlayersInside > 0;
        if (Foes == null) return;
        Ground.See(tick);
        Lamps();
        for (int i = 0; i < _place.Layout.Doors.Length; i++) Foes.Door(i, Zone.Scene.IsOpen(i, tick));
        if (_roll) { _roll = false; if (!Quiet) Roll(tick); }
        if (Zone.PlayersInside == 0 && Ground.Count == 0) return;      // nobody there, nobody to see it
        Ground.Step(tick);
    }

    void Roll(int tick)
    {
        Ground.Clear();
        var night = NightRules.Of(Zone.Scene.Night);
        var d = Foes!.Director;
        (d.Smuggling, d.Stirring, d.Waiting, d.Seconds) = (night.Smugglers, night.Dead, night.Wait, _place.Layout.Seconds * night.Time);
        Foes.Roll(tick);
    }

    /// <summary>Lamps that go out are noticed by whoever is near: the click of the cord, then the dark.</summary>
    void Lamps()
    {
        ulong went = Zone.Scene.Out & ~_out;
        _out = Zone.Scene.Out;
        if (Zone.PlayersInside == 0) return;
        for (int i = 0; went != 0 && i < _place.Layout.Cords.Length; i++)
        {
            if ((went >> i & 1) == 0) continue;
            foreach (var r in Zone.Raiders)
                if (Ground.SeatOf(r.Body) is >= 0 and var seat && Vector3.DistanceSquared(r.Body.Feet, _place.Layout.Cords[i].at) < 16f) { Ground.Hear(seat, r.Body.Feet, LampNoticed); break; }
        }
    }

    /// <summary>Whether the ground there is under water.</summary>
    public bool IsWater(Vector3 feet) => feet.Y < DungeonPlace.Origin.Y / 2 && Foes?.World.Nav is { } nav && nav.At(feet - DungeonPlace.Origin) is >= 0 and var at && nav.Rects[at].Water;
}
