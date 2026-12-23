"""Things one works at, and that change with it: rocks, trees, fires, chests, gates, signs. Each lies in things/NAME, and used up in things/NAME_used.

    python3 things.py OUT [names, by commas]

They face z ahead, stand on y = 0 and are sized for the level's people, who are 1.55 m tall. Rocks and trees go from 0 to 7, as their ore and logs do.
"""
import math, os, sys
import numpy as np
from kit import *
from paint import lin, noise, step, S
from PIL import Image, ImageDraw
import paint
from scipy.spatial import ConvexHull

UP = V(0, 1, 0)
rnd = np.random.default_rng
dark = lambda k: (k, k, k)


# ---- rocks

# ore's colour, how it sits in the rock (lumps or crystals), its material
ORES = [((0.86, 0.47, 0.24), 'lump', 'gem'), ((0.55, 0.27, 0.18), 'lump', 'gem'), ((0.13, 0.13, 0.15), 'lump', 'gem'), ((0.33, 0.40, 0.82), 'lump', 'gem'),
        ((0.26, 0.58, 0.36), 'lump', 'gem'), ((0.30, 0.78, 0.86), 'crystal', 'gem'), ((0.78, 0.13, 0.10), 'scale', 'gem'), ((0.98, 0.45, 0.15), 'crystal', 'hot')]


def rock(g, at, size, seed, mat='stone', points=22, lean=0.0, tint=1.0):
    """a broken stone with flat faces, its foot in the ground; gives back places on it: [(at, outwards)]"""
    r = rnd(seed); p = r.normal(size=(points * 3, 3)); p /= np.linalg.norm(p, axis=1, keepdims=True); keep = []
    for q in p:                 # evenly spread
        if len(keep) < points and all(np.linalg.norm(q - k) > .48 for k in keep): keep.append(q)
    p = np.array(keep); p = np.sign(p) * np.abs(p) ** .72 * r.uniform(.86, 1.06, (len(p), 1)); p[:, 1] = np.where(p[:, 1] < 0, p[:, 1] * .4, p[:, 1]); p = p * np.array(size, float); p[:, 0] += p[:, 1] * lean
    h = ConvexHull(p); P, T, U, spots = [], [], [], []
    for f, e in zip(h.simplices, h.equations):
        q = p[f]; n = e[:3]
        if np.dot(np.cross(q[1] - q[0], q[2] - q[0]), n) < 0: q = q[::-1]
        k = int(np.argmax(np.abs(n))); P.extend(q); U.extend(q[:, [(1, 2), (0, 2), (0, 1)][k]] + seed * .37); T.append((len(P) - 3, len(P) - 2, len(P) - 1)); area = np.linalg.norm(np.cross(q[1] - q[0], q[2] - q[0])) / 2
        for _ in range(1 + int(area * 60)): w = r.dirichlet((1.6, 1.6, 1.6)); spots.append((w @ q + np.array(at, float), n))
    g.add(np.array(P) + np.array(at, float), U, T, mat, tint); return spots, h, np.array(at, float)
def boulders(g, seed, mat='stone'):
    """stones leaning together; gives back the places on them that nobody else covers"""
    made = [rock(g, (x, 0, z), s, seed + i, mat, 24 - 3 * i, l, t) for i, (x, z, s, l, t) in enumerate([(-.12, -.18, (.62, .98, .52), .10, 1.0), (.55, .05, (.44, .62, .42), .18, .93), (-.66, .16, (.36, .46, .36), -.12, .96), (.12, .42, (.34, .30, .28), 0, .9)])]; out = []
    for i, (spots, _, _) in enumerate(made):
        for p, n in spots:
            if p[1] > .10 and n[1] > -.25 and all(j == i or (h.equations[:, :3] @ (p - a) + h.equations[:, 3]).max() > .05 for j, (_, h, a) in enumerate(made)): out.append((p, n))
    return out


def ore(tier, used=False):
    colour, how, mat = ORES[tier]; g = Shape(); r = rnd(tier + 3); stones = boulders(g, 5, 'dark_stone' if tier in (2, 7) else 'field_stone'); P, O = (np.array(k) for k in zip(*stones)); ok = np.arange(len(P)); r.shuffle(ok); taken = []
    for i in ok:
        if len(taken) >= 17: break
        if any(np.linalg.norm(P[i] - t) < .23 for t in taken): continue
        taken.append(P[i]); p, o = P[i], O[i]; s = r.uniform(.085, .15); B = basis(o, unit(r.normal(size=3))); t = np.clip(np.array(lin(*colour)) * r.uniform(.8, 1.25), 0, 1)
        if used:
            if len(taken) % 2: g.ball(p - o * .015, (s * 1.0, s * 1.0, .03), 'soot', n=8, m=B, rough=.12, seed=i, tint=.9)      # the hole it left
            continue
        if how == 'lump': g.ball(p + o * .01, (s * 1.25, s, s * .75), mat, n=10, m=B, rough=.08, seed=i, cut=7, tint=t)
        elif how == 'scale':
            for q in range(3): g.plate([(0, -.6 * s), (.75 * s, .1 * s), (0, 1.5 * s), (-.75 * s, .1 * s)], .022, mat, B @ turn((0, 0, 1), q * 40 - 40) @ turn((1, 0, 0), 24), p + o * (.02 + q * .012), .008, tint=t * (1 - .13 * q), bulge=.02)
        else:
            for q in range(3): d = unit(o + UP * .35 + r.normal(size=3) * .30); L = s * r.uniform(1.4, 2.5); a = s * r.uniform(.6, .95); g.sweep([p - o * .04, p + d * L * .72, p + d * L], ROUND(6), [a * 1.1, a, a * .04], mat, tint=t if mat != 'hot' else np.array((1, .75 + .2 * r.uniform(), .7)), side=None)
    if used:
        for i in range(16):
            a = r.uniform(0, 6.28); q = r.uniform(.75, 1.15); s = r.uniform(.04, .10); rock(g, (math.cos(a) * q, 0, math.sin(a) * q * .8 + .12), (s, s * .8, s), 60 + i, 'dark_stone' if tier in (2, 7) else 'field_stone', 12)
    return g


# ---- trees

LEAF = [((0.36, 0.55, 0.20), (0.55, 0.70, 0.28)), ((0.24, 0.42, 0.15), (0.42, 0.55, 0.20)), ((0.45, 0.58, 0.28), (0.66, 0.74, 0.40)), ((0.74, 0.27, 0.10), (0.93, 0.55, 0.16)), ((0.13, 0.28, 0.17), (0.24, 0.40, 0.22)), ((0.18, 0.46, 0.62), (0.50, 0.82, 0.90)), ((0.50, 0.55, 0.30), (0.78, 0.74, 0.42)), ((0.30, 0.08, 0.20), (0.62, 0.14, 0.32))]
FORM = ['oval', 'round', 'long', 'star', 'needle', 'oval', 'round', 'long']
# height of the trunk, its thickness, crown (across, high, how far up its middle), clumps, lean
TREE = [(2.3, .30, 1.35, 1.25, 3.3, 12, .10), (2.1, .52, 2.05, 1.35, 3.5, 18, .06), (2.6, .42, 1.75, 1.0, 3.7, 14, .22), (2.7, .36, 1.60, 1.60, 4.1, 15, .08), (1.5, .60, 1.35, 2.10, 3.1, 16, .05), (3.0, .40, 1.70, 1.30, 4.4, 14, .18), (3.1, .70, 2.35, 1.45, 4.7, 20, .14), (3.2, .50, 1.80, 1.30, 4.3, 7, .30)]


