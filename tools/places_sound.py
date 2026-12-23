"""What the places sound of: python3 tools/places_sound.py [part of a name ...]   writes Content/sound/places. Needs numpy, scipy, soundfile.

  -fetch    downloads the recordings of places_sources.tsv first (all CC0; needs huggingface_hub and pyarrow)
  -check    measures what is there: length, loudness, and whether a loop comes round without a jump

Every loop is made equally loud (-26 dBFS, RMS) and every single sound too (-20 at its loudest tenth of a second), so that the numbers in
Content/world/gielinor.sounds alone decide what is heard. Which name sounds where stands there; how far it carries, in Engine/Sound/Rules/SoundSheet.cs.
Files made for Sapien (Blender/sound there) are taken over as they are: FROM below.
"""
import csv
import shutil
import sys
from pathlib import Path
from scipy.ndimage import maximum_filter1d
from places_kit import *

HERE = Path(__file__).parent
OUT = HERE.parent / "Content/sound/places"
SAPIEN = Path("/mnt/project-files/content/sound")
FROM = {"city": ["Owl", "Pigeons", "Rooster", "Shutter", "Horse", "Sheep", "Goose", "Pig", "Gust", "Cart", "Choir", "Nave"], "harbour": ["ThunderFar", "SailSnap", "RainOpen"], "rooms": ["Bats", "Bones", "OneDrop"]}
MADE, LOOPS = {}, set()
wanted = [a for a in sys.argv[1:] if a[0] != "-"]


def makes(name, loops=False):
    def keep(f):
        MADE[name] = f
        if loops: LOOPS.add(name)
        return f
    return keep


def rms(x, to):
    """So loud on the whole, with single knocks held at 13 dB above that: in a loop they would come round like a clock."""
    for _ in range(3): x = x * db(to) / np.sqrt((x ** 2).mean()); m = np.abs(x).max(1) if x.ndim > 1 else np.abs(x); g = np.minimum(1, db(to + 13) / np.maximum(maximum_filter1d(m, n(.006), mode="wrap"), 1e-9)); g = uniform_filter1d(g, n(.004), mode="wrap"); x = x * (g if x.ndim == 1 else g[:, None])
    return x
def loudest(x, to=-20):
    """The same for single sounds: a knock may stand 12 dB above its loudest tenth of a second, no more, so that nothing makes anybody jump."""
    for _ in range(3): x = x * db(to) / slow(x, 0.1).max(); g = np.minimum(1, db(to + 12) / np.maximum(maximum_filter1d(np.abs(x), n(.004)), 1e-9)); x = x * uniform_filter1d(g, n(.003))
    return x
def dice(seed): return np.random.default_rng(seed)


# ---- beds, for both ears -------------------------------------------------------------------------------------------------------------

@makes("AirWaste", True)
def _():
    """Wind over open land with nothing to stop it: a wide low push, and a thin dry whistle that comes and goes."""
    def ear(k):
        push = even(band(load(575453, 4 + 30 * k, 40), 70, 700), 2, 0.4); gusts = even(band(load(405601, 5 + 32 * k, 40), 110, 900), 3, 0.35); thin = even(band(load(202518, 10 + 50 * k, 40), 420, 2600), 3, 0.25)
        return loop(mix((push, 0), (gusts, -3), (thin, -11)), 30, 5)
    return np.stack([ear(0), ear(1)], 1)


@makes("AirUnease", True)
def _():
    """What the deep Wilderness adds: hardly a sound, more a pressure. Low tones that never agree, breathing at different speeds, all going round in 32 s."""
    t = time(32); w = lambda k: 2 * np.pi * k / 32
    def ear(s):
        x = np.zeros_like(t)
        for i, (f, a) in enumerate(((55.0, 1), (58.34, .7), (82.5, .5), (87.4, .45), (116.7, .3), (174.8, .16), (233.1, .09))):
            f = round(f * 32) / 32; swell = 0.55 + 0.45 * np.sin(w(1 + i % 4) * t + i * 1.7 + s * 1.1); x += a * swell * np.sin(2 * np.pi * f * t + s * i) * (1 + 0.15 * np.sin(w(3 + i) * t))
        air = loop(band(dice(5 + s).normal(size=n(36)), 180, 620), 32, 4); return mix((x, 0), (air * (0.5 + 0.5 * np.sin(w(2) * t + s * 2)), -9))
    return np.stack([ear(0), ear(1)], 1)


