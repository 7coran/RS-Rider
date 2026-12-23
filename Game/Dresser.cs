using System.Numerics;
using Sapien.Core;
using Sapien.Engine;
using Sapien.Motion;

namespace Rider.Game;

/// <summary>
/// Dresses our own people while the game runs. A body (Content/models/people/rider_m.pack and the folder beside it) is made of pieces, one a slot, on the same named bones; a piece of gear stands in for the piece
/// of its slot, so nothing has to be hidden under anything. All pieces are read once, at the start: what somebody wears is then only a list of them, and changes from one frame to the next.
/// </summary>
sealed class Dresser(People people, Scene scene)
{
    public static readonly string[] Slots = ["hair", "helm", "top", "legs", "hands", "shoes", "cape", "weapon", "back"];
    sealed record Part(Shape Shape, uint Material, int Metal, uint Levels);
    readonly string _packs = Path.Combine(AppContext.BaseDirectory, "Content", "models"); readonly Dictionary<string, PersonModel> _bodies = [], _worn = []; readonly Dictionary<string, Part[]?> _pieces = []; readonly Dictionary<(uint, uint), uint> _tinted = [];

    public static bool Has(string body) => File.Exists(Path.Combine(AppContext.BaseDirectory, "Content", "models", "people", body + ".pack"));

    PersonModel Body(string body) => _bodies.TryGetValue(body, out var b) ? b : _bodies[body] = people.Race(_packs, body);

    /// <summary>A piece on a body: gear/NAME/BODY.pack where each body has its own, gear/NAME.pack where one fits all, or one of the body's own.</summary>
    Part[]? Piece(string body, string name)
    {
        string key = body + "|" + name; if (_pieces.TryGetValue(key, out var known)) return known;
        string? file = new[] { $"{_packs}/people/{(name == body ? body : body + "/" + name)}.pack", $"{_packs}/gear/{name}/{body}.pack", $"{_packs}/gear/{name}.pack" }.FirstOrDefault(File.Exists);
        if (file == null) return _pieces[key] = null;
        var on = Body(body); using var pack = Pack.Open(file, out string? why) ?? throw new InvalidDataException($"{file}: {why}"); var model = new Model(pack); var to = BoneNote.On(model.About.Bones, on.Made.Find); var all = new List<Part>();
        var materials = model.About.Materials.Select(m => scene.MadeMaterial(m, _packs)).ToArray();
        for (int k = 0; k < model.About.Parts.Length; k++)
        {
            var note = model.About.Parts[k];
            // at each step of the body's ladder the coarsest level of this that errs no more
            for (int l = 0; l < note.Errors.Length; l++)
            {
                uint seen = 0; for (int s = 0; s < on.Steps; s++) if (People.Nearest(note.Errors, on.Errors[s]) == l) seen |= 1u << s;
                if (seen != 0 && model.Step(note.Errors.Length - 1 - l)[k] is { Cuts.Length: > 0 } level) all.Add(new(scene.Hung(level, null, to), level.Colour.Length > 0 ? scene.Coloured(materials[note.Material]) : materials[note.Material], model.About.Materials[note.Material].Name switch { "tier" => 1, "tier_trim" => 2, _ => 0 }, seen));
            }
        }
        return _pieces[key] = [.. all];
    }
    /// <summary>Reads a piece ahead of time: after the first picture nothing more can be read.</summary>
    public bool Ready(string body, string piece) => Piece(body, piece) != null;

    /// <summary>Somebody in these pieces, each with the metal of its tier.</summary>
    public PersonModel Wearing(string body, params (string Piece, int Tier)[] what)
    {
        string key = body + string.Concat(what.Select(w => "|" + w.Piece + w.Tier)); if (_worn.TryGetValue(key, out var made)) return made;
        var b = Body(body); made = new() { Made = b.Made, Far = b.Far, FirstFrame = b.FirstFrame, Detail = b.Detail, Errors = b.Errors, InHand = b.InHand, Steps = b.Steps };
        foreach (var (piece, tier) in what.Prepend((body, 0))) foreach (var p in Piece(body, piece) ?? []) made.Parts.Add((p.Shape, p.Metal > 0 ? Things.Of(scene)!.Metal(tier, p.Metal - 1) : p.Material, p.Levels));
        return _worn[key] = made;
    }
    /// <summary>Room for the fullest dress there can be; before <see cref="People.Ready"/>.</summary>
    public void Room(int parts) { if (_bodies.Count == 0) return; var most = new PersonModel { Made = _bodies.Values.First().Made }; for (int i = 0; i < parts; i++) most.Parts.Add(default); people.Models.Add(most); }
}
