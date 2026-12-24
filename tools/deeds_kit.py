"""Tools of deeds_sound.py: load a recording, find what is in it, layer, squash, limit, save. Mono, 48 kHz, float.

Recordings are the free ones of deeds_sources.tsv, by their Freesound number, in the folder RIDER_SOUNDS (default /tmp/snd/raw); `python tools/deeds_kit.py`
downloads what is missing. A name with a / is a finished file of our other game, in the folder RIDER_DONE.
"""
import collections, csv, glob, os, sys, time
from concurrent.futures import ThreadPoolExecutor
from functools import lru_cache
from pathlib import Path
import numpy as np

RATE = 48000
RAW = Path(os.environ.get("RIDER_SOUNDS", "/tmp/snd/raw"))
DONE = Path(os.environ.get("RIDER_DONE", "/mnt/project-files/content/sound"))
LIST = Path(__file__).with_name("deeds_sources.tsv")
USED = set()                                                                       # every recording that was asked for: the credits have to name each


@lru_cache(maxsize=512)
def _load(name):
    import soundfile as sf
    from scipy.signal import resample_poly
    found = glob.glob(str((DONE if "/" in name else RAW) / f"{name}.*"))
    if not found: raise FileNotFoundError(f"recording {name}: run tools/deeds_kit.py")
    x, rate = sf.read(found[0], always_2d=True)
    x = x.mean(1)
    if rate != RATE:
        g = np.gcd(rate, RATE)
        x = resample_poly(x, RATE // g, rate // g)
    x = x - x.mean()
    x.setflags(write=False)
    return x


def load(name, a=0.0, b=None):
    """A recording, or its seconds a to b."""
    USED.add(str(name))
    x = _load(str(name))
    return np.array(x[at(a):None if b is None else at(b)])


class Round(list):
    """Counted round: take 5 of 3 is take 2 again."""
    def __getitem__(self, i): return super().__getitem__(i % len(self)) if isinstance(i, int) else super().__getitem__(i)


def db(x): return 10 ** (x / 20)
def at(s): return int(round(s * RATE))
def long(x): return len(x) / RATE
def clock(length): return np.arange(at(length)) / RATE


def _sos(kind, f, order):
    from scipy.signal import butter
    return butter(order, f, kind, fs=RATE, output="sos")


def low(x, f, order=2):
    from scipy.signal import sosfilt
    return sosfilt(_sos("low", f, order), x)


def high(x, f, order=2):
    from scipy.signal import sosfilt
    return sosfilt(_sos("high", f, order), x)


def band(x, a, b, order=2): return high(low(x, b, order), a, order)


def bell(x, f, gain, width=1.0):
    """Lift or cut around a frequency; zero phase, so layers stay in step."""
    from scipy.signal import sosfiltfilt
    a, b = f * 2 ** (-width / 2), min(f * 2 ** (width / 2), RATE * 0.49)
    return x + sosfiltfilt(_sos("band", [a, b], 1), x) * (db(gain) - 1)


def level(x, peak=1.0): return x * (peak / max(np.abs(x).max(), 1e-9))


def slow(x, ms):
    """How loud it is around every moment."""
    from scipy.ndimage import uniform_filter1d
    return np.sqrt(np.maximum(uniform_filter1d(x * x, max(1, at(ms / 1000)), mode="constant"), 0))


def hits(x, count=99, gap=0.18, over=-26):
    """Where separate hits are loudest, everything within `over` dB of the loudest, in time order."""
    e = slow(x, 6)
    found, left, top = [], e.copy(), e.max()
    while len(found) < count:
        i = int(left.argmax())
        if left[i] < top * db(over): break
        found.append(i)
        left[max(0, i - at(gap)):i + at(gap)] = 0
    return sorted(found)


def strokes(x, count, length, gap=0.3, over=-20, out=0.6):
    """The `count` hits that are most alike in loudness, each cut so that it peaks at once."""
    e = slow(x, 6)
    found = sorted((i for i in hits(x, 99, gap, over) if i + at(length * 0.5) < len(x)), key=lambda i: -e[i])
    return Round(strike(x[max(0, i - at(0.03)):i + at(length)], length, out) for i in sorted(found[:count]))


def strike(x, length=None, out=0.6):
    """Cut so that the loudest moment comes within the first hundredth of a second; dies away over its last part."""
    e = np.abs(x)
    top = int(e[:max(1, min(len(x), at(0.25)))].argmax())
    x = np.array(x[max(0, top - at(0.006)):])
    if length: x = x[:at(length)]
    n = at(0.002)
    x[:n] *= np.linspace(0, 1, n) ** 2
    return ends(x, 0, long(x) * out)


def ends(x, into=0.004, out=0.05):
    """No click at either end."""
    x = np.array(x)
    n, m = min(at(into), len(x) // 2), min(at(out), len(x))
    if n: x[:n] *= np.sin(np.linspace(0, np.pi / 2, n)) ** 2
    if m: x[-m:] *= np.cos(np.linspace(0, np.pi / 2, m)) ** 2
    return x


def phrases(x, gap=0.16, floor=-26, least=0.2, most=2.5):
    """Where somebody makes a sound: from and to, in seconds, loudest first."""
    e = slow(x, 25)
    on = np.concatenate([[0], (e > e.max() * db(floor)).astype(int), [0]])
    a, b = np.nonzero(np.diff(on) == 1)[0], np.nonzero(np.diff(on) == -1)[0]
    if not len(a): return []
    all = [[a[0], b[0]]]
    for i in range(1, len(a)):
        if a[i] - all[-1][1] < at(gap): all[-1][1] = b[i]
        else: all.append([a[i], b[i]])
    all = [(p, min(q, p + at(most))) for p, q in all if q - p >= at(least)]
    all.sort(key=lambda r: -e[r[0]:r[1]].max())
    return [(max(0, p / RATE - 0.02), q / RATE + 0.05) for p, q in all]


def says(x, count, gap=0.16, floor=-26, least=0.2, most=2.0, cut=70):
    """The `count` loudest utterances of a recording."""
    return Round(ends(high(x[at(a):at(b)], cut), 0.008, 0.08) for a, b in phrases(x, gap, floor, least, most)[:count])


def pitch(x, first, last=None):
    """Played faster (above 1) or slower, like tape; with `last` it glides there."""
    if last is None or last == first:
        n = int(len(x) / first)
        return np.interp(np.arange(n) * first, np.arange(len(x)), x)
    n = int(len(x) / ((first + last) / 2))
    way = np.cumsum(np.linspace(first, last, n)); way = way[way < len(x) - 1]
    return np.interp(way, np.arange(len(x)), x)


def deeper(x, share=0.7, by=0.5):
    """A second, larger throat under it, one octave down unless told otherwise, following the first one's loudness."""
    under = pitch(x, by)[:len(x)]
    under = under / np.maximum(slow(under, 40), 1e-3 * np.abs(x).max()) * slow(x, 40)
    return x + low(under, 900) * share


def squash(x, drive): return np.tanh(level(x) * db(drive))


def helmet(x):
    """Heard out of a closed helm."""
    return bell(bell(band(x, 260, 3600), 720, 8, 0.6), 1900, 5, 0.5)


def decay(x, time): return x * 10 ** (-3 * np.arange(len(x)) / RATE / time)


def swell(x, up, power=2.0, hold=0.0):
    """Rises for `up` seconds and falls away after."""
    t = np.arange(len(x)) / RATE
    end = max(long(x) - up - hold, 0.01)
    return x * np.clip(t / up, 0, 1) ** power * np.clip(1 - (t - up - hold) / end, 0, 1) ** 1.5


def limit(x, ceiling=-1.0, ahead=0.0012, release=0.05):
    """Look-ahead limiter: nothing passes the ceiling, and nothing is clipped."""
    from scipy.ndimage import minimum_filter1d, uniform_filter1d
    c = db(ceiling); peak = np.abs(x)
    if peak.max() <= c: return x
    need = np.minimum(1, c / np.maximum(peak, 1e-9))
    n = at(ahead)
    g = minimum_filter1d(need, 2 * n + 1)
    k = np.exp(-1 / (release * RATE)); held = np.empty_like(g); v = 1.0
    for i, a in enumerate(g):
        up = 1 - (1 - v) * k
        v = held[i] = a if a < up else up
    return np.clip(x * uniform_filter1d(held, n + 1), -c, c)


def mix(length, *layers):
    """Layers are (sound, gain in dB[, start in seconds]). Every layer counts from a peak of 1."""
    out = np.zeros(at(length))
    for l in layers:
        x, start = level(l[0]) * db(l[1]), at(l[2]) if len(l) > 2 else 0
        n = min(len(x), len(out) - start)
        if n > 0: out[start:start + n] += x[:n]
    return out


def room(x, seconds, wet=-12, dull=5000, seed=5, more=None):
    """A little of a place around it, made of dying noise."""
    from scipy.signal import fftconvolve
    r = np.random.default_rng(seed)
    n = at(seconds)
    answer = low(r.standard_normal(n), dull) * 10 ** (-3 * np.arange(n) / n)
    answer[:at(0.008)] = 0
    y = fftconvolve(np.concatenate([x, np.zeros(n if more is None else at(more))]), answer / np.sqrt((answer ** 2).sum()))
    out = np.concatenate([x, np.zeros(len(y) - len(x))]) + y * db(wet)
    return out[:len(x) + (n if more is None else at(more))]


def loop(x, length, over=0.8):
    """Goes round without a seam: what comes after the end is laid over the beginning."""
    n, m = at(length), at(over)
    x = np.array(x[:n + m]); t = np.linspace(0, np.pi / 2, m)
    x[:m] = x[:m] * np.sin(t) + x[n:n + m] * np.cos(t)
    return x[:n]


def even(x, ms=400, much=0.8):
    """For beds: no moment sticks out."""
    e = slow(x, ms)
    return x * (np.median(e) / np.maximum(e, np.median(e) * 0.2)) ** much


def loudest(x, ms=60):
    """dB of its loudest moment: what a sound of any length is weighed by."""
    return 20 * np.log10(max(slow(x, ms).max(), 1e-9))


def save(path, x):
    import soundfile as sf
    path = Path(path); path.parent.mkdir(parents=True, exist_ok=True)
    x = np.clip(x + np.random.default_rng(1).triangular(-1, 0, 1, x.shape) / 32768, -1, 1)
    if path.suffix != ".ogg": return sf.write(path, x, RATE, subtype="PCM_16")
    with sf.SoundFile(path, "w", RATE, 1, format="OGG", subtype="VORBIS", compression_level=0.6) as f:
        for i in range(0, len(x), RATE): f.write(x[i:i + RATE])


def fetch():
    """What the list names and the folder lacks, out of the public copy of Freesound on Hugging Face (benjamin-paine/freesound-laion-640k)."""
    import pyarrow.parquet as pq
    from huggingface_hub import HfFileSystem
    kinds = {b"fLaC": "flac", b"OggS": "ogg", b"RIFF": "wav"}
    RAW.mkdir(parents=True, exist_ok=True)
    have = {p.stem for p in RAW.glob("*")}; blocks = collections.defaultdict(list)
    with open(LIST, encoding="utf-8") as f:
        for r in csv.DictReader(f, delimiter="\t", quoting=csv.QUOTE_NONE):
            if r["file"] and r["id"] not in have: blocks[r["file"], int(r["group"])].append(r["id"])

    def one(b):
        for again in range(4):
            try:
                with HfFileSystem().open(b[0], block_size=1 << 20) as f:
                    t = pq.ParquetFile(f, pre_buffer=True).read_row_group(b[1], columns=["audio", "freesound_id"])
                where = {str(n): i for i, n in enumerate(t["freesound_id"].to_pylist())}
                for n in blocks[b]:
                    data = t["audio"][where[n]].as_py()["bytes"]
                    (RAW / f"{n}.{kinds.get(data[:4], 'mp3')}").write_bytes(data)
                return
            except OSError as e: why = e; time.sleep(4)
        print("not fetched:", blocks[b], why)
    with ThreadPoolExecutor(8) as pool: list(pool.map(one, blocks))


if __name__ == "__main__": fetch()
