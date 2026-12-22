namespace Sapien.Online;

/// <summary>A few threads that split one loop and are waited for.</summary>
public sealed class Crew : IDisposable
{
    const int AtOnce = 8;
    readonly Thread[] _threads;
    readonly SemaphoreSlim _go = new(0);
    readonly CountdownEvent _done = new(1);
    Action<int> _work = _ => { };
    int _next, _count;
    volatile bool _stop;
    Exception? _failed;

    /// <param name="threads">The one that asks counts as one.</param>
    public Crew(int threads)
    {
        _threads = new Thread[Math.Max(0, threads - 1)];
        for (int i = 0; i < _threads.Length; i++) (_threads[i] = new Thread(Loop) { IsBackground = true, Name = "Crew" }).Start();
    }

    void Loop()
    {
        while (true)
        {
            _go.Wait();
            if (_stop) return;
            Take();
            _done.Signal();
        }
    }

    void Take()
    {
        try
        {
            int i;
            while ((i = Interlocked.Add(ref _next, AtOnce) - AtOnce) < _count)
                for (int k = i; k < Math.Min(i + AtOnce, _count); k++) _work(k);
        }
        catch (Exception e) { _failed ??= e; }
    }

    public void For(int count, Action<int> work)
    {
        (_work, _count, _next) = (work, count, 0);
        // so few that waking the others would take longer
        if (_threads.Length == 0 || count <= AtOnce) Take();
        else
        {
            _done.Reset(_threads.Length);
            _go.Release(_threads.Length);
            Take();
            _done.Wait();
        }
        if (_failed is { } e) { _failed = null; throw new AggregateException(e); }
    }

    public void Dispose() { _stop = true; _go.Release(Math.Max(1, _threads.Length)); }
}
