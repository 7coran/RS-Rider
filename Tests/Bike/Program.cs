// The bike's tests, without a bike: dotnet run -c Release --project Tests/Bike [part of a name]
using System.Diagnostics;
using System.Reflection;

if (args is ["look"]) return Rider.Bike.Radios.Look(Console.Out); // what the packed game does on a real computer
var only = args.FirstOrDefault() ?? "";
int bad = 0, good = 0;
foreach (var m in typeof(Program).Assembly.GetTypes().Where(t => t.Name.EndsWith("Tests")).SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public)).Where(m => m.GetParameters().Length == 0))
{
    var name = m.DeclaringType!.Name[..^5] + "." + m.Name;
    if (!name.Contains(only, StringComparison.OrdinalIgnoreCase)) continue;
    var clock = Stopwatch.StartNew();
    try { if (m.Invoke(null, null) is Task t) t.GetAwaiter().GetResult(); good++; Console.WriteLine($"ok      {name}  {clock.ElapsedMilliseconds} ms"); }
    catch (Exception e) { bad++; var x = e is TargetInvocationException { InnerException: { } i } ? i : e; Console.WriteLine($"FAILED  {name}\n        {x.Message}\n{(x is Wrong ? "" : x.StackTrace)}"); }
}
Console.WriteLine($"{good} passed, {bad} failed");
return bad > 0 || good == 0 ? 1 : 0;

public sealed class Wrong(string what) : Exception(what);

public static class Check
{
    public static void That(bool ok, string what) { if (!ok) throw new Wrong(what); }
    public static void Near(double got, double want, double within, string what) { if (!(Math.Abs(got - want) <= within)) throw new Wrong($"{what}: got {got:0.####}, expected {want:0.####} within {within:0.####}"); }
}
