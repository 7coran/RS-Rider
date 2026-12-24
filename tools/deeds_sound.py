"""The sounds of fights, creatures and work: python3 tools/deeds_sound.py [part of a name]. Needs numpy, scipy, soundfile.

Cut from the free recordings of deeds_sources.tsv and from finished files of our other game, or made up here from nothing. Every name is a list of takes;
who plays which, and when, is Game/DeedNoise.cs. Creatures only ever make noises: nobody here says a word.
"""
import csv, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).parent))
from deeds_kit import *

OUT = Path(__file__).parent.parent / "Content/sound/deeds"
ALL = {}


def make(loud, *names):
    """Belongs before a function that gives the takes of each of these names, all as loud as `loud` (dB of the loudest 60 ms)."""
    def one(f): ALL[names] = (f, loud); return f
    return one


def rng(n): return np.random.default_rng(n)
def noise(length, seed): return rng(seed).standard_normal(at(length))


# ---- made from nothing

def thump(start, end, length, dies):
    """A push of air that falls in pitch: the weight in a blow."""
    t = clock(length); f = end + (start - end) * np.exp(-t / (dies * 0.4))
    return np.sin(2 * np.pi * np.cumsum(f) / RATE) * np.exp(-t / dies) * np.minimum(t / 0.0015, 1)


def struck(length, notes, seed=0, click=0.0):
    """Something hard that rings: (frequency, loudness, seconds to die)."""
    t, r = clock(length), rng(seed)
    x = sum(a * np.sin(2 * np.pi * f * t + r.uniform(0, 6.28)) * np.exp(-t * 6.9 / d) for f, a, d in notes) * np.minimum(t / 0.0008, 1)
    return x + click * noise(length, seed) * np.exp(-t / 0.002)


def whoosh(length, top, seed, low_=250, high_=2600, wide=0.7):
    """Something goes past: air that opens up and closes again, loudest at `top` seconds."""
    from scipy.signal import stft, istft
    f, t, s = stft(noise(length + 0.1, seed), RATE, nperseg=1024)
    e = np.exp(-((t - top) / np.where(t < top, top * 0.45, (length - top) * 0.38)) ** 2)
    mid = low_ * (high_ / low_) ** e
    s = s * np.exp(-(np.log2(np.maximum(f, 20)[:, None] / mid) / wide) ** 2) * e
    return ends(istft(s, RATE, nperseg=1024)[1][:at(length)], 0.01, 0.05)


def pluck(f, length, bright=0.5, seed=0):
    """A small tongue of metal over wood: the sound of having made something."""
    return struck(length, [(f, 1, length), (f * 2.0, 0.25 * bright, length * 0.5), (f * 3.98, 0.30 * bright, length * 0.22), (f * 6.9, 0.10 * bright, 0.08)], seed, 0.10)


def bubbles(length, many, seed, lo=260, hi=900, dies=0.03):
    """Drops and bubbles: each a little tone that rises as it closes."""
    r, x = rng(seed), np.zeros(at(length + 0.2))
    for _ in range(int(many * length)):
        f, d, s = lo * (hi / lo) ** r.random(), dies * r.uniform(0.6, 1.8), r.uniform(0, length)
        t = clock(d * 5); y = np.sin(2 * np.pi * f * (t + 1.6 * t * t / d * 0.12)) * np.exp(-t / d) * np.minimum(t / 0.002, 1) * r.uniform(0.2, 1)
        x[at(s):at(s) + len(y)] += y[:len(x) - at(s)]
    return x[:at(length)]


def shimmer(length, notes, seed, tremble=6):
    """Light that can be heard: thin tones that waver."""
    t, r = clock(length), rng(seed)
    return sum(np.sin(2 * np.pi * f * t * (1 + r.uniform(-0.002, 0.002)) + 3 * np.sin(2 * np.pi * r.uniform(0.5, 1.5) * tremble * t + r.uniform(0, 6))) * r.uniform(0.5, 1) for f in notes)


