using System.Numerics;
using Sapien.Core;
using Sapien.Engine;
using Sapien.Motion;

namespace Rider.Game;

/// <summary>
/// Dresses our own people while the game runs. A body (Content/models/people/rider_m.pack and the folder beside it) is made of pieces, one a slot, on the same named bones; a piece of gear stands in for the piece
/// of its slot, so nothing has to be hidden under anything. All pieces are read once, at the start: what somebody wears is then only a list of them, and changes from one frame to the next.
/// </summary>
sealed partial class Dresser(People people, Scene scene)
{
    public static readonly string[] Slots = ["hair", "helm", "top", "legs", "hands", "shoes", "cape", "weapon", "back"];
    /// <summary>Hue: of what the rider chooses a colour for, or -1; Hues: the material in each of those colours.</summary>
    sealed record Part(Shape Shape, uint Material, int Tone, uint Levels, int Hue, uint[] Hues);
    readonly string _packs = Path.Combine(AppContext.BaseDirectory, "Content", "models"); readonly Dictionary<string, PersonModel> _bodies = [], _worn = []; readonly Dictionary<string, Part[]?> _pieces = []; readonly Dictionary<(uint, uint), uint> _tinted = [];

    public static bool Has(string body) => File.Exists(Path.Combine(AppContext.BaseDirectory, "Content", "models", "people", body + ".pack"));