def leaves(tier):
    """a spray of painted leaves on nothing"""
    f = f'{paint.HERE}/leaf{tier}.png'
    if os.path.exists(f): return f
    os.makedirs(paint.HERE, exist_ok=True); n = 1024; r = rnd(90 + tier); lo, hi = (np.array(c) for c in LEAF[tier]); im = Image.new('RGBA', (n, n), tuple(int(c * 200) for c in lo) + (0,)); d = ImageDraw.Draw(im); form = FORM[tier]; count = dict(oval=120, round=130, long=110, star=80, needle=330)[form]
    for i in range(count):
        t = i / count; a = r.uniform(0, 2 * math.pi); q = (1 - t * .85) * r.uniform(.75, 1.0) * n * .37; x, y = n / 2 + math.cos(a) * q, n / 2 + math.sin(a) * q; w = a + r.normal() * .5; L = n * dict(oval=.115, round=.10, long=.15, star=.13, needle=.10)[form] * r.uniform(.8, 1.15)
        k = np.clip(.15 + .75 * t + r.normal() * .16, 0, 1); c = lo * (1 - k) + hi * k; u = np.linspace(0, 1, 9); e = lambda u, w_: np.sin(np.pi * u ** .8) * w_
        if form == 'star': b = [(math.cos(w + j * math.pi / 5) * L * (.62 if j % 2 == 0 else .27), math.sin(w + j * math.pi / 5) * L * (.62 if j % 2 == 0 else .27)) for j in range(10)]; one, two = b, b[:6]
        else:
            wide = dict(oval=.27, round=.38, long=.13, needle=.07)[form] * L; ax = np.array([math.cos(w), math.sin(w)]); s = np.array([-ax[1], ax[0]]); left = [ax * (v - .5) * L + s * e(v, wide) for v in u]; right = [ax * (v - .5) * L - s * e(v, wide) for v in u]; one, two = left + right[::-1], left + [ax * (v - .5) * L for v in u[::-1]]
        put = lambda b: [(float(p[0] + x), float(p[1] + y)) for p in b]; col = lambda c: tuple(int(255 * v) for v in np.clip(c, 0, 1)) + (255,)
        d.polygon([(p[0] + 4, p[1] + 7) for p in put(one)], fill=col(lo * .62)); d.polygon(put(one), fill=col(c)); d.polygon(put(two), fill=col(c * 1.13 + .015))
    a = np.asarray(im.resize((512, 512), Image.LANCZOS)).copy(); Image.fromarray(a).save(f); return f


def trunk(g, tier, used):
    high, thick, *_, lean = TREE[tier]; r = rnd(tier + 40); mat = f'bark{tier}'; tips = []; top = .42 + thick * .15 if used else high
    s = np.linspace(0, 1, 12); w = lambda t: V(math.sin(t * 3 + tier) * lean * t * 1.6, t * high, math.cos(t * 2.3 + tier) * lean * t * 1.2); ways = [t * (top / high if used else 1) for t in s]; size = [thick * (1 - .45 * t) * (1 + .55 * math.exp(-t * high / .16)) for t in ways]
    lobes = 5 + tier % 3; a = np.arange(20) * 2 * math.pi / 20; prof = np.stack([np.cos(a), np.sin(a)], 1) * (1 + .10 * np.cos(a * lobes + tier))[:, None]; g.sweep([w(t) for t in ways], prof, size, mat, side=(1, 0, 0), ends=False)
    for i in range(lobes):       # roots
        b = 2 * math.pi * (i + r.uniform(-.2, .2)) / lobes; d = V(math.cos(b), 0, math.sin(b)); q = thick * .5; g.sweep(curve([d * q * .55 + UP * .26 * (1 + thick), d * q * 1.25 + UP * .09, d * q * (2.0 + r.uniform(0, .6)) - UP * .05], 4), ROUND(8), [thick * .36, thick * .26, thick * .07], mat, side=None)
    if used:
        ring = g.at[0].reshape(12, 21, 3)[-1, :20]; p = ring.mean(0); q = (ring - p)[:, [0, 2]] / thick
        g.add(np.concatenate([ring, (p + UP * .012)[None]]), np.concatenate([q, [[0, 0]]]) * .8 + .5, [(i, (i + 1) % 20, 20) for i in range(20)], 'cut_wood')
        for i in range(9): b = r.uniform(0, 6.28); q = thick * r.uniform(1.0, 2.1); g.box((.05, .012, .11), (math.cos(b) * q, .012, math.sin(b) * q), 'light_wood', turn(UP, r.uniform(0, 360)) @ turn((1, 0, 0), r.uniform(-12, 12)), .003)
        return []
    n = 6 if tier != 7 else 9; wide, tall, mid = TREE[tier][2:5]
    for i in range(n):           # boughs, reaching into the crown
        b = 2 * math.pi * (i * .618) ; t = .62 + .38 * (i + 1) / n if tier != 4 else .35 + .6 * (i + 1) / n; p = w(t); d = V(math.cos(b), 0, math.sin(b)); q = wide * r.uniform(.38, .60); e = V(d[0] * q, mid + tall * r.uniform(-.35, .25), d[2] * q)
        k = (p + e) / 2 + d * q * .18 - UP * .12; way = curve([p - d * .02, k, e], 6)
        if tier == 7: way = way + np.cumsum(r.normal(size=way.shape) * .035, 0) * np.linspace(0, 1, len(way))[:, None]
        g.sweep(way, ROUND(9), [thick * .42, thick * .24, thick * .05], mat, side=None); tips.append(way[-1])
        if tier in (6, 7):
            for j in range(3): a0 = way[5 + j * 3]; dd = unit(r.normal(size=3) + d + UP * .5); L = r.uniform(.4, .8); g.sweep(curve([a0, a0 + dd * L * .5 + r.normal(size=3) * .06, a0 + dd * L], 4), ROUND(6), [thick * .15, thick * .09, thick * .015], mat, side=None); tips.append(a0 + dd * L)
    return tips


def crown(tier, tips):
    """leaf cards round a few clumps, lit as if each clump were a ball"""
    high, thick, wide, tall, mid, clumps, _ = TREE[tier]; r = rnd(tier + 70); at, nn, uv, tris, col = [], [], [], [], []; centre = V(0, mid, 0); places = []
    if tier == 7: places = [(t, .42) for t in tips[::3]]
    else:
        for i in range(clumps):
            y = 1 - 2 * (i + .5) / clumps; q = math.sqrt(1 - y * y); b = i * 2.39996; e = V(math.cos(b) * q * wide * .72, y * tall * .70, math.sin(b) * q * wide * .72)
            if tier == 4: e = e * V(1.15 - .55 * (y + 1) / 2, 1, 1.15 - .55 * (y + 1) / 2)
            places.append((centre + e, (.62 + .12 * r.uniform(-1, 1)) * wide / 1.5))
        places.append((centre, wide * .5))
    low = min(p[1] for p, _ in places) - wide * .3; top = max(p[1] for p, _ in places) + wide * .3
    def card(p, B, w, h, o, shade):
        k = len(at) * 4; c = np.array([(-w, -h, 0), (w, -h, 0), (w, h, 0), (-w, h, 0)]) / 2; c[:, 2] -= .10 * w; P = p + c @ B.T; at.append(P); q = P - o; q = q / np.maximum(np.linalg.norm(q, axis=1, keepdims=True), 1e-9); out = P - centre; out = out / np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-9); m = q * .5 + out * .6 + UP * .18; nn.append(m / np.linalg.norm(m, axis=1, keepdims=True)); uv.append([(0, 0), (1, 0), (1, 1), (0, 1)]); tris.extend([(k, k + 1, k + 2), (k, k + 2, k + 3)]); s = shade * (.60 + .40 * np.clip((P[:, 1] - low) / (top - low), 0, 1)); col.append(np.repeat(s[:, None], 3, 1))
    for o, q in places:
        n = 15 if tier != 7 else 6
        for i in range(n):
            y = 1 - 2 * (i + .5) / n; e = math.sqrt(1 - y * y); b = i * 2.39996 + o[0] * 5; d = V(math.cos(b) * e, y, math.sin(b) * e); B = basis(unit(d + r.normal(size=3) * .28), unit(r.normal(size=3))); s = q * r.uniform(1.15, 1.45); card(o + d * q * .62, B, s, s, o, r.uniform(.86, 1.0))
    if tier == 2:                # hanging strands
        for i in range(46):
            b = i * 2.39996; q = wide * math.sqrt((i + 8) / 54) * .98; p = V(math.cos(b) * q, mid - .15 - r.uniform(0, .25), math.sin(b) * q); L = r.uniform(1.3, 2.3); d = V(math.cos(b), 0, math.sin(b))
            for j in range(3): B = basis(unit(d + r.normal(size=3) * .1), np.cross(UP, d)); card(p + d * .10 * math.sin(j) - UP * L * (j + .5) / 3, B, .55, L / 2.5, centre, 1 - .06 * j)
    return dict(at=np.concatenate(at), normal=np.concatenate(nn), uv=np.concatenate(uv), colour=np.concatenate(col), tris=np.array(tris)[:, ::-1])


