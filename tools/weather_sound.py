"""What the weather sounds of: python3 tools/weather_sound.py [part of a name ...]   writes Content/sound/weather. The recordings (all CC0) are listed in weather_sources.tsv.

Thunder near by, the wind of a storm, wheels on snow and on a wet road. Steps on snow are Sapien's, taken over as they are. Loops are -26 dBFS and single sounds -20 at their
loudest tenth of a second, as in places_sound.py; how loud each is played stands in Game/WeatherNoise.cs and Game/RideNoise.cs. Rain and far thunder lie in Content/sound/places.
"""
import sys
from pathlib import Path
from places_kit import *
from places_sound import SAPIEN, loudest, rms, wanted

OUT = Path(__file__).parent.parent / "Content/sound/weather"


def thunder(start, length, tone):
    """A bolt a few hundred metres off: it rolls in over a quarter of a second, so that nobody jumps, and rolls away over the hills."""
    x = pitch(high(load(180327, start, length + 1), 28), tone)
    return hall(fade(low(x[:n(length)], 2600), .22, 2.5), 3, .3, 900, .06)


def storm():
    """Wind that pushes and howls; each ear hears another stretch of it."""
    push, howl = even(band(load(93776), 60, 1500), .8, .4), even(band(load(405601, 5, 80), 150, 3500), 1.2, .45)
    ears = []
    for k in (0, 1): ears.append(loop(longer(push, 40)[n(3 * k):], 24) + db(-3) * loop(howl[n(30 * k):], 24))
    return np.stack(ears, 1)


def snow():
    """Packed snow giving way under a tyre: hundreds of small pieces of steps, without a beat, over a dull bed."""
    import soundfile as sf
    steps = [sf.read(SAPIEN / f"world/StepSnow{i}.wav")[0] for i in range(1, 9)]; dice = np.random.default_rng(4); long = n(12); x = np.zeros(long)
    for at in np.sort(dice.integers(0, long, 12 * 45)):
        s = steps[dice.integers(8)]; k = n(dice.uniform(.05, .11)); a = dice.integers(0, len(s) - k); g = pitch(s[a:a + k] * np.hanning(k), dice.uniform(.8, 1.2)) * dice.uniform(.4, 1); x[(at + np.arange(len(g))) % long] += g
    bed = loop(band(dice.normal(size=n(16)), 90, 420), 12); x = band(np.concatenate([x[-n(1):], x, x[:n(1)]]), 120, 5500)[n(1):-n(1)]
    return rms(x, -26) + rms(bed, -34)


def wet():
    """Water thrown up by a tyre: a fine hiss that never stands quite still."""
    dice = np.random.default_rng(6); x = band(dice.normal(size=n(16)), 1600, 8000); wave = uniform_filter1d(dice.normal(size=n(16)), n(.03)); wave /= wave.std(); return loop(x * np.clip(1 + .3 * wave, .3, 1.8), 12)


MADE = {f"Thunder{i + 1}": (lambda a=a: thunder(*a), False) for i, a in enumerate(((40.8, 8, 1), (54.7, 9, .93), (66.6, 9, .88), (24.7, 7.5, .95)))}
MADE |= {"StormWind": (storm, True), "RollSnow": (snow, True), "RollWet": (wet, True)}
if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    import soundfile as sf
    for name, (make, turns) in MADE.items():
        if wanted and not any(w in name for w in wanted): continue
        x = make(); x = rms(x, -26) if turns else loudest(x); save(OUT / f"{name}.ogg", x); m = x if x.ndim == 1 else x.mean(1)
        print(f"{name:11}{len(x) / RATE:5.1f} s  peak {20 * np.log10(np.abs(x).max()):6.1f}  rms {20 * np.log10(np.sqrt((x ** 2).mean())):6.1f}  seam {abs(m[0] - m[-1]) / np.sqrt((np.diff(m) ** 2).mean()):.1f}  sways {20 * np.log10(slow(m, .3).max() / np.median(slow(m, .3))):.1f} dB")
    for i in range(1, 9): save(OUT / f"StepSnow{i}.ogg", sf.read(SAPIEN / f"world/StepSnow{i}.wav")[0])
