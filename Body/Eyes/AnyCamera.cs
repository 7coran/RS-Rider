using System.Reflection;
using System.Runtime.Loader;

namespace Rider.Body.Eyes;

/// <summary>
/// The player's camera by whichever way gives a picture. Windows lends a camera to one program at a time unless the player allows more, so when a stream or a call has it:
/// first the camera itself, then OBS's virtual camera, then Windows' way of looking along at a camera another program leads. A way that gives nothing for a while is shut and the next is tried,
/// round and round, so it also comes back by itself after a pulled cable or when the other program closes.
/// </summary>
public sealed class AnyCamera : ICamera
{
    /// <summary>Seconds a way has for its first picture, and for the next one once it worked.</summary>
    public const double Patience = 3.5, Hurry = .8;
    readonly Func<ICamera?>[] ways; readonly Func<double> clock; ICamera? now; int at = -1; double since; bool worked; string? first; bool round;
    public string Name { get; private set; } = "";
    public string? Trouble { get; private set; }
    public double Now => now?.Now ?? clock();
    /// <summary>Which way gives the picture, by its place in the row; -1 none yet.</summary>
    public int Way => worked ? at : -1;

    /// <summary>The name that stands for OBS's virtual camera where one is chosen.</summary>
    public const string Obs = "OBS";
    public AnyCamera(string wanted = "") : this(wanted == Obs ? [() => new ObsCamera(), () => new SdlCamera()] : [() => new SdlCamera(wanted), () => new ObsCamera(), () => Shared(wanted)], static () => SDL.SDL3.SDL_GetTicksNS() * 1e-9) { }
    public AnyCamera(Func<ICamera?>[] ways, Func<double> clock) { (this.ways, this.clock) = (ways, clock); Next(); }

    void Next()
    {
        now?.Dispose(); now = null; worked = false; since = clock();
        if (++at >= ways.Length) (at, round) = (0, true);
        now = ways[at]();
    }

    public bool Read(Picture into)
    {
        if (now != null && now.Read(into)) { if (!worked) Name = now.Name; (worked, Trouble, first, round, since) = (true, null, null, false, clock()); return true; }
        var wrong = now?.Trouble; if (at == 0 && wrong != null) first = wrong;
        // being asked for permission is not a camera in use: wait for the answer
        if (at == 0 && now is SdlCamera { Waits: true }) { Trouble = wrong; since = clock(); return false; }
        if (round || at > 0 && clock() - since > .6 || worked && clock() - since > 3) Trouble = first ?? wrong;
        if (now == null || clock() - since > (worked ? Patience : wrong != null ? Hurry : Patience)) Next();
        return false;
    }

    /// <summary>Through Windows' own part for looking along, which only loads on Windows.</summary>
    static ICamera? Shared(string wanted)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)) return null;
        var file = Path.Combine(AppContext.BaseDirectory, "Rider.Body.Windows.dll"); if (!File.Exists(file)) return null;
        AssemblyLoadContext.Default.Resolving -= Beside; AssemblyLoadContext.Default.Resolving += Beside; // its own helpers lie beside it and are not in the game's list of files
        try { return (ICamera?)Activator.CreateInstance(AssemblyLoadContext.Default.LoadFromAssemblyPath(file).GetType("Rider.Body.Windows.SharedCamera", true)!, wanted); }
        catch (Exception) { return null; } // then this way isn't there
    }

    static Assembly? Beside(AssemblyLoadContext c, AssemblyName n) { var f = Path.Combine(AppContext.BaseDirectory, n.Name + ".dll"); return File.Exists(f) ? c.LoadFromAssemblyPath(f) : null; }

    public void Dispose() { now?.Dispose(); now = null; }
}