    /// <summary>A material whose colour is chosen, once in each colour; the picture under it is painted in light greys.</summary>
    readonly Dictionary<string, uint[]> _hues = [];
    uint[] InHues(MaterialNote note, int hue, bool coloured) => _hues.TryGetValue(note.ColourMap + note.Name + coloured, out var known) ? known : _hues[note.ColourMap + note.Name + coloured] = Array.ConvertAll(Looks.Hues[hue].Colours, c => InHue(note, c, coloured));
    uint InHue(MaterialNote note, uint c, bool coloured)
    {
        var seen = Scene.Srgb((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f); uint made = scene.MadeMaterial(note with { Colour = [seen.X, seen.Y, seen.Z, note.Colour[3]] }, _packs); return coloured ? scene.Coloured(made) : made;
    }

    PersonModel Body(string body) => _bodies.TryGetValue(body, out var b) ? b : _bodies[body] = people.Race(_packs, body);

    /// <summary>What was read from a file already: everybody stands on the same bones, so one copy of a helmet fits all men on the graphics card.</summary>
    readonly Dictionary<string, uint[]> _known = []; readonly Dictionary<(string File, int Part, int Level), Shape> _hung = [];
    /// <summary>Files as they were read, until all bodies have been dressed at the start: thirteen of them wear the same ones.</summary>
    readonly Dictionary<string, (ModelNote About, Level?[][] Steps)> _read = [];
    (ModelNote About, Level?[][] Steps) Read(string file)
    {
        if (_read.TryGetValue(file, out var known)) return known; using var pack = Pack.Open(file, out string? why) ?? throw new InvalidDataException($"{file}: {why}");
        var model = new Model(pack); return _read[file] = (model.About, [.. Enumerable.Range(0, model.Steps).Select(model.Step)]);
    }
    /// <summary>A piece on a body: gear/NAME/BODY.pack where each body has its own, or that of the man or woman whose joints it stands on (tools/models/locals.py), gear/NAME.pack where one fits all, or one of the body's own.</summary>
    Part[]? Piece(string body, string name)
    {
        string key = body + "|" + name; if (_pieces.TryGetValue(key, out var known)) return known;
        string? file = new[] { $"{_packs}/people/{(name == body ? body : body + "/" + name)}.pack", $"{_packs}/gear/{name}/{body}.pack", $"{_packs}/gear/{name}/{(Guise.Of(body).Woman ? "rider_f" : "rider_m")}.pack", $"{_packs}/gear/{name}.pack" }.FirstOrDefault(File.Exists);
        if (file == null) return _pieces[key] = null;
        var on = Body(body); var model = Read(file); var to = BoneNote.On(model.About.Bones, on.Made.Find); var all = new List<Part>();
        if (!_known.TryGetValue(file, out var materials)) _known[file] = materials = model.About.Materials.Select(m => scene.MadeMaterial(m, _packs)).ToArray();
        for (int k = 0; k < model.About.Parts.Length; k++)
        {
            var note = model.About.Parts[k];
            // at each step of the body's ladder the coarsest level of this that errs no more
            for (int l = 0; l < note.Errors.Length; l++)
            {
                uint seen = 0; for (int s = 0; s < on.Steps; s++) if (People.Nearest(note.Errors, on.Errors[s]) == l) seen |= 1u << s;
                if (seen != 0 && model.Steps[note.Errors.Length - 1 - l][k] is { Cuts.Length: > 0 } level) {
                    var made = model.About.Materials[note.Material]; int hue = Array.FindIndex(Looks.Hues, h => h.Material == made.Name); bool dots = level.Colour.Length > 0;
                    if (!_hung.TryGetValue((file, k, l), out var shape)) _hung[(file, k, l)] = shape = scene.Hung(level, null, to);
                    // hair under a hat, and hair or a beard taken from somebody else, is in the wearer's own colour
                    uint own = hue >= 0 && Guise.Of(body) is { Own: { } came } kind && kind.Id == body && (file.StartsWith($"{_packs}/gear") || kind.Borrows(name)) && came.TryGetValue(made.Name, out var text) ? InHue(made, Convert.ToUInt32(text.TrimStart('#'), 16), dots) : dots ? scene.Coloured(materials[note.Material]) : materials[note.Material];
                    all.Add(new(shape, own, Tones.Of(made.Name), seen, hue, hue < 0 ? [] : InHues(made, hue, dots)));
                }
            }
        }
        return _pieces[key] = [.. all];
    }
    /// <summary>Reads a piece ahead of time: after the first picture nothing more can be read.</summary>
    public bool Ready(string body, string piece) => Piece(body, piece) != null;

    /// <summary>Somebody in these pieces, each in the colours of its tier.</summary>
    public PersonModel Wearing(string body, params (string Piece, int Tier)[] what) => Wearing(body, null, what);
    public PersonModel Wearing(string body, Looks? look, params (string Piece, int Tier)[] what)
    {
        var kind = Guise.Of(body); bool bald = look != null && kind.Id == body && kind.Haired(look.Hair) is "" or "bald"; string key = $"{body} {look?[0]} {look?[1]} {look?[2]} {look?[3]} {bald}" + string.Concat(what.Select(w => "|" + w.Piece + w.Tier)); if (_worn.TryGetValue(key, out var made)) return made;
        var b = Body(body); made = new() { Made = b.Made, Far = b.Far, FirstFrame = b.FirstFrame, Detail = b.Detail, Errors = b.Errors, InHand = b.InHand, Steps = b.Steps };
        foreach (var (piece, tier) in what.Prepend((body, 0))) foreach (var p in Piece(body, piece) ?? []) if (!bald || p.Hue != 0 || !piece.StartsWith("hat")) made.Parts.Add((p.Shape, p.Tone > 0 ? Things.Of(scene)!.Tones[p.Tone, tier] : p.Hue >= 0 && look != null && look[p.Hue] > 0 && kind.Takes(p.Hue) ? p.Hues[Math.Min(look[p.Hue], p.Hues.Length) - 1] : p.Material, p.Levels));
        // no hood has hair of its own: what shows at the nape is that of the wizards' hat, which ends at the same height
        if (!bald && what.Any(w => w.Piece.StartsWith("hood"))) foreach (var p in Piece(body, "hat1") ?? []) if (p.Hue == 0) made.Parts.Add((p.Shape, look != null && look[0] > 0 && kind.Takes(0) ? p.Hues[Math.Min(look[0], p.Hues.Length) - 1] : p.Material, p.Levels));
        return _worn[key] = made;
    }
    /// <summary>Room for the fullest dress there can be out of all that was read; before <see cref="People.Ready"/>.</summary>
    public void Room()
    {
        _read.Clear(); if (_bodies.Count == 0) return; int parts = 0;
        // the body, and of each kind of piece the one with the most parts: that is never too little
        foreach (string body in _bodies.Keys) parts = Math.Max(parts, _pieces.Where(p => p.Value != null && p.Key.StartsWith(body + "|")).GroupBy(p => p.Key.Split('|')[1].Split('_')[0].TrimEnd([.. "0123456789"]) switch { "plate" or "hide" or "robe" => "body", "helm" or "hood" or "hat" or "hair" => "head", "sword" or "bow" or "staff" => "weapon", var own => own }).Sum(g => g.Max(p => p.Value!.Length)));
        parts++;        // the hair under a hood
        var most = new PersonModel { Made = _bodies.Values.First().Made }; for (int i = 0; i < parts; i++) most.Parts.Add(default); people.Models.Add(most);
    }
}