@makes("AirWood", True)
def _():
    """Trees by day: leaves in a light wind, and the birds of the whole wood."""
    def ear(k): return loop(mix((even(band(load(574284, 8 + 60 * k, 40), 140, 5000), 1.5, .5), 0), (even(high(load(518670, 5 + 40 * k, 40), 1500), 1, .5), -4)), 28, 4)
    return np.stack([ear(0), ear(1)], 1)


@makes("AirDawn", True)
def _():
    """All birds at once, as only at daybreak."""
    def ear(k): return loop(mix((even(high(load(518670, 2 + 44 * k, 38), 1300), 1, .5), 0), (even(high(load(563922), 1800), 1, .6), -7) if k else (even(high(longer(load(568113), 40), 1700), 1, .6), -7)), 22, 3)
    return np.stack([ear(0), ear(1)], 1)


# ---- loops with a place --------------------------------------------------------------------------------------------------------------

@makes("Fountain", True)
def _(): return loop(mix((calm(even(high(load(460553, 2, 50), 250), .5, .8)), 0), (even(band(load(455350, 5, 50), 300, 5000), .5, .8), -8)), 20)


@makes("Lapping", True)
def _(): return loop(mix((even(band(load(553872, 20, 45), 150, 3500), 1, .5), 0), (calm(even(band(load(268177, 2, 45), 200, 3000), 1, .4), 14), -5)), 24)


@makes("Frogs", True)
def _(): return loop(mix((even(high(load(393778, 3, 48), 300), .8, .5), 0), (even(high(load(364300, 5, 48), 400), .8, .6), -4)), 24)


@makes("Crickets", True)
def _(): return loop(even(high(load(552452, 5, 50), 1500), .5, .8), 18)


@makes("LavaFlow", True)
def _():
    """The slow river: a rumble one feels, crust that cracks, thick bubbles underneath."""
    deep = even(band(load(172936, 10, 60), 38, 420), 1, .6); thick = low(longer(pitch(load(474849), 0.75), 60), 700); crust = calm(even(high(load(172630), 900), .8, .5), 16)
    return loop(mix((deep, 0), (even(thick, .6, .6), -4), (longer(crust, 60), -13)), 26, 4)


@makes("LavaBubble", True)
def _(): return loop(mix((even(low(longer(pitch(load(352904), 0.62), 40), 1500), .5, .6), 0), (even(longer(pitch(load(456806), 0.8), 40), .5, .6), -2), (even(low(longer(pitch(load(145036), 0.7), 40), 900), .5, .6), -4)), 22, 3)


@makes("Kitchen", True)
def _(): return loop(mix((even(high(load(322037, 45, 60), 350), .5, .7), 0), (even(longer(high(load(520680, 5), 250), 60), .5, .7), -3)), 24, 3)


@makes("Campfire", True)
def _(): return loop(mix((calm(even(high(longer(load(558967), 40), 160), .5, .7), 14), 0), (calm(even(high(load(501280, 2, 40), 500), 1, .4), 18), -2)), 20, 3)


@makes("Hall", True)
def _():
    """A great open trading place: hundreds who all talk at once, nobody to be made out."""
    x = band(load(353695), 170, 4200); y = band(load(393685, 2, 42), 200, 3800); return loop(mix((even(x[:n(42)], .3, .7), 0), (even(shuffled(y, 42, dice(3)), .3, .7), -5)), 26, 4)


@makes("Mead", True)
def _():
    """A low house full of big people: pub talk, taken a little deeper and out of order."""
    x = pitch(high(load(498533, 3, 60), 110), 0.9); return loop(mix((even(shuffled(x, 40, dice(4), (.3, .6)), .3, .6), 0), (even(low(x[:n(40)], 1800), .4, .7), -2)), 24, 4)


