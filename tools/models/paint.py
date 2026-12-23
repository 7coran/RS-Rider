"""The painted materials of RS Rider's own models: soft, low and warm, as the level's are. Each is one tiling picture and a colour, made here from noise."""
import os
import numpy as np
from PIL import Image
HERE = os.path.join(os.environ.get('RIDER_MODELS', '/tmp/rider-models'), 'pictures'); S = 512
# metres one picture covers
TILE = dict({'mail': 0.10, 'hair_m': 0.12, 'hair_f': 0.12, 'fur': 0.16, 'scales': 0.6, 'hidebody': 0.3, 'hide': 0.16, 'hide_trim': 0.16, 'robe': 0.3, 'robe_trim': 0.3, 'under': 0.3, **{f'bark{i}': 0.8 for i in range(8)}}, leather=0.16, dark_leather=0.16, stone=0.9, dark_stone=0.9, field_stone=0.9, pale_stone=0.9, brick=0.7, soot=0.9, ash=0.6, ember=0.5, cut_wood=1.0, light_wood=0.5, dark_wood=0.5, bone=0.4, rubber=0.06, wood=0.5, rope=0.05, cloth=0.3, bark=0.8)
TIERS = ['bronze', 'iron', 'steel', 'mithril', 'adamant', 'rune', 'dragon', 'hellforged']
lin = lambda *c: tuple(float(((x + 0.055) / 1.055) ** 2.4 if x > 0.04045 else x / 12.92) for x in c)
# (metal's own colour, its second colour), as RuneScape has them
METAL = dict(bronze=((0.71, 0.47, 0.25), (0.42, 0.26, 0.15)), iron=((0.56, 0.53, 0.50), (0.33, 0.29, 0.27)), steel=((0.76, 0.77, 0.80), (0.40, 0.42, 0.47)), mithril=((0.42, 0.46, 0.78), (0.72, 0.74, 0.86)),
             adamant=((0.33, 0.58, 0.40), (0.70, 0.72, 0.60)), rune=((0.30, 0.68, 0.76), (0.86, 0.74, 0.40)), dragon=((0.74, 0.14, 0.11), (0.86, 0.66, 0.30)), hellforged=((0.23, 0.19, 0.20), (0.95, 0.42, 0.12)))


def noise(seed, power=2.0, stretch=(1, 1), low=1, high=200):
    """tiles; the higher the power, the softer"""
    g = np.random.default_rng(seed); f = np.fft.fft2(g.normal(size=(S, S))); y, x = np.meshgrid(np.fft.fftfreq(S) * S * stretch[0], np.fft.fftfreq(S) * S * stretch[1], indexing='ij'); r = np.hypot(x, y)
    f *= np.where((r >= low) & (r < high), 1 / np.maximum(r, 1) ** (power / 1), 0); n = np.fft.ifft2(f).real; return (n - n.mean()) / n.std()
def cells(seed, n, stretch=1.0):
    """distance to the nearest and second nearest of n points, tiling, and which one"""
    g = np.random.default_rng(seed); p = g.uniform(0, S, (n, 2)); y, x = np.mgrid[0:S, 0:S]; d = np.full((n, S, S), 1e9, np.float32)
    for i, (a, b) in enumerate(p): dy = np.abs(y - a); dx = np.abs(x - b); d[i] = np.hypot(np.minimum(dy, S - dy) * stretch, np.minimum(dx, S - dx))
    k = np.argsort(d, 0)[:2]; return np.take_along_axis(d, k[:1], 0)[0], np.take_along_axis(d, k[1:2], 0)[0], k[0]
def facing(h, strong=1.0):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strong; dy = (np.roll(h, 1, 0) - np.roll(h, -1, 0)) * strong; n = np.stack([-dx, -dy, np.ones_like(h)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True); return n * 0.5 + 0.5
def file(name, a):
    os.makedirs(HERE, exist_ok=True); f = f'{HERE}/{name}.png'; Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype('uint8')).save(f); return f
grey = lambda v: np.repeat(v[..., None], 3, -1)
mixed = lambda a, b, t: np.asarray(a) * (1 - t[..., None]) + np.asarray(b) * t[..., None]
step = lambda v, a, b: np.clip((v - a) / (b - a), 0, 1) ** 2 * (3 - 2 * np.clip((v - a) / (b - a), 0, 1))
_made = {}


