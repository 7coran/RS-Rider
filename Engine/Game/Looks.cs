using Sapien.Engine;
using Sapien.Loot;
using Sapien.Online;
using Sapien.Player;
using Sapien.Sound;

namespace Sapien.Game;

/// <summary>
/// Which body somebody has: the race and sex the server says a player is, and any by their number for those of whom nothing is said and for the
/// town's people. Without packed races everybody is the armoured knight. What they wear comes from the wardrobe, by the sets the server tells.
/// </summary>
sealed class Looks : IDisposable
{
    readonly PersonModel[] _any;
    readonly (PlayRace race, bool woman)[] _kinds = [];
    readonly PersonModel?[] _races = new PersonModel?[(int)PlayRace.Count * 2];
    /// <summary>The armour that can be tried on while a character is made.</summary>
    const string TryOn = "paladin";

    readonly Wardrobe? _wardrobe;
    readonly Clothes? _always;
    /// <summary>For each armour set its number in the wardrobe, -1 while nobody has made it.</summary>
    readonly int[] _sets = [];
    readonly string _folder;

    /// <param name="race">For trying things out: only these, whatever anybody says: redorc_m,starborn_f or knight.</param>
    public Looks(Gpu gpu, Scene scene, People people, string data, string packs, string? race, string? wear)
    {
        string folder = _folder = Path.Combine(packs, "people");
        string[] all = Directory.Exists(folder) ? [.. Directory.GetFiles(folder, "*.pack").Select(f => Path.GetFileNameWithoutExtension(f)!).Where(n => n.EndsWith("_f") || n.EndsWith("_m")).Order()] : [];
        if (all.Length == 0 || race == "knight") { _any = [people.Knight(Path.Combine(data, "kit", "char_bone_new_one"))]; return; }
        if (race != null) all = race.Split(',');
        _any = [.. all.Select(n => people.Bare(packs, n))];
        people.Wardrobe = _wardrobe = new(gpu, scene, packs, all.Zip(_any), 600L << 20) { Named = (kind, number) => Pieces.File((PieceKind)kind, number) };
        _sets = [.. Enumerable.Range(0, (int)ArmourSet.Count).Select(s => _wardrobe.Set(((ArmourSet)s).ToString().ToLowerInvariant()))];
        if (wear != null)
        {
            // gear/paladin/torso,gear/paladin/legs or a whole set: gear/paladin
            var c = new Clothes();
            foreach (string w in wear.Split(','))
                if (w.Split('/') is [_, var set, ..] parts)
                    for (int slot = 0; slot < Wardrobe.Slots.Length; slot++) if (parts.Length < 3 || parts[2] == Wardrobe.Slots[slot]) c = c.With(slot, _wardrobe.Set(set));
            _always = c;
        }
        _kinds = [.. all.Select(RaceSounds.Of)];
        if (race != null) return;
        for (int i = 0; i < all.Length; i++)
            if (_kinds[i] is (not PlayRace.None and var r, var woman))
                _races[(int)r * 2 + (woman ? 1 : 0)] = _any[i];
    }

    /// <summary>What somebody wears and which hair, beard and horns they picked, for the wardrobe. A set's cape and back come with its chest piece.</summary>
    public Clothes Of(in Outfit wears, in Figure.Four picks)
    {
        if (_always is { } trial) return trial with { Picks = Bits(in picks) };
        var c = new Clothes(0, Bits(in picks));
        Put(0, GearSlot.Head, in wears); Put(1, GearSlot.Shoulders, in wears); Put(2, GearSlot.Chest, in wears); Put(3, GearSlot.Arms, in wears);
        Put(4, GearSlot.Legs, in wears); Put(5, GearSlot.Boots, in wears); Put(6, GearSlot.Chest, in wears); Put(7, GearSlot.Chest, in wears);
        return c;

        void Put(int slot, GearSlot from, in Outfit wears) { if (wears.Set(from) is var set && set < ArmourSet.Count && (int)set < _sets.Length) c = c.With(slot, _sets[(int)set]); }
    }

    /// <summary>The set to try on while a character is made, or nothing on.</summary>
    public Clothes Trying(bool armoured, in Figure.Four picks)
    {
        var c = new Clothes(0, Bits(in picks));
        if (armoured && _wardrobe?.Set(TryOn) is { } set) for (int slot = 0; slot < Wardrobe.Slots.Length; slot++) c = c.With(slot, set);
        return c;
    }

    /// <summary>Hair, beard and horns for one of the town's people, always the same by their number; every third man is shaven.</summary>
    public Clothes Townsfolk(int id)
    {
        if (_kinds.Length == 0) return default;
        var (race, woman) = _kinds[id % _kinds.Length];
        var picks = new Figure.Four();
        for (int kind = 0; kind < (int)PieceKind.Count; kind++)
        {
            byte[] some = [.. Pieces.For(race, woman, (PieceKind)kind)];
            uint any = (uint)(id * 73856093 ^ (kind + 1) * 19349663);
            any ^= any >> 13; any *= 0x5bd1e995; any ^= any >> 15;
            if (some.Length > 0) picks[kind] = kind == (int)PieceKind.Beard && any % 3 == 0 ? Pieces.Nothing : some[any / 3 % some.Length];
        }
        return Of(new Outfit(), in picks);
    }

    static uint Bits(in Figure.Four picks) => picks[0] | (uint)picks[1] << 8 | (uint)picks[2] << 16 | (uint)picks[3] << 24;

    public void Dispose() => _wardrobe?.Dispose();

    public PersonModel Of(int id) => _any[id % _any.Length];
    /// <summary>The race whose body <see cref="Of(int, byte, bool)"/> gives.</summary>
    public PlayRace Shown(int id, byte race, bool woman) => _kinds.Length == 0 || race < (byte)PlayRace.Count && _races[race * 2 + (woman ? 1 : 0)] != null ? (PlayRace)race : _kinds[id % _kinds.Length].race;
    public PersonModel Of(int id, byte race, bool woman) => race < (byte)PlayRace.Count && _races[race * 2 + (woman ? 1 : 0)] is { } made ? made : Of(id);
    /// <summary>This body's model of a piece is there.</summary>
    public bool Has(in Figure body, PieceKind kind, int number) => File.Exists(Path.Combine(_folder, body.BodyName, Pieces.File(kind, number) + ".pack"));
    /// <summary>There are bodies for both sexes.</summary>
    public bool Has(PlayRace race) => _races[(int)race * 2] != null && _races[(int)race * 2 + 1] != null;
}