@makes("Murmur", True)
def _():
    """A handful of people who talk among themselves. No word of any language is left whole."""
    x = band(load(393682), 180, 3600); y = band(load(457043), 180, 3600); d = dice(8)
    return loop(mix((even(shuffled(x, 34, d), .3, .5), 0), (even(shuffled(pitch(y, 1.05), 34, d), .3, .5), -2), (shuffled(pitch(y, 0.93), 34, d), -4)), 22, 3)


@makes("Creaks", True)
def _(): return loop(mix((calm(even(high(load(134095, 10, 60), 160), 1, .4), 14), 0), (even(band(load(574284, 90, 60), 100, 900), 1.5, .5), -5)), 26, 4)


@makes("Mill", True)
def _():
    """The guild's great wheel of sails: old wood that turns, and cloth passing through the air every three seconds."""
    wood = even(pitch(band(load(483355), 120, 2200), .85), .8, .6)[:n(34)]; t = np.arange(len(wood)) / RATE; air = band(dice(2).normal(size=len(wood)), 120, 700) * (0.12 + np.maximum(0, np.sin(2 * np.pi * t / 3)) ** 3); return loop(mix((wood, 0), (air, -3)), 24, 3)


@makes("Temple", True)
def _():
    """Inside the lava: many throats on one dark chord, none of them a throat. A fifth that a half tone keeps gnawing at."""
    t = time(24); f = lambda x: round(x * 24) / 24; x = np.zeros_like(t); d = dice(6)
    for i, (hz, a) in enumerate(((73.4, 1), (110, .8), (116.5, .35), (146.8, .5), (220, .3), (233.1, .14))):
        for off in (-.004, 0, .005):
            for h in range(1, 9): x += a / h ** 1.1 * np.exp(-((hz * h - 420) / 420) ** 2 * .7) * np.sin(2 * np.pi * f(hz * h * (1 + off)) * t + d.uniform(0, 6.28)) * (1 + .35 * np.sin(2 * np.pi * (1 + (i + h) % 3) * t / 24 + i))
    air = loop(band(d.normal(size=n(28)), 250, 900), 24, 4); return mix((x, 0), (air, -14))


@makes("Stones", True)
def _():
    """Standing stones with power in them: glass that is never struck, only rubbed."""
    t = time(20); f = lambda x: round(x * 20) / 20; x = sum(a * np.sin(2 * np.pi * f(hz) * t + i) * (.5 + .5 * np.sin(2 * np.pi * (1 + i % 5) * t / 20 + i * 2)) for i, (hz, a) in enumerate(((98, .8), (147, .6), (196.4, .5), (293.1, .35), (415.3, .2), (587.7, .1), (831, .05))))
    return mix((x, 0), (loop(band(dice(9).normal(size=n(24)), 500, 1800), 20, 4), -20))


# ---- single sounds -------------------------------------------------------------------------------------------------------------------

def takes(name, *pieces):
    """Several of one kind, NAME1, NAME2 ...: each a function, or (recording, start, length) with what is done to it."""
    for i, p in enumerate(pieces): MADE[f"{name}{i + 1}"] = p


def of(name, start, length, do=lambda x: x, over=60, end=.08): return lambda: cut(do(high(load(name, max(0, start - .2), length + 1), over)), min(start, .2), length, end=end)


