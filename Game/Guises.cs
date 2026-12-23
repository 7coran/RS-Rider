using System.Text.Json;

namespace Rider.Game;

/// <summary>
/// Somebody the player can be: a body in Content/models/people, what the page calls them, and what can be changed about them. The people of Varrock stand in riders.json there (written by tools/models/locals.py) and our own two in own.json, in the order they are shown; the first is
/// who everybody starts as. Hair: the pieces that work on them, "" being none; no list at all means that their own head stays as it is. Hues: the materials that take a colour; Own: the colours they came in, as seen. Beard: whether one fits them; Bearded: they came with it.
/// </summary>
public sealed record Guise(string Id, string Name, bool Woman = false, string[]? Hair = null, string[]? Styles = null, bool Beard = false, bool Bearded = false, string[]? Hues = null, Dictionary<string, string>? Own = null)
{
    static readonly string s_people = Path.Combine(AppContext.BaseDirectory, "Content", "models", "people");
    /// <summary>Everybody whose body is there.</summary>
    public static readonly Guise[] All = [.. Read("riders.json").Concat(Read("own.json")).Where(k => File.Exists(Path.Combine(s_people, k.Id + ".pack")))];
    static Guise[] Read(string list) => Path.Combine(s_people, list) is var file && File.Exists(file) ? JsonSerializer.Deserialize<Guise[]>(File.ReadAllText(file), JsonSerializerOptions.Web)! : [];
    static readonly Guise s_none = new("rider_m", "Rider");
    /// <summary>Whoever is called that, or the first there is; the first woman for who was the woman before there were more.</summary>
    public static Guise Of(string? id) => All.FirstOrDefault(k => k.Id == id) ?? (id == "rider_f" ? All.FirstOrDefault(k => k.Woman) : null) ?? All.FirstOrDefault() ?? s_none;

    public int Styled => Hair?.Length ?? 0;
    /// <summary>The piece for a hair style: null when their own head stays as it is, "" for none.</summary>
    public string? Haired(int style) => Styled == 0 ? null : Hair![Math.Clamp(style, 0, Styled - 1)];
    /// <summary>Whether a piece came from somebody else, in that one's colours: every head of hair but their own, which is the first, and the beard of whoever came without.</summary>
    public bool Borrows(string piece) => piece == "beard" ? !Bearded : piece.StartsWith("hair") && piece != Hair?[0];
    public bool Takes(int hue) => Hues?.Contains(Looks.Hues[hue].Material) == true;
    /// <summary>The colours to choose from, and what each is in <see cref="Looks"/>: first the one they came in, which is 0, then all others.</summary>
    public (int[] At, uint[] Colours) Palette(int hue)
    {
        var all = Looks.Hues[hue].Colours; uint own = Own != null && Own.TryGetValue(Looks.Hues[hue].Material, out var text) ? Convert.ToUInt32(text.TrimStart('#'), 16) : all[0]; int[] rest = [.. Enumerable.Range(0, all.Length).Where(i => all[i] != own)];
        return ([0, .. rest.Select(i => i + 1)], [own, .. rest.Select(i => all[i])]);
    }
    /// <summary>As they came.</summary>
    public Looks Plain => Bearded ? s_bearded : Looks.Plain;
    static readonly Looks s_bearded = new() { Beard = true };
    public Looks Any(Random by)
    {
        var look = new Looks { Hair = by.Next(Math.Max(1, Styled)), Beard = Beard && by.Next(3) == 0 }; for (int i = 0; i < Looks.Hues.Length; i++) look = look.With(i, by.Next(Looks.Hues[i].Colours.Length + 1)); return look;
    }
}
