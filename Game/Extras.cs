using System.Reflection;
using SDL;

namespace Rider.Game;

// How the game finds its pieces. Whoever adds something writes files of their own and touches none that others write in:
//   a verb of the command line   [Verb("film-photos")] on a static int Run(string[] args)
//   something beside the ride    a class : Extra, with its own keys, a step every frame, and an end
//   lines in the options         [Section("Picture", 30, "Weather")] on a void X(int x) in OldScreen.Weather.cs
//   a window of its own          [Sheet("photos")] on a void X(int x, int y) there, opened with OpenSheet("photos")
//   something to be remembered   a property in a file of its own: public sealed partial class Wants, in namespace Rider.Game.Old
// `Rider extras` lists all of it and fails when two want the same key, verb or place.

/// <summary>A verb of the command line.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class VerbAttribute(string name) : Attribute { public string Name => name; }

/// <summary>A key of the ride, told on the help page. With two parts wanting the same key, `Rider extras` fails.</summary>
/// <param name="Says">The key as it is called, "T".</param><param name="Does">What it does, in two or three small words.</param>
/// <param name="Shift">Only together with Shift; without it only alone.</param>
/// <param name="May">Asked before it counts. A ride has always begun, and no page lies over it.</param>
public sealed record Shortcut(SDL_Scancode Key, string Says, string Does, Action Act, Func<bool>? May = null, bool Shift = false);

/// <summary>What a part may reach of the running game.</summary>
sealed class Session
{
    public required string[] Args; /// <summary>The player's own folder, where a part may keep files.</summary>
    public required string Home; public required Play Play; public required View View; public required OnFoot Foot; public required Begin Begin; public required Old.Wants Wants; public required Noise Noise;
    public Old.OldScreen Screen => View.Screen;
    /// <summary>Writes down what was changed in <see cref="Wants"/>.</summary>
    public required Action Remember;
    /// <summary>Whether a key is held just now.</summary>
    public required Func<SDL_Scancode, bool> Down;
    /// <summary>The ride has begun and the first page is shut.</summary>
    public bool Rides => Begin.Began && !Begin.Open;
}

/// <summary>Something that lives beside the ride and that the ride itself needs to know nothing of. One of each kind is made; without a window it is never opened, and only its keys are read.</summary>
abstract class Extra
{
    /// <summary>The running game, from <see cref="Open"/> on.</summary>
    protected Session S = null!;
    public void Open(Session s) { S = s; Opened(); }
    public virtual IEnumerable<Shortcut> Keys => [];
    protected virtual void Opened() { }
    /// <summary>Once a frame, after the picture was handed over, on the first page as well.</summary>
    public virtual void Frame(float dt) { }
    /// <summary>A ride is over and its things were written down.</summary>
    public virtual void Rode() { }
    /// <summary>The game closes. At most a second, please.</summary>
    public virtual void Close() { }
}

static class Extras
{
    static readonly Type[] s_types = typeof(Extras).Assembly.GetTypes();
    const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>One of every kind, in the order of their names.</summary>
    public static readonly Extra[] All = [.. s_types.Where(t => t.IsSubclassOf(typeof(Extra)) && !t.IsAbstract).OrderBy(t => t.FullName, StringComparer.Ordinal).Select(t => (Extra)Activator.CreateInstance(t, true)!)];
    public static readonly Shortcut[] Keys = [.. All.SelectMany(p => p.Keys)];

    static IEnumerable<(string Name, MethodInfo Does)> Verbs => from t in s_types from m in t.GetMethods(Any) from v in m.GetCustomAttributes<VerbAttribute>() select (v.Name, m);
    /// <summary>Does what the verb says; null when nobody knows it.</summary>
    public static int? Do(string verb, string[] args)
    {
        if (Verbs.FirstOrDefault(v => v.Name == verb).Does is not { } does) return null;
        // every film can be asked for in another size: `-size 2560x1440`
        if (verb.StartsWith("film-") && Start.Option(args, "-size")?.Split('x').Select(uint.Parse).ToArray() is { } size) (Sapien.Engine.Renderer.Width, Sapien.Engine.Renderer.Height) = (size[0], size[1]);
        return does.CreateDelegate<Func<string[], int>>()(args);
    }

    /// <summary>A part that fails is left out from then on, and the ride goes on without it.</summary>
    public static void Each(string what, Action<Extra> does)
    {
        foreach (var p in All) if (!s_out.Contains(p)) try { does(p); } catch (Exception e) { s_out.Add(p); Sapien.Core.Log.Fail($"{p.GetType().Name} stopped at {what}: {e}"); }
    }
    static readonly HashSet<Extra> s_out = [];

    /// <summary>`Rider extras`: all of it in a list. Fails when two want the same.</summary>
    [Verb("extras")]
    static int List(string[] args)
    {
        int wrong = 0; void Twice(string what, IEnumerable<string> names) { foreach (var g in names.GroupBy(n => n).Where(g => g.Count() > 1)) { wrong++; Console.WriteLine($"WRONG  {g.Count()} want the {what} {g.Key}"); } }
        Console.WriteLine("verbs     " + string.Join(", ", Verbs.Select(v => v.Name).Order())); Twice("verb", Verbs.Select(v => v.Name));
        Console.WriteLine("extras    " + string.Join(", ", All.Select(p => p.GetType().Name)));
        foreach (var k in Keys) Console.WriteLine($"key       {k.Says}: {k.Does}"); Twice("key", Keys.Select(k => (k.Shift ? "Shift and " : "") + k.Key).Concat(Rides.Taken.Select(k => k.ToString())));
        foreach (var (page, order, name) in Old.OldScreen.Sections) Console.WriteLine($"options   {page} {order}: {name}"); Twice("place in the options", Old.OldScreen.Sections.Select(s => $"{s.Page} {s.Order}"));
        foreach (string s in Old.OldScreen.Sections.Select(s => s.Page).Distinct().Where(p => !Old.OldScreen.OptionPages.Contains(p))) { wrong++; Console.WriteLine($"WRONG  the options have no page {s}"); }
        Console.WriteLine("windows   " + string.Join(", ", Old.OldScreen.Sheets)); Twice("window", Old.OldScreen.Sheets); return wrong == 0 ? 0 : 1;
    }
}
