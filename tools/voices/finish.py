"""A take, made ready for the game: silence cut off both ends, one loudness for everybody, mono Ogg Vorbis at 44.1 kHz."""
import pathlib, subprocess
import numpy as np, pyloudnorm, soundfile as sf

RATE, LOUD, PEAK = 44100, -19.0, 0.8


def tidy(x, rate, tail=0.12):
    """Cuts what is 45 dB under the loudest moment, keeping a breath before and the end of the last sound."""
    n = max(1, rate // 100)
    level = np.sqrt(np.convolve(x * x, np.ones(n) / n, 'same'))
    on = np.flatnonzero(level > max(level.max() * 10 ** (-45 / 20), 1e-5))
    if len(on) == 0:
        return x
    a, b = max(0, on[0] - rate // 50), min(len(x), on[-1] + int(rate * tail))
    x = x[a:b].copy()
    i, o = min(len(x), rate // 200), min(len(x), rate // 25)
    x[:i] *= np.linspace(0, 1, i)
    x[-o:] *= np.linspace(1, 0, o)
    return x


def level(x, rate):
    """To one loudness. Short lines are measured repeated, a shout keeps a little of its size and a whisper of its smallness by the caller's own choice of take, not here."""
    y = np.tile(x, int(np.ceil(rate * 0.8 / max(1, len(x)))) + 1) if len(x) < rate * 0.8 else x
    now = pyloudnorm.Meter(rate).integrated_loudness(y)
    if not np.isfinite(now):
        return x
    x = x * 10 ** ((LOUD - now) / 20)
    # the few peaks above are bent, not cut
    over = np.abs(x) > PEAK * 0.75
    k = PEAK * 0.25
    x[over] = np.sign(x[over]) * (PEAK * 0.75 + k * np.tanh((np.abs(x[over]) - PEAK * 0.75) / k))
    return x


# warnings that must be over before the next word comes, in seconds: these are said faster, at the same pitch
HURRY = {'CoachReadyStop': 1.05, 'CoachReadyStand': 1.08}


def finish(wav, ogg, quality=0):
    x, rate = sf.read(wav, dtype='float64', always_2d=True)
    x = level(tidy(x.mean(1), rate), rate)
    fast = len(x) / rate / HURRY.get(pathlib.Path(ogg).stem, 1e9)
    hurry = ['-af', f'atempo={fast:.3f}'] if fast > 1 else []
    p = subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'f32le', '-ar', str(rate), '-ac', '1', '-i', '-', '-map_metadata', '-1', '-fflags', '+bitexact', '-flags:a', '+bitexact', *hurry, '-ar', str(RATE), '-c:a', 'libvorbis', '-q:a', str(quality), str(ogg)],
                       input=x.astype('<f4').tobytes(), capture_output=True)
    if p.returncode:
        raise RuntimeError(p.stderr.decode())
    return len(x) / rate