def pictures(name):
    """(colour, facing) files of a material"""
    if name in _made: return _made[name]
    if name == 'metal':          # beaten by hand: soft dents, brushed light, a few scratches
        a, b, _ = cells(3, 60); dent = np.clip(a / 44, 0, 1) ** 2; big = noise(1, 1.8, low=1, high=10); brush = noise(2, 1.0, (7, 1), low=8); v = 0.84 + 0.055 * big + 0.025 * brush + 0.07 * dent; s = noise(8, 1.0, (3, 0.15), low=12); v = v + 0.10 * step(s, 2.1, 2.7) - 0.10 * step(-s, 2.2, 2.8)
        r = grey(v), facing(dent * 1.0 + 0.2 * big, 1.5)
    elif name == 'leather':
        a, b, _ = cells(5, 700); crack = step(b - a, 0, 3.0); big = noise(11, 1.8, high=14); v = 0.80 + 0.06 * big + 0.10 * (crack - 1) * 1.2; r = grey(v), facing(crack + 0.2 * big, 1.0)
    elif name == 'wood':         # grain runs up the picture
        ring = noise(21, 1.6, (1.4, 0.16), low=1, high=60); fine = noise(22, 1.0, (3, 0.1), low=10); v = 0.80 + 0.09 * np.sin(ring * 2.2) + 0.05 * fine; k = step(noise(23, 1.3, (1.6, 0.6), low=3, high=20), 2.0, 2.8); v -= 0.25 * k; r = mixed((1.0, 0.98, 0.95), (0.86, 0.72, 0.60), np.clip(1 - v, 0, 1)) * v[..., None] * 1.08, facing(v * 4, 1.0)
    elif name == 'rubber':
        y, x = np.mgrid[0:S, 0:S] / S; rib = np.abs(((x * 6 + np.abs(((y * 6) % 1) - 0.5)) % 1) - 0.5) * 2; h = step(rib, 0.25, 0.45); r = grey(0.70 + 0.22 * h + 0.03 * noise(31, 1.5)), facing(h * 2, 1.0)
    elif name == 'rope':
        y, x = np.mgrid[0:S, 0:S] / S; h = np.abs(np.sin(np.pi * (x * 4 + y * 4))); r = grey(0.52 + 0.42 * h + 0.04 * noise(32, 1.0, low=8)), facing(h * 6, 1.0)
    elif name == 'cloth':
        y, x = np.mgrid[0:S, 0:S] / S; w = np.sin(2 * np.pi * x * 64) * 0.5 + np.sin(2 * np.pi * y * 64) * 0.5; big = noise(41, 1.9, high=12); r = grey(0.84 + 0.03 * w + 0.05 * big), facing(w * 0.4 + big * 0.6, 0.8)
    elif name == 'stone':        # flat strokes, a few cracks
        a, b, k = cells(51, 26); g = np.random.default_rng(52).uniform(-1, 1, 26)[k]; big = noise(53, 1.8, high=16); v = 0.78 + 0.05 * g + 0.075 * big + 0.015 * noise(54, 1.0, low=20) - 0.14 * (1 - step(b - a + 5 * noise(55, 1.6), 0, 7)); r = mixed((1, 0.99, 0.97), (0.95, 0.95, 1.0), step(big, -1, 1)) * v[..., None], facing(big * 1.6 + g * 0.8 + step(b - a, 0, 7) * 2, 1.2)
    elif name == 'mail':
        y, x = np.mgrid[0:S, 0:S] / S * 16; r = 0
        for o in (0, 0.5): q = np.hypot((x + o) % 1 - 0.5, ((y + o) % 1 - 0.5) * 1.15); r = np.maximum(r, step(np.abs(q - 0.36), 0.14, 0.04))
        r = grey(0.30 + 0.60 * r), facing(r * 5, 1.0)
    elif name == 'rings':        # a tree cut through; its middle is the picture's middle
        y, x = np.mgrid[0:S, 0:S] / S - 0.5; q = np.hypot(x, y) + 0.008 * noise(63, 1.8, high=8); v = 0.88 + 0.09 * np.sin(q * 90) + 0.03 * noise(64, 1.0, low=16) - 0.25 * step(np.abs(np.sin(np.arctan2(y, x) * 2.5 + 1)), 0.985, 1.0) * step(q, 0.05, 0.3); r = grey(v), None
    elif name == 'scales':       # rows of round scales, each over the next
        y, x = np.mgrid[0:S, 0:S] / S * 10; h = np.zeros((S, S)); g = np.random.default_rng(91).uniform(-1, 1, (12, 12)); tone = np.zeros((S, S))
        for k in range(2):
            yy, xx = y + k * .5, x + k * .5; fy, fx = yy % 1, xx % 1 - .5; q = np.hypot(fx * 1.02, np.maximum(0, .62 - fy) * .9); one = np.where(q < .52, 1 - fy * .75 + .0 * q, 0) * step(q, .52, .44); t = g[(np.floor(yy).astype(int)) % 10, (np.floor(xx).astype(int)) % 10]; tone = np.where(one > h, t, tone); h = np.maximum(h, one)
        r = grey(np.clip(.52 + .42 * h + .05 * tone + .03 * noise(92, 1.8, high=12), 0, 1)), facing(h * 5, 1.0)
    elif name == 'bark':
        h = noise(61, 1.35, (1.0, 0.18), low=2, high=80); v = 0.68 + 0.16 * np.tanh(h * 1.3) + 0.04 * noise(62, 1.7); r = mixed((1, 0.97, 0.92), (0.8, 0.72, 0.66), 1 - np.clip(v, 0, 1)) * v[..., None] * 1.1, facing(np.tanh(h * 1.3) * 3, 1.0)
    else: r = grey(0.86 + 0.06 * noise(71, 1.8, high=20) + 0.02 * noise(72, 1.0, low=16)), None
    _made[name] = (file(name, r[0]), None if r[1] is None else file(name + '_n', r[1])); return _made[name]


