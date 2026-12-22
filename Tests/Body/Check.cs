using System.Diagnostics;
using System.Reflection;

namespace Rider.Body.Tests;

public sealed class Wrong(string what) : Exception(what);
public static class Check
{
    public static void That(bool ok, string what) { if (!ok) throw new Wrong(what); }
    public static void Near(double got, double want, double within, string what) { if (!(Math.Abs(got - want) <= within)) throw new Wrong($"{what}: got {got:0.###}, expected {want:0.###} within {within:0.###}"); }
    public static int All(string only)
    {
        int bad = 0, good = 0;
        foreach (var m in typeof(Check).Assembly.GetTypes().Where(t => t.Name.EndsWith("Tests")).SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public)).Where(m => m.GetParameters().Length == 0))
        {
            var name = m.DeclaringType!.Name[..^5] + "." + m.Name; if (!name.Contains(only, StringComparison.OrdinalIgnoreCase)) continue;
            var t = Stopwatch.StartNew();
            try { m.Invoke(null, null); good++; Console.WriteLine($"ok      {name}  {t.ElapsedMilliseconds} ms"); }
            catch (Exception e) { bad++; var x = e.InnerException ?? e; Console.WriteLine($"FAILED  {name}\n        {x.Message}\n{(x is Wrong ? "" : x.StackTrace)}"); }
        }
        Console.WriteLine($"{good} passed, {bad} failed"); return bad > 0 || good == 0 ? 1 : 0;
    }
}
