using System.Reflection;

namespace Rider.Game.Old;

/// <summary>Lines on a page of the options. On a `void X(int x)` of <see cref="OldScreen"/>, written in a file of its own; it has room for nine lines (Tick, Set, Pick, Go). A page with more than one of them shows their names in its first line.</summary>
/// <param name="page">"Bike", "On foot", "Game", "Picture", "Sound", "Comfort" or "Help".</param><param name="order">Where it stands among the others there.</param><param name="name">One to three short words.</param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SectionAttribute(string page, int order, string name) : Attribute { public string Page => page; public int Order => order; public string Name => name; }

/// <summary>A window for the saddle, 880 by 500: on a `void X(int x, int y)` of <see cref="OldScreen"/> that begins with Sheet2 and ends with Cross. <see cref="OldScreen.OpenSheet"/> opens it, over the first page too.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SheetAttribute(string name) : Attribute { public string Name => name; }

sealed partial class OldScreen
{
    static IEnumerable<(T Mark, MethodInfo Does)> Marked<T>() where T : Attribute => typeof(OldScreen).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly).Where(m => m.GetCustomAttribute<T>() != null).Select(m => (m.GetCustomAttribute<T>()!, m));
    static readonly Dictionary<string, (string Name, int Order, Action<OldScreen, int> Paint)[]> s_sections = Marked<SectionAttribute>().OrderBy(m => m.Mark.Order).GroupBy(m => m.Mark.Page).ToDictionary(g => g.Key, g => g.Select(m => (m.Mark.Name, m.Mark.Order, m.Does.CreateDelegate<Action<OldScreen, int>>())).ToArray());
    static readonly (string Name, Action<OldScreen, int, int> Paint)[] s_sheets = [.. Marked<SheetAttribute>().Select(m => (m.Mark.Name, m.Does.CreateDelegate<Action<OldScreen, int, int>>()))];

    /// <summary>For the list of all parts and for the pictures of every page.</summary>
    public static IEnumerable<(string Page, int Order, string Name)> Sections => s_sections.SelectMany(p => p.Value.Select(s => (p.Key, s.Order, s.Name)));
    public static IEnumerable<string> OptionPages => s_all.Select(p => p.Name); public static IEnumerable<string> Sheets => s_sheets.Select(s => s.Name);

    readonly Dictionary<string, int> _section = [];
    /// <summary>The options at one part of one page.</summary>
    public void ShowSection(string page, string name) { _section[page] = Math.Max(0, Array.FindIndex(s_sections[page], s => s.Name == name)); AllOptions(Array.FindIndex(s_all, p => p.Name == page)); _painted = -1; }
    /// <summary>The lines of the open page reach into what is told below them.</summary>
    public bool TooLong { get; private set; }

    void PaintSections(int x, int low)
    {
        string page = s_all[_all].Name; var all = s_sections[page]; int at = Math.Min(_section.GetValueOrDefault(page), all.Length - 1);
        _till = low; if (all.Length > 5) Tabs(x, [.. all.Select(s => s.Name)], at, i => _section[page] = i); else if (all.Length > 1) Pick(x, page, s_all[_all].About, [.. all.Select(s => s.Name)], at, Math.Min(150, (AllW - 208 - 120) / all.Length), i => _section[page] = i);
        all[at].Paint(this, x); TooLong = _ay > low + 4;
    }

    string _sheet = "";
    /// <summary>Opens the window with this name (<see cref="SheetAttribute"/>), or shuts it when it is the open one.</summary>
    public void OpenSheet(string name) { if (Pane == Pane.Own && _sheet == name) { Shut(); return; } (_sheet, Pane, _fromAll, _walksFirst) = (name, Pane.Own, false, true); D.Forget(); _painted = -1; }
    /// <summary>Whether that window is open just now.</summary>
    public bool SheetOpen(string name) => Pane == Pane.Own && _sheet == name;
    void PaintSheet(int x, int y) => s_sheets.First(s => s.Name == _sheet).Paint(this, x, y);
}
