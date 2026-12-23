"""The rider's own sounds, made up from nothing: python3 tools/sounds.py [Content/sound/rider]. Needs numpy and ffmpeg.

Everything else in Content/sound is a CC0 recording taken over from Sapien (its Blender/sound). Names are what Game/Noise.cs plays.
"""
import subprocess, sys, wave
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

# ---------------------------------------------------------------- the ride (Game/RideNoise.cs)
# Loops go round by construction: noise is made as a spectrum, single grains wrap over the end. Two layers under every tyre are of unequal length, so that the two together never
# repeat within minutes. Every file is levelled by loudness (rms in dB under full scale), not by its peak: how loud each is in the ride stands in RideSound.cs alone.
def ogg(name, x, rms, quality=3):
    """x: samples, or two rows of them for left and right."""
    x = np.atleast_2d(x); x = x * 10 ** (rms / 20) / np.sqrt((x ** 2).mean()); assert np.abs(x).max() < 1, (name, np.abs(x).max())
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "f32le", "-ar", str(RATE), "-ac", str(len(x)), "-i", "-", "-map_metadata", "-1", "-fflags", "+bitexact", "-flags:a", "+bitexact",
        "-c:a", "libvorbis", "-q:a", str(quality), str(OUT / f"{name}.ogg")], input=x.T.astype("<f4").tobytes(), check=True)


def shape(n, curve):
    """dB at frequencies, straight lines between them."""
    f = np.fft.rfftfreq(n, 1 / RATE); return 10 ** (np.interp(np.log(np.maximum(f, 1)), np.log(list(curve)), list(curve.values())) / 20) * (f > 20)


def air(n, curve): return unit(np.fft.irfft(np.fft.rfft(chance.standard_normal(n)) * shape(n, curve), n))
def unit(x): return x / np.sqrt((x ** 2).mean())
def tamed(x): x = unit(x); return unit(np.tanh(x / 2.6))        # no single grain jumps out
def slow(n, hz, db):
    """Swells and sinks by itself, hardly quicker than hz, by db either way."""
    s = np.fft.rfft(chance.standard_normal(n)); s[np.fft.rfftfreq(n, 1 / RATE) > hz] = 0; s[0] = 0; return 10 ** (np.clip(unit(np.fft.irfft(s, n)), -2, 2) * db / 20)


def knock(f, s, tone=1.0):
    """Something small is hit: it rings at f for s, with as much noise in it as tone leaves."""
    k = t(.2); return (tone * np.sin(2 * np.pi * f * k) + (1 - tone) * filtered(chance.standard_normal(len(k)), f * .6, f * 1.6) * 3) * np.exp(-k / s) * np.minimum(1, k / min(.001, s / 3))


def grains(n, rate, jitter, make):
    """One grain after another, evenly but for a jitter (a share of the time between two), or by chance alone (None)."""
    x = np.zeros(n); many = round(rate * n / RATE)
    for i in range(many):
        at = chance.uniform(0, n) if jitter is None else (i + (jitter * chance.standard_normal() if i else 0)) / many * n; y = make(i)
        np.add.at(x, (int(at) + np.arange(len(y))) % n, y)
    return x


def luck(spread): return float(np.exp(chance.standard_normal() * spread))
def secs(s): return int(s * RATE)


# tyres, as at 7 m/s (25 km/h). Roll is what comes up through the frame, Grain what the rubber does on the ground
n = secs(7.3); ogg("RollCobble", tamed(grains(n, 52, .13, lambda i: knock(chance.uniform(85, 170), .011, .8) * luck(.45) + knock(chance.uniform(300, 520), .004, .4) * .3 * luck(.5))) * slow(n, 2, 1.2) + .2 * air(n, {40: -6, 90: 0, 300: -4, 900: -20}), -21)
n = secs(9.7); ogg("GrainCobble", air(n, {120: -22, 350: -5, 700: 0, 1300: -3, 2600: -13, 5000: -28, 9000: -46}) * (1 + .5 * unit(np.abs(air(n, {20: 0, 60: 0, 90: -30})))) * slow(n, 1.5, 1), -21)
n = secs(8.3); ogg("RollEarth", air(n, {40: -8, 80: 0, 220: -2, 500: -12, 1200: -30}) * slow(n, 5, 1.6) + .5 * unit(grains(n, 9, None, lambda i: knock(chance.uniform(70, 150), .018, .7) * luck(.6))), -21)
n = secs(11.1); ogg("GrainEarth", tamed(grains(n, 330, None, lambda i: knock(700 * luck(.42), chance.uniform(.0012, .004), .1) * luck(.6))) + .55 * air(n, {200: -14, 500: 0, 1200: -4, 3000: -18, 7000: -40}) * slow(n, 3, 1.5), -21)
n = secs(8.9); ogg("RollGrass", air(n, {35: -6, 70: 0, 160: -3, 350: -14, 900: -34}) * slow(n, 4, 2), -21)
n = secs(10.3); ogg("GrainGrass", air(n, {250: -18, 700: -4, 1500: 0, 2600: -4, 5000: -15, 9000: -34}) * slow(n, 9, 1.3) * slow(n, 2, .8), -21)
# planks, one wheel after the other, and the hollow under them
n = secs(6.1); ogg("RollWood", grains(n, 33, .06, lambda i: knock(chance.uniform(125, 215), .028, .9) * luck(.25) + knock(chance.uniform(420, 640), .008, .7) * .28) + .15 * air(n, {80: 0, 250: 0, 800: -14, 2500: -34}), -21)