KINDS = {   # name: (picture, colour, kind, rough, metal)
    'steel': ('metal', (0.74, 0.75, 0.77), 'metal', 0.38, 0.75), 'black': ('metal', (0.17, 0.17, 0.19), 'metal', 0.5, 0.35), 'brass': ('metal', (0.80, 0.62, 0.30), 'metal', 0.4, 0.7), 'leather': ('leather', (0.47, 0.28, 0.16), 'leather', 0.62, 0), 'dark_leather': ('leather', (0.23, 0.16, 0.13), 'leather', 0.6, 0),
    'stone': ('stone', (0.56, 0.54, 0.50), 'stone', 0.9, 0), 'field_stone': ('stone', (0.60, 0.49, 0.37), 'stone', 0.9, 0), 'dark_stone': ('stone', (0.34, 0.33, 0.33), 'stone', 0.9, 0), 'pale_stone': ('stone', (0.78, 0.75, 0.67), 'stone', 0.85, 0), 'brick': ('stone', (0.58, 0.33, 0.24), 'stone', 0.9, 0),
    'soot': ('stone', (0.12, 0.11, 0.11), 'stone', 0.95, 0), 'ash': ('stone', (0.50, 0.48, 0.47), 'stone', 1.0, 0), 'cut_wood': ('rings', (0.83, 0.64, 0.42), 'wood', 0.8, 0), 'light_wood': ('wood', (0.78, 0.59, 0.38), 'wood', 0.75, 0),
    'red_cloth': ('cloth', (0.66, 0.15, 0.13), 'cloth', 0.9, 0), 'blue_cloth': ('cloth', (0.18, 0.30, 0.56), 'cloth', 0.9, 0), 'white_cloth': ('cloth', (0.90, 0.86, 0.77), 'cloth', 0.9, 0), 'green_cloth': ('cloth', (0.24, 0.44, 0.24), 'cloth', 0.9, 0), 'purple_cloth': ('cloth', (0.40, 0.22, 0.50), 'cloth', 0.9, 0),
    'paper': ('plain', (0.93, 0.87, 0.71), 'plain', 0.9, 0), 'ink': ('plain', (0.20, 0.15, 0.13), 'plain', 0.9, 0), 'wax': ('plain', (0.93, 0.89, 0.76), 'plain', 0.6, 0), 'gold': ('metal', (0.95, 0.74, 0.28), 'metal', 0.3, 0.8), 'bone': ('leather', (0.90, 0.85, 0.71), 'plain', 0.7, 0),
    'fish': ('plain', (0.62, 0.58, 0.44), 'plain', 0.3, 0.2), 'food': ('plain', (0.95, 0.93, 0.90), 'plain', 0.7, 0), 'gem': ('plain', (0.95, 0.95, 0.97), 'plain', 0.18, 0.1), 'foam': ('plain', (0.92, 0.97, 1.0), 'plain', 0.5, 0),
    'mail': ('mail', (0.42, 0.42, 0.45), 'metal', 0.5, 0.4), 'under': ('cloth', (0.20, 0.17, 0.17), 'cloth', 0.9, 0), 'string': ('plain', (0.85, 0.82, 0.74), 'plain', 0.8, 0), 'cape': ('cloth', (0.95, 0.95, 0.95), 'cloth', 0.85, 0), 'cape_trim': ('cloth', (0.95, 0.95, 0.95), 'cloth', 0.85, 0),
    'fire': ('plain', (1.0, 0.62, 0.18), 'plain', 1.0, 0, (1.0, 0.36, 0.06), 3.0), 'fire_core': ('plain', (1.0, 0.92, 0.55), 'plain', 1.0, 0, (1.0, 0.72, 0.22), 5.0), 'ember': ('stone', (0.85, 0.28, 0.08), 'plain', 1.0, 0, (0.9, 0.16, 0.02), 1.6), 'hot': ('plain', (1.0, 0.55, 0.2), 'plain', 0.7, 0, (1.0, 0.30, 0.04), 2.5),
    'gilt': ('plain', (0.92, 0.69, 0.27), 'metal', 0.34, 0.75), 'polish': ('plain', (0.9, 0.9, 0.93), 'metal', 0.34, 0.6), 'fur': ('bark', (0.36, 0.23, 0.14), 'cloth', 0.95, 0),
    'scales': ('scales', (0.3, 0.5, 0.25), 'leather', 0.6, 0), 'hidebody': ('leather', (0.3, 0.25, 0.25), 'leather', 0.75, 0), 'eyeglow': ('plain', (1.0, 0.75, 0.2), 'plain', 1.0, 0, (1.0, 0.45, 0.05), 2.4), 'frost': ('plain', (0.80, 0.93, 1.0), 'plain', 0.2, 0.1, (0.25, 0.50, 0.65), 0.5),
    'slash': ('plain', (0.95, 0.97, 1.0), 'plain', 1.0, 0, (0.75, 0.85, 1.0), 2.2),
    'curse': ('plain', (0.75, 0.2, 0.5), 'plain', 1.0, 0, (0.7, 0.04, 0.22), 2.0),
    'rubber': ('rubber', (0.13, 0.125, 0.125), 'plain', 0.85, 0), 'wood': ('wood', (0.60, 0.42, 0.26), 'wood', 0.75, 0), 'dark_wood': ('wood', (0.36, 0.25, 0.17), 'wood', 0.75, 0), 'rope': ('rope', (0.70, 0.58, 0.40), 'cloth', 0.9, 0),
}