far = lambda x: hall(low(x, 1600), 3.2, .62, 1300, .05)
takes("Wolf", *[lambda a=a, b=b, i=i, p=p: far(fade(pitch(clean(high(load(i, a, b), 200)), p), .3, .5)) for i, a, b, p in ((500646, 7.6, 6.6, 1), (500646, 29.2, 8, .94), (378334, .9, 5.6, .72), (500646, 40.5, 7.4, 1.05))])
takes("Ghost", *[lambda a=a, b=b, p=p: hall(fade(low(pitch(clean(high(load(377737, a, b), 120)), p), 1500), .7, .8) * (.75 + .25 * np.sin(2 * np.pi * 3.1 * np.arange(int(n(b) / p)) / RATE)), 2.8, .75, 1700) for a, b, p in ((1, 2.6, .8), (4.2, 3, 1.18), (5.8, 3.2, .92))])
takes("Rat", of(463789, 17.05, 1.2, clean, 1500), of(463789, 20.3, 1.55, clean, 1500), of(463789, 25.75, 1.05, clean, 1500), of(536753, 0, 1.0, over=1500), of(463789, 1.65, 1.35, clean, 1500))
takes("Duck", of(558858, .65, .75, clean), of(244718, 9.95, 1.4, clean, 250), of(244718, .05, .6, clean, 250), of(244718, 14.7, .65, clean, 250))
takes("BirdSong", of(549275, 4.2, 1.35, clean, 500), of(549275, 33.6, 2.9, clean, 500), of(568113, 9.65, 2.6, clean, 1200, .3), of(568113, .15, 1.95, clean, 1200, .2), of(549275, 27.8, 2.7, clean, 500), of(568113, 16.4, 2.4, clean, 1200, .3))
takes("Sparrow", of(404663, 6.3, 1.6, clean, 1800), of(404663, 19.6, .8, clean, 1800), of(404663, 29.5, 2.0, clean, 1800), of(404663, 8.4, 1.8, clean, 1800))
takes("Coo", of(479589, .1, 2.8, clean, 250, .3), of(479589, 3.4, 2.0, clean, 250, .3), of(479589, 5.8, 2.2, clean, 250, .3))
takes("Bear", of(519599, 9.2, 3.2, clean, 60, .5), of(519599, 47.2, 3.7, clean, 60, .5), of(519599, 27.4, 3.0, clean, 60, .5))
takes("Snort", of(437111, .35, 1.35, clean, 100, .15), of(437111, 3.95, 1.7, clean, 100, .15), of(437111, 5.95, 1.2, clean, 100, .15))
creak = lambda i, a, b, lo=250: lambda: fade(low(clean(high(load(i, a, b), lo)), 3000), .05, .4)
takes("DryCreak", creak(134095, 41.3, 2.0), creak(95264, 7.7, 1.8), creak(134095, 105.2, 1.9), creak(527838, 39.6, 1.8), creak(95264, 11.1, 1.7), creak(134095, 50.4, 1.8))
soft = lambda x: low(x, 3200)
takes("LaughMan", of(413666, 14.75, 1.7, soft), of(413666, 34.4, 1.2, soft), of(413666, 71.0, 1.25, soft), of(413666, 29.6, 1.05, soft))
takes("LaughFew", of(507983, 0, 2.3, soft, end=.4), lambda: hall(fade(soft(high(load(570894, .3, 2.6), 100)), .02, .3), .7, .25), lambda: hall(mix((fade(soft(high(load(413666, 56.6, 1.6), 100)), .02, .3), 0), (fade(soft(high(load(570896, .4, 1.6), 100)), .02, .3), -2)), .7, .25))
takes("Cough", of(341086, 0, .9, soft), of(342587, .05, 1.75, soft), of(482660, .03, 1.3, soft), of(546398, .15, 1.3, soft))
takes("Sigh", of(318089, .1, 1.2, soft), of(336540, 3.0, 1.3, soft), of(70758, 1.65, .75, soft))
takes("HandBell", *[lambda a=a, b=b: hall(fade(high(load(200318, a, b), 400), .002, .7), 1.2, .15, 5000) for a, b in ((.1, 3.6), (3.6, 3.2))])
takes("BankCoins", of(575565, .3, 1.6, over=300), of(575565, 2.1, 2.1, over=300), of(489684, 14.6, 1.5, over=300), of(489684, 18.6, 1.7, over=300), of(631599, 4.6, 1.8, over=300))
takes("Cheers", lambda: hall(low(fade(high(load(274510), 90), .01, .2), 3000), .9, .3), lambda: hall(low(fade(pitch(high(load(274510), 90), .9), .01, .2), 2600), .9, .35))
takes("Chop", of(244871, 1.35, 1.7, over=90), of(244871, 4.2, 1.2, over=90), of(244871, 6.3, 1.5, over=90))
takes("RockFall", of(438686, 1.3, 1.6, over=70, end=.4), of(438686, 26, 1.8, over=70, end=.4))
takes("Sweep", of(547653, 8.0, 1.7, clean, 400, .2), of(547653, 12.7, 2.9, clean, 400, .2), of(547653, 45.4, 1.6, clean, 400, .2))
takes("Flag", of(386794, .1, 1.7, over=110, end=.3), of(386797, .1, 1.9, over=110, end=.3), of(386797, 3.0, 1.8, over=110, end=.3))
takes("ImpChatter", of(616816, 0, .6, over=300), lambda: fade(pitch(high(load(205751), 300), 1.25), .005, .1))
takes("Squeal", of(437934, .55, 1.7, clean, 1200, .3), of(437934, 8.3, 2.2, clean, 1200, .3))


