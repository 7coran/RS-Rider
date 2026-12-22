"""The rider's own sounds, made up from nothing: python3 tools/sounds.py [Content/sound/rider]. Needs numpy.

Everything else in Content/sound is a CC0 recording taken over from Sapien (its Blender/sound). Names are what Game/Noise.cs plays.
"""
import sys, wave
from pathlib import Path
import numpy as np

RATE = 48000
OUT = Path(sys.argv[1] if len(sys.argv) > 1 else Path(__file__).parent.parent / "Content/sound/rider")
chance = np.random.default_rng(7)


def t(s): return np.arange(int(s * RATE)) / RATE


def save(name, x, peak):
    x = x * peak / np.abs(x).max()
    with wave.open(str(OUT / f"{name}.wav"), "wb") as f:
        f.setnchannels(1); f.setsampwidth(2); f.setframerate(RATE); f.writeframes((x * 32767).astype("<i2").tobytes())


def filtered(x, low, high):
    """Between two frequencies, going round: a loop stays a loop."""
    s = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / RATE)
    return np.fft.irfft(s / (1 + (low / np.maximum(f, 1)) ** 4) / (1 + (f / high) ** 4), len(x))


def put(into, x, at): i = int(at * RATE); n = min(len(x), len(into) - i); into[i:i + n] += x[:n]


def note(f, s, bright=1.0, attack=0.012):
    """A small brass choir: three slightly different horns whose overtones open and close."""
    k = t(s); x = np.zeros_like(k); shape = np.minimum(1, k / attack) * np.exp(-k * 2.2 / s) * np.minimum(1, (s - k) / 0.05)
    for off in (-0.0022, 0, 0.0027):
        for h in range(1, 10): x += np.sin(2 * np.pi * f * (1 + off) * h * k + h) / h ** 1.25 * np.exp(-(h - 1) * (0.32 + k * 0.9 / s) / bright)
    return x * shape


def chime(f, s):
    k = t(s); return sum(np.sin(2 * np.pi * f * h * k) * a * np.exp(-k * d) for h, a, d in ((1, 1, 5 / s), (2.76, .5, 8 / s), (5.4, .25, 14 / s), (8.93, .12, 22 / s))) * np.minimum(1, k / .002)


def hz(n): return 440 * 2 ** ((n - 69) / 12)


def tune(notes, length, bright=1.0, bells=True):
    x = np.zeros(int(length * RATE))
    for at, n, s, loud in notes:
        put(x, note(hz(n), s, bright) * loud, at)
        if bells: put(x, chime(hz(n + 12), s * 1.5) * loud * .5, at)
    for back, loud in ((.083, .22), (.137, .16), (.211, .1)): x[int(back * RATE):] += x[:-int(back * RATE)] * loud     # a little hall
    return x


OUT.mkdir(parents=True, exist_ok=True)
save("LevelUp", tune([(0, 67, .22, .8), (.13, 71, .22, .85), (.26, 74, .22, .9), (.40, 79, 1.1, 1), (.40, 71, 1.1, .6), (.40, 62, 1.1, .5)], 1.9, 1.2), .6)
save("LevelBig", tune([(0, 60, .2, .8), (.12, 64, .2, .8), (.24, 67, .2, .9), (.38, 72, .5, 1), (.38, 64, .5, .6), (.80, 74, .22, .9), (.95, 76, 1.5, 1), (.95, 72, 1.5, .7), (.95, 67, 1.5, .6), (.95, 48, 1.5, .8)], 2.9, 1.3), .65)
save("QuestDone", tune([(0, 62, .3, .8), (.2, 66, .3, .8), (.4, 69, .45, .9), (.75, 67, .3, .8), (.95, 71, .3, .9), (1.2, 74, 1.7, 1), (1.2, 69, 1.7, .65), (1.2, 66, 1.7, .6), (1.2, 50, 1.7, .8)], 3.3, 1.1), .62)
save("SealWon", tune([(0, 55, .5, 1), (0, 43, .5, 1), (.45, 58, .5, 1), (.9, 62, .3, 1), (1.1, 63, .3, 1), (1.35, 67, 2.4, 1.1), (1.35, 59, 2.4, .8), (1.35, 55, 2.4, .8), (1.35, 43, 2.4, 1)], 4.2, 1.6), .7)
x = np.zeros(int(2 * RATE))
for i, n in enumerate((76, 81, 83, 88, 93, 95)): put(x, chime(hz(n), 1.6), i * .075)
save("RareFound", x, .5)
for i, f in enumerate((1, 1.06, .95), 1):
    x = np.zeros(int(.5 * RATE)); put(x, chime(2350 * f, .3), 0); put(x, chime(3120 * f, .34) * .8, .055); save(f"Coin{i}", x, .4)
    save(f"Gain{i}", chime(1320 * f, .16), .22)
# four warnings that ears tell apart: down for easing off, up for pushing, low twice for left, high twice for right
def horn(a, b, s): k = t(s); f = a + (b - a) * (k / s); p = 2 * np.pi * np.cumsum(f) / RATE; return (np.sin(p) + .5 * np.sin(2 * p) + .3 * np.sin(3 * p)) * np.minimum(1, k / .01) * np.minimum(1, (s - k) / .06)
save("WarnEase", horn(700, 330, .42), .5); save("WarnPush", horn(330, 760, .42), .5)
for name, f in (("WarnLeft", 392), ("WarnRight", 784)): x = np.zeros(int(.4 * RATE)); put(x, horn(f, f, .14), 0); put(x, horn(f, f, .2), .19); save(name, x, .5)
x = np.zeros(int(1.3 * RATE)); put(x, chime(2093, 1.2), 0); put(x, chime(2093, 1.2) * .9, .11); save("BikeBell", x, .45)
# loops of exactly two seconds. The chain: links on teeth over a soft whirr; the freewheel: pawls; tyres: rolling
def ticks(rate, low, high, s=.006, wobble=.15):
    x = np.zeros(2 * RATE); n = int(rate * 2)
    for i in range(n):
        k = t(s); y = chance.standard_normal(len(k)) * np.exp(-k * 900); at = int(i / n * len(x)); idx = (at + np.arange(len(y))) % len(x); x[idx] += y * (1 + wobble * chance.standard_normal())
    return filtered(x, low, high)
rough = chance.standard_normal(2 * RATE)
save("ChainRun", ticks(46, 1500, 6500) + .05 * filtered(rough, 500, 2200), .3)
save("FreeWheel", ticks(24, 2200, 9000, .009, .05), .35)
save("TyresRoll", filtered(rough, 70, 520) + .25 * filtered(chance.standard_normal(2 * RATE), 900, 2600), .35)
print(len(list(OUT.glob("*.wav"))), "sounds in", OUT)
