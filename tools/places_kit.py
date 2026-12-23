"""Tools for tools/places_sound.py: load a recording, find what is in it, make a loop without a seam, save. A small part of Sapien's Blender/sound/kit.py.

Recordings lie in the folder named by SAPIEN_SOUNDS (default /tmp/snd/raw), one microphone each. All at 48 kHz.
"""
import glob
import os
from functools import lru_cache
from pathlib import Path
import numpy as np
import soundfile as sf
from scipy.ndimage import uniform_filter1d
from scipy.signal import butter, fftconvolve, resample_poly, sosfiltfilt

RATE = 48000
RAW = Path(os.environ.get("SAPIEN_SOUNDS", "/tmp/snd/raw"))
used = set()       # every recording that went into something: the credits are checked against it


@lru_cache(maxsize=64)
def _load(path):
    x, rate = sf.read(path, always_2d=True)
    if rate != RATE:
        g = np.gcd(rate, RATE); x = resample_poly(x, RATE // g, rate // g, axis=0)
    return x


def load(name, start=0.0, length=None):
    path = glob.glob(str(RAW / f"{name}.*"))
    if not path: raise FileNotFoundError(f"recording {name}: python3 tools/places_sound.py -fetch")
    used.add(str(name)); x = _load(path[0]).mean(1); a = int(start * RATE)
    x = x[a:a + int(length * RATE)] if length else x[a:]
    return x - x.mean()


def db(x): return 10 ** (x / 20)
def n(s): return int(round(s * RATE))
def time(s): return np.arange(n(s)) / RATE


def low(x, f, order=2): return sosfiltfilt(butter(order, f, "low", fs=RATE, output="sos"), x, axis=0)
def high(x, f, order=2): return sosfiltfilt(butter(order, f, "high", fs=RATE, output="sos"), x, axis=0)
def band(x, a, b, order=2): return high(low(x, b, order), a, order)


def pitch(x, factor):
    """Played faster (above 1) or slower, like tape."""
    k = int(len(x) / factor); return np.interp(np.arange(k) * factor, np.arange(len(x)), x)


def slow(x, s):
    """How loud it is, over windows of so many seconds."""
    return np.sqrt(np.maximum(uniform_filter1d(x * x, max(1, n(s)), mode="nearest"), 1e-14))


def even(x, s=0.4, share=0.7, most=12):
    """Rides the gain, so that no single moment of a loop sticks out and gives it away when it comes round again."""
    e = slow(x, s); g = np.clip((np.median(e) / e) ** share, db(-24), db(most)); return x * uniform_filter1d(g, n(s / 2), mode="nearest")


def calm(x, over=9):
    """Takes the point off clicks and knocks that stand more than `over` dB out of their surroundings."""
    e, around = slow(x, 0.004), slow(x, 0.6); g = np.minimum(1, around * db(over) / e); return x * uniform_filter1d(g, n(0.004), mode="nearest")


def clean(x, down=12, quiet=15):
    """Takes the steady noise of place and microphone down: what a band never falls below is taken as noise."""
    from scipy.signal import istft, stft
    _, _, s = stft(x, RATE, nperseg=2048); m = np.abs(s); floor = np.percentile(m, quiet, axis=1, keepdims=True) * 2.2
    g = np.clip((m - floor) / np.maximum(m, 1e-9), db(-down), 1); g = uniform_filter1d(uniform_filter1d(g, 5, axis=1), 3, axis=0)
    return istft(s * g, RATE, nperseg=2048)[1][:len(x)]


def loop(x, length, cross=2.5):
    """Exactly `length` seconds that go round: the end runs over into what came before the beginning."""
    a, c = n(length), n(cross)
    if len(x) < a + c: raise ValueError(f"{len(x) / RATE:.1f} s are too short for a loop of {length} s")
    y = x[c:c + a].copy(); t = np.linspace(0, np.pi / 2, c); y[-c:] = y[-c:] * np.cos(t) + x[:c] * np.sin(t); return y


def longer(x, length, cross=1.5):
    """A short recording laid behind itself until it is long enough; each time it begins elsewhere."""
    c = n(cross); t = np.linspace(0, np.pi / 2, c); out = x.copy(); k = 0
    while len(out) < n(length):
        k += 1; y = np.roll(x, -int(len(x) * 0.381966 * k)); y = fade(y, 0.02, 0.02) if len(x) < 2 * c else y
        out = np.concatenate([out[:-c], out[-c:] * np.cos(t) + y[:c] * np.sin(t), y[c:]])
    return out[:n(length)]


def both(x, length, cross=2.5):
    """Two ears for a bed: each hears another stretch of the same place."""
    x = longer(x, length * 1.6 + cross); half = n(length * 0.55); return np.stack([loop(x, length, cross), loop(x[half:], length, cross)], 1)


def shuffled(x, length, dice, grain=(0.22, 0.42), cross=0.05):
    """The same voices in another order, syllable by syllable: talk that says nothing in any language."""
    out = np.zeros(n(length + 1)); at = 0; c = n(cross); t = np.sin(np.linspace(0, np.pi / 2, c)) ** 2
    while at < n(length):
        k = n(dice.uniform(*grain)); a = dice.integers(0, len(x) - k); y = x[a:a + k].copy(); y[:c] *= t; y[-c:] *= t[::-1]; out[at:at + k] += y[:len(out) - at]; at += k - c
    return out[:n(length)]


def fade(x, start=0.004, end=0.05):
    y = x.copy(); a, b = max(2, n(start)), max(2, n(end)); y[:a] *= np.linspace(0, 1, a); y[-b:] *= np.cos(np.linspace(0, np.pi / 2, b)) ** 2; return y


def cut(x, start, length, begin=0.004, end=0.08): return fade(x[n(start):n(start + length)], begin, end)


def phrases(x, gap=0.35, under=-22, least=0.08, before=0.03, after=0.12):
    """Where something sounds, in seconds: [(start, end, loudest)], as long as pauses are longer than `gap`."""
    e = slow(x, 0.02); on = np.nonzero(e > e.max() * db(under))[0]
    if len(on) == 0: return []
    cuts = np.nonzero(np.diff(on) > n(gap))[0]; starts = np.concatenate([[on[0]], on[cuts + 1]]); ends = np.concatenate([on[cuts], [on[-1]]])
    return [(max(0, a / RATE - before), min(len(x) / RATE, b / RATE + after), e[a:b + 1].max()) for a, b in zip(starts, ends) if (b - a) / RATE >= least]


def hall(x, seconds, wet=0.4, dull=3500, first=0.02, seed=1):
    """Far away or under a roof: an echo that dies within so many seconds. Longer than what went in."""
    dice = np.random.default_rng(seed); t = time(seconds); ir = dice.normal(size=len(t)) * 10 ** (-3 * t / seconds) * np.minimum(1, t / 0.01); ir = low(ir, dull); ir /= np.sqrt((ir ** 2).sum())
    y = np.concatenate([x, np.zeros(n(seconds))]); w = fftconvolve(y, ir)[:len(y)]; w = np.concatenate([np.zeros(n(first)), w])[:len(y)]; return y * (1 - wet) + w * wet


def mix(*layers):
    """(sound, dB): each is first made equally loud, so that the numbers say what is heard."""
    k = min(len(x) for x, _ in layers); return sum(x[:k] / max(np.sqrt((x[:k] ** 2).mean()), 1e-9) * db(gain) for x, gain in layers)


def put(into, x, at, loud=1.0): i = n(at); k = min(len(x), len(into) - i); into[i:i + k] += x[:k] * loud


def save(path, x):
    path = Path(path); path.parent.mkdir(parents=True, exist_ok=True)
    x = np.clip(x, -0.99, 0.99).astype(np.float32); q = 0.62     # 0 is best, 1 smallest
    with sf.SoundFile(str(path), "w", RATE, 1 if x.ndim == 1 else x.shape[1], format="OGG", subtype="VORBIS", compression_level=q) as f:
        for i in range(0, len(x), RATE): f.write(x[i:i + RATE])