class Tree(Shape):
    """a trunk, worked out like everything else, and leaves that are only pictures"""
    def __init__(self, tier): super().__init__(); self.tier = tier; self.leaf = crown(tier, trunk(self, tier, False))
    def save(self, file, **how):
        M = Model('engine'); parts = self.made(**how)
        for p in parts: p.pop('of'); p['material'] = paint.material(M, p.pop('mat'))
        more = dict(glow=(.02, .10, .14)) if self.tier == 5 else dict(glow=(.10, .0, .03)) if self.tier == 7 else {}
        parts.append(dict(self.leaf, material=M.material(f'leaf{self.tier}', 'foliage', (1, 1, 1), .85, colour_map=leaves(self.tier), both_sides=True, cut_out=True, **more)))
        M.place(M.mesh(parts), name=os.path.basename(file)[:-4]); os.makedirs(os.path.dirname(file), exist_ok=True); M.save(file); return sum(len(p['tris']) for p in parts)
def log(tier, used=False):
    if not used: return Tree(tier)
    g = Shape(); trunk(g, tier, True); return g


# ---- fire and small pieces

def flame(g, at, h, seed=0, n=5):
    r = rnd(seed); at = np.asarray(at, float)
    for i in range(n):
        a = i * 2.4; q = 0 if i == 0 else h * .24; k = h * (1 if i == 0 else r.uniform(.5, .75)); b = at + V(math.cos(a) * q, 0, math.sin(a) * q); s = V(r.normal() * .10, 1, r.normal() * .10)
        for mat, f in (('fire', 1.0), ('fire_core', .55)): g.sweep([b + s * k * f * t + V(math.sin(t * 5 + i) * .05 * k, 0, math.cos(t * 4 + i) * .05 * k) * t + V(0, 0, .10 * k * (1 - f)) for t in (0, .12, .3, .5, .72, 1)], ROUND(8), [k * f * w for w in (.16, .34, .42, .32, .16, .01)], mat, side=None)
def firewood(g, at, r=.30, n=6, mat='bark0', burnt=False):
    for i in range(n): a = 2 * math.pi * i / n + .2; d = V(math.cos(a), 0, math.sin(a)); g.sweep([at + d * r + UP * .03, at + d * .03 + UP * (.05 if burnt else .24)], ROUND(9), .085, 'soot' if burnt else mat, side=None); (None if burnt else g.lathe([(.040, 0), (0, .004)], at + d * r + UP * .03 + unit(d * (r - .03) - UP * .21) * .001, d * .8 - UP * .55, 9, 'cut_wood'))
def nails(g, points, axis=(0, 0, 1), r=.012, mat='black'):
    for p in points: g.rivet(p, axis, r, mat, 7)
def legs(g, w, d, h, t, mat='wood'):
    for x in (-1, 1):
        for z in (-1, 1): g.box((t, h, t), (x * (w / 2 - t / 2), h / 2, z * (d / 2 - t / 2)), mat)
def stones(g, w, h, d, at, mat, rows, across, seed=0, gap=.008, front=True):
    """courses of cut stones round a box; the inside is one dark block"""
    r = rnd(seed); at = np.asarray(at, float); g.box((w - .04, h - .02, d - .04), at + UP * h / 2, 'soot'); H = h / rows
    for j in range(rows):
        for side, L, o, out in ((0, w, V(1, 0, 0), V(0, 0, d / 2)), (1, w, V(1, 0, 0), V(0, 0, -d / 2)), (2, d, V(0, 0, 1), V(w / 2, 0, 0)), (3, d, V(0, 0, 1), V(-w / 2, 0, 0))):
            n = max(1, round(across * L / w)); cuts = np.linspace(-L / 2, L / 2, n + 1); cuts[1:-1] += (L / n) * (.25 if j % 2 else -.25) + r.uniform(-.06, .06, n - 1) * L / n
            for a, b in zip(cuts[:-1], cuts[1:]):
                th = .07 + r.uniform(0, .014); size = V(b - a - gap, H - gap, th); m = np.stack([o, UP, np.cross(o, UP)], 1); k = 1 if side < 2 else -1; g.box(size, at + o * (a + b) / 2 + UP * (H * (j + .5)) + out * (1 - .02 / np.linalg.norm(out)), mat, m, .012, tint=r.uniform(.84, 1.05))
def pan(g, at, r=.20, mat='black'):
    at = np.asarray(at, float); g.lathe([(0, .012), (r * .82, .012), (r * .95, .06), (r, .06), (r * .88, 0), (0, 0)][::-1], at, UP, 20, mat); g.sweep([at + V(r * .9, .05, 0), at + V(r * 1.4, .07, 0), at + V(r * 2.1, .08, 0)], SQUARE(.5), [(.03, .014)] * 3, mat)
def pot(g, at, r=.17, h=.24, mat='black', full=None):
    at = np.asarray(at, float); g.lathe([(0, 0), (r * .78, 0), (r, h * .3), (r * 1.02, h * .62), (r * .86, h * .9), (r * .95, h), (r * .84, h * 1.0), (r * .74, h * .86), (0, h * .84)], at, UP, 20, mat)
    if full: g.lathe([(r * .77, 0), (0, .012)], at + UP * h * .87, UP, 16, 'food', tint=lin(*full))
    for s in (-1, 1): g.sweep([at + V(s * r * .98, h * .7 + .035 * math.sin(a) , .035 * math.cos(a) ) + V(s * .03 * abs(math.cos(a)) * 0 + s * .02, 0, 0) for a in np.linspace(0, 2 * math.pi, 9)[:-1]], ROUND(6), .012, mat, closed=True)


# ---- what one works at

