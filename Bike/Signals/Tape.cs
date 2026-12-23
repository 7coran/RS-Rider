using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace Rider.Bike.Signals;

/// <summary>Writes down every byte that goes to and from the devices, for finding out what a trainer nobody here owns really does. Off unless asked for; holds riding data, so it stays on the rider's computer.</summary>
public sealed class Tape(IRadio radio, TextWriter to) : IRadio
{
    readonly Lock gate = new(); readonly long start = Stopwatch.GetTimestamp();
    internal void Line(string what, Guid from, ReadOnlySpan<byte> d)
    {
        var id = from.ToString(); var text = Convert.ToHexString(d);
        lock (gate) to.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Stopwatch.GetElapsedTime(start).TotalSeconds:0.000}\t{what}\t{(id.EndsWith("-0000-1000-8000-00805f9b34fb") ? id[4..8] : id)}\t{text}"));
    }
    public string? Trouble => radio.Trouble;
    public string Prefix => radio.Prefix;
    readonly HashSet<string> known = [];
    public void Scan(bool on) => radio.Scan(on);
    public void Note(string line) { lock (gate) { to.WriteLine("note\t" + line); to.Flush(); } }
    public bool TryFound(out Found found) { if (!radio.TryFound(out found)) return false; if (found.Name.Length > 0 && known.Add(found.Address)) lock (gate) to.WriteLine($"found\t{found.Name}\t{found.Signal}\t{string.Join(' ', found.Services)}"); return true; }
    public async Task<ILink> Open(string address, CancellationToken stop)
    {
        try { var l = await radio.Open(address, stop).ConfigureAwait(false); Line("opened", default, []); return new Taped(this, l); } catch (Exception e) { lock (gate) to.WriteLine("not opened\t" + e.Message); throw; }
    }
    public void Dispose() { radio.Dispose(); lock (gate) to.Flush(); }

    sealed class Taped(Tape tape, ILink link) : ILink
    {
        public bool Up => link.Up;
        public bool Has(Guid what) => link.Has(what);
        public ConcurrentQueue<Heard> Inbox { get { while (link.Inbox.TryDequeue(out var h)) { tape.Line("heard", h.From, h.Data); passed.Enqueue(h); } return passed; } }
        readonly ConcurrentQueue<Heard> passed = new();
        public async Task<byte[]> Read(Guid what) { var d = await link.Read(what).ConfigureAwait(false); tape.Line("read", what, d); return d; }
        public Task Listen(Guid what) { tape.Line("listen", what, []); return link.Listen(what); }
        public async Task Tell(Guid what, byte[] data) { tape.Line("tell", what, data); try { await link.Tell(what, data).ConfigureAwait(false); } catch (Exception e) { tape.Line("refused " + e.Message, what, []); throw; } }
        public void Dispose() { tape.Line("closed", default, []); link.Dispose(); }
    }
}
