namespace Sapien.Interface;

/// <summary>
/// What a key is called on what the player holds. Screens name keys as they are printed on a keyboard; while a controller is used the same
/// places show its buttons. Over a window the buttons mean something else than in the world, so a key says where it belongs.
/// </summary>
public static class KeyNames
{
    readonly record struct Place(Label Words, string Key, bool World);
    static readonly List<Place> s_all = [];

    /// <summary>A controller is what the player holds.</summary>
    public static bool Pad { get; private set; }

    static readonly Dictionary<string, string> World = new()
    {
        ["Mouse"] = "Right stick", ["W"] = "Left stick", ["A"] = "", ["S"] = "", ["D"] = "", ["Shift"] = "L3", ["Space"] = "A", ["Ctrl"] = "B", ["E"] = "X", ["R"] = "X", ["X"] = "Y", ["Tab"] = "R3",
        ["LMB"] = "RT", ["RMB"] = "LT", ["I"] = "Up", ["J"] = "Left", ["K"] = "Down", ["B"] = "Down", ["O"] = "Right", ["L"] = "Right", ["Back"] = "Right", ["M"] = "View", ["Y"] = "Hold View", ["Esc"] = "Menu", ["Enter"] = "Enter",
        ["1"] = "Up", ["2"] = "Right", ["3"] = "Down", ["4"] = "Left", ["5"] = "Y", ["6"] = "B", ["7"] = "A", ["8"] = "X",
    };
    static readonly Dictionary<string, string> Window = new()
    {
        ["LMB"] = "A", ["RMB"] = "X", ["Esc"] = "B", ["Q"] = "LB", ["E"] = "RB", ["F"] = "Y", ["Tab"] = "R3", ["Shift"] = "LT", ["Ctrl"] = "RT", ["R"] = "L3", ["M"] = "View", ["O"] = "Right", ["K"] = "Down", ["I"] = "Up",
    };

    public static string Name(string key, bool world) => Pad && (world ? World : Window).TryGetValue(key, out var name) ? name : key;

    /// <summary>A place on the skill bar: with LB held the first eight, with RB the next, with both the last.</summary>
    public static string Skill(int place) => place == 0 ? "RT" : (((place - 1) / 8) switch { 0 => "LB ", 1 => "RB ", _ => "LR " }) + Eight[(place - 1) % 8];
    // the fonts have arrows up and down only
    static readonly string[] Eight = ["A", "B", "X", "Y", "↑", "›", "↓", "‹"];

    internal static Element Make(Element? parent, string key, bool world)
    {
        bool mouse = key is "LMB" or "RMB";
        Element box = mouse ? Ui.Box(parent, key == "LMB" ? "mouse mouse-left" : "mouse mouse-right") : Ui.Text(parent, "key");
        var words = mouse ? Ui.Text(box, "key mouse-name") : (Label)box;
        var place = new Place(words, key, world);
        s_all.Add(place);
        Say(place);
        return box;
    }

    /// <summary>One that is thrown away again.</summary>
    public static void Forget(Element box) => s_all.RemoveAll(p => p.Words == box || p.Words.Parent == box);

    static void Say(Place p)
    {
        string name = Name(p.Key, p.World);
        Ui.Say(p.Words, name);
        Ui.On(p.Words, "no-name", name == "");
        if (p.Key is "LMB" or "RMB") Ui.On(p.Words.Parent!, "as-pad", Pad);
    }

    public static void Use(bool pad)
    {
        if (Pad == pad) return;
        Pad = pad;
        foreach (var p in s_all) Say(p);
    }
}
