namespace Sapien.Sound;

/// <summary>
/// What a room of the undercroft sounds of when nobody is in it. Never a step, a voice or a door: in an extraction
/// dungeon those are always real. Files: Blender/sound/places.py. Rooms that are another place from run to run
/// (Blender/envpipe/raid/scenes.py) have a bed for each arrangement.
/// </summary>
public static class RoomSounds
{
    static readonly (string kind, string[] rooms)[] Kinds =
    {
        ("RoomSettle", new[] { "Charnel", "Pauper's pit", "Plague crypt", "First dead", "Catacomb" }),
        ("RoomRun", new[] { "Quay", "Sluice hall", "Old mill", "Drains", "Pump house" }),
        ("RoomPool", new[] { "Cistern", "Drowned chapel", "Eel ponds", "Baths", "Washing hall", "Tannery" }),
        ("RoomTimber", new[] { "Winch house", "Ropewalk", "Timber store", "Coffin makers", "Boat shed", "Rope store", "Granary", "Lodge" }),
        ("RoomEmbers", new[] { "Kiln", "Foundry", "Glassworks", "Kitchens" }),
        ("RoomDraught", new[] { "Porch", "Lower church", "Cloister", "Yard", "Bell pits", "Coffin lift" }),
        ("RoomDeep", new[] { "Sunken street", "Forum", "Arena", "Temple" }),
    };

    /// <summary>The single sound now and then of each arrangement, from 1.</summary>
    static readonly (string room, string?[] singles)[] Changing =
    {
        ("Library", new[] { "OnePage", "OneCreak", "OneCreak", "OneEmber" }),   // reading room, stacks, fallen row, burnt out
        ("Cistern", new[] { "OneDrop", "OneCreak", "OneEmber", "OneDrop" }),    // still water, landing, silted up, settling tanks
        ("Foundry", new[] { "OneEmber", null, "OneCreak", "OneEmber" }),        // furnace lit, twenty-one bells, fallen bell, slag
        ("Refectory", new[] { null, "OneEmber", null, "OneCreak" }),            // feast, barricade, sick hall, tree through the vault
    };

    static readonly Dictionary<(string, int), (string bed, string? single)> All = Build();

    static Dictionary<(string, int), (string, string?)> Build()
    {
        var all = new Dictionary<(string, int), (string, string?)>();
        foreach ((string kind, string[] rooms) in Kinds)
            foreach (string room in rooms)
                all[(room, 0)] = (kind, kind switch { "RoomPool" or "RoomRun" => "OneDrop", "RoomTimber" => "OneCreak", "RoomEmbers" => "OneEmber", _ => null });
        foreach ((string room, string?[] singles) in Changing)
            for (int i = 0; i < singles.Length; i++) all[(room, i + 1)] = ("Room" + room + (i + 1), singles[i]);
        return all;
    }

    /// <param name="number">The arrangement this run gave the room, from 1; a room with only one kind of sound ignores it.</param>
    public static (string bed, string? single) Of(string room, int number) =>
        All.TryGetValue((room, number), out (string, string?) own) || All.TryGetValue((room, 0), out own) ? own : ("RoomDrip", "OneDrop");

    public static IEnumerable<string> Names
    {
        get
        {
            foreach ((string bed, string? single) in All.Values) { yield return bed; if (single != null) yield return single; }
            yield return "RoomDrip";
        }
    }
}

/// <summary>Plays the room the listener is in and glides over when they enter another.</summary>
public sealed class RoomBeds
{
    const float Glide = 1f / 1.6f;

    readonly SoundEngine _sound;
    string? _now, _old, _single;
    float _loud, _oldLoud, _wait = 6f;
    uint _dice = 88172645u;

    public RoomBeds(SoundEngine sound) => _sound = sound;

    /// <summary>Once a frame.</summary>
    /// <param name="room">The room by the plan's name; null outside any: then nothing is heard.</param>
    public void Frame(string? room, int number, float dt)
    {
        string? want = null;
        if (room != null) (want, _single) = RoomSounds.Of(room, number);
        if (want != _now)
        {
            // Back before the old one had faded: go on with it. A third room waits until one of the two is silent.
            if (want == _old) { (_now, _old) = (_old, _now); (_loud, _oldLoud) = (_oldLoud, _loud); }
            else if (_oldLoud <= 0f) { _old = _now; _oldLoud = _loud; _now = want; _loud = 0f; }
        }
        _loud = Math.Min(1f, _loud + dt * Glide);
        _oldLoud = Math.Max(0f, _oldLoud - dt * Glide);
        if (_now != null) _sound.Bed(_now, _loud);
        if (_old != null && _oldLoud > 0f) _sound.Bed(_old, _oldLoud);

        if (_single == null || room == null || (_wait -= dt) > 0f) return;
        _wait = 5f + 11f * Dice();
        float turn = Dice() * MathF.Tau, far = 5f + 9f * Dice();
        _sound.At(_single, _sound.Ear + new System.Numerics.Vector3(MathF.Cos(turn) * far, 1f + 3f * Dice(), MathF.Sin(turn) * far));
    }

    float Dice() { _dice ^= _dice << 13; _dice ^= _dice >> 17; _dice ^= _dice << 5; return (_dice >> 8) * (1f / (1 << 24)); }
}