def zap(length, seed, rate=90):
    """Sparks: torn noise that jumps."""
    r = rng(seed); t = clock(length); gate = np.repeat(r.random(int(length * rate) + 2) ** 3, RATE // rate + 1)[:len(t)]
    return high(np.tanh(4 * noise(length, seed + 1) * gate), 900)


def throat(length, f0, vowels, seed, rough=0.3):
    """A hum with a mouth around it that changes shape: (seconds, first, second resonance) each."""
    r, t = rng(seed), clock(length); f = f0 * (1 + 0.015 * np.sin(2 * np.pi * 5.2 * t) + rough * 0.05 * low(r.standard_normal(len(t)), 25) * 40)
    ph = np.cumsum(f) / RATE; x = (ph % 1 - 0.5) + rough * 0.4 * r.standard_normal(len(t)) * (ph % 1 < 0.3); x = low(x, 2600)
    at_ = np.array([v[0] for v in vowels]); out = np.zeros(len(t)); n = at(0.04)
    for i in range(0, len(t), n // 2):
        s = x[max(0, i - n):i + n]; s0 = min(i, n); a = np.interp(i / RATE, at_, [v[1] for v in vowels]); b = np.interp(i / RATE, at_, [v[2] for v in vowels])
        y = (bell(s, a, 16, 0.5) + bell(s, b, 13, 0.4))[s0:s0 + n]; w = np.hanning(n + 2)[1:-1][:len(y)]; out[i:i + len(y)] += (y * w)[:len(out) - i]
    return out


def steps(x, moments, seed=0, spread=0.12):
    """The same thing several times, never twice alike."""
    r = rng(seed); out = np.zeros(at(max(moments) + long(x) * 1.3 + 0.05))
    for i, m in enumerate(moments):
        y = pitch(x, r.uniform(1 - spread, 1 + spread)) * r.uniform(0.6, 1); out[at(m):at(m) + len(y)] += y[:len(out) - at(m)]
    return out


def done(name, *takes): return [load(f"{name}{i}") for i in takes]
def bits(x, *moments, length=0.4, out=0.6):
    """Single hits at known seconds of a recording."""
    return [strike(x[max(0, at(m) - at(0.05)):at(m) + at(length + 0.05)], length, out) for m in moments]


# ---- those one meets. Talk: met, and now and then. Wind: the big blow is coming, it grows for a second or so. Hurt. Fall.

@make(-15, "RatTalk", "RatWind", "RatHurt", "RatFall")
def rat():
    a, b, c = load(134791), load(288941), load(472399); s = says(b, 5, 0.05, -20, 0.06); q = says(a, 3, least=0.25)
    chew = lambda n: steps(strike(high(noise(0.02, n), 1800), 0.02), np.cumsum(rng(n).uniform(0.05, 0.10, 6)), n)
    yield [mix(0.55, (deeper(pitch(s[i], 0.62), 0.5), 0), (pitch(s[j], 0.72), -4, 0.2 + 0.03 * i), (chew(i), -16, 0.05)) for i, j in ((0, 1), (2, 3), (4, 0), (1, 2))]
    yield [ends(mix(1.15, (deeper(pitch(q[i % len(q)], p, p * 1.5), 0.6), 0, 0.35), (swell(band(noise(1.0, 40 + i), 1500, 6000), 0.8), -9), (chew(9 + i), -10, 0.1)), 0.03) for i, p in ((0, 0.42), (1, 0.46), (0, 0.5))]
    yield [deeper(pitch(s[i], 1.05, 0.7), 0.4) for i in (0, 2, 3)]
    yield [mix(0.95, (deeper(pitch(c[:at(1.2)], p, p * 0.45), 0.5), 0), (thump(150, 60, 0.3, 0.07), -7, 0.6)) for p in (0.95, 0.8)]


@make(-15, "ImpTalk", "ImpWind", "ImpHurt", "ImpFall")
def imp():
    laugh, g, h, a, s = load(576984), load(482343), load(482357), load(482340), load(482364)
    yield [pitch(laugh, 1.1), pitch(laugh[at(0.3):], 0.94), mix(0.7, (pitch(g, 1.15), 0), (pitch(h, 1.5), -5, 0.35)), mix(0.75, (pitch(h, 1.35), 0), (pitch(g, 1.35), -2, 0.28))]
    yield [ends(pitch(s[at(0.2):at(1.5)], 0.85, 1.5), 0.02), ends(pitch(laugh, 0.75, 1.45), 0.02), ends(mix(1.0, (pitch(s[at(0.7):], 1.0, 1.6), 0), (pitch(laugh, 1.3), -6, 0.2)), 0.02)]
    yield [pitch(a, 1.3, 1.0), pitch(g, 1.6, 1.1), pitch(a, 1.1, 1.35)]
    yield [mix(1.1, (pitch(s, 1.5, 0.55), 0), (whoosh(0.5, 0.2, 3), -8, 0.6)), mix(1.0, (pitch(a, 1.2, 0.5), 0), (pitch(laugh, 1.1, 0.4), -5, 0.3))]


def folk(voice, more, p, wind, fall):
    """Somebody of flesh and blood: grunts, a breath that is drawn and pushed out, pain, the end."""
    e, h, d = done(f"races/{voice}Effort", 1, 2, 3), done(f"races/{voice}Pain", 1, 2, 3), done(f"races/{voice}Dying", 1, 2); air = load(353147); breath = says(air, 1, most=0.8)[0]
    yield [pitch(x, p) for x in e] + more
    yield [ends(mix(1.15, (swell(pitch(breath, 1.1), 0.5), -8), (deeper(pitch(w, p * 0.92, p * 1.08), 0.35), 0, 0.5)), 0.03) for w in wind(e)]
    yield [pitch(x, p) for x in h]
    yield [mix(long(x) / p + 0.35, (pitch(x, p, p * 0.92), 0), (body(4), -6, long(x) / p - 0.12)) for x in d + fall]


def body(seed): return mix(0.35, (load(187136, 0.34, 0.68), 0), (thump(110, 48, 0.3, 0.06), -4))


@make(-15, "ManTalk", "ManWind", "ManHurt", "ManFall")
def man():
    g = says(load(464684), 3, 0.1, most=0.7); yield from folk("BloodmarkedMan", [pitch(g[0], 1.0)], 1.0, lambda e: [g[0], g[1], e[2]], [load(345456)])


@make(-15, "BruteTalk", "BruteWind", "BruteHurt", "BruteFall")
def brute():
    g = says(load(464676), 3, 0.1, most=0.9); roar = load(607201, 0.0, 1.1)
    yield from folk("IronOrcMan", [pitch(g[0], 0.95)], 0.96, lambda e: [roar, pitch(roar, 0.88), deeper(g[0], 0.6)], [])


@make(-15, "KnightTalk", "KnightWind", "KnightHurt", "KnightFall")
def knight():
    plate = plates(); r = rng(11)
    parts = list(folk("AngelkinMan", [], 0.92, lambda e: says(load(464684), 3, 0.1, most=0.7), [load(345452)]))
    for k, takes in enumerate(parts): yield [mix(long(x) + 0.3, (helmet(x), 0), (plate[int(r.integers(len(plate)))], -9 if k != 3 else -5, 0.0 if k < 3 else max(0, long(x) - 0.3))) for x in takes]


def plates(): return [strike(load(467120, m - 0.05, m + 0.5), 0.45) for m in (4.85, 6.60, 7.96, 10.68, 13.29, 15.46, 18.25, 19.60)]


@make(-16, "MageTalk", "MageWind", "MageHurt", "MageFall")
def mage():
    # an old man who hums to himself; the blow is a chant of no words that climbs
    hum = lambda n, f, v: room(ends(throat(0.8, f, v, n, 0.5), 0.05, 0.2), 0.5, -14)
    chant = lambda n, f: room(ends(mix(1.3, (swell(throat(1.2, f, [(0, 300, 800), (0.5, 600, 1000), (1.2, 380, 2100)], n, 0.6), 1.0, 1.2), 0), (swell(throat(1.2, f * 1.5, [(0, 300, 900), (1.2, 650, 1700)], n + 9, 0.4), 1.0, 2), -7), (swell(load(338344, 0.6, 1.8), 1.0), -8)), 0.04), 0.6, -13)
    parts = list(folk("RavenfolkMan", [], 0.9, lambda e: e, []))
    yield [hum(1, 98, [(0, 300, 900), (0.8, 480, 1200)]), hum(2, 92, [(0, 520, 1100), (0.4, 320, 800), (0.8, 300, 850)]), *parts[0][:2]]
    yield [chant(3, 105), chant(4, 98), chant(5, 112)]
    yield parts[2]
    yield parts[3]


@make(-15, "BonesTalk", "BonesWind", "BonesHurt", "BonesFall")
def bones():
    a, b = load(202102), load(473526); one = done("world/HitBone", 1, 2, 3, 4); tap = [strike(high(x, 500), 0.12) for x in one]
    teeth = lambda n, every: steps(tap[n % 4], np.arange(5) * every, n, 0.08)
    yield [mix(0.6, (teeth(0, 0.07), 0), (a[at(0.85):at(1.4)], -5)), mix(0.6, (b[at(0.65):at(1.2)], 0), (teeth(1, 0.06), -4, 0.15)), mix(0.55, (teeth(2, 0.09), 0)), mix(0.7, (a[at(2.5):at(3.1)], 0), (teeth(3, 0.055), -3, 0.3))]
    quick = lambda n: np.cumsum(0.17 * 0.86 ** np.arange(16)) + rng(n).uniform(0, 0.01, 16)
    yield [ends(mix(1.25, (steps(tap[n], quick(n), n) * np.linspace(0.3, 1, len(steps(tap[n], quick(n), n))), 0), (swell(x, 1.0), -4)), 0.01) for n, x in ((0, a[at(3.0):at(4.2)]), (1, b[at(1.9):at(3.1)]), (3, a[at(3.6):at(4.8)]))]
    yield [mix(0.4, (one[i], 0), (tap[j], -4, 0.09), (tap[i], -8, 0.16)) for i, j in ((0, 1), (1, 2), (3, 0))]
    yield [mix(1.3, (one[1], 0), (load("rooms/Bones", 0, 1.2), -2, 0.05), (load("world/LandBones1"), -3, 0.18)), mix(1.3, (one[2], 0), (load("creatures/Bonewalker_Rise_1", 0, 1.1)[::-1] * np.linspace(1, 0.3, len(load("creatures/Bonewalker_Rise_1", 0, 1.1))), -2, 0.04), (load("world/LandBones2"), -2, 0.2), (load("world/LandBones3"), -6, 0.5))]


@make(-15, "BearTalk", "BearWind", "BearHurt", "BearFall")
def bear():
    a, g = load(479825), load(519599)
    yield [ends(high(deeper(pitch(g[at(p):at(q)], 1.1), 0.4), 60), 0.04, 0.2) for p, q in ((8.9, 10.1), (10.2, 11.4), (24.4, 25.6), (47.2, 48.4))]
    yield [ends(deeper(pitch(a[at(p):at(q)], 0.80, 0.92), 0.8), 0.12, 0.15) for p, q in ((0.3, 1.5), (3.2, 4.5), (6.9, 8.1))]
    yield [deeper(pitch(a[at(p):at(q)], 1.05, 0.9), 0.4) for p, q in ((2.3, 2.75), (4.7, 5.2), (1.5, 2.0))]
    yield [mix(1.7, (deeper(pitch(a[at(p):at(q)], 0.9, 0.5), 0.8), 0), (thump(90, 38, 0.5, 0.11), -1, 1.05), (body(2), -6, 1.05)) for p, q in ((4.4, 5.5), (7.6, 8.7))]


@make(-15, "HorseTalk", "HorseWind", "HorseHurt", "HorseFall")
def horse():
    n, w, s, g = load(479674), load(437110), load(479676), load(437099); hoof = lambda i: strike(load("world/StepCobble%d" % i), 0.2)
    yield [ends(s[at(0.9):at(1.75)], 0.02, 0.15), ends(s[at(5.6):at(6.4)], 0.02, 0.15), ends(g[at(8.4):at(8.95)], 0.02, 0.1), ends(g[at(34.8):at(35.6)], 0.02, 0.1)]
    yield [ends(mix(1.25, (x, 0), (steps(hoof(k), (0.55, 0.72, 0.98), k), -5)), 0.03, 0.12) for k, x in ((1, n[at(0.7):at(1.95)]), (2, w[at(10.75):at(11.95)]), (3, w[at(11.2):at(12.4)]))]
    yield [n[at(7.5):at(8.1)], n[at(5.6):at(6.2)], n[at(9.25):at(9.9)]]
    yield [mix(1.6, (pitch(x, 1.0, 0.6), 0), (thump(100, 42, 0.5, 0.1), -1, 0.95), (body(3), -4, 0.95), (hoof(5), -8, 1.12)) for x in (n[at(0.7):at(1.7)], w[at(11.0):at(12.0)])]


@make(-15, "DeadTalk", "DeadWind", "DeadHurt", "DeadFall")
def dead():
    m = [load(i) for i in (417825, 417820, 417824, 417827)]; wet = says(load(546086, 26.5, 28.6), 3, 0.05, least=0.1, most=0.4)
    yield [ends(deeper(pitch(x[:at(1.3)], p), 0.5), 0.05, 0.25) for x, p in zip(m, (0.92, 0.88, 0.95, 0.85))]
    yield [ends(deeper(pitch(x, 0.75, 1.15), 0.8), 0.15, 0.1)[:at(1.4)] for x in (m[1][at(0.3):at(1.6)], load(445992)[:at(1.3)], m[2][at(0.4):at(1.7)])]
    yield [mix(0.5, (pitch(x, 1.05, 0.85), 0), (wet[i % len(wet)], -5)) for i, x in enumerate((m[3][at(0.25):at(0.7)], m[0][at(0.0):at(0.45)], m[1][at(1.0):at(1.45)]))]
    yield [mix(1.7, (pitch(load(445982), 0.9, 0.7), 0), (body(6), -3, 1.2), (wet[0], -6, 1.25)), mix(1.6, (deeper(pitch(m[1][at(0.3):at(1.6)], 0.95, 0.5), 0.6), 0), (body(7), -3, 1.1), (wet[-1], -6, 1.2))]


@make(-16, "GhostTalk", "GhostWind", "GhostHurt", "GhostFall")
def ghost():
    h, w, b = load(432778), load(377737), load(338344)
    far = lambda x, p, q=None: room(ends(band(pitch(x, p, q), 220, 4200), 0.12, 0.3), 1.1, -5, 3500, more=0.5)
    yield [far(b[at(1.6):at(2.7)], 1.1), far(w[at(0.6):at(1.6)], 1.7, 1.3), far(h[at(1.2):at(2.2)], 1.25, 0.95), far(load("creatures/Mourner_Idle_1", 0, 1.3), 1.2)]
    yield [ends(far(np.concatenate([x[::-1]]), 0.9, 1.5), 0.2, 0.1)[:at(1.5)] for x in (h[at(1.4):at(2.8)], w[at(3.6):at(5.0)], h[at(3.2):at(4.6)])]
    yield [far(h[at(p):at(p + 0.5)], 1.6, 1.1)[:at(0.7)] for p in (1.5, 2.8, 4.1)]
    yield [far(h[at(2.8):at(4.2)], 1.3, 0.5), mix(1.9, (far(w[at(4.3):at(5.6)], 1.9, 0.7), 0), (far(b[at(3.0):at(4.4)], 1.3, 0.7), -4))]


@make(-15, "GiantTalk", "GiantWind", "GiantHurt", "GiantFall")
def giant():
    g, d, foot = load(627025), load(607201), load(622737); p = [g[at(a):at(b)] for a, b in ((2.6, 3.5), (4.0, 5.0), (7.7, 8.7), (9.0, 9.9), (11.6, 12.5), (13.2, 14.1), (14.6, 15.5), (20.5, 21.3))]
    stomp = [strike(foot[at(m - 0.1):at(m + 0.6)], 0.55) for m in (2.6, 5.33, 8.98, 11.76)]
    yield [ends(deeper(pitch(p[i], 0.78), 0.6), 0.03, 0.15) for i in (0, 1, 3, 6)]
    yield [ends(mix(1.5, (swell(load(f"creatures/SmugglerBruiser_Wind_{i}"), 0.7, 0.8, 0.4), -4), (deeper(pitch(x, 0.68, 0.85), 0.8), 0, 0.15), (stomp[i % 4], -5, 0.0)), 0.02, 0.15) for i, x in ((1, d[at(0.2):at(1.2)]), (2, p[2]), (3, p[4]))]
    yield [deeper(pitch(x[:at(0.5)], 0.9, 0.75), 0.6) for x in (p[5], p[7], d[at(1.2):at(1.7)])]
    yield [mix(2.1, (deeper(pitch(x, 0.75, 0.55), 0.7), 0), (stomp[0], 1, 1.25), (thump(70, 30, 0.6, 0.16), 1, 1.27), (load(521956, 0.2, 1.1), -9, 1.3)) for x in (d[at(1.0):at(2.0)], p[1])]


@make(-15, "DemonTalk", "DemonWind", "DemonHurt", "DemonFall")
def demon():
    v, q = load(444444), load(411751); e, h, d = (done("races/HellforgedMan" + k, *range(1, n + 1)) for k, n in (("Effort", 3), ("Pain", 3), ("Dying", 2)))
    hot = lambda n, length: swell(low(np.tanh(3 * band(noise(length, n), 60, 900) * (1 + low(noise(length, n + 1), 30) * 12)), 2400), length * 0.7)
    yield [ends(deeper(pitch(x, 0.8), 0.9), 0.04, 0.2) for x in (v[at(1.2):at(2.1)], v[at(2.7):at(3.6)], q[at(1.4):at(2.2)], v[at(4.6):at(5.6)])]
    yield [ends(mix(1.45, (deeper(pitch(x, 0.72, 0.95), 0.9), 0), (hot(20 + i, 1.4), -7)), 0.08, 0.1) for i, x in enumerate((v[at(5.8):at(7.0)], q[at(0.9):at(2.1)], v[at(7.0):at(8.1)]))]
    yield [deeper(pitch(x, 0.82, 0.72), 0.8) for x in h]
    yield [mix(1.9, (deeper(pitch(x, 0.8, 0.5), 1.0), 0), (hot(31 + i, 1.5), -4, 0.2), (thump(80, 32, 0.6, 0.14), 0, 1.15)) for i, x in enumerate(d)]


@make(-14, "DragonTalk", "DragonWind", "DragonHurt", "DragonFall")
def dragon():
    a, b, c = load(479380), load(411755), load(411756)
    yield [ends(deeper(pitch(x, 0.95), 0.5), 0.06, 0.25) for x in (a[at(8.6):at(9.9)], a[at(11.9):at(13.1)], c[at(0.4):at(1.6)], a[at(36.9):at(38.1)])]
    # it breathes in, and one can hear what for
    yield [ends(mix(1.7, (swell(band(noise(1.6, 50 + i), 300, 2600), 1.35, 1.6), -5), (deeper(pitch(x, 0.75, 1.0), 0.7), 0, 0.1), (swell(zap(1.5, 60 + i, 35), 1.4, 3), -16)), 0.06, 0.08) for i, x in enumerate((b[at(0.3):at(1.7)], a[at(34.4):at(35.8)], a[at(0.5):at(1.9)]))]
    yield [deeper(pitch(x, 1.1, 0.95), 0.4) for x in (b[at(2.6):at(3.2)], a[at(9.55):at(10.15)], a[at(12.6):at(13.2)])]
    yield [mix(2.6, (deeper(pitch(x, 0.95, 0.5), 0.8), 0), (thump(65, 28, 0.8, 0.2), 1, 1.75), (body(8), -5, 1.75), (load(521956, 0.2, 1.2), -9, 1.8)) for x in (b[at(0.3):at(1.7)], a[at(0.6):at(2.0)])]


@make(-15, "HoundTalk", "HoundWind", "HoundHurt", "HoundFall")
def hound():
    g, s, f, y = load(461519), load(461518), load(461516), load(439535)
    yield [ends(deeper(pitch(x, 0.85), 0.5), 0.05, 0.15) for x in (g[at(1.9):at(3.0)], g[at(4.4):at(5.4)], s[at(1.9):at(3.0)], g[at(26.4):at(27.4)])]
    yield [ends(mix(1.35, (swell(deeper(pitch(x, 0.72, 0.9), 0.6), 0.7, 1), -2), (deeper(pitch(k, 0.8), 0.6), 0, 0.92)), 0.05, 0.08) for x, k in ((g[at(14.8):at(15.9)], f[at(6.02):at(6.4)]), (g[at(22.0):at(23.1)], f[at(7.6):at(7.95)]), (s[at(1.2):at(2.3)], f[at(10.2):at(10.5)]))]
    cry = f[at(8.1):at(8.5)]
    yield [pitch(cry, 1.0, 1.5), pitch(f[at(12.6):at(13.0)], 1.1, 1.5), pitch(y[at(10.2):at(10.6)], 1.1, 1.6)]
    yield [mix(1.4, (pitch(cry, 1.3, 0.8), 0), (deeper(pitch(g[at(8.1):at(9.0)], 0.9, 0.45), 0.5), -3, 0.28), (body(9), -3, 1.0)), mix(1.4, (pitch(y[at(10.2):at(10.8)], 1.35, 0.7), 0), (deeper(pitch(g[at(14.8):at(15.6)], 0.9, 0.45), 0.5), -4, 0.35), (body(5), -3, 1.0))]


@make(-17, "IceCracks")
def ice():
    a, b = load(422618), load(422621); yield [strike(high(x[at(m - 0.05):at(m + 0.55)], 250), 0.45) for x, m in ((a, 0.71), (a, 1.35), (b, 0.81), (b, 1.59))]


def coins_in(length, many, seed, spread=0.5):
    """So many coins, one after another, off a real heap of them."""
    x = load(118862); c = [strike(high(x[at(m - 0.02):at(m + 0.25)], 1200), 0.22) for m in (0.22, 0.52, 0.97, 1.25, 1.61, 1.98, 2.26, 2.54)]; r = rng(seed); out = np.zeros(at(length))
    for i, m in enumerate(np.sort(r.beta(1, 2.2, many)) * spread):
        y = pitch(c[int(r.integers(len(c)))], r.uniform(0.85, 1.2)) * (1 if i == 0 else r.uniform(0.35, 0.9)); m = 0 if i == 0 else m; out[at(m):at(m) + len(y)] += y[:len(out) - at(m)]
    return out


def keys(a, length=0.6): return high(load(173943, a, a + length), 700)


@make(-15, "TollTalk", "TollWind", "TollHurt", "TollFall")
def toll():
    # small, round and sure of himself; his purse is always with him
    c = [says(load(197728, a, b), 1, most=0.8)[0] for a, b in ((2.4, 3.2), (4.8, 5.9), (9.5, 10.7))]; parts = list(folk("GravelingMan", [], 0.9, lambda e: [pitch(c[1], 0.8), pitch(c[2], 0.8), e[0]], []))
    yield [mix(0.8, (deeper(pitch(x, 0.85), 0.4), 0), (coins_in(0.5, 5, i), -9, 0.25)) for i, x in enumerate((*c, parts[0][1]))]
    yield [mix(1.4, (x, 0), (steps(coins_in(0.25, 5, 7 + i, 0.1), np.arange(6) * 0.19, i), -5, 0.1)) for i, x in enumerate(parts[1])]
    yield [mix(0.6, (x, 0), (coins_in(0.4, 4, 12 + i, 0.2), -8, 0.06)) for i, x in enumerate(parts[2])]
    yield [mix(1.9, (x, 0), (coins_in(1.4, 34, 17 + i, 1.0), -3, 0.35)) for i, x in enumerate(parts[3])]


@make(-16, "CuratorTalk", "CuratorWind", "CuratorHurt", "CuratorFall")
def curator():
    # disapproves: a dry throat, a tongue that clicks, a breath drawn in horror; and something of the collection breaks
    c = [says(load(197728, a, b), 1, most=0.8)[0] for a, b in ((7.1, 8.2), (12.0, 12.5), (13.5, 14.1))]; tut = strike(struck(0.05, [(1750, 1, 0.02), (3100, 0.6, 0.012)], 3, 0.5), 0.05)
    gasp = swell(band(load(353147, 0.0, 1.0), 700, 5000), 0.55); vase = [strike(load("world/BreakClay%d" % i), 0.6) for i in (1, 2)]; parts = list(folk("RavenfolkMan", [], 0.96, lambda e: e, []))
    yield [pitch(c[0], 1.08), steps(tut, (0, 0.21, 0.42), 1, 0.05), pitch(c[1], 1.05), mix(0.7, (steps(tut, (0, 0.19), 2, 0.05), 0), (pitch(c[2], 1.1), -2, 0.3))]
    yield [ends(mix(1.2, (gasp, -4), (pitch(x, 0.95, 1.15), 0, 0.55)), 0.04) for x in (parts[0][0], parts[0][1], parts[0][2])]
    yield parts[2]
    yield [mix(1.5, (x, 0), (vase[i], -3, long(x) - 0.15), (body(1), -7, long(x) - 0.2)) for i, x in enumerate(parts[3])]


@make(-15, "LadyTalk", "LadyWind", "LadyHurt", "LadyFall")
def lady():
    # the landlady: a throat cleared like a door being locked, her keys, and a laugh nobody wants to hear twice
    c, l, h, s = load(586979), load(189277), load(218190), load(464672)
    yield [mix(0.95, (pitch(x, 0.93), 0), (keys(m, 0.5), -11, 0.4)) for x, m in ((c[at(1.7):at(2.5)], 3.5), (c[at(4.8):at(5.5)], 7.5), (c[at(7.6):at(8.3)], 9.57), (pitch(l[at(6.8):at(7.5)], 0.9), 11.15))]
    yield [ends(mix(1.4, (swell(keys(m, 1.2), 1.0, 1), -6), (deeper(pitch(x, 0.85, 1.0), 0.4), 0, 0.35)), 0.02, 0.12) for x, m in ((l[at(0.45):at(1.4)], 15.7), (s[at(0.65):at(1.5)], 18.6), (l[at(4.9):at(5.8)], 23.4))]
    yield [pitch(x, 0.95) for x in (h[at(2.0):at(2.55)], h[at(7.4):at(7.85)], s[at(0.05):at(0.6)])]
    yield [mix(1.7, (pitch(h[at(8.05):at(9.2)], 1.0, 0.8), 0), (keys(26.3, 0.7), -5, 1.0), (body(2), -4, 1.05)), mix(1.7, (pitch(h[at(11.3):at(12.4)], 1.0, 0.75), 0), (keys(20.7, 0.7), -5, 0.95), (body(3), -4, 1.0))]


@make(-15, "WindTalk", "WindWind", "WindHurt", "WindFall")
def wind():
    # nobody there: only air, that whistles round something with a mouth
    h, g = load(113173), load(113174)
    face = lambda n, f, up, length, wide=0.22: swell(sum(band(noise(length, n + k), f * m * (1 - wide * 0.3), f * m * (1 + wide * 0.3)) * a for k, (m, a) in enumerate(((1, 1), (1.52, 0.5), (2.3, 0.35)))), up, 1.3)
    gust = lambda x, p, q, up: swell(high(pitch(x, p, q), 120), up, 1.2)
    yield [mix(1.6, (gust(h[at(2.8):at(4.4)], 1.1, 0.95, 0.6), 0), (face(70 + i, f, 0.6, 1.5), -7)) for i, f in enumerate((520, 430, 610, 380))]
    yield [ends(mix(2.0, (gust(g[at(a):at(a + 2.4)], 0.9, 1.7, 1.6), 0), (pitch(face(80 + i, 480, 1.7, 2.6), 0.8, 1.7), -3), (whoosh(1.9, 1.5, 85 + i, 200, 2400), -4)), 0.05, 0.12) for i, a in enumerate((7.4, 10.4, 13.5))]
    yield [pitch(mix(0.9, (whoosh(0.8, 0.12, 90 + i, 300, 1900), 0), (face(93 + i, 700, 0.1, 0.8), -5)), 1.1, 0.7) for i in range(3)]
    yield [mix(3.0, (gust(h[at(5):at(9)], 1.7, 0.6, 0.3), 0), (pitch(face(97 + i, 760, 0.3, 3.2), 1.4, 0.5), -4)) for i in range(2)]


# ---- what they strike with, and what hits the rider

@make(-14, "FoeBite", "FoeBlade", "FoeClub", "FoeBolt", "FoeFire", "FoeGust", "FoeHoof")
def foes():
    jaw = done("world/HitBone", 1, 2, 3); f = says(load(461516), 4, least=0.15, most=0.35); flesh = done("world/HitFlesh", 1, 2, 3, 4)
    yield [strike(mix(0.42, (high(jaw[i], 400), -2), (flesh[i], 0, 0.004), (deeper(pitch(f[i], 0.8), 0.4), -5, 0.01)), 0.42) for i in range(3)]
    yield [strike(mix(0.45, (x, 0), (plates()[i], -6), (flesh[i], -4)), 0.45) for i, x in enumerate(done("world/HitBlade", 1, 2, 3))]
    p = load(535362); yield [strike(mix(0.48, (strike(p[at(m - 0.05):at(m + 0.4)], 0.4), 0), (thump(120, 45, 0.4, 0.09), 0), (jaw[i], -12)), 0.48) for i, m in enumerate((0.76, 1.28, 2.60))]
    yield [mix(0.7, (strike(squash(zap(0.6, 3 + i, 70) * np.exp(-clock(0.6) / 0.14), 6), 0.6), -4), (thump(170, 50, 0.5, 0.1), 0), (load(f"world/SpellHit{i + 1}"), -3)) for i in range(3)]
    fire = load(395038); yield [mix(1.3, (swell(fire[at(m):at(m + 1.3)], 0.12, 1, 0.2), 0), (whoosh(1.1, 0.14, 5 + i, 150, 1500), -2), (thump(90, 40, 0.5, 0.12), -3)) for i, m in enumerate((5.85, 7.35, 9.92))]
    yield [mix(1.1, (whoosh(1.0, 0.13, 15 + i, 180, 1600), 0), (swell(load(113174, 8 + i, 9 + i), 0.12), -4), (thump(90, 45, 0.4, 0.1), -6)) for i in range(3)]
    yield [strike(mix(0.42, (load(f"world/StepCobble{i}"), -3), (thump(140, 55, 0.35, 0.07), 0), (flesh[i], -3)), 0.42) for i in (1, 2, 3)]


@make(-15, "DodgeBy", "BreakFree", "ShieldRing")
def met():
    yield [whoosh(0.6, 0.16, 100 + i, 220, h) for i, h in enumerate((3200, 2600, 3800, 2900))]
    tear = load(492475); yield [mix(0.75, (strike(x, 0.4), -2), (whoosh(0.7, 0.16, 110 + i, 200, 2400), 0, 0.03), (thump(130, 60, 0.3, 0.07), -3)) for i, x in enumerate((tear[at(5.4):at(5.9)], tear[at(9.85):at(10.3)], tear[at(16.1):at(16.6)]))]
    b = load(588277); yield [mix(0.9, (strike(b[at(m - 0.03):at(m + 0.6)], 0.6), -3), (struck(0.9, [(p * f, a, d) for f, a, d in ((523, 1, 0.9), (831, 0.6, 0.6), (1397, 0.4, 0.4))], i), -4), (thump(150, 70, 0.3, 0.08), -4)) for i, (m, p) in enumerate(((2.52, 1), (6.97, 0.9), (11.96, 1.12)))]


# ---- what a blow lands on

@make(-14, "OnFlesh", "OnHide", "OnBone", "OnPlate", "OnStone", "OnGhost", "OnScale")
def lands():
    f, b, k, s = (done("world/" + n, *range(1, m + 1)) for n, m in (("HitFlesh", 4), ("HitBlade", 4), ("HitBone", 4), ("HitStone", 3))); g = load(241950); punch = bits(g, 1.24, 3.19, 4.67, 6.50, 7.80, length=0.35)
    cut = lambda i: strike(high(b[i % 4], 1800), 0.2)
    yield [strike(mix(0.36, (f[i % 4], 0), (punch[i], -3), (cut(i), -11)), 0.36) for i in range(5)]
    yield [strike(mix(0.38, (low(punch[i], 1500), 0), (strike(band(load("world/BulletCloth%d" % (i % 3 + 1)), 150, 2500), 0.25), -4), (cut(i), -13)), 0.38) for i in range(5)]
    crack = load(202102); c = bits(high(crack, 300), 1.29, 2.57, 3.16, 4.43, 4.75, length=0.2)
    yield [strike(mix(0.36, (k[i % 4], 0), (c[i], -3, 0.005)), 0.36) for i in range(5)]
    m = done("world/HitMetal", 1, 2, 3, 4); a = plates(); yield [strike(mix(0.46, (m[i % 4], -2), (b[i % 4], -4), (a[i], -4), (thump(160, 80, 0.2, 0.04), -4)), 0.46) for i in range(5)]
    r = load(558414); t = bits(r, 1.86, 4.21, 6.58, 8.99, 11.37, length=0.3); yield [strike(mix(0.4, (s[i % 3], 0), (t[i], -5), (load(569503 if i % 2 else 569508, 0, 0.35), -10)), 0.4) for i in range(5)]
    yield [mix(0.6, (whoosh(0.5, 0.05, 120 + i, 300, 1800), 0), (swell(shimmer(0.5, (620 + 40 * i, 930, 1420), i), 0.02, 1), -8), (low(f[i % 4], 500), -4)) for i in range(4)]
    yield [strike(mix(0.42, (punch[i], 0), (high(k[i % 4], 700), -5), (strike(high(m[i % 4], 2500), 0.15), -14), (thump(120, 60, 0.3, 0.06), -3)), 0.42) for i in range(5)]


# ---- what the rider strikes with

@make(-17, "SwordSwing", "BowPull", "BowLoose", "ArrowStick")
def arms():
    sw = done("world/Swing", 1, 2, 3, 4)
    yield [mix(0.42, (x, 0), (whoosh(0.4, 0.13, 130 + i, 400, 3600, 0.5), -5), (struck(0.35, [(3100 + 170 * i, 1, 0.3), (4720 + 90 * i, 0.5, 0.2)], i) * np.clip(clock(0.35) / 0.1, 0, 1), -24, 0.05)) for i, x in enumerate(sw + [pitch(sw[0], 1.12)])]
    d = load(490556); yield [ends(x, 0.04, 0.08) for x in (d[at(0.0):at(0.8)], pitch(d[at(0.9):at(1.8)], 1.08), pitch(d[at(0.2):at(1.0)], 0.93))]
    rel = [load(384915, 0.2, 0.7), load(384916, 0.1, 0.6), load(384917, 0.32, 0.8), load(384918, 0.07, 0.6)]; snap = load(394178)
    yield [strike(mix(0.45, (strike(high(x, 70), 0.4), 0), (pitch(snap, p), -4), (struck(0.4, [(176 * p, 1, 0.25), (351 * p, 0.6, 0.18), (530 * p, 0.3, 0.1)], i), -7), (whoosh(0.35, 0.06, 140 + i, 700, 4500, 0.4), -10, 0.02)), 0.45) for i, (x, p) in enumerate(zip(rel, (1, 0.94, 1.06, 0.98)))]
    hit = [load(534943), load(534944), load(534945), load(534946)]; yield [strike(mix(0.4, (strike(x, 0.38), 0), (load(f"world/ArrowHit{i % 3 + 1}"), -4), (thump(190, 90, 0.15, 0.03), -5)), 0.4) for i, x in enumerate(hit)]


# element: what its cast gathers, what flies, what bursts
@make(-15, *[f"Spell{e}{k}" for e in ("Air", "Earth", "Fire", "Chaos", "Nature", "Death", "Blood", "Wrath") for k in ("Cast", "Fly", "Hit")])
def spells():
    rise = lambda x, up=0.75: ends(swell(x, up, 1.6), 0.02, 0.08)
    fire, arc = load(395038), load(393823); wet = says(load(546086, 26.5, 28.6), 3, 0.05, least=0.1, most=0.5); bang = done("world/SpellHit", 1, 2, 3)
    def three(cast, fly, hit): return [cast(0), cast(1)], [fly(0), fly(1)], [hit(0), hit(1), hit(2)]
    burst = lambda i, weight=0: (thump(150 - 25 * weight, 48 - 8 * weight, 0.5, 0.09 + 0.04 * weight), -2)
    yield from three(lambda i: rise(mix(0.95, (whoosh(0.95, 0.7, 200 + i, 300, 2400), 0), (load(113173, 3 + i, 3.95 + i), -7))),
                     lambda i: whoosh(0.45, 0.12 + 0.05 * i, 204 + i, 500, 5200 - 1500 * i, 0.5),
                     lambda i: mix(0.6, (whoosh(0.55, 0.05, 206 + i, 400, 3400), 0), burst(i), (bang[i], -8)))
    stone = lambda i, a=0.3: load((569502, 569503, 569508)[i % 3], 0, a)
    yield from three(lambda i: rise(mix(0.95, (low(noise(0.95, 210 + i), 160), 0), (load(521956, 0.3 + 0.8 * i, 1.25 + 0.8 * i), -4))),
                     lambda i: mix(0.45, (low(whoosh(0.45, 0.15, 213 + i, 120, 900), 1500), 0), (stone(i, 0.4), -10)),
                     lambda i: mix(0.75, (stone(i, 0.7), 0), burst(i, 1), (done("world/HitStone", 1, 2, 3)[i], -3)))
    yield from three(lambda i: rise(mix(0.95, (fire[at(10.2 + i):at(11.15 + i)], 0), (whoosh(0.9, 0.7, 220 + i, 150, 1300), -5))),
                     lambda i: mix(0.5, (whoosh(0.5, 0.13, 223 + i, 250, 2000), 0), (swell(fire[at(7.4 + 0.3 * i):at(7.9 + 0.3 * i)], 0.1, 1), -3)),
                     lambda i: mix(0.9, (swell(fire[at((5.9, 7.4, 12.8)[i]):at((5.9, 7.4, 12.8)[i] + 0.9)], 0.01, 1), 0), burst(i, 1), (bang[i], -6), (crackles(0.8, 26, 226 + i), -9)))
    yield from three(lambda i: rise(mix(0.95, (zap(0.95, 230 + i, 60), -3), (shimmer(0.95, (311, 466, 739, 1108), 230 + i, 14), -3))),
                     lambda i: mix(0.45, (zap(0.45, 233 + i, 120) * np.exp(-clock(0.45) / 0.16), 0), (pitch(shimmer(0.7, (880, 1244), 4 + i, 20), 1.8, 0.8)[:at(0.45)] * np.exp(-clock(0.45) / 0.14), -5)),
                     lambda i: mix(0.65, (zap(0.6, 236 + i, 80) * np.exp(-clock(0.6) / 0.1), -2), burst(i), (strike(arc[at((1.71, 8.67, 13.53)[i] - 0.05):at((1.71, 8.67, 13.53)[i] + 0.4)], 0.4), -4), (bang[i], -4)))
    leaf = load(117884)
    yield from three(lambda i: rise(mix(0.95, (load(498403, 14.3 + i, 15.25 + i), -2), (shimmer(0.95, (392, 587, 784), 240 + i, 3), -4), (bubbles(0.95, 18, 240 + i, 300, 900), -8))),
                     lambda i: mix(0.45, (whoosh(0.45, 0.14, 243 + i, 500, 2600), -2), (swell(leaf[at(5.6 + i):at(6.05 + i)], 0.12, 1), 0)),
                     lambda i: mix(0.7, (strike(load("world/BreakWood%d" % (i + 1)), 0.4), -4), (leaf[at((6.5, 7.5, 8.1)[i]):at((6.5, 7.5, 8.1)[i] + 0.5)], -5), burst(i), (struck(0.7, [(294, 1, 0.7), (440, 0.7, 0.6), (587, 0.5, 0.4)], i), -5)))
    moan = load(432778)
    yield from three(lambda i: rise(room(mix(0.95, (pitch(moan[at(1.3 + i):at(2.0 + i)], 0.7), 0), (shimmer(0.95, (110, 164.8, 233), 250 + i, 2), -4)), 0.7, -7, 2500, more=0.05)),
                     lambda i: mix(0.5, (whoosh(0.5, 0.17, 253 + i, 160, 1100), 0), (pitch(moan[at(2.6 + i):at(3.1 + i)], 1.5, 0.9), -5)),
                     lambda i: room(mix(0.8, (thump(85, 30, 0.7, 0.2), 0), (struck(0.8, [(98, 1, 0.8), (233, 0.6, 0.7), (349, 0.35, 0.5)], i), -4), (bang[i], -8), (pitch(moan[at(3.2 + 0.4 * i):at(3.7 + 0.4 * i)], 1.2, 0.7), -9)), 0.6, -9, 2000, more=0.2))
    beat = lambda: steps(thump(75, 42, 0.18, 0.05), (0, 0.16, 0.48, 0.64), 3, 0.03)
    yield from three(lambda i: rise(mix(0.95, (beat(), 0), (bubbles(0.95, 30, 260 + i, 140, 420, 0.05), -6), (whoosh(0.95, 0.75, 262 + i, 150, 900), -6))),
                     lambda i: mix(0.45, (whoosh(0.45, 0.13, 263 + i, 250, 1500), 0), (bubbles(0.4, 50, 263 + i, 200, 700), -7)),
                     lambda i: mix(0.65, (strike(wet[i % len(wet)], 0.45), 0), burst(i, 1), (load(f"world/HitFlesh{i + 1}"), -4), (bang[i], -9)))
    yield from three(lambda i: rise(mix(0.95, (fire[at(10.4 + i):at(11.35 + i)], -3), (zap(0.95, 270 + i, 50), -5), (shimmer(0.95, (73.4, 110, 155.6, 311), 270 + i, 5), 0))),
                     lambda i: mix(0.5, (whoosh(0.5, 0.14, 273 + i, 130, 2600, 0.9), 0), (zap(0.45, 274 + i, 90) * np.exp(-clock(0.45) / 0.2), -7)),
                     lambda i: mix(1.0, (thump(100, 30, 0.8, 0.18), 0), (load(180327, 6.45 + 0.02 * i, 7.3), -5), (swell(fire[at(13.0 + 0.3 * i):at(13.9 + 0.3 * i)], 0.01, 1), -4), (bang[i], -4), (zap(0.5, 276 + i, 90) * np.exp(-clock(0.5) / 0.1), -8)))


def crackles(length, many, seed, soft=1500):
    """Dry wood in a fire: single sharp cracks, small ones mostly."""
    r, x = rng(seed), np.zeros(at(length + 0.1))
    for m in np.sort(r.uniform(0, length, int(many * length))):
        n = at(r.uniform(0.001, 0.006)); y = r.standard_normal(n) * np.exp(-np.linspace(0, 6, n)) * r.random() ** 3; x[at(m):at(m) + n] += y
    return high(x, soft)[:at(length)]


@make(-11, "GreatCleave", "GreatPin", "GreatDrain", "FinishBlow")
def great():
    s, big = done("world/SwingBig", 1, 2, 3), done("world/SpellBig", 1, 2); b, m = done("world/HitBlade", 1, 2, 3), done("world/HitMetal", 1, 2)
    yield [mix(1.3, (s[i], -3), (whoosh(0.5, 0.2, 280 + i, 200, 3000), -5), (b[i], 0, 0.24), (m[i], -4, 0.24), (thump(110, 34, 0.8, 0.17), 1, 0.24), (struck(1.0, [(740, 1, 1.0), (1180, 0.6, 0.8), (1890, 0.4, 0.5)], i), -13, 0.24)) for i in (0, 1)]
    shots = [load(384915, 0.2, 0.7), load(384916, 0.1, 0.6)]; hit = [load(534943), load(534944)]
    yield [mix(1.2, (shots[i], -1), (load(394178), -4), (whoosh(0.45, 0.1, 284 + i, 700, 5200, 0.4), -6), (strike(hit[i], 0.5), 0, 0.27), (thump(140, 45, 0.6, 0.12), 0, 0.27), (load("world/BreakWood%d" % (i + 1)), -8, 0.27), (struck(0.7, [(208, 1, 0.5), (415, 0.5, 0.4), (623, 0.3, 0.3)], i), -9, 0.28)) for i in (0, 1)]
    yield [mix(1.8, (big[i][:at(1.2)], -3), (thump(95, 34, 0.8, 0.17), 0, 0.12), (ends(pitch(shimmer(1.3, (392, 494, 587, 784), 290 + i, 4), 0.8, 1.2)[:at(1.2)], 0.3, 0.5), -9, 0.5), (whoosh(1.0, 0.8, 292 + i, 200, 2000), -8, 0.2)) for i in (0, 1)]
    yield [mix(1.5, (b[i], -2), (load(f"world/HitBone{i + 1}"), -2, 0.01), (thump(120, 30, 1.0, 0.24), 2), (load(180327, 6.47, 7.6), -9, 0.02), (load(f"world/Swing{i + 1}"), -8), (struck(1.3, [(294, 1, 1.3), (440, 0.7, 1.1), (587, 0.5, 0.9), (880, 0.3, 0.6)], i), -9, 0.05)) for i in (0, 1, 2)]


# ---- what helps

@make(-18, "SpiritFull", "PrayerOn", "PrayerOff", "PrayerGone", "PrayerSaves")
def prayers():
    bowl = lambda f, length, n: room(struck(length, [(f, 1, length), (f * 1.004, 0.6, length), (f * 2.71, 0.35, length * 0.5), (f * 5.2, 0.12, length * 0.2)], n, 0.03), 0.8, -12)
    yield [room(mix(1.0, (pluck(587, 0.9), 0), (pluck(880, 0.8), -1, 0.09), (whoosh(0.5, 0.2, 300, 400, 3200), -12)), 0.5, -14)]
    yield [mix(1.4, (bowl(p, 1.3, 1), 0), (bowl(p * 1.5, 1.0, 2), -5, 0.08), (swell(shimmer(1.2, (p * 2, p * 3), 3, 2), 0.4), -13)) for p in (392, 440, 349)]
    yield [mix(0.8, (bowl(330, 0.7, 4), 0), (bowl(262, 0.7, 5), -3, 0.07))]
    yield [mix(1.7, (bowl(294, 1.0, 6), 0), (bowl(233, 1.4, 7), -1, 0.22), (whoosh(1.2, 0.3, 303, 200, 1000), -9, 0.2))]
    yield [mix(2.4, (whoosh(0.9, 0.7, 305, 300, 3000), -6), (bowl(392, 2.0, 8), 0, 0.3), (bowl(494, 1.9, 9), -2, 0.38), (bowl(587, 1.8, 10), -3, 0.46), (swell(shimmer(1.8, (784, 988, 1175), 11, 3), 0.5), -12, 0.4))]


@make(-17, "EatBite", "DrinkDown")
def meals():
    c, w = load(217204), load(419789); bite = [strike(high(c[at(m - 0.04):at(m + 0.35)], 120), 0.3) for m in (4.08, 4.42, 5.84, 10.04, 10.48, 11.0)]; gulp = [ends(high(w[at(a):at(b)], 70), 0.01, 0.05) for a, b in ((21.85, 22.2), (26.35, 26.75), (31.2, 31.65))]
    yield [mix(0.95, (bite[i], 0), (low(bite[j], 2500), -5, 0.28), (gulp[i % 3], -7, 0.55)) for i, j in ((0, 1), (2, 3), (4, 5), (3, 0))]
    cork = [load(335357, 0, 0.5), load(335358, 0, 0.5)]; yield [mix(1.35, (strike(cork[i % 2], 0.3), -2), (gulp[i], 0, 0.32), (gulp[(i + 1) % 3], -2, 0.62), (pitch(gulp[(i + 2) % 3], 0.95), -4, 0.92), (bubbles(0.8, 14, 310 + i, 350, 900), -13, 0.35)) for i in (0, 1, 2)]


# ---- work. One stroke for a turn or two of the legs, and what it sounds like when a piece is done

@make(-16, "PickRock", "OreLoose")
def mining():
    a, b, c = load(558412), load(558414), load(202103); s = strokes(a, 4, 0.42, 0.6) + strokes(b, 3, 0.42, 0.6)
    yield [strike(mix(0.45, (x, 0), (load(202103 if i % 2 else 233630, 0.44 if i % 2 else 0.27, 0.8), -9), (thump(170, 80, 0.15, 0.035), -7)), 0.45) for i, x in enumerate(s[:7])]
    yield [mix(1.1, (strike(load(i, 0, 0.9), 0.8), 0), (load(521956, 0.25 + 0.7 * k, 1.1 + 0.7 * k), -4, 0.06), (thump(110, 50, 0.3, 0.07), -4), (struck(0.4, [(2093, 1, 0.35), (3322, 0.6, 0.25)], k), -17, 0.1)) for k, i in enumerate((569502, 569508, 569503))]


@make(-16, "SmithHammer", "QuenchHiss", "BellowsBlow", "BarPours")
def smithing():
    a = done("city/Anvil", 1, 2, 3, 4, 5, 6)
    yield [strike(mix(0.85, (x, 0), (struck(0.7, [(1244 * p, 1, 0.7), (2960 * p, 0.5, 0.4), (4870 * p, 0.3, 0.25)], i, 0.3), -9), (thump(200, 95, 0.1, 0.025), -5)), 0.85, 0.5) for i, (x, p) in enumerate(zip(a, (1, 1.01, 0.99, 1.02, 0.985, 1.0)))]
    hiss = lambda n: mix(1.5, (high(noise(1.5, n), 2200) * np.exp(-clock(1.5) / 0.35) * np.minimum(clock(1.5) / 0.02, 1), 0), (bubbles(1.3, 45, n, 200, 800, 0.02) * np.exp(-clock(1.3) / 0.4), -5, 0.05), (load(353124, 0.4 + n % 3, 1.7 + n % 3) * np.exp(-clock(1.3) / 0.4), -5))
    yield [hiss(320), hiss(321), hiss(322)]
    yield [mix(1.1, (whoosh(1.0, 0.4, 325 + i, 130, 700, 0.8), 0), (swell(load(395038, 10.2 + i, 11.2 + i), 0.45, 1.2), -7), (load("rooms/OneCreak", 0, 0.5), -16)) for i in range(3)]
    yield [mix(1.5, (hiss(330 + i), -4, 0.15), (low(whoosh(0.9, 0.3, 332 + i, 120, 500), 900), -4), (strike(a[i + 2], 0.8), -1, 0.62), (strike(a[i], 0.8), -9, 0.86)) for i in range(2)]


@make(-16, "AxeChop", "LogSplit", "TreeFalls")
def chopping():
    a, b = load(573813), load(378879); s = strokes(a[:at(40)], 4, 0.4, 0.8, -14) + strokes(b[:at(60)], 3, 0.4, 0.8, -14); w = load(583272)
    yield [strike(mix(0.42, (x, 0), (pitch(w, 1 + 0.04 * (i % 3 - 1)), -3), (thump(150, 75, 0.15, 0.035), -6)), 0.42) for i, x in enumerate(s[:7])]
    k = done("world/BreakWood", 1, 2, 3); yield [mix(0.95, (strike(k[i], 0.6), 0), (pitch(strike(k[(i + 1) % 3], 0.5), 1.25), -5, 0.09), (steps(strike(load(583272), 0.15), (0.32, 0.45), i), -8)) for i in range(3)]
    f, g = load(494071), load(486262); yield [ends(f[at(0.3):at(5.6)], 0.05, 0.8), ends(g[at(5.3):at(10.6)], 0.05, 0.8)]


@make(-19, "ShaveLong", "ShaveFine", "BlowClean", "ArrowsTied")
def fletching():
    w = load(481889, 0, 22); scr = says(high(w, 700), 5, 0.12, -22, 0.15, 0.7, 700)
    grain = lambda n, length, f: swell(band(noise(length, n), f, f * 3.2) * (0.5 + np.repeat(rng(n).random(int(length * 130) + 2), RATE // 130 + 1)[:at(length)]), length * 0.45, 0.8)
    yield [mix(0.55, (grain(340 + i, 0.5, 1300 - 90 * i), 0), (pitch(scr[i % len(scr)], 0.9), -3)) for i in range(4)]
    yield [mix(0.24, (grain(350 + i, 0.2, 2300 + 120 * i), 0), (pitch(scr[(i + 1) % len(scr)], 1.4)[:at(0.2)], -6)) for i in range(5)]
    yield [swell(band(noise(0.8, 356 + i), 400, 3800), 0.18, 1) for i in range(2)]
    t = [strike(load(f"world/ArrowHit{i}"), 0.15) for i in (1, 2, 3)]; tap = struck(0.09, [(1150, 1, 0.05), (1900, 0.6, 0.03)], 2, 0.4)
    yield [mix(0.8, (steps(tap, np.sort(rng(i).uniform(0, 0.22, 9)), i), 0), (t[i], -5, 0.2), (load(416286, 0.5, 0.9), -7, 0.3)) for i in range(3)]


@make(-19, "NeedlePulls", "SnipLeather", "ClayTurns", "CraftReady")
def crafting():
    n, c, s = load(456772), load(269761), load(506577); thread = [ends(high(n[at(a):at(b)], 400), 0.02, 0.06) for a, b in ((1.4, 1.85), (3.4, 3.85), (7.7, 8.05), (10.35, 10.75))]
    leather = [ends(high(c[at(m - 0.1):at(m + 0.4)], 250), 0.03, 0.1) for m in (5.5, 15.5, 18.9, 34.0)]
    pop = lambda i: strike(band(noise(0.05, 360 + i), 700, 3000) * np.exp(-clock(0.05) / 0.008), 0.05)
    yield [mix(0.55, (pop(i), -3), (thread[i], 0, 0.05), (leather[i], -6, 0.08)) for i in range(4)]
    yield [strike(high(s[at(m - 0.05):at(m + 0.35)], 300), 0.33) for m in (0.59, 3.5, 6.44)]
    yield [mix(0.5, (swell(band(noise(0.5, 365 + i), 250, 1300), 0.2, 1), 0), (bubbles(0.4, 14, 366 + i, 180, 420, 0.02), -4)) for i in range(3)]
    yield [mix(0.7, (strike(load("interface/Wear"), 0.5), 0), (strike(leather[i], 0.3), -4, 0.1), (struck(0.5, [(1568, 1, 0.4), (2637, 0.4, 0.3)], i), -14, 0.14)) for i in range(2)]


@make(-18, "PanStirs", "PanBurns", "DishDone", "FoodGoesIn")
def cooking():
    z, b = load(353124), load(440830); r = load(486999); scrape = says(high(r, 300), 5, 0.12, -20, 0.12, 0.6, 300)
    yield [mix(0.6, (scrape[i], 0), (z[at(0.5 + i):at(1.05 + i)], -8)) for i in range(4)]
    yield [mix(1.4, (high(noise(1.4, 370 + i), 1500) * np.exp(-clock(1.4) / 0.4), -3), (crackles(1.2, 70, 371 + i, 900) * np.exp(-clock(1.2) / 0.5), 0), (z[at(4.6):at(6.0)], -3)) for i in range(2)]
    dish = lambda i: struck(0.6, [(1320 * 1.11 ** (i % 4), 1, 0.35), (2480 * 0.93 ** (i % 3), 0.7, 0.25), (3890 + 210 * i, 0.4, 0.15)], i, 0.5)
    yield [mix(0.8, (dish(i), -2), (dish(i + 3), -8, 0.10 + 0.05 * i), (thump(230, 140, 0.08, 0.02), -5), (z[at(8.4):at(9.1)] * np.exp(-clock(0.7) / 0.2), -10)) for i in range(3)]
    yield [mix(1.0, (ends(b[at(m):at(m + 0.95)], 0.01, 0.3), 0)) for m in (15.4, 25.2)]


@make(-17, "FlintStrikes", "TwigsLaid", "FireCatches")
def firemaking():
    f = load(499027); yield [strike(high(f[at(m - 0.03):at(m + 0.4)], 500), 0.35) for m in (4.0, 5.35, 10.17, 13.16, 16.86)]
    k = done("world/BreakWood", 1, 2, 3); yield [mix(0.4, (pitch(strike(k[i % 3], 0.35), 1.7 + 0.15 * i), 0), (crackles(0.3, 40, 380 + i), -8)) for i in range(4)]
    u = load(378637); yield [mix(1.7, (whoosh(1.0, 0.25, 384 + i, 110, 900, 0.9), 0), (ends(high(u[at(0.1):at(1.3)], 45), 0.05, 0.4), -3), (crackles(1.6, 45, 386 + i), -8, 0.1), (thump(90, 45, 0.4, 0.1), -5, 0.18)) for i in range(2)]


@make(-17, "LineCast", "FloatBobs", "ReelTurns", "FishFights", "FishLands")
def fishing():
    c = load(464697); plop = [load(478704, 0, 0.45), strike(load(507094, 0.3, 0.8), 0.45)]; j, w = load(507091), load(207240)
    yield [mix(1.7, (whoosh(0.4, 0.2, 390 + i, 600, 4200, 0.4), -4), (ends(high(c[:at(0.9)], 250), 0.02, 0.2), -4, 0.2), (plop[i], 0, 1.15)) for i in range(2)]
    yield [mix(0.6, (bubbles(0.5, 7, 393 + i, 320, 760, 0.045), 0), (ends(high(w[at(m):at(m + 0.5)], 250), 0.05, 0.2), -9)) for i, m in enumerate((6.6, 10.8, 16.0, 25.6))]
    click = lambda n, k: steps(struck(0.03, [(2900, 1, 0.02), (4300, 0.7, 0.012)], n, 0.6), np.arange(k) * 0.052 + rng(n).uniform(0, 0.006, k), n, 0.04)
    r = load(466205); yield [mix(0.45, (click(i, 7), 0), (high(r[at(m):at(m + 0.4)], 900), -4)) for i, m in enumerate((0.9, 1.5, 2.3, 3.0))]
    yield [mix(1.0, (ends(high(w[at(m - 0.1):at(m + 0.8)], 200), 0.02, 0.3), 0), (whoosh(0.5, 0.2, 398 + i, 300, 2000), -8)) for i, m in enumerate((15.84, 29.41, 31.66))]
    flop = strokes(load(570208), 4, 0.25, 0.25); yield [mix(1.2, (ends(high(j[at(m):at(m + 0.9)], 150), 0.01, 0.4), 0), (flop[i], -4, 0.5), (flop[i + 1], -6, 0.72), (flop[(i + 2) % 4], -9, 0.88)) for i, m in enumerate((1.0, 2.5, 3.6))]


@make(-18, "StirPot", "PestleGrinds", "HerbPicked", "PotionCorked")
def herblore():
    s = load(554557); st = says(high(s[at(30):at(45)], 250), 6, 0.12, -20, 0.15, 0.6, 250); m = load(398762)
    yield [mix(0.6, (st[i % len(st)], -2), (bubbles(0.5, 12, 400 + i, 250, 650, 0.035), -3)) for i in range(4)]
    yield [ends(high(m[at(t - 0.08):at(t + 0.4)], 200), 0.01, 0.1) for t in (8.71, 11.37, 22.97, 31.46, 39.63)]
    leaf, g = load(387083), load(209758); yield [mix(0.5, (strike(pitch(leaf, 0.95 + 0.07 * i), 0.35), 0), (pitch(g, 0.9 + 0.08 * i), -3, 0.02), (load(498403, 14.3 + 0.4 * i, 14.6 + 0.4 * i), -9, 0.1)) for i in range(4)]
    glass = lambda i: struck(0.5, [(2217, 1, 0.4), (3520, 0.6, 0.3), (5274, 0.3, 0.2)], i, 0.2); yield [mix(0.95, (bubbles(0.45, 26, 406 + i, 300, 1100), -4), (strike(load(335357 if i else 335358, 0, 0.4), 0.3), 0, 0.42), (glass(i), -9, 0.62)) for i in range(2)]


@make(-18, "StoneAnswers", "RunesBound")
def runecraft():
    yield [room(mix(0.9, (struck(0.8, [(f, 1, 0.7), (f * 1.5, 0.5, 0.6), (f * 2.76, 0.25, 0.3)], i), 0), (swell(shimmer(0.8, (f * 2, f * 3.01), i, 3), 0.3), -9), (load("world/HitStone%d" % (i % 3 + 1)), -14)), 0.6, -10) for i, f in enumerate((196, 220, 174.6, 247))]
    yield [room(mix(1.4, (ends(swell(shimmer(0.5, (220, 330, 495), 410 + i, 8), 0.45, 2), 0.01, 0.04), -4), (thump(120, 45, 0.5, 0.11), 0, 0.42), (struck(1.0, [(440, 1, 0.9), (660, 0.7, 0.8), (1320, 0.4, 0.5), (1976, 0.25, 0.3)], i), -3, 0.42), (load(f"world/SpellCast{i + 1}"), -8, 0.3)), 0.7, -11) for i in range(3)]


@make(-19, "PrayerBowl", "PrayerHeard", "BonesRest")
def prayer():
    bowl = lambda f, n: room(struck(2.6, [(f, 1, 2.6), (f * 1.003, 0.7, 2.6), (f * 2.74, 0.4, 1.4), (f * 5.1, 0.12, 0.5)], n, 0.02), 1.0, -13)
    yield [bowl(220, 1), bowl(247, 2), bowl(196, 3)]
    yield [mix(2.6, (bowl(294, 4), 0), (bowl(440, 5), -4, 0.15), (bowl(587, 6), -8, 0.3))]
    d = load(384361); b = done("world/LandBones", 1, 2, 3); yield [mix(1.3, (pitch(strike(b[i], 0.5), 1.1), -3), (ends(high(d[at(m):at(m + 0.7)], 60), 0.01, 0.2), 0, 0.42), (load("world/LandGrass%d" % (i + 1)), -4, 0.85)) for i, m in enumerate((8.25, 12.2, 16.2))]


@make(-20, "PocketRustles", "FeetPatter", "PurseTaken")
def thieving():
    p = load(416286); yield [ends(high(p[at(m - 0.12):at(m + 0.35)], 300), 0.05, 0.15) for m in (0.56, 1.17, 1.59, 2.0)]
    yield [mix(0.4, (pitch(load(f"world/StepCobble{i}"), 1.12), 0), (whoosh(0.3, 0.1, 420 + i, 400, 2200), -10)) for i in (1, 3, 5, 7)]
    yield [mix(0.75, (whoosh(0.25, 0.1, 425 + i, 500, 3000, 0.5), -6), (coins_in(0.5, 7, 426 + i, 0.18), 0, 0.12), (high(p[at(0.5):at(0.8)], 300), -8, 0.3)) for i in range(3)]


@make(-17, "SpadeDigs", "RakePulls", "EarthStamped", "SeedsFall", "CropPulled", "CropDropped")
def farming():
    d, e = load(384361), load(419606); g = load(137243); leaf, gr = load(387083), load(209758)
    yield [ends(high(d[at(m - 0.03):at(m + 0.62)], 55), 0.004, 0.2) for m in (3.86, 8.39, 12.38, 16.39, 20.48)]
    yield [mix(0.75, (swell(high(load(f"world/StepGravel{i + 1}"), 300), 0.1, 1), -4), (swell(band(noise(0.7, 430 + i), 700, 4200) * (0.4 + np.repeat(rng(i).random(70), at(0.0101))[:at(0.7)]), 0.4, 1), 0)) for i in range(3)]
    yield [strike(mix(0.4, (load(f"world/LandGrass{i}"), 0), (thump(120, 55, 0.25, 0.05), -1)), 0.4) for i in (1, 2, 3)]
    yield [mix(0.95, (ends(high(g[at(m):at(m + 0.8)], 1200), 0.02, 0.3), 0), (load("world/StepGrass%d" % (i + 1)), -9, 0.5)) for i, m in enumerate((17.9, 27.5, 32.1))]
    yield [mix(0.55, (pitch(leaf, 0.8 + 0.06 * i), 0), (pitch(gr, 0.85 + 0.05 * i), -4, 0.03), (thump(260, 150, 0.08, 0.02), -9, 0.12), (load("world/StepGrass%d" % (i + 1)), -10, 0.16)) for i in range(5)]
    yield [mix(0.6, (thump(210, 95, 0.12, 0.03), -2), (load("world/LandGrass%d" % (i + 1)), -4), (strike(high(load("rooms/OneCreak", 0, 0.3), 500), 0.2), -12, 0.1)) for i in range(3)]


@make(-17, "BushRustles", "TwigSnaps", "PreyChirps", "TrapSnaps", "PreyAway")
def hunting():
    b, l = load(117884), load(498403); yield [ends(high(x, 350), 0.06, 0.2) for x in (b[at(5.6):at(6.2)], b[at(7.4):at(8.0)], l[at(14.2):at(14.8)], l[at(19.1):at(19.7)])]
    yield [strike(pitch(load(f"world/BreakWood{i}"), 2.2), 0.2) for i in (1, 2, 3)]
    r = says(load(583078), 6, 0.05, -20, 0.08, 0.35, 300); yield [pitch(r[i], 1.1 + 0.08 * i) for i in range(4)]
    t, m = load(278203), load(278151); yield [mix(0.9, (strike(x, 0.4), 0), (keys(15.7 + i, 0.4), -14, 0.1), (b[at(8.1):at(8.7)], -8, 0.08), (thump(170, 80, 0.15, 0.04), -3)) for i, x in enumerate((t, m, pitch(t, 0.86)))]
    yield [mix(1.3, (steps(strike(load("world/StepGrass%d" % (i + 1)), 0.2), np.arange(9) * 0.095, i), 0) , (ends(b[at(6.4 + i):at(7.4 + i)], 0.02, 0.5), -5)) for i in range(2)]


@make(-16, "HammerNail", "SawStroke", "BeamHauled", "BoardLaid")
def building():
    n, q = load(118341), load(540139); s = strokes(n[:at(5)], 3, 0.3, 0.25, -12) + strokes(q, 3, 0.3, 0.4, -12)
    yield [strike(mix(0.32, (x, 0), (struck(0.2, [(2350 + 40 * i, 1, 0.12), (3900, 0.5, 0.08)], i, 0.3), -12), (thump(210, 120, 0.08, 0.02), -6)), 0.32) for i, x in enumerate(s[:6])]
    w = load(593203); yield [ends(high(w[at(a):at(a + 0.75)], 200), 0.04, 0.12) for a in (3.2, 4.1, 8.6, 13.1)]
    c = load("rooms/OneCreak"); yield [mix(1.0, (pitch(c[:at(1.0)], 0.7 + 0.1 * i), 0), (low(load(263498, m, m + 0.7), 1800), -5, 0.1)) for i, m in enumerate((7.3, 12.0, 14.4))]
    k = done("world/BreakWood", 1, 2, 3); yield [mix(0.7, (strike(load("city/Mallet%d" % (i + 1)), 0.5), 0), (pitch(low(k[i], 2500), 0.8), -5), (thump(130, 70, 0.2, 0.045), -1)) for i in range(3)]


# ---- news

@make(-19, "PieceDone", "CoinsFew", "CoinsSome", "CoinsHeap")
def pays():
    # one small note for every piece; which one tells the skill (DeedNoise plays it higher or lower)
    yield [pluck(523.25, 0.9, b, i) for i, b in enumerate((0.45, 0.6, 0.5))]
    yield [coins_in(0.45, 2 + i % 2, 440 + i, 0.15) for i in range(4)]
    yield [coins_in(0.8, 9 + i, 445 + i, 0.4) for i in range(4)]
    yield [mix(1.6, (coins_in(1.5, 42 + 4 * i, 450 + i, 1.0), 0), (load(416286, 0.4, 1.2), -9)) for i in range(3)]


@make(-20, "DropsSoft", "DropsHard", "DropsWood", "DropsGlass", "DropsBone", "DropsRune", "DropsSeed")
def drops():
    p = load(416286); g = load(137243)
    yield [mix(0.4, (thump(170, 90, 0.12, 0.03), 0), (ends(high(p[at(m):at(m + 0.3)], 250), 0.01, 0.1), -3)) for m in (0.5, 1.1, 1.9)]
    yield [strike(mix(0.4, (pitch(load("world/HitStone%d" % i), 1.4), -2), (struck(0.3, [(1480 + 130 * i, 1, 0.25), (2310, 0.5, 0.15)], i, 0.2), -6), (thump(200, 110, 0.1, 0.025), -3)), 0.4) for i in (1, 2, 3)]
    tap = lambda i: struck(0.12, [(620 + 70 * (i * 5 % 7), 1, 0.08), (1290 + 90 * (i * 3 % 5), 0.6, 0.05), (2100, 0.3, 0.03)], i, 0.3); yield [mix(0.4, (tap(i), 0), (tap(i + 4), -4, 0.07 + 0.03 * i), (tap(i + 7), -8, 0.15 + 0.04 * i)) for i in range(3)]
    yield [mix(0.5, (struck(0.4, [(2300 + 140 * i, 1, 0.3), (3700, 0.6, 0.2), (5400, 0.3, 0.12)], i, 0.3), 0), (bubbles(0.3, 14, 460 + i, 500, 1100, 0.02), -9, 0.04)) for i in range(2)]
    k = done("world/HitBone", 1, 2, 3); yield [mix(0.4, (pitch(strike(high(k[i], 400), 0.2), 1.3), 0), (pitch(strike(high(k[(i + 1) % 3], 400), 0.2), 1.5), -5, 0.09)) for i in range(3)]
    yield [mix(0.55, (struck(0.5, [(880 * m, 1, 0.45), (1320 * m, 0.6, 0.35), (2490 * m, 0.3, 0.2)], i, 0.15), 0), (struck(0.4, [(1175 * m, 1, 0.3)], i + 2, 0.1), -7, 0.07)) for i, m in enumerate((1, 1.125, 0.89))]
    yield [ends(high(g[at(m):at(m + 0.35)], 1500), 0.01, 0.15) for m in (17.0, 28.0, 31.7)]


@make(-17, "ScrollOpens", "RiddleSolved", "CasketOpens", "FindTurnsUp", "PetFound")
def finds():
    s = load(503663); page = ends(high(s[at(11.3):at(12.3)], 300), 0.03, 0.2); r = lambda x: room(x, 0.6, -14)
    yield [mix(1.3, (page, 0), (swell(shimmer(0.8, (659, 988), 1, 2), 0.3), -15, 0.4))]
    yield [r(mix(1.4, (strike(load("interface/Tick"), 0.05), -4), (pluck(440, 0.8), -2, 0.05), (pluck(554.4, 0.8), -1, 0.17), (pluck(830.6, 1.0), 0, 0.29)))]
    creak = load("rooms/OneCreak"); lock = strike(load(278151), 0.25)
    yield [r(mix(3.0, (lock, -2), (keys(7.5, 0.4), -10), (pitch(creak[:at(1.0)], 0.9, 1.3), -3, 0.18), (coins_in(1.4, 24, 470, 0.9), -5, 0.85), (pluck(392, 1.2), -4, 0.9), (pluck(587.3, 1.2), -4, 1.02), (pluck(784, 1.4), -3, 1.14), (swell(shimmer(1.5, (1175, 1568, 2349), 5, 3), 0.5), -14, 0.9)))]
    yield [r(mix(1.6, (load(498403, 14.3, 14.8), -7), (pluck(494, 0.9), 0, 0.12), (pluck(740, 1.0), -1, 0.25), (pluck(988, 1.1), -3, 0.36), (load(565725, 3.1, 3.6), -14, 0.25)))]
    q = says(load(583078), 6, 0.05, -20, 0.08, 0.35, 300)
    yield [r(mix(2.0, (pitch(q[0], 1.3, 1.6), -3), (pitch(q[1], 1.5, 1.8), -5, 0.2), (pluck(523.3, 1.0), 0, 0.42), (pluck(659.3, 1.0), 0, 0.54), (pluck(587.3, 1.0), -1, 0.70), (pluck(880, 1.2), 0, 0.84), (pitch(q[2], 1.6, 2.0), -7, 1.05)))]


@make(-18, "LogEntry", "ErrandDone", "PageDone", "RankUp", "ContractTaken", "ContractDone", "PointsCome", "RipeNow", "Superior", "EnoughNow", "GotAway", "FellHere")
def told():
    r = lambda x, s=0.6: room(x, s, -14); s = load(503663); quill = high(steps(ends(band(noise(0.07, 480), 2200, 7000), 0.01, 0.03), (0, 0.08, 0.2, 0.27), 1), 1500)
    horn = lambda f, length, n=0: low(sum(np.sin(2 * np.pi * f * k * clock(length) + 0.25 * np.sin(2 * np.pi * 5 * clock(length))) / k ** 1.3 for k in range(1, 12)), f * 6) * np.minimum(clock(length) / 0.05, 1) * np.exp(-clock(length) / (length * 0.45))
    drum = lambda f=95: thump(f * 1.5, f, 0.4, 0.09)
    stamp = strike(mix(0.4, (thump(180, 85, 0.2, 0.04), 0), (load("city/Mallet1", 0, 0.35), -4)), 0.4)
    yield [mix(0.7, (quill, 0), (pluck(784, 0.6), -4, 0.08))]
    yield [r(mix(1.2, (quill, -7), (pluck(523.3, 0.8), 0, 0.1), (pluck(784, 1.0), 0, 0.22)))]
    yield [r(mix(2.0, (ends(high(s[at(0.2):at(0.9)], 300), 0.02, 0.2), -4), (pluck(392, 1.0), 0, 0.3), (pluck(493.9, 1.0), 0, 0.42), (pluck(587.3, 1.0), 0, 0.54), (pluck(784, 1.3), 1, 0.70)))]
    yield [r(mix(3.0, (drum(), -3), (horn(196, 0.5), -3), (drum(), -4, 0.3), (horn(261.6, 0.5), -2, 0.3), (drum(80), 0, 0.6), (horn(293.7, 1.9), 0, 0.6), (horn(440, 1.8), -4, 0.6), (horn(587.3, 1.7), -7, 0.62), (pluck(1175, 1.3), -9, 0.62)), 1.0)]
    yield [mix(1.3, (ends(high(s[at(3.2):at(3.8)], 300), 0.02, 0.1), -4), (stamp, 0, 0.62), (drum(70), -5, 0.62))]
    yield [r(mix(1.8, (stamp, 0), (stamp, -3, 0.18), (pluck(329.6, 1.0), -2, 0.34), (pluck(493.9, 1.1), -1, 0.46), (pluck(659.3, 1.3), -1, 0.58)))]
    yield [mix(0.7, (pluck(988, 0.5), -2), (pluck(1318.5, 0.6), -3, 0.07))]
    yield [r(mix(1.3, (pitch(load(387083), 0.9), -4), (pluck(587.3, 0.8, 0.2), 0, 0.12), (pluck(698.5, 1.0, 0.2), -1, 0.26)))]
    # somebody larger than usual has turned round
    yield [r(mix(2.3, (drum(55), 0), (horn(73.4, 2.0), 0), (horn(77.8, 1.9), -4, 0.02), (horn(110, 1.9), -5, 0.02), (drum(50), -2, 0.35), (whoosh(1.5, 0.5, 485, 120, 900), -8)), 1.2)]
    yield [r(mix(2.6, (pluck(440, 1.6, 0.3), 0), (pluck(349.2, 1.6, 0.3), -1, 0.30), (pluck(261.6, 1.9, 0.3), 0, 0.60)))]
    yield [r(mix(1.3, (whoosh(0.8, 0.2, 488, 250, 2200), -4), (pluck(392, 0.8), -1, 0.25), (pluck(523.3, 1.0), 0, 0.36)))]
    yield [r(mix(1.8, (body(1), 0), (horn(146.8, 1.4), -7, 0.12), (horn(138.6, 1.4), -9, 0.4), (coins_in(1.0, 14, 489, 0.7), -13, 0.3)), 1.0)]


@make(-16, "TeleportGo", "AlchemyTurns", "GiftOfBananas", "MetalMelts")
def handspells():
    yield [room(mix(1.9, (whoosh(1.5, 1.05, 500, 200, 4200, 0.9), 0), (ends(pitch(shimmer(1.7, (294, 440, 587, 880), 1, 5), 0.7, 1.6)[:at(1.25)], 0.4, 0.06), -5), (thump(90, 40, 0.5, 0.12), -2, 1.12), (pluck(1175, 0.7), -9, 1.14)), 0.8, -11)]
    yield [mix(1.5, (swell(shimmer(0.6, (330, 494, 740), 2, 9), 0.5), -3), (coins_in(0.9, 14, 501, 0.45), 0, 0.55), (whoosh(0.7, 0.45, 502, 300, 3000), -7))]
    yield [mix(1.2, (swell(shimmer(0.6, (392, 587, 988), 3, 7), 0.4), -4), (steps(strike(load(387083), 0.3), (0, 0.1, 0.22, 0.31), 2), 0, 0.42))]
    yield [mix(1.5, (load(395038, 10.2, 11.0) * np.linspace(0.2, 1, at(0.8)), -3), (strike(load("city/Anvil1"), 0.7), -2, 0.72), (high(noise(0.7, 504), 2500) * np.exp(-clock(0.7) / 0.15), -9, 0.74))]


# ---- what goes on as long as the work does

@make(-24, "FurnaceRoars", "PanSizzles", "FireCrackles", "PotBubbles", "AltarHums", "WheelTurns")
def beds():
    n = 9.0; t = clock(n + 1); smooth = lambda f, seed: 1 + 0.35 * level(low(noise(n + 1, seed), f))
    yield [loop(even(mix(n + 1, (low(noise(n + 1, 510), 220), 0), (np.tile(even(load(395038, 10.0, 15.0)), 3), -8), (crackles(n + 1, 9, 511), -14)) * smooth(1.5, 512)), n)]
    yield [loop(even(high(load(353124, 9.5, 9.5 + n + 1), 700)), n)]
    yield [loop(mix(n + 1, (crackles(n + 1, 16, 514, 900), 0), (low(noise(n + 1, 515), 260) * smooth(2, 516), -9), (band(noise(n + 1, 517), 300, 1500), -26)), n)]
    yield [loop(even(mix(n + 1, (even(high(load(572377, 13.0, 13.0 + n + 1), 120)), -2), (bubbles(n + 1, 9, 519, 170, 520, 0.045), 0)), 700, 0.5), n)]
    hum = sum(a * np.sin(2 * np.pi * round(f * n) / n * t) for f, a in ((55, 0.6), (82.5, 0.8), (110, 1), (110.44, 0.8), (165, 0.5), (220.33, 0.3), (330, 0.15)))
    yield [loop(level(hum) * (1 + 0.25 * np.sin(2 * np.pi * 2 / n * t)) + low(noise(n + 1, 520), 300) * 0.05, n)]
    turn = 0.75; yield [loop(level(np.tile(ends(band(noise(turn, 521), 180, 900), 0.2, 0.35), 14)[:at(n + 1)]) + 0.5 * level(band(noise(n + 1, 522), 120, 500)) + 0.06 * sum(np.sin(2 * np.pi * f * t) for f in (92, 184.4)), n)]


def finish(name, x, loud):
    """Ends clean, as loud as its kind, and never over the top. One that hits begins with it."""
    if name not in ALL_BEDS:
        e = slow(x, 20); on = np.nonzero(e > e.max() * db(-46))[0]; x = x[:min(len(x), on[-1] + at(0.03))]        # nobody listens to the silence after it
        x = ends(high(x, 45), 0, min(0.05, long(x) * 0.2))
        # a push below 140 Hz eats the loudness of a hit and small speakers have none of it: never more than half of what is above, a little more for what is really heavy
        deep = bass(x); rest = x - deep; most = 0.85 if any(k in name for k in ("Fall", "Great", "Finish", "Giant", "Superior")) else 0.5
        x = rest + deep * min(1, most * np.sqrt((rest ** 2).sum() / max((deep ** 2).sum(), 1e-12)))
    return limit(x * db(loud - loudest(x, 60 if long(x) > 0.1 else 30)), -1.2)


def bass(x):
    from scipy.signal import butter, sosfiltfilt
    return sosfiltfilt(butter(2, 140, "low", fs=RATE, output="sos"), x, padlen=min(len(x) - 1, 3000))


ALL_BEDS = set()
if __name__ == "__main__":
    part = sys.argv[1] if len(sys.argv) > 1 else ""; ALL_BEDS = {n for names, (f, _) in ALL.items() if f is beds for n in names}; count = size = 0
    OUT.mkdir(parents=True, exist_ok=True)
    if not part:
        for old in OUT.iterdir(): old.unlink()
    for names, (f, loud) in ALL.items():
        if part and not any(part in n for n in names): continue
        made = list(f()); assert len(made) == len(names), (names, len(made))
        for name, takes in zip(names, made):
            for i, x in enumerate(takes, 1):
                y = finish(name, np.asarray(x, float), loud); assert np.isfinite(y).all(), name
                path = OUT / f"{name}{i if len(takes) > 1 else ''}{'.wav' if long(y) < 0.5 else '.ogg'}"
                for other in (".wav", ".ogg"): path.with_suffix(other).unlink(missing_ok=True)
                save(path, y); count += 1; size += path.stat().st_size
    print(count, "files,", f"{size / 1e6:.1f} MB")
    known = {r["id"] for r in csv.DictReader(open(LIST, encoding="utf-8"), delimiter="\t", quoting=csv.QUOTE_NONE)} if LIST.exists() else set()
    missing = {u for u in USED if "/" not in u} - known
    if missing: print("Not credited in deeds_sources.tsv:", *sorted(missing))
