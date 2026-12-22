using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Runtime.InteropServices;

namespace Sapien;

/// <summary>Writes down every method whose machine code is made while the game runs (`game -run-only -late`): what <see cref="Warm"/> has missed.</summary>
public sealed class Late : EventListener
{
    readonly ConcurrentQueue<(long thread, DateTime at, string method)> _made = new();

    protected override void OnEventSourceCreated(EventSource source)
    {
        const EventKeywords Jit = (EventKeywords)0x10;
        if (source.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(source, EventLevel.Verbose, Jit);
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        if (e.EventName?.StartsWith("MethodLoadVerbose") == true && e.Payload is { Count: > 8 } p) _made.Enqueue((e.OSThreadId, e.TimeStamp, $"{p[6]}.{p[7]} {p[8]}"));
    }

    /// <summary>What the calling thread had to wait for since then, in order. Code that was made again, only faster, is made on another thread.</summary>
    public IEnumerable<string> Since(DateTime then) => _made.Where(m => m.thread == Thread && m.at >= then).Select(m => _made.Any(o => o.method == m.method && o.at < then) ? m.method + " (again)" : m.method);

    static long Thread => OperatingSystem.IsWindows() ? GetCurrentThreadId() : gettid();
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("libc")] static extern int gettid();
}