# the eight trees, from Logs to Cursed logs
BARK = [(0.50, 0.36, 0.24), (0.42, 0.31, 0.22), (0.47, 0.43, 0.30), (0.45, 0.30, 0.25), (0.40, 0.24, 0.18), (0.38, 0.42, 0.55), (0.70, 0.66, 0.56), (0.20, 0.16, 0.18)]


# what archers and mages wear, from the first tier to the last: its colour, its second colour
HIDE = [((0.60, 0.46, 0.33), (0.88, 0.82, 0.72)), ((0.44, 0.27, 0.15), (0.24, 0.15, 0.10)), ((0.31, 0.21, 0.14), (0.66, 0.66, 0.68)), ((0.24, 0.44, 0.20), (0.62, 0.47, 0.25)), ((0.16, 0.30, 0.56), (0.72, 0.62, 0.36)), ((0.60, 0.13, 0.10), (0.80, 0.62, 0.30)), ((0.15, 0.14, 0.16), (0.74, 0.56, 0.26)), ((0.27, 0.10, 0.08), (0.95, 0.42, 0.12))]
ROBE = [((0.24, 0.36, 0.66), (0.86, 0.80, 0.62)), ((0.14, 0.20, 0.50), (0.84, 0.68, 0.28)), ((0.17, 0.15, 0.19), (0.58, 0.16, 0.16)), ((0.24, 0.48, 0.68), (0.92, 0.86, 0.62)), ((0.30, 0.55, 0.38), (0.90, 0.78, 0.40)), ((0.76, 0.72, 0.86), (0.46, 0.22, 0.62)), ((0.86, 0.79, 0.64), (0.62, 0.15, 0.13)), ((0.22, 0.09, 0.30), (0.62, 0.14, 0.38))]
JEWEL = [(0.45, 0.75, 0.95), (0.95, 0.85, 0.35), (0.90, 0.20, 0.20), (0.35, 0.55, 1.0), (0.30, 0.95, 0.50), (0.75, 0.40, 1.0), (1.0, 0.55, 0.20), (1.0, 0.25, 0.60)]
# level 99 capes in the order of the game's skills (Rules/Skills.cs): cloth, border
CAPE = [((0.13, 0.42, 0.20), (0.80, 0.18, 0.14)), ((0.24, 0.46, 0.20), (0.85, 0.72, 0.42)), ((0.20, 0.24, 0.62), (0.85, 0.85, 0.92)), ((0.42, 0.56, 0.74), (0.90, 0.88, 0.80)), ((0.86, 0.84, 0.80), (0.72, 0.12, 0.14)), ((0.92, 0.91, 0.86), (0.86, 0.70, 0.26)), ((0.16, 0.14, 0.17), (0.66, 0.12, 0.14)), ((0.16, 0.20, 0.46), (0.74, 0.40, 0.20)), ((0.40, 0.20, 0.42), (0.18, 0.13, 0.20)), ((0.36, 0.40, 0.46), (0.62, 0.76, 0.86)), ((0.42, 0.40, 0.38), (0.90, 0.62, 0.20)), ((0.24, 0.36, 0.18), (0.62, 0.44, 0.24)), ((0.56, 0.40, 0.25), (0.92, 0.82, 0.55)), ((0.50, 0.17, 0.38), (0.92, 0.84, 0.70)), ((0.82, 0.76, 0.52), (0.42, 0.26, 0.56)), ((0.58, 0.13, 0.12), (0.92, 0.78, 0.35)), ((0.38, 0.56, 0.74), (0.92, 0.88, 0.62)), ((0.86, 0.46, 0.14), (0.95, 0.82, 0.30)), ((0.12, 0.38, 0.36), (0.80, 0.72, 0.52)), ((0.16, 0.44, 0.16), (0.84, 0.80, 0.36)), ((0.32, 0.50, 0.18), (0.70, 0.48, 0.28)), ((0.52, 0.42, 0.28), (0.26, 0.18, 0.12)), ((0.74, 0.62, 0.42), (0.52, 0.30, 0.18))]
def about(name):
    if '#' in name: pic, c = name.split('#'); n = int(c, 16); d = KINDS.get(pic, (pic, 0, pic, .85, 0)); return (d[0], tuple((n >> k & 255) / 255 for k in (16, 8, 0)), d[2], d[3], d[4])          # 'cloth#203050': a picture in a colour of its own
    f, _, rest = name.partition('_')
    if f in ('hide', 'robe'): t, trim = (int(rest[0]) if rest[:1].isdigit() else 0), name.endswith('trim'); return ('cloth' if f == 'robe' else 'metal' if trim and t == 2 else 'leather', (HIDE if f == 'hide' else ROBE)[t][int(trim)], 'cloth' if f == 'robe' else 'leather', 0.9 if f == 'robe' else 0.6, 0)
    if f == 'cape' and rest[:1].isdigit(): return ('cloth', CAPE[int(rest.split('_')[0])][int(name.endswith('trim'))], 'cloth', 0.85, 0)
    if f == 'hair': return ('bark', (0.606, 0.356, 0.174) if rest == 'm' else (0.712, 0.250, 0.114), 'plain', 0.7, 0)                                # as rider.py's own: a chosen colour goes in its place
    if f == 'jewel': return ('plain', JEWEL[int(rest or 0)], 'plain', 0.2, 0)
    if name in KINDS: return KINDS[name][:5]
    if name.startswith('bark'): return ('bark', BARK[int(name[4:])], 'wood', 0.95, 0)
    a, _, b = name.partition('_')
    if a in METAL: c = METAL[a][1 if b == 'trim' else 0]; return ('metal', c, 'metal', 0.36 if a != 'iron' else 0.5, 0.65)
    raise KeyError(name)
def material(M, name):
    """tier and tier_trim stand for whatever tier is worn; the game puts that tier's own in their place"""
    if name in ('tier', 'tier_trim'): real = 'bronze' + name[4:]
    else: real = name
    pic, colour, kind, rough, metal = about(real); c, f = pictures(pic); more = dict(glow=lin(0.62, 0.16, 0.02)) if real == 'hellforged_trim' else {}
    if real in ('hide_7_trim', 'robe_7_trim'): more = dict(glow=tuple(0.35 * v ** 2 for v in colour))
    if real.startswith('jewel'): more = dict(glow=tuple(0.7 * v ** 2 for v in colour), glow_power=1.6)
    if len(KINDS.get(real, ())) > 5: more = dict(glow=KINDS[real][5], glow_power=KINDS[real][6])
    return M.material('hair' if name.startswith('hair_') else name, kind, lin(*colour), rough, metal, colour_map=c, normal_map=f, **more)