def stove(used=False):
    g = Shape(); stones(g, 1.15, .82, .72, (0, .06, 0), 'brick', 5, 4, 3); g.box((1.28, .08, .86), (0, .04, 0), 'dark_stone'); g.box((1.26, .07, .84), (0, .915, 0), 'dark_stone', bevel=.014)
    # the mouth, with its iron door ajar
    a = np.linspace(0, math.pi, 9); mouth = [(-.21, 0), (.21, 0)] + [(math.cos(t) * .21, .17 + math.sin(t) * .15) for t in a]; g.plate([(x * 1.22, y * 1.16 - .02) for x, y in mouth], .05, 'black', at=(0, .24, .375), bevel=.01); g.plate(mouth, .02, 'soot' if used else 'ember', at=(0, .25, .396), bevel=.002)
    if not used: flame(g, (0, .26, .40), .22, 3, 3)
    g.plate(mouth, .03, 'black', turn(UP, -68) , (.33, .25, .56), .008); nails(g, [(.30, .32, .57), (.30, .46, .57)], (1, 0, 0))
    for x in (-.28, .28): g.lathe([(.20, 0), (.20, .012), (.15, .014), (.14, .006), (0, .006)], (x, .95, 0), UP, 20, 'black'); (None if used else g.lathe([(.135, .008), (0, .010)], (x, .95, 0), UP, 16, 'ember'))
    g.sweep([(-.42, .93, -.27), (-.42, 1.75, -.27), (-.42, 1.80, -.27)], ROUND(14), .16, 'black', side=(1, 0, 0)); g.lathe([(.07, 0), (.10, 0), (.10, .03), (.07, .03)], (-.42, 1.2, -.27), UP, 14, 'brass'); g.lathe([(0, .01), (.14, 0), (.0, .08)], (-.42, 1.87, -.27), UP, 14, 'black')
    for q in range(3): b = q * 2.1; g.tube(V(-.42, 1.78, -.27) + V(math.cos(b), 0, math.sin(b)) * .075, V(-.42, 1.89, -.27) + V(math.cos(b), 0, math.sin(b)) * .085, .014, 'black', n=6)
    pot(g, (-.28, .965, .02), .165, .21, 'black' if used else 'brass', None if used else (.72, .36, .14)); pan(g, (.26, .965, .02), .165)
    if not used: g.ball((.23, .99, .02), (.07, .018, .06), 'food', n=10, tint=lin(.97, .95, .9)); g.ball((.225, 1.006, .015), (.026, .014, .026), 'food', n=8, tint=lin(.98, .72, .15)); g.box((.11, .02, .035), (.31, .985, .06), 'food', turn(UP, 25), .008, tint=lin(.75, .30, .22))
    return g


def anvil(used=False):
    """used: as it stands when nobody works; otherwise a glowing bar lies on it"""
    g = Shape(); a = np.arange(16) * 2 * math.pi / 16; prof = np.stack([np.cos(a), np.sin(a)], 1) * (1 + .05 * np.sin(a * 3))[:, None]; g.sweep([(0, 0, 0), (0, .06, 0), (0, .44, 0), (0, .46, 0)], prof, [.60, .56, .53, .505], 'bark1', side=(1, 0, 0), ends=False); P = np.stack([prof[:, 0] * .2525, np.full(16, .46), -prof[:, 1] * .2525], 1); g.add(np.concatenate([P, [(0, .462, 0)]]), np.concatenate([prof * .45 + .5, [[.5, .5]]]), [(i, (i + 1) % 16, 16) for i in range(16)], 'cut_wood')
    for y in (.12, .38): g.sweep([(0, y - .001, 0), (0, y, 0), (0, y + .04, 0), (0, y + .041, 0)], prof, [.52, .585 - y * .07, .583 - y * .07, .51], 'black', side=(1, 0, 0))
    way = [(0, .46, 0), (0, .50, 0), (0, .54, 0), (0, .60, 0), (0, .66, 0), (0, .70, 0), (0, .72, 0), (0, .80, 0), (0, .812, 0)]; g.sweep(way, SQUARE(.18), [(.40, .27), (.40, .27), (.30, .19), (.22, .13), (.26, .14), (.42, .18), (.50, .20), (.50, .20), (.48, .18)], 'steel', side=(1, 0, 0))
    g.sweep([(.24, .755, 0), (.33, .765, 0), (.44, .785, 0), (.55, .812, 0)], ROUND(14), [(.18, .115), (.15, .10), (.09, .07), (.012, .012)], 'steel', side=(0, 0, 1)); g.box((.14, .055, .17), (-.30, .782, 0), 'steel', bevel=.01); g.box((.03, .004, .03), (-.31, .812, .03), 'soot', bevel=.001)
    # the hammer: resting, or beside the glowing bar
    m = turn(UP, 35) if not used else turn(UP, -20); at = V(-.16, .835, .02) if not used else V(.02, .838, 0); h = Shape(); h.box((.055, .05, .125), (0, 0, 0), 'black', bevel=.01); h.sweep([(.02, 0, 0), (-.30, 0, 0)], SQUARE(.5), (.030, .024), 'light_wood', side=(0, 0, 1)); g.put(h, m, at)
    if not used: g.box((.26, .026, .05), (.09, .826, .0), 'hot', turn(UP, 8), .006)
    return g


def furnace(used=False):
    g = Shape(); mat = 'dark_stone'; stones(g, 1.5, .55, 1.3, (0, 0, 0), mat, 3, 4, 5); stones(g, 1.24, .80, 1.08, (0, .55, 0), mat, 4, 3, 6); stones(g, .86, .45, .76, (0, 1.35, -.05), mat, 2, 2, 7); stones(g, .50, .60, .46, (0, 1.80, -.08), mat, 3, 2, 8); g.box((.62, .08, .58), (0, 2.42, -.08), 'dark_stone', bevel=.015)
    for x in (-1, 1):            # the arch round its mouth
        g.box((.15, .42, .16), (x * .36, .76, .56), 'pale_stone', bevel=.015)
    for i in range(7): t = math.pi * (i + .5) / 7; g.box((.17, .175, .17), (math.cos(t) * .37, .97 + math.sin(t) * .33, .56), 'pale_stone', turn((0, 0, 1), math.degrees(t) - 90), .015, tint=1.05 if i == 3 else .95)
    a = np.linspace(0, math.pi, 11); hole = [(-.29, 0), (.29, 0)] + [(math.cos(t) * .29, .42 + math.sin(t) * .26) for t in a]; g.plate(hole, .03, 'soot' if used else 'ember', at=(0, .56, .555), bevel=.002); g.box((.78, .09, .36), (0, .555, .68), 'pale_stone', bevel=.02)
    r = rnd(4)
    for i in range(16): p = V(r.uniform(-.24, .24), .62, r.uniform(.60, .72)); g.ball(p, r.uniform(.03, .055), 'soot' if used or i % 3 == 0 else 'ember', n=8, rough=.1, seed=i, cut=5)
    if not used: flame(g, (0, .62, .62), .42, 5, 5)
    # bellows on the right, a crucible with a pouring lip, two bars
    b = V(.98, .34, .15); out = [(math.sin(t) * .20 * (1 if abs(t) < 9 else 0), -math.cos(t) * .24) for t in np.linspace(.55, 2 * math.pi - .55, 14)] + [(-.03, -.40), (.03, -.40)]; mm = lambda q: np.stack([V(1, 0, 0), V(0, 0, 1), V(0, -1, 0)], 1) @ turn((1, 0, 0), q)
    for q, y in ((7, .11), (-7, -.11)): g.plate(out, .03, 'wood', mm(q), b + UP * y, .006)
    g.sweep([b + UP * y for y in (-.10, -.05, 0, .05, .10)], np.array(out[:14]) / .24, [(.44, .44), (.36, .36), (.44, .44), (.36, .36), (.44, .44)], 'leather', side=(1, 0, 0)); g.tube(b + V(0, 0, -.38), b + V(-.12, 0, -.62), .05, 'black', .03); legs_ = Shape(); legs(legs_, .34, .36, .21, .05); g.put(legs_, at=(b[0], 0, b[2]))
    pot(g, (-.93, 0, .42), .15, .22, 'dark_stone', None if used else (1, .55, .15)); [g.box((.24, .055, .09), (-.90 + k * .03, .03 + k * .058, .02 + k * .02), 'steel' if k else 'brass', turn(UP, 20 - 30 * k), .014) for k in range(2)]
    return g


