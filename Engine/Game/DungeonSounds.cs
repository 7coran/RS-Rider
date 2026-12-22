using System.Numerics;
using Sapien.Dungeon;
using Sapien.Loot;
using Sapien.Sound;

namespace Sapien.Game;

/// <summary>
/// The extraction dungeon as this player hears it: the room they stand in, and what anybody inside did to
/// doors, lamps and bells. Everything but a room's bed comes from where it happened, and nothing is made up: a door is always somebody.
/// Its creatures are heard through <see cref="CreatureSounds"/>.
/// </summary>
sealed class DungeonSounds
{
    static readonly float[] Tolls = [300f, 120f, 45f];
    static readonly string[] Alarms = ["Bats", "Chains", "Bones"];

    readonly SoundEngine _sound;
    readonly RoomBeds _rooms;
    bool _inside;
    int _opened, _startled, _rung, _hand, _tolled, _seed;
    ulong _out;
    BrokenBits _broken;

    public readonly Task Loading;

    public DungeonSounds(SoundEngine sound)
    {
        (_sound, _rooms) = (sound, new(sound));
        Loading = sound.Load(RoomSounds.Names);
    }

    /// <summary>Every frame, up in the city too: the room fades out behind whoever leaves.</summary>
    public void Frame(DungeonView deep, Vector3 feet, int tick, float dt)
    {
        var layout = deep.Layout;
        int room = deep.Below ? layout.RoomAt(feet + Vector3.UnitY) : -1;
        _rooms.Frame(room >= 0 ? layout.RoomName(room) : null, room >= 0 ? layout.ArrangementOf(deep.Run.Seed, room) : 0, dt);
        if (!deep.Below) { _inside = false; return; }
        World(layout, in deep.Run, feet, tick);
    }

    void World(RaidLayout layout, in RaidScene run, Vector3 feet, int tick)
    {
        int opened = 0, tolled = 0;
        for (int i = 0; i < layout.Doors.Length; i++) if (run.IsOpen(i, tick)) opened |= 1 << i;
        float left = run.Left(layout, tick);
        while (tolled < Tolls.Length && left <= Tolls[tolled]) tolled++;

        // what was so before this player came in is not news
        if (_inside && run.Seed == _seed)
        {
            for (int i = 0; i < layout.Doors.Length; i++) if ((opened & ~_opened & 1 << i) != 0) _sound.At("Gate", layout.Doors[i].At + Vector3.UnitY);
            for (int i = 0; i < layout.Cords.Length; i++)
                if (((run.Out ^ _out) >> i & 1) != 0) _sound.At((run.Out >> i & 1) != 0 ? "LampOut" : "LampLit", layout.Cords[i].at + Vector3.UnitY * 2f);
            for (int w = 0; w < BrokenBits.Words; w++)
                for (ulong now = run.Broken[w] & ~_broken[w]; now != 0; now &= now - 1)
                    if (w * 64 + BitOperations.TrailingZeroCount(now) is var i && i < layout.Breakables.Length)
                        _sound.At(layout.Breakables[i].Of switch { RaidLayout.Stuff.Wood => "BreakWood", RaidLayout.Stuff.Clay => "BreakClay", _ => "LandMetal" }, layout.Breakables[i].Middle);
            if (run.StartledTick != _startled && run.StartledTick != 0 && (uint)run.Startled < (uint)layout.Startles.Length)
            {
                var s = layout.Startles[run.Startled];
                if ((uint)s.What < (uint)Alarms.Length) _sound.At(Alarms[(int)s.What], s.At);
            }
            if (run.RungTick != _rung && run.RungTick != 0 && (uint)run.RungExit < (uint)layout.Exits.Length) _sound.At("LiftBell", layout.Exits[run.RungExit].At + Vector3.UnitY * 2.5f);
            if (tolled > _tolled || run.HandTick != _hand && run.HandTick != 0 && run.HandWord != HandWord.Carried) _sound.Own("Toll");
        }
        _broken = run.Broken;
        (_inside, _seed, _opened, _out, _startled, _rung, _hand, _tolled) = (true, run.Seed, opened, run.Out, run.StartledTick, run.RungTick, run.HandTick, tolled);

        if (layout.Lever is { } lever && run.LeverRuns(tick)) _sound.Hold("Winch", lever + Vector3.UnitY);
        if (float.IsFinite(left) && RaidLight.Tide(left, 1f - Math.Clamp((feet.Y - layout.Low.Y) / MathF.Max(1f, layout.High.Y - layout.Low.Y), 0f, 1f)) is > 0.01f and var tide) _sound.Bed("Tide", tide);
    }
}
