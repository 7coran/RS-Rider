namespace Rider.Voice;

/// <summary>From sound to commands, without a clock or a thread of its own: tests feed it files as fast as it goes.</summary>
sealed class Mind : IDisposable
{
    /// <summary>Moments a second.</summary>
    public const int Beat = 25;
    readonly Net _net; readonly Words _words; readonly Bands _bands = new(); readonly List<float[]> _frames = []; readonly Search _name, _said;
    readonly List<(string Id, string Says, bool Guess)> _ways = []; Dictionary<int, Search.Found> _ends = []; List<float[]> _past = [];
    int _now, _until = -1, _since, _looked, _shut = -1, _talked; float _gain = 1, _loud = 0.03f, _sure; bool _asked;
    public bool OnlyAsked; public bool Attends => _now < _until; public double Time => (double)(_now * 4 + _frames.Count) / 100;
    /// <summary>For measuring: everything that was decided, also what was turned down.</summary>
    public Action<string>? Tells;

    public Mind(string folder) { _net = new(folder); _words = new(folder); (_name, _said) = (new(_net, _words), new(_net, _words)); _name.For([("hey rider", 0), ("a rider", 1), ("hi rider", 1)]); }
    public void Phrases(IReadOnlyList<Phrase> all) { _ways.Clear(); foreach (var p in all) foreach (string s in p.Says) _ways.Add((p.Id, s, p.Guess)); _said.Loose = _ways.Exists(w => w.Guess) ? 25 : 16; _said.Forget(); _said.For(_ways.Select((w, i) => (w.Says, i))); _ends.Clear(); }
    /// <summary>Commands count without the name for so many seconds from now.</summary>
    public void Attend(float seconds) { int now = _now + _frames.Count / 4; if (!Attends) Open(now, 0, true); _until = Math.Max(_until, now + (int)(seconds * Beat)); }

    public void Take(ReadOnlySpan<float> sound, Action<Heard> heard)
    {
        Span<float> even = stackalloc float[1600];
        while (sound.Length > 0)
        {
            var piece = sound[..Math.Min(1600, sound.Length)]; sound = sound[piece.Length..]; float sum = 0; foreach (float s in piece) sum += s * s; float loud = MathF.Sqrt(sum / piece.Length);
            // a quiet microphone is turned up, slowly, by the loudest it has heard lately
            _loud = MathF.Max(loud, _loud * 0.997f); float want = Math.Clamp(Level / MathF.Max(_loud, 1e-4f), 0.3f, 12), from = _gain; _gain += (want - _gain) * 0.3f;
            foreach (float v in piece) { _sum += v * v; if (++_many == Bands.Rate / Beat) { _loudness.Add(MathF.Sqrt(_sum / _many)); (_sum, _many) = (0, 0); } }
            for (int i = 0; i < piece.Length; i++) even[i] = Math.Clamp(piece[i] * (from + (_gain - from) * i / piece.Length), -1, 1);
            _bands.Take(even[..piece.Length], _frames.Add);
            while (_frames.Count >= _net.Wants) { var all = _net.Hear(_frames); _frames.RemoveRange(0, _net.Moves); _looked = 0; for (int at = 0; at < all.Length; at += _net.Wide) Moment(all.AsSpan(at, _net.Wide).ToArray(), heard); }
            if (_frames.Count - _looked >= (_name.Busy || Attends && (!_asked || _now - _talked < 50) ? Often : Seldom)) Ahead(heard);
        }
    }
    /// <summary>
    /// The net takes in more than a second at a time, which is long to wait for a "left". So in between it hears what there is so far, with the room's own hum behind it. If that is a whole command it counts,
    /// otherwise all goes back to where it was.
    /// </summary>
    void Ahead(Action<Heard> heard)
    {
        int real = _looked = _frames.Count, moments = (real - 9) / 4; if (moments < 4) return;
        var hum = new float[Bands.Many]; var some = new float[real]; for (int m = 0; m < hum.Length; m++) { for (int i = 0; i < real; i++) some[i] = _frames[i][m]; Array.Sort(some); hum[m] = some[real / 5]; }
        var all = _net.Hear([.. _frames, .. Enumerable.Repeat(hum, _net.Wants - real)], false);
        var (name, said, ends, past, now, until, since, sure, asked) = (_name.Mark(), _said.Mark(), new Dictionary<int, Search.Found>(_ends), _past.ToList(), _now, _until, _since, _sure, _asked); bool got = false;
        for (int at = 0; at < moments && !got; at++) Moment(all.AsSpan(at * _net.Wide, _net.Wide).ToArray(), h => { if (h.Id != "") { got = true; heard(h); } });
        int then = _now; name(); said(); (_ends, _past, _now, _until, _since, _sure, _asked) = (ends, past, now, until, since, sure, asked);
        // the same sound comes again, and the net may place its last piece a little later than before: until that is over nothing counts any more, else "seven" is heard twice
        if (got) { _shut = then + Echo; _until = _now; }
    }
    public static float Level = 0.1f, NameFit = -5, NameWorst = -5, Fit = 3.5f, Each = 0.5f, Worst = 3.5f, WorstEach = 0.35f, Clear = 2, Skip = 2, Guess = 6, GuessEach = 2.2f, GuessClear = 3; public static int Quiet = 8, Wait = 110, Pause = 26, Echo = 20, Often = 24, Seldom = 64;