def altar(used=False):
    g = Shape(); g.box((2.05, .12, 1.15), (0, .06, 0), 'stone', bevel=.02); g.box((1.75, .10, .90), (0, .17, 0), 'stone', bevel=.02); g.box((1.36, .62, .56), (0, .52, 0), 'pale_stone', bevel=.02)
    for x in (-.60, 0, .60): g.box((.16, .62, .63), (x, .52, 0), 'pale_stone', bevel=.03, tint=.93)
    g.box((1.62, .11, .80), (0, .885, 0), 'pale_stone', bevel=.03); w = [(0, .945, -.36), (0, .948, 0), (0, .948, .36), (0, .935, .408), (0, .80, .418), (0, .46, .422)]; g.sweep(w, SQUARE(.02), [(.56, .012)] * 6, 'purple_cloth', side=(1, 0, 0)); g.box((.56, .035, .016), (0, .48, .424), 'gold', bevel=.004)
    g.plate([(math.cos(a) * q, math.sin(a) * q) for a, q in zip(np.arange(8) * math.pi / 4 + math.pi / 2, (.13, .035) * 4)], .014, 'gold', at=(0, .67, .432), bevel=.003)
    # sun and post behind it
    g.box((.10, .10, .10), (0, .99, -.24), 'gold', bevel=.01); g.tube((0, .95, -.24), (0, 1.42, -.24), .045, 'gold'); g.lathe([(0, -.02), (.10, -.02), (.135, -.025), (.15, 0), (.135, .025), (.10, .02)], (0, 1.52, -.24), (0, 0, 1), 28, 'gold'); g.lathe([(.11, -.006), (.11, .006), (0, .02)], (0, 1.52, -.24), (0, 0, 1), 20, 'pale_stone')
    for i in range(8): a = i * math.pi / 4; d = V(math.cos(a), math.sin(a), 0); g.sweep([V(0, 1.52, -.24) + d * .145, V(0, 1.52, -.24) + d * (.27 if i % 2 == 0 else .22)], SQUARE(.3), [(.05, .02), (.006, .01)], 'gold', side=(0, 0, 1))
    for x, h in ((-.62, .20), (-.50, .13), (.52, .16), (.64, .22)):
        g.lathe([(.055, 0), (.06, .012), (.035, .02), (0, .02)], (x, .94, .12), UP, 14, 'brass'); g.lathe([(.030, 0), (.029, h), (.02, h - .006), (0, h - .008)], (x, .955, .12), UP, 12, 'wax'); g.tube((x, .95 + h, .12), (x, .97 + h, .12), .006, 'ink', n=5); (None if used else flame(g, (x, .965 + h, .12), .085, 1, 1))
    for x, m in ((0, 0),): g.lathe([(0, 0), (.10, 0), (.05, .02), (.10, .05), (.17, .10), (.16, .105), (.08, .055), (0, .05)], (x, .945, .10), UP, 20, 'brass')
    if not used:
        for i in range(4): bone(g, V(0, 1.03 + .018 * i, .10), .22, turn(UP, 50 * i + 10))
    else: g.ball((0, 1.0, .10), (.10, .03, .10), 'ash', n=10, rough=.05)
    return g


def bone(g, at, L, m, mat='bone'):
    b = Shape(); t = L * .13; b.sweep([(-L / 2, 0, 0), (-L * .3, 0, 0), (0, 0, 0), (L * .3, 0, 0), (L / 2, 0, 0)], ROUND(8), [t * 1.1, t * .9, t * .8, t * .9, t * 1.1], mat, side=(0, 1, 0))
    for x in (-1, 1):
        for z in (-1, 1): b.ball((x * L * .5, 0, z * t * .42), t * .62, mat, n=8)
    return g.put(b, m, at)


def awning(g, w, d, y0, y1, z0, one, two, n=8):
    """striped cloth from the back's height to the front's, with a scalloped hem"""
    for i in range(n):
        x = (i + .5) / n * w - w / 2; s = w / n; way = [(x, y1 + (y0 - y1) * t - .07 * math.sin(math.pi * t), z0 + d * t) for t in np.linspace(0, 1, 6)]; g.sweep(way, SQUARE(.02), [(s * .998, .016)] * 6, one if i % 2 else two, side=(1, 0, 0))
        g.plate([(s * .499, 0), (-s * .499, 0)] + [(-math.cos(a) * s * .499, -.08 - math.sin(a) * .07) for a in np.linspace(0, math.pi, 7)], .014, one if i % 2 else two, at=(x, y0 + .008, z0 + d), bevel=.002)
def crate(g, at, size, m=None, goods=None, seed=0):
    k = Shape(); w, h, d = size; t = .018
    for z in (-1, 1):
        for y in (.27, .75): k.box((w, h * .42, t), (0, h * y, z * (d / 2 - t / 2)), 'light_wood', bevel=.004)
    for x in (-1, 1): k.box((t, h * .9, d - .04), (x * (w / 2 - t / 2), h / 2, 0), 'light_wood', bevel=.004)
    k.box((w - .03, t, d - .03), (0, .02, 0), 'wood', bevel=.003)
    if goods:
        r = rnd(seed); q, c, form = goods; nx, nz = max(1, int((w - .05) / (q * 2))), max(1, int((d - .05) / (q * 2)))
        for lay in range(2):
            for i in range(nx - lay):
                for j in range(nz - lay): p = V((i - (nx - lay - 1) / 2) * q * 2 + r.normal() * .004, h * .72 + lay * q * 1.4, (j - (nz - lay - 1) / 2) * q * 2); k.ball(p, (q, q * form, q), 'food', n=10, tint=np.clip(np.array(lin(*c)) * r.uniform(.8, 1.2), 0, 1)); (k.tube(p + UP * q * form * .9, p + UP * (q * form + .02), .008, 'dark_wood', n=5) if form > .9 else None)
        k.box((w - .04, .01, d - .04), (0, h * .58, 0), 'soot', bevel=.002)
    return g.put(k, m, at)