# wind past two ears: hardly alike, so it lies around the head and not in it. Low is the buffeting in the ears, High the rush over them
def ears(n, curve, alike, gusts):
    both = air(n, curve); together = slow(n, .5, gusts); return np.array([(alike * both + (1 - alike ** 2) ** .5 * air(n, curve)) * together * slow(n, 7, .9) for _ in range(2)])
ogg("WindLow", ears(secs(13.1), {30: -12, 70: -2, 130: 0, 300: -3, 600: -11, 1200: -24, 3000: -44}, .5, 1.7), -21)
ogg("WindHigh", ears(secs(16.7), {150: -24, 400: -7, 750: 0, 1300: -2, 2200: -9, 4000: -21, 8000: -40}, .35, 2.2), -21)

# the chain at 90 turns a minute: 75 links a second come onto the ring, every one a little otherwise, and the ring is never quite round
n = secs(8); k = np.arange(n) / RATE
ogg("ChainRun", (tamed(grains(n, 75, .1, lambda i: (knock(chance.uniform(1500, 2500), .0016, .35) + .5 * knock(chance.uniform(620, 900), .003, .6)) * luck(.35))) + .4 * air(n, {200: -14, 500: 0, 1100: -3, 2400: -14, 5000: -34})) * (1 + .16 * np.sin(2 * np.pi * 1.5 * k)) * slow(n, 2, .8), -21)
# pawls. One wheel is heard through three loops that click at the same moment, each started on a click: what is heard of which only changes how soft a click is
for name, rate, s, high, body in (("FreeSlow", 6, 6, 2100, .55), ("FreeWheel", 24, 5, 2500, .4), ("FreeFast", 96, 4, 2900, .3)):
    n = secs(s); ogg(name, grains(n, rate, .012, lambda i: (knock(high * luck(.05), .0016, .6) + body * knock(high * .37, .0032, .8)) * (1 + .18 * np.sin(2 * np.pi * i / 24) + .08 * chance.standard_normal())), {6: -39, 24: -33, 96: -27}[rate], 5)
n = secs(5.3); ogg("BrakeRub", air(n, {150: -18, 400: -4, 900: 0, 1700: -6, 3500: -20, 8000: -42}) * (1 + .3 * np.sin(2 * np.pi * np.arange(n) / n * 16) + .12 * np.sin(2 * np.pi * np.arange(n) / n * 32)) * slow(n, 6, 1), -21)


# single ones
def small(name, x, peak): save(name, x * np.minimum(1, (len(x) - np.arange(len(x))) / 480), peak)
for i in range(1, 5):
    x = np.zeros(secs(.3)); put(x, knock(chance.uniform(72, 112), .03, .95), 0); put(x, knock(chance.uniform(210, 330), .009, .7) * .4, .002); put(x, knock(chance.uniform(600, 900), .003, .4) * .12, 0); small(f"Thump{i}", x, .5)
for i in range(1, 4):
    x = np.zeros(secs(.35)); at = .004
    for loud in (1, .4 * luck(.3), .16 * luck(.3)): put(x, knock(chance.uniform(1700, 2700), .0035, .75) * loud, at); at += chance.uniform(.05, .11)
    small(f"Pebble{i}", x, .3)
    n = secs(.4); x = grains(n, 170, None, lambda i: knock(1900 * luck(.35), .0018, .1) * luck(.7)) * np.exp(-((np.arange(n) / RATE - .13) / .07) ** 2); small(f"Leaf{i}", x, .3)
    n = secs(.46); k = np.arange(n) / n; small(f"Push{i}", air(n, {90: -8, 200: 0, 450: -3, 1000: -14, 2500: -34}) * np.sin(np.pi * k ** .8) ** 2, .4)
for i in (1, 2):
    x = np.zeros(secs(.32)); put(x, knock(1250, .003, .6) * .5, 0); put(x, knock(chance.uniform(820, 960), .007, .7), .055); put(x, knock(1900, .003, .5) * .45, .062); put(x, knock(430, .012, .8) * .5, .058); put(x, knock(1500, .003, .4) * .25, .115); small(f"Shift{i}", x, .4)
    # rubber on a rim that nearly stands: a short note that sags, more breath than whistle
    k = t(.34); f = (890 + 60 * i) * (1 - .16 * k / .34) * (1 + .008 * np.sin(2 * np.pi * 31 * k)); p = 2 * np.pi * np.cumsum(f) / RATE; e = np.minimum(1, k / .05) * np.minimum(1, (.34 - k) / .16)
    small(f"Squeak{i}", (np.sin(p) + .3 * np.sin(2 * p) + .1 * np.sin(3 * p) + .35 * filtered(chance.standard_normal(len(k)), 700, 1800)) * e, .3)
print(len([*OUT.glob("*.wav"), *OUT.glob("*.ogg")]), "sounds in", OUT)
