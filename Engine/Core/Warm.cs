using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace Sapien;

/// <summary>
/// Makes the machine code of the whole program while it loads. .NET otherwise does that for each method the first time it is called, and the first
/// shot, skill or death of a game then stops it for 5 to 25 ms. <see cref="Late"/> tells what is still missed.
/// </summary>
public static class Warm
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static Task Start(params string[] leaveOut) => Task.Run(() =>
    {
        // everything the program is made of, also what has not been loaded yet
        var found = new List<Assembly> { Assembly.GetEntryAssembly()! };
        for (int i = 0; i < found.Count; i++)
            foreach (var n in found[i].GetReferencedAssemblies())
                if (n.Name!.StartsWith("Sapien") && !found.Any(a => a.GetName().Name == n.Name)) found.Add(Assembly.Load(n));
        var ours = found.SelectMany(a => a.GetTypes())
            .Where(t => !t.ContainsGenericParameters && !leaveOut.Any(n => t.Namespace?.StartsWith(n) == true)).ToArray();
        var half = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
        // Lists, spans and the like of our own structs are code of their own, and only whoever calls them knows of which: found by reading the callers,
        // and then those they call in turn.
        var seen = new ConcurrentDictionary<MethodBase, bool>();
        var next = new ConcurrentBag<MethodBase>();
        Parallel.ForEach(ours, half, t =>
        {
            foreach (var m in t.GetMethods(All).Concat<MethodBase>(t.GetConstructors(All)))
            {
                if (m.IsAbstract || m.ContainsGenericParameters) continue;
                if (!(m.IsConstructor && m.IsStatic)) Make(m);
                Calls(m, seen, next);
            }
        });
        while (!next.IsEmpty)
        {
            var these = next.ToArray();
            next = [];
            Parallel.ForEach(these, half, m => { Make(m); Calls(m, seen, next); });
        }
    });

    static void Make(MethodBase m)
    {
        // a method for another system or a missing library can't be made; whoever calls it will hear about it
        try
        {
            RuntimeTypeHandle[] of = [.. (m.DeclaringType is { IsGenericType: true } t ? t.GetGenericArguments() : []).Concat(m.IsGenericMethod ? m.GetGenericArguments() : []).Select(a => a.TypeHandle)];
            // without a place to be called at, one that is reached through an interface or a base class is passed over in silence
            if (m.IsVirtual) m.MethodHandle.GetFunctionPointer();
            if (of.Length == 0) RuntimeHelpers.PrepareMethod(m.MethodHandle); else RuntimeHelpers.PrepareMethod(m.MethodHandle, of);
        }
        catch (Exception) { }
    }

    /// <summary>Generic code a method calls, made for structs: of classes there is one for all of them, and .NET brings that along.</summary>
    static void Calls(MethodBase m, ConcurrentDictionary<MethodBase, bool> seen, ConcurrentBag<MethodBase> next)
    {
        byte[]? il;
        Type[]? ofType, ofMethod;
        try
        {
            il = m.GetMethodBody()?.GetILAsByteArray();
            (ofType, ofMethod) = (m.DeclaringType is { IsGenericType: true } t ? t.GetGenericArguments() : null, m.IsGenericMethod ? m.GetGenericArguments() : null);
        }
        catch (Exception) { return; }
        if (il == null) return;
        void Add(MethodBase to) { if (seen.TryAdd(to, true)) next.Add(to); }
        void Whole(Type t)
        {
            if (!t.IsPrimitive) foreach (var its in t.GetMethods(All)) if (!its.IsAbstract && !its.ContainsGenericParameters) Add(its);
        }
        for (int i = 0; i < il.Length;)
        {
            var op = il[i] == 0xFE ? s_long[il[i + 1]] : s_short[il[i]];
            i += op.Size;
            if (op.OperandType == OperandType.InlineMethod)
                try
                {
                    var to = m.Module.ResolveMethod(BitConverter.ToInt32(il, i), ofType, ofMethod);
                    if (to is { IsAbstract: false, ContainsGenericParameters: false } && OfStructs(to))
                    {
                        Add(to);
                        // how two of a struct are told apart or put in order is chosen while the program runs
                        if (to.DeclaringType is { IsGenericType: true } c && (c.GetGenericTypeDefinition() == typeof(EqualityComparer<>) || c.GetGenericTypeDefinition() == typeof(Comparer<>)))
                        {
                            Whole(c.GetProperty("Default")!.GetValue(null)!.GetType());
                            Whole(c.GetGenericArguments()[0]);
                        }
                    }
                }
                catch (Exception) { }
            else if (op == OpCodes.Constrained)
                try
                {
                    // a struct asked to do what an interface says: the end of every foreach over a list
                    if (m.Module.ResolveType(BitConverter.ToInt32(il, i), ofType, ofMethod) is { IsValueType: true, IsGenericType: true, ContainsGenericParameters: false } its) Whole(its);
                }
                catch (Exception) { }
            i += op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                _ => 4,
            };
        }
    }

    static bool OfStructs(MethodBase m) =>
        m.IsGenericMethod && m.GetGenericArguments().Any(a => a.IsValueType) || m.DeclaringType is { IsGenericType: true } t && t.GetGenericArguments().Any(a => a.IsValueType);

    static readonly OpCode[] s_short = new OpCode[256], s_long = new OpCode[256];
    static Warm()
    {
        foreach (var f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            if (f.GetValue(null) is OpCode o) (o.Size == 1 ? s_short : s_long)[o.Value & 255] = o;
    }
}