def armour(k):
    """A guard shifts his weight: a few plates and rings out of a long rattle."""
    def make():
        x = high(load(545675), 180); e = slow(x, .5); at = [19.5, 33, 47, 58][k]; i = n(at) + int(e[n(at):n(at + 9)].argmax()); return cut(clean(x[max(0, i - n(.9)):i + n(1.2)]), .1, 1.6, .05, .35)
    return make
takes("Armour", *[armour(k) for k in range(4)])


def pick(k):
    """A pickaxe into rock, struck two or three times without hurry."""
    def make():
        x = high(load(202103), 120); at = [.36, 1.72, 3.06, 4.4, 5.72]; d = dice(20 + k); y = np.zeros(n(3.6))
        for j in range(2 + k % 2): put(y, pitch(cut(x, at[(k * 2 + j) % 5], .75, .002, .3), d.uniform(.92, 1.08)), .02 + j * d.uniform(.95, 1.1), d.uniform(.75, 1))
        return fade(hall(y, .6, .18, 3000), .002, .3)
    return make
takes("Pickaxe", *[pick(k) for k in range(4)])


def drums(pattern, beat, seed):
    """Big skins beaten by people who have had a few: (when, how deep, how hard), in beats."""
    def make():
        a, b, d = cut(load(375257), 0, 2.2, .001, .8), cut(load(375263), 0, 1.6, .001, .6), dice(seed); y = np.zeros(n(pattern[-1][0] * beat + 3))
        for at, deep, hard in pattern:
            for who in range(2): put(y, pitch(a if deep else b, (.95 if deep else 1.5) * d.uniform(.97, 1.03)), max(0, at * beat + who * .012 + d.normal() * .006), hard * d.uniform(.8, 1))
        return hall(y, 1.1, .25, 1800)
    return make
takes("Drums", drums([(0, 1, 1), (1.5, 0, .5), (2, 0, .7), (3, 1, .9), (4, 1, 1), (5, 0, .6), (5.5, 0, .6), (6, 0, .7), (7, 1, 1)], .46, 1), drums([(0, 1, 1), (.75, 1, .7), (2, 0, .7), (2.5, 0, .5), (3, 0, .7), (4, 1, 1), (4.75, 1, .7), (6, 0, .8)], .5, 2), drums([(0, 0, .5), (.5, 0, .55), (1, 0, .6), (1.5, 0, .7), (2, 1, .9), (3, 1, 1), (4, 1, 1)], .42, 3))
takes("Growl", *[lambda a=a, p=p: fade(low(pitch(high(load(172936, a, 9), 30), p), 260), 1.6, 2.6) for a, p in ((58, .7), (100, .62), (122, .75))])       # not a throat: the ground


# ---- the work ------------------------------------------------------------------------------------------------------------------------