def stall(used=False):
    g = Shape(); W, D = 2.3, 1.1
    for x in (-1, 1):
        g.box((.08, 2.05, .08), (x * W / 2, 1.025, .46), 'wood', bevel=.012); g.box((.08, 2.45, .08), (x * W / 2, 1.225, -.46), 'wood', bevel=.012); g.box((.06, .06, .96), (x * W / 2, .30, 0), 'wood'); g.sweep([(x * W / 2, 1.7, .46), (x * W / 2 - x * .32, 2.02, .46)], SQUARE(.2), .05, 'wood', side=(0, 0, 1)); g.lathe([(.05, 0), (.055, .03), (.03, .06), (.045, .09), (0, .13)], (x * W / 2, 2.45, -.46), UP, 10, 'wood')
    g.box((W + .1, .06, .07), (0, 2.03, .46), 'wood'); g.box((W + .1, .06, .07), (0, 2.42, -.46), 'wood')
    for i in range(5): g.box((W + .14, .035, .195), (0, .80, -.40 + i * .2), 'light_wood', bevel=.006, tint=(1, .93, .97, .9, 1)[i])
    for i in range(11): g.box((.20, .62, .025), (-1.03 + i * .206, .47, .45), 'wood', bevel=.006, tint=1 - .05 * (i % 3))
    g.box((W, .05, .035), (0, .70, .47), 'dark_wood'); g.box((W, .05, .035), (0, .24, .47), 'dark_wood'); awning(g, W + .36, 1.42, 1.98, 2.52, -.60, 'red_cloth', 'white_cloth', 10)
    goods = [((.80, .16, .12), .95), ((.45, .62, .18), .95), ((.93, .60, .16), .95), ((.72, .50, .26), .62)]
    for i, (c, f) in enumerate(goods): crate(g, (-.84 + i * .56, .82, .20), (.48, .15, .42), turn((1, 0, 0), 12), None if used else (.052 if i < 3 else .075, c, f), i)
    if not used:
        for i, c in enumerate([(.50, .22, .15), (.86, .74, .48), (.32, .42, .55)]): b = V(-.75 + i * .34, .82, -.25); g.lathe([(0, 0), (.10, 0), (.13, .07), (.12, .17), (.05, .22), (.06, .25), (0, .25)], b, UP, 14, 'food', tint=lin(*c))
        for i in range(4): x = .42 + i * .16; g.tube((x, 2.00, .30), (x, 1.90, .30), .008, 'rope', n=5); g.sweep(curve([(x, 1.92, .30), (x + .01, 1.78, .31), (x + .035, 1.64, .33)], 4), ROUND(9), [.02, .05, .052, .05, .02], 'food', tint=lin(.56, .22, .16), side=(1, 0, 0))
        g.box((.34, .03, .20), (.62, .84, -.25), 'wood', bevel=.006); [g.ball((.54 + i * .09, .89, -.25), (.055, .045, .10), 'food', n=10, tint=lin(.80, .55, .27)) for i in range(3)]
    else: g.plate([(-.16, -.10), (.16, -.10), (.16, .10), (-.16, .10)], .015, 'light_wood', at=(0, .62, .49), bevel=.003); [g.box((.22 - .06 * i, .012, .004), (0, .655 - i * .035, .50), 'ink', bevel=.001) for i in range(3)]
    return g


def campfire(used=False):
    g = Shape(); r = rnd(8); g.ball((0, -.01, 0), (.40, .035, .40), 'soot', n=16, rough=.06)
    for i in range(11): a = 2 * math.pi * i / 11; s = r.uniform(.085, .125); g.ball((math.cos(a) * .47, s * .5, math.sin(a) * .47), (s * 1.15, s * .85, s), 'stone', n=10, m=turn(UP, r.uniform(0, 360)), rough=.08, seed=i, cut=7)
    firewood(g, V(0, 0, 0), .33, 6, 'bark0', used)
    if used: g.ball((0, .01, 0), (.26, .055, .26), 'ash', n=14, rough=.08); [g.ball((r.normal() * .1, .05, r.normal() * .1), .022, 'ember', n=6) for _ in range(4)]
    else: flame(g, (0, .06, 0), .62, 2, 6); [g.ball((r.normal() * .12, .05, r.normal() * .12), .045, 'ember', n=8, rough=.1, seed=i, cut=4) for i in range(9)]
    return g


def chest(used=False):
    """used: open and empty; whole: shut. chest_full is open with what is in it"""
    g = Shape(); W, D, H = .92, .56, .36
    for z in (-1, 1): [g.box((W - .02, H / 3 - .004, .045), (0, .05 + H * (i + .5) / 3, z * (D / 2 - .022)), 'wood', bevel=.007, tint=(.92, 1, .95)[i]) for i in range(3)]
    for x in (-1, 1): g.box((.045, H, D - .02), (x * (W / 2 - .022), .05 + H / 2, 0), 'wood', bevel=.007)
    g.box((W + .03, .06, D + .03), (0, .035, 0), 'dark_wood', bevel=.012); g.box((W - .08, .03, D - .08), (0, .085, 0), 'dark_wood'); lid = Shape(); a = np.linspace(0, math.pi, 9); R = D / 2
    for i in range(8): t = (a[i] + a[i + 1]) / 2; lid.box((W - .02, R * math.pi / 8 + .006, .04), (0, math.sin(t) * (R - .02) * .74, math.cos(t) * (R - .02)), 'wood', turn((1, 0, 0), math.degrees(math.atan2(math.cos(t) * -.74, 1) * 0 - t)) , .006, tint=1 - .06 * (i % 2))
    for x in (-1, 1): lid.plate([(math.cos(t) * (R - .03), math.sin(t) * (R - .03) * .74) for t in a], .035, 'wood', np.stack([V(0, 0, 1), UP, V(1, 0, 0)], 1), (x * (W / 2 - .03), 0, 0), .005)
    for x in (-W / 2 + .02, -.0, W / 2 - .02):
        if x == 0: continue
        lid.sweep([(x, math.sin(t) * (R + .008) * .75, math.cos(t) * (R + .008)) for t in np.linspace(0, math.pi, 13)], SQUARE(.2), [(.075, .02)] * 13, 'tier', side=(1, 0, 0)); [g.box((.075, H + .02, .02), (x, .05 + H / 2, z * (D / 2 + .008)), 'tier', bevel=.005) for z in (-1, 1)]; nails(g, [(x, y, D / 2 + .018) for y in (.12, .34)], r=.013, mat='steel'); [lid.rivet((x, math.sin(t) * (R + .018) * .75, math.cos(t) * (R + .018)), (0, math.sin(t), math.cos(t)), .013, 'steel', 7) for t in (.45, 1.1, 1.75)]
    lid.box((.13, .15, .02), (0, .02, R + .012), 'tier', bevel=.008); g.box((.15, .13, .02), (0, .33, D / 2 + .012), 'tier', bevel=.008); lid.lathe([(.022, 0), (.022, .008), (0, .008)], (0, -.01, R + .022), (0, 0, 1), 10, 'soot')
    for x in (-1, 1): g.sweep(curve([(x * (W / 2 + .01), .30, .09), (x * (W / 2 + .06), .24, .06), (x * (W / 2 + .06), .24, -.06), (x * (W / 2 + .01), .30, -.09)], 4), ROUND(7), .022, 'rope', side=None)
    if not used: g.put(lid, at=(0, .05 + H + .012, 0))
    else: hinge = V(0, .05 + H + .012, -R); m = turn((1, 0, 0), -105); g.put(lid, m, hinge - m @ V(0, 0, -R))
    if used == 'full':
        r = rnd(6); g.ball((0, .28, 0), (.42, .14, .23), 'gold', n=18, rough=.03)
        for i in range(120): a, q = r.uniform(0, 6.28), math.sqrt(r.uniform(0, 1)); x, z = math.cos(a) * q * .39, math.sin(a) * q * .21; coin(g, V(x, .285 + .14 * math.sqrt(max(0, 1 - q * q)), z), .030, basis(unit(V(x, .35, z) + r.normal(size=3) * .22)))
        for i, c in enumerate([(.85, .10, .14), (.12, .60, .30), (.16, .30, .85), (.75, .85, .95)]): g.ball((-.22 + .15 * i, .435 - .02 * (i % 2), .05 + .03 * (i % 2)), (.035, .028, .035), 'gem', n=8, cut=6, seed=i, tint=lin(*c))
    return g
def coin(g, at, r, B, mat='gold'): return g.lathe([(0, -r * .13), (r * .9, -r * .13), (r, -r * .06), (r, r * .06), (r * .9, r * .13), (r * .74, r * .07), (0, r * .07)], at, B[:, 2], 12, mat)