    void Moment(float[] moment, Action<Heard> heard)
    {
        _past.Add(moment); if (_past.Count > 40) _past.RemoveAt(0); bool attends = Attends && _now >= _shut;
        if (!OnlyAsked)
        {
            _name.Clock = _now; _name.From = _shut; _name.Step(moment);
            foreach (var e in _name.Ends) if (e.Behind > NameFit && e.Worst > NameWorst && _now - e.Ended < 4 && (!attends || e.Began > _since || !_asked && e.Behind > _sure))
                {
                    Tells?.Invoke($"{_now / 25f:0.00} name behind {e.Behind:0.0} worst {e.Worst:0.0}"); Open(e.Ended + 1, e.Behind, false); _until = _now + Wait; attends = true;
                    // what came after the name has been heard already
                    int first = _now - _past.Count + 1; for (int t = Math.Max(first, e.Ended); t < _now; t++) Follow(_past[t - first], t, heard); break;
                }
        }
        if (attends) Follow(moment, _now, heard);
        _now++;
    }
    void Open(int since, float sure, bool asked) { if (!asked || since - _until > Beat) _talked = since; since = Math.Max(since, _shut); (_since, _sure, _asked) = (since, sure, asked); _said.Forget(); _said.From = since; _ends.Clear(); }

    void Follow(float[] moment, int t, Action<Heard> heard)
    {
        _said.Clock = t; _said.Step(moment); if (_said.Spoke.Count > 0 && _said.Spoke[^1] > _talked) _talked = _said.Spoke[^1];
        foreach (var e in _said.Ends) if (!_ends.TryGetValue(e.Phrase, out var had) || Worth(e) >= Worth(had)) _ends[e.Phrase] = e;
        // ears that stay open through a whole game begin anew after every silence: what was said before it, and wasn't for them, is not held against the next word
        if (_asked && _said.Spoke.Count > 0 && t - _said.Spoke[^1] > Pause) { _said.Forget(); _since = _said.From = t; _ends.Clear(); }
        if (_ends.Count == 0) return;
        int spoke = _said.Spoke.Count > 0 ? _said.Spoke[^1] : 0; var best = _ends.Values.MaxBy(Worth);
        if (t - Math.Max(spoke, best.Ended) < Quiet && t - best.Ended < 25) return;
        string id = _ways[best.Phrase].Id; float other = _ends.Values.Where(e => _ways[e.Phrase].Id != id).Select(Worth).DefaultIfEmpty(-99).Max(), worth = Worth(best), clear = worth - other;
        // a long phrase may be further off than a short one, and is still far likelier meant than a "two" in somebody's talk
        float may = -Fit - Each * best.Pieces; bool good = worth > may && clear > Clear && best.Worst > -Worst - WorstEach * best.Pieces; bool guess = !good && _ways[best.Phrase].Guess && worth > -Guess - GuessEach * best.Pieces && clear > GuessClear; if ((good || guess) && !Sounded(best)) { _ends.Clear(); return; } if (good || guess || worth > may * 3) Tells?.Invoke($"{t / 25f:0.00} {(good ? "yes" : guess ? "guess" : "no")} \"{_ways[best.Phrase].Says}\" worth {worth:0.0} worst {best.Worst:0.0} clear {clear:0.0} name {_sure:0.0}");
        if (good || guess) { heard(new(id, _ways[best.Phrase].Says, guess ? 0.2f : Math.Clamp(1 + (worth + _sure) / 25, Ears.Clear, 1))); _until = t; _shut = t + Echo; _ends.Clear(); }
        else if (t - best.Ended >= 25) { if (worth > may * 2) heard(new("", _ways[best.Phrase].Says, 0)); _ends.Clear(); }
    }
    // how loud every moment was, as it came in
    readonly List<float> _loudness = []; float _sum; int _many;
    /// <summary>Somebody made a sound there. In dead silence, as some microphones send between words, the net goes on hearing the word it heard last.</summary>
    bool Sounded(Search.Found e) { for (int t = Math.Max(0, e.Began - 6); t <= e.Ended + 2 && t < _loudness.Count; t++) if (_loudness[t] > _loud * 0.06f) return true; return false; }
    /// <summary>How well it explains all that was said since the name: every piece before or after it that belongs to nothing costs.</summary>
    float Worth(Search.Found e) { int extra = 0; foreach (int s in _said.Spoke) if (s >= _since && s < e.Began - 1 || s > e.Ended + 1) extra++; return e.Behind - Skip * extra; }
    public void Dispose() => _net.Dispose();
}
