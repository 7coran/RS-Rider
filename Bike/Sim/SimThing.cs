using System.Collections.Concurrent;
using Rider.Bike.Signals;

namespace Rider.Bike.Sim;

/// <summary>
/// The bare bones of a make-believe device that speaks a maker's own language: a subclass says what it has, answers what it is told and sends what it measures.
/// Written from what is known about the real one, never from our own reading code, or a test would only prove that we agree with ourselves.
/// </summary>
public abstract class SimThing(string address, string name) : IRadio
{
    public string Address => address;
    public string Name => name;
    /// <summary>Everything it was told, oldest first.</summary>
    public readonly List<(Guid To, byte[] Data)> Told = [];
    /// <summary>Not to be found or connected.</summary>
    public bool Gone;
    /// <summary>Every n-th message is cut short or rubbish.</summary>
    public int RubbishEvery;
    protected double Clock { get; private set; }
    int sent; Link? link; bool scan; double scanAt; readonly ConcurrentQueue<Found> founds = new();

    protected abstract Guid[] Services { get; }
    /// <summary>The characteristics it has.</summary>
    protected abstract Guid[] Has { get; }
    protected virtual byte[] Read(Guid what) => throw new IOException("not readable");
    /// <summary>It was written to. Throw to refuse.</summary>
    protected virtual void Take(Guid to, byte[] data) { }
    /// <summary>The program started listening to one of its characteristics.</summary>
    protected virtual void Heeded(Guid what) { }
    /// <summary>A new connection: a real one forgets what was said on the last.</summary>
    protected virtual void Opened() { }
    /// <summary>Time went on while connected.</summary>
    protected virtual void Live(float dt) { }
    public bool Connected => link is { Up: true };

    protected void Say(Guid from, params byte[] data)
    {
        if (link is not { Up: true } l || !l.Listening.ContainsKey(from)) return;
        if (RubbishEvery > 0 && ++sent % RubbishEvery == 0) data = (sent / RubbishEvery % 3) switch { 0 => [], 1 => data[..(data.Length / 2)], _ => [.. data.Select((x, i) => (byte)(x * 73 + i * 151 + sent))] };
        l.Inbox.Enqueue(new(from, data, Clock));
    }
    public void Drop() { link?.Break(); link = null; }
    public void Step(double time)
    {
        var dt = (float)Math.Clamp(time - Clock, 0, .5); Clock = time;
        if (Gone && link != null) Drop();
        if (scan && !Gone && time >= scanAt) { scanAt = time + 1; founds.Enqueue(new(address, name, Services, -50)); }
        if (link is { Up: true }) Live(dt);
    }

    public string? Trouble => null;
    public void Scan(bool on) { scan = on; scanAt = 0; }
    public bool TryFound(out Found found) => founds.TryDequeue(out found!);
    public Task<ILink> Open(string a, CancellationToken stop)
    {
        if (a != address || Gone) return Task.FromException<ILink>(new IOException("not there"));
        link?.Break(); link = new(this); Opened(); return Task.FromResult<ILink>(link);
    }
    public void Dispose() { }

    sealed class Link(SimThing t) : ILink
    {
        public readonly ConcurrentDictionary<Guid, bool> Listening = new();
        public ConcurrentQueue<Heard> Inbox { get; } = new();
        public bool Up { get; private set; } = true;
        public void Break() => Up = false;
        public bool Has(Guid what) => t.Has.Contains(what);
        public Task<byte[]> Read(Guid what) { try { return Task.FromResult(t.Read(what)); } catch (IOException e) { return Task.FromException<byte[]>(e); } }
        public Task Listen(Guid what) { if (!Has(what)) return Task.FromException(new IOException("not there")); Listening[what] = true; t.Heeded(what); return Task.CompletedTask; }
        public Task Tell(Guid what, byte[] data) { if (!Up || !Has(what)) return Task.FromException(new IOException("down")); t.Told.Add((what, data)); try { t.Take(what, data); return Task.CompletedTask; } catch (IOException e) { return Task.FromException(e); } }
        public void Dispose() { Up = false; if (t.link == this) t.link = null; }
    }
}

/// <summary>Several radios on one clock, whatever kinds of device are behind them.</summary>
public sealed class SimAir(params IRadio[] all) : IRadio
{
    public string? Trouble => null;
    public string Prefix => "sim:";
    public void Scan(bool on) { foreach (var r in all) r.Scan(on); }
    public bool TryFound(out Found found) { foreach (var r in all) if (r.TryFound(out found)) return true; found = null!; return false; }
    public async Task<ILink> Open(string address, CancellationToken stop) { foreach (var r in all) try { return await r.Open(address, stop); } catch (IOException) { } throw new IOException("not there"); }
    public void Step(double time) { foreach (var r in all) if (r is SimThing t) t.Step(time); else if (r is SimTrainer s) s.Step(time); }
    public void Dispose() { }
}