def leaf(g, w, h, at, m, hinge, iron='black', arch=.0):
    """one door leaf: boards, ledges, strap hinges; hinge: -1 left, 1 right"""
    k = Shape(); n = max(3, round(w / .17)); top = lambda x: h + arch * math.sqrt(max(0, 1 - ((x * hinge + w / 2) / w) ** 2)) if arch else h
    for i in range(n):
        a, b = -w / 2 + w * i / n + .002, -w / 2 + w * (i + 1) / n - .002; k.plate([(a, .02), (b, .02), (b, top(b)), ((a + b) / 2, top((a + b) / 2)), (a, top(a))], .05, 'wood', bevel=.008, tint=(1, .9, .96)[i % 3])
    for y in (h * .16, h * .80):
        for z in (-1, 1): k.sweep([(hinge * w * .5, y, z * .032), (-hinge * w * .30, y, z * .032), (-hinge * w * .40, y, z * .032)], SQUARE(.2), [(.012, .085), (.012, .055), (.012, .012)], iron, side=(0, 0, 1)); nails(k, [(hinge * w * t, y, z * .038) for t in (.42, .15, -.14)], (0, 0, z), .013)
        k.lathe([(.024, -.06), (.024, .06), (0, .065)], (hinge * w * .5, y, 0), UP, 10, iron)
    for z in (-1, 1): x = -hinge * w * .38; k.lathe([(.034, 0), (.034, .01), (0, .014)], (x, h * .48, z * .025), (0, 0, z), 14, iron); k.sweep([(x + math.sin(a) * .055, h * .48 - .055 + math.cos(a) * .055, z * .048) for a in np.linspace(0, 2 * math.pi, 15)[:-1]], ROUND(7), .014, 'steel', closed=True)
    return g.put(k, m, at)
def swung(g, w, h, x, hinge, open_, **k):
    """a leaf that hangs at x = the hinge's place and has turned inwards by so many degrees"""
    m = turn(UP, hinge * open_); return leaf(g, w, h, V(x, 0, 0) + m @ V(-hinge * w / 2, 0, 0), m, hinge, **k)
def door(used=False):
    g = Shape(); w, h = .95, 1.95
    for x in (-1, 1): g.box((.14, h + .08, .20), (x * (w / 2 + .08), (h + .08) / 2, 0), 'dark_wood', bevel=.012)
    g.box((w + .44, .16, .23), (0, h + .12, 0), 'dark_wood', bevel=.014); g.box((w + .16, .035, .26), (0, .012, 0), 'stone', bevel=.01); swung(g, w, h, -w / 2, -1, 100 if used else 0); return g
def gate(used=False):
    """a city gate, 4 m between its posts and 3.6 m high: two leaves of oak and iron under their own arch"""
    g = Shape(); w, h = 2.0, 2.75
    for s in (-1, 1):
        k = Shape(); leaf(k, w, h, (0, 0, 0), np.eye(3), s, 'black', arch=.85); [k.box((w - .1, .13, .05), (0, y, .05), 'dark_wood', bevel=.01) for y in (.22, 1.25, 2.35)]; k.sweep([(s * w * .46, .3, .052), (-s * w * .44, 2.3, .052)], SQUARE(.15), (.05, .12), 'dark_wood', side=(0, 0, 1)); nails(k, [(x, y, .078) for y in (.22, 1.25, 2.35) for x in np.linspace(-.85, .85, 6)], r=.026)
        if s == -1 and not used: k.box((1.3, .13, .07), (.75, 1.55, .10), 'wood', bevel=.012); k.box((.09, .24, .12), (.4, 1.55, .09), 'black', bevel=.01)
        m = turn(UP, s * (100 if used else 0)); g.put(k, m, V(s * w, 0, 0) + m @ V(-s * w / 2, 0, 0))
    return g


GLYPH = {c: r.split() for c, r in dict(F='11111 10000 11110 10000 10000 10000 10000', I='11111 00100 00100 00100 00100 00100 11111', N='10001 11001 10101 10101 10011 10001 10001', S='01111 10000 10000 01110 00001 00001 11110', H='10001 10001 10001 11111 10001 10001 10001').items()}
def word(g, text, at, size, mat, z=.02):
    """in square letters, one bar for each run"""
    x = -(len(text) * 6 - 1) * size / 2
    for c in text:
        for j, row in enumerate(GLYPH[c]):
            i = 0
            while i < 5:
                if row[i] == '1':
                    e = i
                    while e < 5 and row[e] == '1': e += 1
                    g.box(((e - i) * size, size * 1.02, z), V(at) .reshape(3) + V(x + (i + e) / 2 * size, (3 - j) * size, 0), mat, bevel=size * .06); i = e
                else: i += 1
        x += 6 * size
def bunting(g, a, b, sag, n, colours=('red_cloth', 'gold', 'blue_cloth', 'green_cloth')):
    a, b = np.array(a, float), np.array(b, float); p = lambda t: a + (b - a) * t - UP * sag * 4 * t * (1 - t); g.sweep([p(t) for t in np.linspace(0, 1, 14)], ROUND(5), .014, 'rope', side=None); x = unit(b - a)
    for i in range(n): c = p((i + .5) / n); m = np.stack([x, UP, np.cross(x, UP)], 1); mat = colours[i % len(colours)]; g.plate([(-.09, 0), (0, -.22), (.09, 0)], .010, mat if mat != 'gold' else 'white_cloth', m @ turn((1, 0, 0), 8 * math.sin(i * 2.1)), c, .002)
def arch(used=False):
    """the finish: 6 m wide, for a road; whole with the ribbon across, used with it torn"""
    g = Shape(); w, h = 3.0, 3.35
    for x in (-1, 1):
        for z in (-.22, .22): g.box((.15, h, .15), (x * w, h / 2, z), 'wood', bevel=.015)
        for y in (.5, 1.5, 2.5): g.sweep([(x * w, y - .4, -.22), (x * w, y + .4, .22)], SQUARE(.2), .06, 'dark_wood', side=(1, 0, 0))
        g.box((.42, .22, .82), (x * w, .11, 0), 'stone', bevel=.03); g.lathe([(.05, 0), (.03, .1), (.06, .16), (0, .24)], (x * w, h + .74, 0), UP, 12, 'gold')
        g.sweep([(x * w, h - .1, .315), (x * w, 2.2, .33), (x * w, 1.35, .315)], SQUARE(.03), [(.46, .014)] * 3, 'blue_cloth' if x < 0 else 'red_cloth', side=(1, 0, 0)); g.box((.50, .05, .03), (x * w, h - .1, .315), 'gold', bevel=.01)
        wheel_ = Shape(); c = V(x * w, 2.35, .34); wheel_.sweep([V(math.cos(a), math.sin(a), 0) * .15 for a in np.linspace(0, 2 * math.pi, 25)[:-1]], ROUND(6), .022, 'gold', closed=True, side=None); [wheel_.tube((0, 0, 0), V(math.cos(a), math.sin(a), 0) * .15, .009, 'gold', n=5) for a in np.arange(8) * math.pi / 4]; wheel_.lathe([(.025, -.012), (.025, .012), (0, .016)], (0, 0, 0), (0, 0, 1), 10, 'gold'); g.put(wheel_, at=c)
    g.box((2 * w + .5, .16, .62), (0, h + .04, 0), 'dark_wood', bevel=.02); g.box((2 * w + .5, .12, .62), (0, h + .70, 0), 'dark_wood', bevel=.02)
    for z in (-1, 1): g.box((2 * w + .3, .52, .03), (0, h + .38, z * .24), 'white_cloth', bevel=.006); k = Shape(); word(k, 'FINISH', (0, 0, 0), .058, 'red_cloth'); g.put(k, turn(UP, 0 if z > 0 else 180), (0, h + .38, z * .265), mirror=True); [g.box((.14, .125, .012), (s * (2.95 - .14 * i), h + .19 + .125 * j, z * .26), 'ink', bevel=.002) for s in (-1, 1) for i in range(9) for j in range(4) if (i + j) % 2]
    bunting(g, (-w, h - .1, .30), (w, h - .1, .30), .28, 20)
    if not used: g.sweep([(x, .98 - .05 * (1 - (x / w) ** 2), .30) for x in np.linspace(-w + .08, w - .08, 17)], SQUARE(.02), [(.012, .11)] * 17, 'red_cloth', side=(0, 0, 1))
    else:
        for x in (-1, 1): g.sweep(curve([(x * (w - .08), .98, .30), (x * (w - .22), .72, .36), (x * (w - .16), .35, .40), (x * (w - .42), .03, .50), (x * (w - .95), .015, .62)], 5), SQUARE(.02), [(.11, .012)], 'red_cloth', side=(0, 0, 1))
    return g


