namespace Rider.Voice;

public sealed partial class Ears
{
    Thread? _thread; volatile bool _run;
    /// <summary>Opens the microphone, on a thread of its own. Only ever after the player's yes.</summary>
    public void Listen(Func<IMicrophone> open)
    {
        if (_thread != null) return; (Trouble, _run, Listening) = (null, true, true); _heard.Clear();
        _thread = new Thread(() => Work(open)) { IsBackground = true, Name = "voice", Priority = ThreadPriority.BelowNormal }; _thread.Start();
    }
    /// <summary>Closes it. What was in memory is gone.</summary>
    public void Stop() { _run = false; _thread?.Join(2000); _thread = null; (Listening, Level, _attend) = (false, 0, 0); _heard.Clear(); }
    public void Dispose() => Stop();

    void Work(Func<IMicrophone> open)
    {
        try
        {
            using var mind = new Mind(_models); using var from = open(); var piece = new float[Bands.Rate / 10]; IReadOnlyList<Phrase>? had = null;
            while (_run)
            {
                int n = from.Read(piece); Trouble = from.Trouble; if (n == 0) { Level *= 0.9f; Thread.Sleep(20); continue; }
                if (Deaf) Array.Clear(piece, 0, n);
                if (Phrases is var now && now != had) { mind.Phrases(now); had = now; }
                mind.OnlyAsked = OnlyAsked; if (_attend > _clock) mind.Attend((float)(_attend - _clock)); _attend = 0;
                float loud = 0; foreach (float s in piece.AsSpan(0, n)) loud += s * s; loud = Math.Clamp(1 + MathF.Log10(loud / n + 1e-9f) / 5, 0, 1); Level = loud > Level ? loud : Level + (loud - Level) * 0.2f;
                mind.Take(piece.AsSpan(0, n), _heard.Enqueue); _open = mind.Attends;
            }
        }
        catch (Exception e) { Trouble = "Voice commands stopped: " + e.Message; }
        finally { Array.Clear(_nothing); _open = false; }
    }
    static readonly float[] _nothing = []; volatile bool _open;
}
