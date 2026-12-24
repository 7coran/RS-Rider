namespace Rider.Voice;

/// <summary>Turns sound into what the net was taught on: 80 loudnesses from low to high, a hundred times a second, as Kaldi works them out.</summary>
sealed class Bands
{
    public const int Many = 80, Rate = 16000; const int Long = 400, Step = 160, Fft = 512;
    readonly float[] _window = new float[Long], _kept = new float[Long], _re = new float[Fft], _im = new float[Fft], _cos = new float[Fft / 2], _sin = new float[Fft / 2]; readonly int[] _swap = new int[Fft];
    readonly (int From, float[] Share)[] _mel = new (int, float[])[Many]; int _have;

    public Bands()
    {
        for (int i = 0; i < Long; i++) _window[i] = MathF.Pow(0.5f - 0.5f * MathF.Cos(MathF.Tau * i / (Long - 1)), 0.85f);
        for (int i = 0; i < Fft / 2; i++) (_sin[i], _cos[i]) = MathF.SinCos(-MathF.Tau * i / Fft);
        for (int i = 0; i < Fft; i++) { int r = 0; for (int b = 0; b < 9; b++) if ((i >> b & 1) != 0) r |= 256 >> b; _swap[i] = r; }
        static float Mel(float hertz) => 1127 * MathF.Log(1 + hertz / 700);
        float low = Mel(20), wide = (Mel(Rate / 2 - 400) - low) / (Many + 1);
        for (int m = 0; m < Many; m++)
        {
            float left = low + m * wide; var share = new List<float>(); int from = -1;
            for (int k = 0; k < Fft / 2; k++) { float at = (Mel((float)k * Rate / Fft) - left) / wide; if (at <= 0 || at >= 2) continue; if (from < 0) from = k; share.Add(at <= 1 ? at : 2 - at); }
            _mel[m] = (Math.Max(from, 0), [.. share]);
        }
    }
    public void Forget() { _have = 0; Array.Clear(_kept); }

    /// <summary>Takes sound of any length and calls back for every finished hundredth of a second.</summary>
    public void Take(ReadOnlySpan<float> sound, Action<float[]> each)
    {
        while (sound.Length > 0)
        {
            int n = Math.Min(sound.Length, Long - _have); sound[..n].CopyTo(_kept.AsSpan(_have)); _have += n; sound = sound[n..];
            if (_have < Long) return;
            each(Frame()); Array.Copy(_kept, Step, _kept, 0, Long - Step); _have = Long - Step;
        }
    }
    float[] Frame()
    {
        float mean = 0; foreach (float s in _kept) mean += s; mean /= Long;
        Array.Clear(_re); Array.Clear(_im);
        for (int i = 0; i < Long; i++) { float now = _kept[i] - mean, before = _kept[Math.Max(i - 1, 0)] - mean; _re[_swap[i]] = (now - 0.97f * before) * _window[i]; }
        for (int half = 1; half < Fft; half *= 2)
            for (int i = 0, skip = Fft / 2 / half; i < Fft; i += 2 * half)
                for (int j = 0; j < half; j++)
                {
                    int a = i + j, b = a + half; float c = _cos[j * skip], s = _sin[j * skip], x = _re[b] * c - _im[b] * s, y = _re[b] * s + _im[b] * c;
                    (_re[b], _im[b], _re[a], _im[a]) = (_re[a] - x, _im[a] - y, _re[a] + x, _im[a] + y);
                }
        var into = new float[Many];
        for (int m = 0; m < Many; m++) { var (from, share) = _mel[m]; float sum = 0; for (int k = 0; k < share.Length; k++) sum += share[k] * (_re[from + k] * _re[from + k] + _im[from + k] * _im[from + k]); into[m] = MathF.Log(MathF.Max(sum, 1.1920929e-7f)); }
        return into;
    }
}