def signpost(arms=3):
    """a post with that many arms, each the height of one name; they point left, right and ahead by turns"""
    g = Shape(); g.sweep([(0, 0, 0), (0, 1.2, 0), (.015, 2.35, 0)], SQUARE(.25), [.13, .115, .10], 'wood', side=(1, 0, 0)); g.lathe([(.085, 0), (.085, .025), (0, .11)], (.015, 2.34, 0), UP, 4, 'dark_wood'); r = rnd(2)
    for i in range(7): a = i * .9; s = r.uniform(.07, .12); g.ball((math.cos(a) * .16, s * .35, math.sin(a) * .16), s, 'stone', n=8, rough=.1, seed=i, cut=6)
    for i in range(arms): arm = Shape(); arm.plate([(.0, -.10), (.72, -.095), (.86, 0), (.72, .10), (.0, .095)], .035, 'light_wood', bevel=.007, tint=1 - .06 * i); [arm.box((.40 - .12 * j, .018, .004), (.36 - .05 * j, .025 - .05 * j, z * .019), 'ink', bevel=.001) for j in range(2) for z in (-1, 1)]; nails(arm, [(.05, y, .018) for y in (-.05, .05)], r=.011); g.put(arm, turn(UP, (12, 171, -84, 100)[i]), (0, 2.12 - .245 * i, .0) + V(0, 0, (.065, .065, 0, 0)[i]))
    return g


def board(used=False):
    g = Shape()
    for x in (-1, 1): g.box((.11, 1.95, .11), (x * .72, .975, 0), 'wood', bevel=.014)
    for i in range(5): g.box((1.36, .175, .035), (0, .82 + i * .18, 0), 'light_wood', bevel=.006, tint=(1, .92, .97, .9, .96)[i])
    for y in (.70, 1.66): g.box((1.62, .07, .09), (0, y, 0), 'dark_wood', bevel=.01)
    for z, q in ((.20, 32), (-.20, -32)): g.box((1.86, .035, .50), (0, 2.0, z), 'dark_wood', turn((1, 0, 0), q), .008)
    g.box((1.90, .05, .07), (0, 2.13, 0), 'dark_wood', bevel=.01); r = rnd(12); sheets = [(-.47, 1.42, .24, .30), (-.15, 1.36, .28, .36), (.21, 1.44, .22, .26), (.49, 1.35, .22, .34), (-.45, 1.00, .28, .34), (-.08, .97, .24, .26), (.26, 1.02, .30, .38), (.52, .93, .16, .20)]
    for i, (x, y, w, h) in enumerate(sheets):
        if used and i not in (3, 5): nails(g, [(x, y + h * .4, .02)], r=.010, mat='steel'); continue
        k = Shape(); k.sweep([(0, h / 2, .003), (0, 0, .004), (0, -h * .36, .008), (0, -h / 2, .026)], SQUARE(.02), [(w, .005)] * 4, 'paper', side=(1, 0, 0), tint=r.uniform(.86, 1)); [k.box((w * r.uniform(.5, .8), .010, .003), (0, h * .10 - j * .036, .0075), 'ink', bevel=.0008) for j in range(int(h / .09))]; k.box((w * .55, .028, .003), (0, h * .30, .0065), 'red_cloth' if i % 3 == 1 else 'ink', bevel=.0008); k.rivet((0, h * .43, .006), (0, 0, 1), .012, 'brass'); g.put(k, turn((0, 0, 1), r.uniform(-6, 6)), (x, y, .018))
    return g


def fishing(used=False):
    """rings and bubbles on the water, whose surface is y = 0; whole, with a fish jumping"""
    g = Shape()
    for i, q in enumerate((.32, .60, .95) if not used else (.7,)): g.lathe([(q - .035, 0), (q - .01, .014), (q + .03, 0)][::-1], (0, 0, 0), UP, 40, 'foam', tint=1 - .10 * i)
    if used: return g
    r = rnd(3); [g.ball((r.normal() * .22, .012, r.normal() * .22), r.uniform(.018, .045), 'foam', n=8) for _ in range(16)]
    k = Shape(); s = np.linspace(0, 1, 12); a = 2.2 - s * 1.25; way = np.stack([np.cos(a) * .36, np.sin(a) * .36 - .1, 0 * a], 1); k.sweep(way, ROUND(12), [(.012, .02), (.055, .10), (.075, .14), (.08, .15), (.075, .14), (.055, .11), (.035, .07), (.02, .045), (.012, .04)], 'fish', side=(0, 0, 1)); e = way[-1]; d = unit(way[-1] - way[-2]); u = V(-d[1], d[0], 0)
    M = np.stack([d, u, V(0, 0, 1)], 1); k.plate([(-.02, -.012), (.12, -.10), (.075, 0), (.12, .10), (-.02, .012)], .010, 'fish', M, e, .003, tint=.8); c = way[5]; n = unit(c); k.plate([(-.06, 0), (.07, 0), (.05, .035), (-.03, .045)], .008, 'fish', np.stack([V(n[1], -n[0], 0), n, V(0, 0, 1)], 1), c + n * .055, .002, tint=.8)
    for z in (-1, 1): k.ball(way[1] + V(.0, .012, z * .030), .010, 'ink', n=6)
    g.put(k, turn(UP, 25), (0, .16, 0)); return g


ALL = {**{f'ore{t}': (lambda u=False, t=t: ore(t, u)) for t in range(8)}, **{f'log{t}': (lambda u=False, t=t: log(t, u)) for t in range(8)}, 'fishing': fishing, 'stove': stove, 'anvil': anvil, 'furnace': furnace, 'altar': altar, 'stall': stall, 'campfire': campfire, 'chest': chest, 'door': door, 'gate': gate, 'arch': arch, 'board': board}

def one(a):
    name, used, to = a; how = dict(reach=.35, dark=.6, rays=24)
    if name.startswith('signpost'): g = signpost(int(name[8:])); file = name
    else: g = ALL[name](used); file = name + ('_full' if used == 'full' else '_used' if used else '')
    return file, g.save(f'{to}/things/{file}/{file}.glb', ground=not name.startswith('fishing'), **how)

if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else None
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'stone', 'rings', 'bark', 'plain', 'rubber'): paint.pictures(m)
    for t in range(8): leaves(t)
    todo = [(n, u, to) for n in ALL for u in ((False, True, 'full') if n == 'chest' else (False, True))] + [(f'signpost{i}', False, to) for i in (2, 3, 4)]; todo = [t for t in todo if not only or t[0] in only]
    with Pool(4) as p:
        for r in p.imap(one, todo): print(*r, flush=True)