def measured(path):
    x, _ = sf.read(path, always_2d=True); m = x.mean(1); loop_ = path.stem in LOOPS or path.stem in ("Choir", "Nave"); s = np.abs(np.fft.rfft(m)) ** 2; c = np.cumsum(s) / s.sum(); f = [np.searchsorted(c, q) * RATE / len(m) for q in (.1, .5, .9)]
    say = f"{path.stem:14}{len(m) / RATE:6.1f} s {x.shape[1]} ch {path.stat().st_size / 1024:5.0f} KB  rms {20 * np.log10(np.sqrt((x ** 2).mean()) + 1e-9):6.1f}  loudest {20 * np.log10(slow(m, .1).max()):6.1f}  peak {20 * np.log10(np.abs(x).max()):5.1f}  Hz {f[0]:5.0f} {f[1]:5.0f} {f[2]:5.0f}"
    if loop_:
        # at the seam: the step from the last sample to the first against the usual step, and the loudness just before and after
        usual = np.sqrt((np.diff(m) ** 2).mean()); step = abs(m[0] - m[-1]) / usual; k = n(.25); change = 20 * np.log10(np.sqrt((m[:k] ** 2).mean()) / np.sqrt((m[-k:] ** 2).mean())); parts = np.sqrt((m[:len(m) // k * k].reshape(-1, k) ** 2).mean(1)); sway = np.std(np.diff(20 * np.log10(parts)))
        say += f"  seam step {step:4.1f}x, {change:+5.1f} dB (usual {sway:3.1f}){'  LOOK' if step > 5 or abs(change) > 3 * max(sway, 1) else ''}"
    return say


if __name__ == "__main__":
    rows = {r["id"]: r for r in csv.DictReader(open(HERE / "places_sources.tsv", encoding="utf-8"), delimiter="\t", quoting=csv.QUOTE_NONE)} if (HERE / "places_sources.tsv").exists() else {}
    if "-fetch" in sys.argv:
        import collections
        import pyarrow.parquet as pq
        from huggingface_hub import HfFileSystem
        RAW.mkdir(parents=True, exist_ok=True); have = {p.stem for p in RAW.glob("*")}; blocks = collections.defaultdict(list)
        for r in rows.values():
            if r["id"] not in have: blocks[r["file"], int(r["group"])].append(r["id"])
        for (file, group), ids in blocks.items():
            with HfFileSystem().open("datasets/benjamin-paine/freesound-laion-640k/data/" + file) as f: t = pq.ParquetFile(f, pre_buffer=True).read_row_group(group, columns=["audio", "freesound_id"])
            at = {str(v): i for i, v in enumerate(t["freesound_id"].to_pylist())}
            for i in ids: d = t["audio"][at[i]].as_py()["bytes"]; (RAW / f"{i}.{ {b'fLaC': 'flac', b'OggS': 'ogg', b'RIFF': 'wav'}.get(d[:4], 'mp3')}").write_bytes(d)
    OUT.mkdir(parents=True, exist_ok=True)
    if "-check" not in sys.argv:
        for name, make in MADE.items():
            if wanted and not any(w in name for w in wanted): continue
            x = make(); save(OUT / f"{name}.ogg", rms(x, -26) if name in LOOPS else loudest(x))
        if not wanted:
            for folder, names in FROM.items():
                for name in names:
                    for p in sorted((SAPIEN / folder).glob(f"{name}*")):
                        if p.stem.rstrip("0123456789") != name: continue
                        if p.suffix == ".ogg": shutil.copyfile(p, OUT / p.name)
                        else: x, r = sf.read(p); assert r == RATE; save(OUT / f"{p.stem}.ogg", x)
            missing = used - set(rows); print("not credited:", " ".join(sorted(missing)) or "none", "| credited but not used:", " ".join(sorted(set(rows) - used)) or "none")
    for p in sorted(OUT.glob("*.ogg")):
        if not wanted or any(w in p.stem for w in wanted): print(measured(p))
    print(f"{len(list(OUT.glob('*.ogg')))} files, {sum(p.stat().st_size for p in OUT.glob('*.ogg')) / 2 ** 20:.1f} MB")
