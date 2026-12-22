using System.Numerics;
using Sapien.Engine;
using Sapien.World;

namespace Sapien.Game;

/// <summary>All that moves in the city besides its people: doors, boats, animals. One line in <see cref="GameRun"/>.</summary>
static class TownScenery
{
    public static Action<double, double, Vector3, float>? Of(TownCrowd? crowd, ISolids solids, float? river, Boxes boxes, (uint planks, uint sails, uint trim) wood, uint dark, uint pale, People people, Looks looks, string packs)
    {
        if (crowd == null) return null;
        var city = crowd.Life.Data;
        float water = river ?? -1000f;
        var doors = crowd.Doors = new(city, solids, wood.trim, wood.planks, dark);
        var beasts = new TownBeasts(city, people, solids, packs, boxes, dark, pale, wood.trim);
        var boats = PracticeGround.Vehicles(solids) is { } vehicles ? new TownBoats(vehicles, boxes, people, looks, wood.planks) { Beasts = beasts } : null;
        var animals = new TownAnimals(city, crowd, doors, beasts, boxes, water, dark, pale);
        var work = new TownWork(crowd, boxes, wood.planks, dark, pale);
        return (shown, own, feet, dt) =>
        {
            float hour = (float)City.CityClock.Hour((int)shown);
            beasts.Frame(hour, feet, dt);
            doors.Frame(boxes, feet, dt);
            boats?.Frame(own, feet, dt);
            animals.Frame(hour, feet, dt);
            work.Frame();
        };
    }
}
