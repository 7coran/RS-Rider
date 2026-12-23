using System.Collections.Concurrent;
using Rider.Bike.Tongues;

namespace Rider.Bike.Signals;

/// <summary>
/// Bikes that take no connection and only call out to everybody. What a radio overhears goes in here, and comes out as a device like any other: found by a scan, opened, listened to, lost when it falls silent.
/// </summary>
/// <param name="clock">Seconds, the same clock that the radio's other messages carry.</param>
public sealed class Callers(Func<double> clock)
{
    /// <summary>What the address of such a device begins with, so that one paired long ago is not tried with a connection.</summary>
    public const string Mark = "ble:~";
    /// <summary>A bike goes to sleep soon after its rider has left.</summary>
    const double Silent = 30;
    readonly Lock gate = new(); readonly List<Call> open = [];

    /// <summary>Somebody waits for calls, so the radio has to go on looking.</summary>
    public bool Heeded { get { lock (gate) return open.Count > 0; } }

    /// <summary>The radio overheard this.</summary>
    /// <param name="call">All of the maker's data, its number included, low byte first.</param>
    /// <returns>What a scan may show, or null when it is nothing of ours.</returns>
    public Found? Hear(ulong address, byte[] call, string name, int signal)
    {
        if (!Keiser.Is(call, name, out var shown)) return null;
        var f = new Found(Mark + address.ToString("X12"), shown, [Keiser.Service], signal);
        lock (gate) foreach (var o in open) if (o.Address == f.Address) o.Take(call);
        return f;
    }

    /// <summary>Done as soon as it calls.</summary>
    public async Task<ILink> Open(string address, CancellationToken stop)
    {
        var o = new Call(this, address); lock (gate) open.Add(o);
        using var gaveUp = stop.Register(() => o.First.TrySetCanceled(stop));
        try { await o.First.Task.ConfigureAwait(false); return o; } catch { o.Dispose(); throw; }
    }

    sealed class Call(Callers all, string address) : ILink
    {
        public string Address => address;
        public readonly TaskCompletionSource First = new();
        double heard; volatile bool closed, listens;
        public void Take(byte[] call) { Volatile.Write(ref heard, all.clock()); if (listens) Inbox.Enqueue(new(Keiser.Called, call, heard)); First.TrySetResult(); }
        public bool Up => !closed && all.clock() - Volatile.Read(ref heard) < Silent;
        public bool Has(Guid what) => what == Keiser.Called;
        public ConcurrentQueue<Heard> Inbox { get; } = new();
        public Task Listen(Guid what) { listens = Has(what); return Task.CompletedTask; }
        public Task<byte[]> Read(Guid what) => Task.FromException<byte[]>(new IOException("it only calls"));
        public Task Tell(Guid what, byte[] data) => Task.FromException(new IOException("it only calls"));
        public void Dispose() { closed = true; lock (all.gate) all.open.Remove(this); }
    }
    readonly Func<double> clock = clock;
}
