using System.Numerics;
using Sapien.Dungeon;
using Sapien.Engine;
using Sapien.Foes;
using Sapien.Motion;
using Sapien.Zone;

namespace Sapien.Game;

/// <summary>The finished bodies of the dungeon's creatures, for those nearest to the player: each keeps its place among the drawn characters for as long as it is near.</summary>
sealed class FoeBodies
{
    /// <summary>More of them are never drawn at once: far more than one hall holds.</summary>
    public const int Most = 40;

    readonly People _people;
    readonly Dictionary<MobKind, PersonModel[]> _models = [];      // a kind may come in several looks
    readonly int _first;
    readonly int[] _who = new int[Most];
    readonly PersonModel[] _dressed = new PersonModel[Most];
    readonly bool[] _seen = new bool[Most];

    FoeBodies(People people, int first) => (_people, _first) = (people, first);

    /// <summary>A place's data may bring only the kinds that live there: the others are drawn in plain boxes.</summary>
    public static bool Packed(string packs) => FoeRig.All.Values.Any(r => Has(packs, r));
    static bool Has(string packs, FoeRig r) => File.Exists($"{packs}/creatures/{r.Name}.pack");

    /// <summary>Loads them; before <see cref="People.Ready"/>. The characters from <paramref name="first"/> on are theirs.</summary>
    public static FoeBodies Load(People people, string packs, int first)
    {
        var made = new FoeBodies(people, first);
        foreach (var (kind, rig) in FoeRig.All) if (Has(packs, rig))
            made._models[kind] = [.. new[] { "", "_b", "_c" }.Select(look => $"creatures/{rig.Name}{look}").Where((name, i) => i == 0 || File.Exists($"{packs}/{name}.pack")).Select(name => people.Creature(packs, name))];
        int n = 0;      // everybody is somebody from the start, so that the first fight dresses nobody
        foreach (var model in made._models.Values.SelectMany(m => m).Concat(Enumerable.Repeat(made._models.Values.First()[0], Most)).Take(Most)) made._dressed[n++] = model;
        return made;
    }

    /// <summary>After <see cref="People.Ready"/>.</summary>
    public void Dress() { for (int i = 0; i < Most; i++) _people.Dress(_first + i, _dressed[i]); }

    public void Begin() => Array.Clear(_seen);

    /// <returns>False when there is no place left: then it is not drawn.</returns>
    public bool Show(int id, FoeFigure f)
    {
        int place = Array.IndexOf(_who, id);
        if (place < 0)
        {
            if (!_models.TryGetValue(f.Rig.Kind, out var looks)) return false;
            var model = looks[id % looks.Length];
            for (int i = 0; i < Most; i++)
                if (_who[i] == 0 && (place < 0 || _dressed[i] == model && _dressed[place] != model)) place = i;
            if (place < 0) return false;
            _who[place] = id;
            _dressed[place] = model;
            _people.Dress(_first + place, model);
        }
        _seen[place] = true;
        Span<Rows> rows = stackalloc Rows[FoeRig.Bones];
        f.Write(rows);
        _people.Show(_first + place, rows, f.Place, f.Yaw);
        return true;
    }

    /// <summary>Who was not shown since <see cref="Begin"/> gives up its place.</summary>
    public void End()
    {
        for (int i = 0; i < Most; i++)
            if (_who[i] != 0 && !_seen[i]) { _people.Hide(_first + i); _who[i] = 0; }
    }
}
