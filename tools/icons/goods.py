"""What is mined, cut, caught, cooked and brewed: eight steps of each, and coins and bones."""
import math
import numpy as np
from render import Mesh, arc, curve, mirror

METAL = [0x8a5a2b, 0x6e645c, 0x9c9c9c, 0x4a4f86, 0x4b6b4b, 0x3f8f9c, 0x8a1c14, 0x2b2523]
GLOW, PAPER, BONE, GOLD, SILVER, WOOD, DARKWOOD = 0xf07818, 0xc9b98a, 0xc4bfa6, 0xc89c1e, 0xa4a6aa, 0x7a5228, 0x4a3018
ALL = {}
def draws(id):
    """Keeps the picture of everything made by the function below it. An id ending in * is called with each tier."""
    def keep(f):
        if id.endswith("*"):
            for t in range(8): ALL[id[:-1] + str(t)] = lambda t=t: f(t)
        else: ALL[id] = f
        return f
    return keep

def coin(m, x, y, z, r=3.2, rot=(0, 0, 0)):
    """A face with a darker rim, and a shine to its upper left."""
    m.lathe([(r * .74, .5), (r * .8, .5)], 0xd8b030, 9, (x, y, z), rot, smooth=False).lathe([(r * .74, .5), (r, .45), (r, -.7)], [0xa87c14, 0x6c4c08], 9, (x, y, z), rot, smooth=False); return m.dot((x - r * .3, y + .8, z - r * .25), 0xf0d868)
def coins(n):
    def draw():
        m = Mesh()
        if n <= 5:
            for x, y, z in [(0, 0, 0), (7, 0, 2.5), (1.8, 0, 7.6), (8.6, 0, 9.6), (4.4, 1.6, 4.8)][:n]: coin(m, x, y, z, 3.7)
            return m.icon((48, 12, 0), {1: (12, 12), 2: (20, 14), 3: (20, 18), 4: (22, 21), 5: (24, 23)}[n])
        g = np.random.default_rng(n); layers, spread, r = {25: (3, 7, 3.4), 100: (4, 10, 3.6), 250: (6, 12, 3.6), 1000: (8, 14, 3.7), 10000: (10, 15.5, 3.7)}[n]
        for k in range(layers):
            s = spread * (1 - k / (layers - .2)) ** .8; c = max(1, int(s * .85)); m.lathe([(s, 0), (s + 1, -1.9)], 0x7c5810, 12, (0, k * 1.9, 0), flat=.75)
            for i in range(c): a = i * 2 * math.pi / c + k * .7; coin(m, s * math.cos(a), k * 1.9, s * .75 * math.sin(a), r, (float(g.uniform(-12, 18)), 0, float(g.uniform(-14, 14))))
        if n == 10000: m.box((-13, 4, 10), (7, 3.4, 4), 0xd8b028, (.75, .6), (0, 30, 0)).box((13, 4, 9), (7, 3.4, 4), 0xd8b028, (.75, .6), (0, -25, 0)); m.lathe([(0, 3), (2.6, .6), (0, -3)], 0xc01818, 6, (0, 21.6, 0), smooth=False)
        return m.icon((36, 8, 0), {25: (22, 18), 100: (26, 21), 250: (28, 23), 1000: (30, 26), 10000: (31, 28)}[n])
    return draw
for n in (1, 2, 3, 4, 5, 25, 100, 250, 1000, 10000): ALL[f"coins_{n}"] = coins(n)
ALL["coins"] = coins(100)

def bone(m, a, b, r=1.5, knob=2.4, col=BONE):
    a, b = np.array(a, float), np.array(b, float); d = (b - a) / np.linalg.norm(b - a); s = np.array([-d[1], d[0], 0]); m.tube([a, a * .7 + b * .3, a * .3 + b * .7, b], [r * 1.15, r * .85, r * .85, r * 1.15], col, 6)
    for e, o in ((a, -1), (b, 1)):
        for k in (-1, 1): m.ball(e + d * o * knob * .3 + s * k * knob * .72, knob, col, 6, 4)
    return m
@draws("bones")
def bones(): m = Mesh(); bone(m, (-10, -8, 0), (10, 8, 0)); bone(m, (-10, 7, 4), (9, -8, 4)); return m.icon((0, 0, 0), (26, 23))
@draws("big_bones")
def big_bones(): m = Mesh(); bone(m, (-10, -9, 0), (10, 9, 0), 2.8, 4.4); return m.icon((0, 0, 0), (30, 27))
@draws("dragon_bones")
def dragon_bones():
    m = Mesh(); bone(m, (-11, -9, 0), (9, 10, 0), 2.1, 3.3, 0xb8b496)
    for x, y in ((-6, -1), (0, 4.5), (6, 10)): m.tube([(x + 2, y - 3), (x - 1, y + 2), (x - 4.5, y + 4.6)], [1.7, 1.2, .1], 0xd4d0b4, 5)
    m.tube([(-4, -8, 3), (3, -7, 3), (8, -3, 3), (11, 3, 3)], [2, 1.7, 1.2, .2], 0xa8a284, 5); return m.icon((0, 0, 0), (30, 27))
@draws("essence")
def essence(): return Mesh().rock((0, 0, 0), (10, 9, 8), [0xa8a8a2, 0xc6c6c2, 0x8e8e94], 5, .13, .4).rock((-7, -6, 5), (5, 4, 4), [0xb0b0aa, 0xcacac6], 9, .13, .4, n=0).icon((12, 20, 0), (26, 23))
def feathered(m, a, b, w, col, spine=0xe0dcc8):
    a, b = np.array(a, float), np.array(b, float); d = b - a; s = np.array([-d[1], d[0]]) / np.linalg.norm(d)
    p = lambda t, k: tuple(a + d * t + s * k * w)
    for side, sh in ((1, 1), (-1, -1)): m.sheet(lambda u, v: (*p(.24 + .76 * u, side * v * math.sin(math.pi * min(1, .12 + u * .93)) ** .6), -v * 2.4 * (1 if side > 0 else -1)), 7, 2, col)
    m.line([(*a, 3), (*(a + d * .9), 3)], spine); return m
@draws("feather")
def feather(): m = Mesh(); feathered(m, (-9, -11), (4, 13), 4, 0xa8a8a4); feathered(m, (-9, -11), (13, 5), 4, 0xbcbcb8); return m.icon((0, 0, 0), (27, 26))

ORE = [([0x6a4a34, 0x5c4030], [0xc8702c, 0xb05c20]), ([0x5a4438, 0x4e3a30], [0x8c3a22, 0x7a4636]), ([0x4c4a48, 0x403e3c], [0xb4b4b4, 0xd0d0d0]), ([0x5c4a3c, 0x4e4034], [0x5058a8, 0x6470c0]), ([0x5c4c38, 0x4e4030], [0x3e8a48, 0x52a058]), ([0x5a5048, 0x4c443c], [0x38a8b8, 0x50c8d4]), ([0x4a2a24, 0x3e2420], [0xa81c14, 0xc83024]), ([0x2a2422, 0x1e1a18], [0xf08020, 0xe05010])]
@draws("ore*")
def ore(t):
    s, v = ORE[t]; m = Mesh()
    for i, (x, y, z, r) in enumerate([(-7, -3, 0, 7.4), (7, -4, -1, 7.2), (0, 5.5, -3, 7.4), (0, -6, 7, 5.6)]): m.rock((x, y, z), (r * 1.12, r * .95, r * 1.12), [s[i % 2], *v], t * 10 + i, .12, .4, (i * 40, i * 70, 20), n=0)
    if t == 6:
        for x, y in ((-7, 1), (3, 9), (7, -1)): m.tube([(x, y, 4), (x - 1, y + 4, 5), (x - 3, y + 6, 5)], [2, 1.2, .1], 0xc83024, 4, False)
    return m.icon((18, 10, 0), (29, 25))
@draws("bar*")
def bar(t):
    m = Mesh().box((0, 0, 0), (25, 7, 11), METAL[t] if t != 2 else 0xa8a8ac, (.84, .55))
    if t == 7: m.line([(-10, -2, 5.4), (-4, 1, 4.6), (1, -2, 5.4), (6, 2, 4.2), (11, -1, 5)], GLOW).line([(-8, 3.6, -1), (-2, 3.6, 1), (3, 3.6, -1), (8, 3.6, 1)], GLOW)
    return m.icon((40, -38, 14), (28, 24))

LOG = [(0x5e4424, 0xb08c54), (0x6b5636, 0xc2a468), (0x55582e, 0xa8a45c), (0x7c4a20, 0xd08a40), (0x4a2618, 0xa85c30), (0x2c4a50, 0x4ca8b4), (0x8a8a80, 0xd8d4bc), (0x241c28, 0x7a3a8c)]
def log(m, at, r, l, bark, cut, seed=0):
    g = np.random.default_rng(seed); n = 8; m.lathe([(r, l / 2), (r, -l / 2)], bark, n, at, (90, 0, 0), smooth=False, caps=False); z = at[2] + l / 2
    m.face([(at[0] + r * math.cos(2 * math.pi * (i + .5) / n), at[1] + r * math.sin(2 * math.pi * (i + .5) / n), z) for i in range(n)], cut); m.ball((at[0], at[1], z), (r * .45, r * .45, .3), bark, 6, 3)
@draws("log*")
def logs(t):
    bark, cut = LOG[t]; m = Mesh()
    for i, (x, y) in enumerate([(-5, 0), (5, 0), (0, 8.4)]): log(m, (x, y, (i % 2) * 2), 4.8, 24, bark, cut)
    if t == 2: m.tube([(6, 4, 2), (10, 8, 3), (13, 6, 4)], [.8, .6, .4], bark, 4).plate([(0, 0), (3, 1.4), (6, 0), (3, -1.4)], .3, 0x7c9a3c, (11, 7, 5), (0, 0, 10))
    if t == 5: m.dot((0, 9, 14), 0xc8f0f4).dot((-6, 1, 13), 0xc8f0f4).dot((6, -1, 15), 0xc8f0f4)
    if t == 7: m.line([(4, 13, -4), (4, 13, 6)], 0xa050c0).line([(9, 4, -3), (9, 4, 7)], 0xa050c0)
    return m.icon((27, -40, 0), (30, 26))
@draws("load*")
def load(t):
    bark, cut = LOG[t]; col = [0x9c7844, 0xb0925a, 0x989450, 0xb87430, 0x8a4a28, 0x3c8c98, 0xa49e84, 0x5a3468][t]; m = Mesh()
    if t in (2, 4, 6):
        for x, y, z in ((-4.6, 0, 0), (4.6, 0, 2), (0, 8, -1)): m.box((x, y, z), (7.6, 7, 32), col)
    else:
        for i, (x, y, z, a) in enumerate([(-6, 0, 0, 0), (6, 0, 2, 0), (-1, 3.4, 0, 9), (1, 6.8, 1, -8)]): m.box((x, y, z), (10.6, 2.8, 32), col, rot=(0, a, 0))
        for z in (-11, 12): m.dot((-1, 9, z), DARKWOOD)
    return m.icon((38, -47, 0), (31, 26))

PELT = mirror([(0, 13), (3, 12.5), (4.4, 9), (8, 9.6), (12, 13), (14, 10.4), (10.4, 5), (8.6, 0), (9.4, -5), (13.4, -9), (12, -12.4), (7, -9.4), (3.4, -10), (1.2, -14), (0, -14.4)])
def pelt(col, back, scales=None, spots=()):
    m = Mesh().plate(PELT, 1.6, col, bevel=1.4, edge=back)
    for x, y, rx, ry in spots: m.ball((x, y, .4), (rx, ry, .8), 0x54381f, 7, 4, smooth=False)
    if scales:
        for j, y in enumerate(range(9, -11, -4)):
            for x in range(-6 + 2 * (j % 2), 8, 4): m.face([(x - 1.6, y, 1), (x, y - 2.4, 2.2), (x + 1.6, y, 1)], scales)
    return m
@draws("hide*")
def hide(t):
    if t == 0: m = pelt(0xc4bcac, 0xa89878, None, [(-4, 5, 4, 3), (5, -1, 3, 4.4), (-4, -7, 3, 2.4), (11, 10, 2, 2)]); return m.icon((-20, 14, 14), (29, 27))
    if t == 1: # rolled up and tied
        m = Mesh().sheet(lambda u, v: ((v - .5) * 22, 5.4 * (1 - .35 * u) * math.sin(u * 10), 5.4 * (1 - .35 * u) * math.cos(u * 10)), 22, 1, 0x8a5a30, smooth=True).sheet(lambda u, v: ((v - .5) * 22, -5.3 + .5 * u, 9 * u + 1), 2, 1, 0x9c6a3a)
        for x in (-6, 6): m.ring((x, 0, 0), 5.8, .7, 0xc8b484, 12, 4, (0, 90, 0))
        return m.icon((24, -34, 14), (28, 24))
    if t == 2:
        m = Mesh().box((0, 0, 0), (21, 3, 17), 0x6a4426).box((0, 3, 0), (21, 3, 17), 0x74492a)
        for x in (-7, -2.4, 2.4, 7): 
            for z in (-5, 0, 5): m.ball((x, 4.8, z), (1.2, 1, 1.2), 0xb8b8bc, 5, 3)
        return m.icon((46, -28, 0), (29, 25))
    c, b, s = {3: (0x3c7a34, 0x94a060, 0x5a9a4c), 4: (0x34508c, 0x8894a8, 0x5474b4), 5: (0x8c241c, 0xb08468, 0xb43c2c), 6: (0x2c2a2e, 0x6c6460, 0x4a484e), 7: (0x2a1a18, 0xe06818, 0xe87020)}[t]
    return pelt(c, b, s).icon((-20, 14, 14), (29, 27))

@draws("raw*")
def raw(t):
    m = Mesh(); red, fat = 0xa43430, 0xd8b8a4
    if t == 0: m.ball((0, 0, 0), (8, 5.4, 5), 0xa04840).ball((-7, 2, 1), (3.6, 3, 3), 0xb05850).tube(curve((7, 1), (13, 3), (15, 8), (12, 12)), [1.4] * 5 + [1.1] * 5 + [.9] * 6, 0xd08c88, 6).tube([(-1, -4, 3), (-3, -8, 4)], [1.4, .8], 0xd08c88, 5).tube([(4, -4, 3), (4, -8, 4)], [1.4, .8], 0xd08c88, 5); return m.icon((10, 0, 8), (29, 23))
    if t == 1:
        o = curve((-11, 1), (-7, 8), (2, 9), (10, 6), (12, -2), (6, -8), (-3, -6), (-9, -5), (-11, 1), n=4)[:-1]; m.plate(o, 4, fat, bevel=.6); m.plate([(x * .83, y * .8) for x, y in o], 4.6, red, bevel=.6); m.ring((3, 1, 2.4), 2.4, .9, 0xe0dcc8, 10, 4).ball((3, 1, 2.4), (1.6, 1.6, .7), 0xc87868, 6, 3); return m.icon((-34, 14, 18), (29, 25))
    if t == 2:
        g = np.random.default_rng(3); m.ball((0, 1.4, 0), (10, 4, 9), 0x9c3c3c, 10, 6)
        for k in range(34):
            a = g.uniform(0, 6.28); r = 10 * g.uniform(0, 1) ** .5; y = (1 - (r / 11) ** 2) * 9; b = g.uniform(0, 6.28); p = np.array([r * math.cos(a), y, r * math.sin(a)]); d = np.array([math.cos(b), -.2, math.sin(b)]) * 3.4; m.tube([p - d, p + (0, .9, 0), p + d], 1.25, [0xb84c48, 0xcc6c64, 0xd89088][k % 3], 5)
        return m.icon((36, 0, 0), (28, 22))
    if t == 3:
        for i, (x, y, c) in enumerate([(-8, 6, red), (2, 9, 0xc87020), (10, 3, 0x7c3428), (0, -1, 0xa89048), (-9, -5, 0xc87020), (8, -7, red), (-1, -10, 0x6c8c30)]): m.box((x, y, 0), (6.4, 6, 6.4), c, rot=(34, 20 + 25 * i, 0))
        return m.icon((0, 0, 0), (29, 27))
    if t in (4, 5):
        meat, end = (0xd49cae, 0xe8c4cc) if t == 4 else (0xb05048, 0xd08c7c)
        m.lathe([(0, 11), (5, 10), (8.4, 5), (8, -1), (4.6, -7), (2.4, -10)], meat, 10).tube([(0, -9), (0, -16)], 1.7, 0xd8d4c0, 6)
        for k in (-1, 1): m.ball((k * 1.5, -16.4, 0), 2.1, 0xd8d4c0, 6, 4)
        if t == 4: m.lathe([(0, 12), (.9, 7), (1.9, 1), (2.1, 0)], [0xf0ead0, 0xd8c898, 0xf0ead0], 6, (-6, 7, 3), (0, 0, 32), smooth=False); return m.icon((10, 0, -42), (30, 27))
        m.ball((0, 9.4, 2.4), (4.4, 2.6, 4.4), end, 8, 4); return m.icon((0, 0, -45), (31, 28))
    if t == 6:
        p = curve((-9, -6), (-2, -7), (6, -3), (9, 4), (6, 11), n=3); m.tube(p, [6, 5.7, 5.3, 4.9, 4.4, 4, 3.5, 3, 2.4, 1.8, 1.1, .6, .1][:len(p)], 0x4a7434, 8, smooth=False, capcol=0xb84038); m.ball((-9.2, -6, 0), (.8, 2, 2), 0xe0dcc8, 6, 4)
        for i in (2, 4, 6, 8): x, y = p[i]; m.tube([(x - .5, y + 3.6 - i * .2), (x - 2.2, y + 8 - i * .4)], [1.6, .1], 0x9aa850, 4)
        return m.icon((0, 26, 0), (29, 26))
    return ribs(m, 0x7c1c1c, 0xb83c34, 0xd4ccb0).icon((-28, 16, 14), (30, 26))
def ribs(m, meat, light, bone):
    m.sheet(lambda u, v: ((u - .5) * 22, (v - .5) * 13, 3.4 * math.cos((v - .5) * 2.4)), 9, 3, lambda i, j: meat if i % 2 else light).plate([(-11, -6.4), (11, -6.4), (11, 6.4), (-11, 6.4)], 1.4, meat, (0, 0, .8))
    for x in (-8.6, -3.7, 1.2, 6.1): m.tube([(x, 5, 1), (x + .4, 9.5, .6)], 1.4, bone, 6).ball((x + .4, 9.8, .6), 1.8, bone, 6, 4)
    return m
def bowl(m, col, soup, r=11, y=0): return m.lathe([(r, 5.4), (r * .97, 2.4), (r * .72, -2.4), (r * .42, -4.6), (r * .42, -5.6)], col, 14, (0, y, 0), caps=False).lathe([(r, 5.4), (r * .84, 5.4), (r * .84, 3.8)], [col, col], 14, (0, y, 0), caps=False).face([(r * .86 * math.cos(a * math.pi / 7), y + 4, r * .86 * math.sin(a * math.pi / 7)) for a in range(14)], soup)
def plate(m, r=13, col=0xb8b8b4): return m.lathe([(r, .6), (r * .7, -.6), (r * .6, -1.6)], col, 16, smooth=False)
@draws("food*")
def food(t):
    m = Mesh()
    if t == 0:
        m.tube([(-15, -12), (14, 12)], .7, 0xc8a870, 5)
        for i, c in enumerate([0x8a4c20, 0xb03c20, 0x7a4018, 0x5a7a2c, 0x8a4c20]): x = -8.4 + i * 4.3; m.ball((x, x * .83, 0), (3.2, 4.4, 4) if i % 2 == 0 else (1.6, 3.8, 3.6), c, 7, 4, (0, 0, 40), smooth=False)
        m.tube(curve((9, 8, 2), (13, 5, 2), (11, 1, 2), (14, -2, 2)), .9, 0xc48878, 5); return m.icon((0, 0, 0), (30, 27))
    if t == 1:
        o = curve((-11, 1), (-7, 8), (2, 9), (10, 6), (12, -2), (6, -8), (-3, -6), (-9, -5), (-11, 1), n=4)[:-1]; m.plate(o, 4.4, 0xb08850, bevel=.6); m.plate([(x * .86, y * .82) for x, y in o], 5, 0x744020, bevel=.8).ring((3, 1, 2.6), 2.4, .9, 0xd8d0b0, 10, 4)
        for x in (-6, -2): m.line([(x - 1, -3, 4), (x + 1, 5, 4)], 0x3c2010)
        return m.icon((-34, 14, 18), (29, 25))
    if t == 2:
        m.lathe([(0, 5), (6, 4.4), (10.4, 2)], 0xc08c40, 12, caps=False).lathe([(12, 2.4), (12.4, 1), (9.6, -5)], [0xd4a452, 0xa87434], 12, smooth=False)
        for a in range(0, 360, 30): m.ball((11.6 * math.cos(math.radians(a)), 2.2, 11.6 * math.sin(math.radians(a))), 1.7, 0xd4a452, 6, 4)
        for a in (90, 210, 330): m.line([(2 * math.cos(math.radians(a)), 6, 2 * math.sin(math.radians(a))), (6.4 * math.cos(math.radians(a)), 5.2, 6.4 * math.sin(math.radians(a)))], 0x5c3010)
        return m.icon((40, 0, 0), (29, 23))
    if t == 3:
        bowl(m, 0x8c5c2c, 0x8a4c1c)
        for x, z, c in ((-4, -2, 0xc87024), (3, -4, 0xb89c50), (5, 3, 0x5c2c14), (-2, 4, 0xb89c50), (-6, 4, 0x5c2c14), (0, 0, 0xc87024)): m.box((x, 4.6, z), (3, 2.4, 3), c, rot=(0, x * 20, 0))
        return m.icon((38, 0, 0), (28, 23))
    if t == 4:
        m.lathe([(0, 9), (7, 8), (10.6, 5), (11, 2.6)], 0xc8903c, 12).lathe([(11, -2), (10, -5), (8, -5.6)], 0xc8903c, 12)
        g = np.random.default_rng(2)
        for k in range(18): a = k * .35 * 2; m.tube([(8 * math.cos(a), .6, 8 * math.sin(a)), (12 * math.cos(a), g.uniform(-1, 1), 12 * math.sin(a)), (12.8 * math.cos(a + .2), -3, 12.8 * math.sin(a + .2))], 1.3, [0xc87c80, 0xb05c64][k % 2], 5)
        m.lathe([(0, 13), (1.2, 6), (2.6, 0)], [0xf0ead0, 0xd8c898], 6, (3, 7, 2), (0, 0, -14), smooth=False); return m.icon((22, 0, 0), (27, 27))
    if t == 5:
        m.lathe([(0, 11), (5, 10), (8.4, 5), (8, -1), (4.6, -7), (2.4, -10)], 0x98561e, 10).tube([(0, -9), (0, -16)], 1.7, 0xd8d4c0, 6).ball((-2, 5, 5), (5, 5, 4), 0xac6828, 7, 5)
        for k in (-1, 1): m.ball((k * 1.5, -16.4, 0), 2.1, 0xd8d4c0, 6, 4)
        return m.icon((0, 0, -45), (31, 28))
    if t == 6:
        for i, (x, y, a) in enumerate([(-9, 1, 8), (0, -1, -4), (9, 0, 6)]): m.sheet(lambda u, v, a=a: ((v - .5) * 6 + 1.2 * math.sin(u * 7 + i), (u - .5) * 25, 2 * math.sin(u * 9 + i * 2)), 8, 2, lambda p, q: [0x64281a, 0x8c4428][(p * 2 + q) % 3 == 0], (x, y, i * 2), (0, 0, a))
        return m.icon((0, 20, -22), (29, 26))
    ribs(m, 0x3c1c10, 0x6e2c14, 0xb0a488)
    for x, y in ((-6, 3), (2, -2), (7, 2)): m.dot((x, y, 5), 0xd06018, 2, 1)
    m.plate([(-4, -4), (-1, -5), (0, -8), (1, -4)], 1, 0xb84010, (-3, -1, 4)); return m.icon((-28, 16, 14), (30, 26))

STONE = 0x77756e
SIGN = [
    ("...####....", "..#....##..", "........#..", "#########..", "...........", "##########.", "..........#", ".....##..#.", "......###.."),
    (".....#.....", "....###....", "....####...", "...##o##...", "..##ooo##..", "..#ooooo#.#", ".##ooooo###", "##ooooooo##", "###########"),
    (".....#.....", "....##.....", "....###..#.", "..#.####.#.", ".##.####.##", ".#########.", ".###ooo###.", ".##ooooo##.", "..#ooooo#..", "...##o##..."),
    (".....#.....", ".#...#...#.", "..#.###.#..", "...#ooo#...", "..#ooooo#..", "####ooo####", "..#ooooo#..", "...#ooo#...", "..#.###.#..", ".#...#...#.", ".....#....."),
    (".....#.....", "....###....", "...##o##...", "..###o###..", "..#o#o#o#..", "..##ooo##..", "..###o###..", "...##o##...", "....#o#....", ".....o.....", ".....o....."),
    ("..#######..", ".#########.", ".#########.", ".#ooo#ooo#.", ".#ooo#ooo#.", ".####o####.", "..##ooo##..", "...#####...", "...#o#o#...", "...#o#o#..."),
    (".....#.....", ".....#.....", "....###....", "....###....", "...#####...", "..##o####..", "..#o#####..", "..#o#####..", "..#######..", "...#####..."),
    ("#.........#", "##.......##", ".##.....##.", ".#########.", ".#o#####o#.", ".#oo###oo#.", ".#########.", "..#o#o#o#..", "...#####...", "....###...."),
]
SIGNCOL = [(0xe8ecf0, 0), (0x5c3810, 0x9c6420), (0xe04c10, 0xf0c020), (0xe0b818, 0xf0e8a0), (0x2ca02c, 0x145014), (0xe8e8e8, 0x202020), (0xc01010, 0xf08070), (0xa01818, 0xf0b020)]
@draws("rune*")
def rune(t):
    m = Mesh().lathe([(8, 3), (11.4, 1.4), (12, -1), (9.6, -3.4)], STONE, 11, rot=(82, 0, 0), smooth=False, flat=.88); a, b = SIGNCOL[t]
    return m.stamp((0, 0, 4), SIGN[t], {"#": a, "o": b}, True).icon((0, 0, 0), (27, 25))

def fish(m, l, h, col, belly, fin, tail=1.0, d=.55, dorsal=((-2, 3), (3, 5.4), (5, 2.6))):
    """Head to the left, l long and h high."""
    p = [(-1, 0), (-.86, .34), (-.6, .72), (-.2, 1), (.25, .86), (.6, .5), (.86, .22), (.95, .2)]; n = 10
    P = [[(x * l / 2, y * h / 2 * math.sin(a), y * h / 2 * d * math.cos(a)) for a in [2 * math.pi * k / n for k in range(n + 1)]] for x, y in p]
    for i in range(len(p) - 1):
        for k in range(n):
            mid = math.sin(2 * math.pi * (k + .5) / n); m.quad(P[i][k], P[i][k + 1], P[i + 1][k + 1], P[i + 1][k], belly if mid < -.35 else col)
    x, s = l * .45, h * .62 * tail; m.plate([(x - 1, 1), (x + s, s), (x + s * .62, 0), (x + s, -s), (x - 1, -1)], .8, fin); m.plate([(a, b + h * .24) for a, b in dorsal], .8, fin); m.plate([(-1, -h * .4), (3, -h * .4), (3.4, -h * .4 - 2.8)], .8, fin); m.plate([(-l * .16, 0), (-l * .02, -h * .1), (l * .02, -h * .34)], .6, fin, (0, 0, h * d * .5))
    return m.dot((-l * .29, h * .08, h), 0xd8d4b8, 2, 1).dot((-l * .29 - .4, h * .08, h + 1), 0x101010)
@draws("fish*")
def rawfish(t): return anyfish(t, False)
@draws("dish*")
def dish(t): return anyfish(t, True)
def anyfish(t, done):
    m = Mesh(); pick = lambda a, b: b if done else a
    if t == 0:
        c, d = pick((0x8c8478, 0xa49c8c), (0xd06438, 0xe88c58))
        for x, y, a in ((-6, 5, 10), (7, 3, -30), (-1, -7, 30)):
            s = Mesh(); p = arc(5, 200, -60, 7); s.tube(p, [2.4, 2.7, 2.6, 2.3, 2, 1.7, 1.3, .8], [c, d] * 4, 6, smooth=False).plate([(0, 0), (4, 2), (3, -1), (4, -3)], .6, c, (2, -5, 0), (0, 0, 180)); s.line([(-5, -2, 1), (-8, -5, 1)], c).line([(-5, -2, 1), (-9, -2, 1)], c).dot((-4.6, -.4, 3), 0x101010); m.add(s, (x, y, 0), (0, 0, a))
        return m.icon((0, 0, 0), (30, 26))
    if t == 1:
        fish(m, 25, 9, *pick((0x6c7048, 0xb0a880, 0x5c5c3c), (0x8a5424, 0xb47c3c, 0x6e4018)))
        for x, y in ((-4, 1.6), (0, 2.4), (4, 1.4), (1, -.2), (7, .6)): m.dot((x, y, 9), pick(0x34381c, 0x4a2810))
        return m.icon((0, 0, -32), (30, 26))
    if t == 2: return fish(m, 25, 11.4, *pick((0xb0707c, 0xc8b8b8, 0x8c4c58), (0xc4682c, 0xdc9450, 0x94481c)), dorsal=((-2, 3), (1, 5.4), (4, 2.6))).icon((0, 0, 34), (30, 26))
    if t == 3:
        c, d = pick((0x3c4868, 0x586890), (0xb02c14, 0xd0482c)); m.tube([(0, 6), (0, 2), (0, -2), (0, -5), (0, -8), (0, -11)], [2.6, 3.8, 3.8, 3.2, 2.8, 2], [c, d, c, d, c], 8, smooth=False)
        for a in (-40, -20, 0, 20, 40): m.plate([(-1.2, 0), (1.2, 0), (1.7, -5), (-1.7, -5)], .8, c, (0, -10.5, 0), (0, 0, a))
        for k in (-1, 1):
            m.tube([(k * 2.6, 3, 1), (k * 7, 5, 1), (k * 7, 9, 1)], [1.2, 1.2, 1.4], c, 5).plate([(-2, -1), (2, -1), (3.4, 3), (1.8, 8), (.6, 3.6), (-1.6, 7), (-2.8, 3)], 2, d, (k * 7.4, 10, 1), (0, 0, -k * 8), bevel=.5); m.line([(k, 6, 2), (k * 3, 13, 2)], c).dot((k * 1.6, 5.4, 6), 0x101010)
            for y in (1, -2, -5): m.line([(k * 3, y, 1), (k * 7, y - 2.4, 1)], c)
        return m.icon((0, 0, 28), (29, 28))
    if t == 4: fish(m, 21, 8.4, *pick((0x56688c, 0xa8b0bc, 0x3c4868), (0x8c5824, 0xc09048, 0x6c3c14)), tail=1.15, dorsal=((-4, 1), (-1, 6.4), (1, 1))); m.tube([(-9.6, .4), (-21, 1.6)], [1.5, .3], pick(0x8c94a0, 0xa87838), 5); return m.icon((0, 0, -40), (31, 28))
    if t == 5:
        c, b, f = pick((0x6c5c44, 0xa89878, 0x54442c), (0xa86c2c, 0xd0a058, 0x80481c)); m.lathe([(0, 9), (4, 7.4), (7.4, 3), (7.6, -1), (4, -6), (1.6, -11)], c, 10, flat=.6).plate([(-1.2, 0), (1.2, 0), (4, -6), (0, -4.6), (-4, -6)], .8, f, (0, -10, 0))
        for k in (-1, 1): m.plate([(0, 0), (k * 5.4, -1), (k * 6, -4.6), (0, -4)], .8, f, (k * 6, 0, 0)).ball((k * 3.4, 4.4, 3.4), 1.6, 0xd8d0a0, 6, 4).dot((k * 3.4, 4.4, 9), 0x101010)
        m.line([(-4.4, .6, 9), (-2, -1, 9), (2, -1, 9), (4.4, .6, 9)], 0x281810); m.dot((-2, -.2, 9), 0xe8e4d0).dot((2, -.2, 9), 0xe8e4d0); m.tube([(0, 8, 2), (0, 12, 3), (3, 13, 4)], .5, f, 4).ball((3.4, 12.6, 4), 1.4, pick(0xe0d880, 0xd8b050), 6, 4); return m.icon((0, 0, 22), (27, 28))
    if t == 6:
        fish(m, 27, 9.6, *pick((0x5c6470, 0xb8bcc0, 0x4c545e), (0x7e4c20, 0xbc8c4c, 0x643a14)), tail=1.1, d=.7, dorsal=((-2.6, 1), (2.6, 8.4), (3.6, 1))); m.line([(-11.4, -1.8, 9), (-9, -2.4, 9), (-7, -1.4, 9)], 0xe8e4e0)
        for x in (-5, -3.6): m.line([(x, 1.4, 9), (x, -1.2, 9)], pick(0x343a44, 0x482810))
        return m.icon((0, 0, 28), (31, 28))
    c, b, f = pick((0x34405c, 0xb0b4b8, 0x283048), (0x7c4a20, 0xc09050, 0x603614)); w = mirror([(1.6, 8), (2.6, 7), (5, 5.4), (14.4, .4), (15.4, -2.4), (6, -4), (2, -7), (0, -7.4)]); m.plate(w, 2.4, c, bevel=1.4); m.lathe([(0, 7.4), (3, 4), (3.4, -2), (.6, -8)], c, 7, (0, 0, .6), smooth=False, flat=.6).tube(curve((0, -7), (1, -12), (4, -16)), [.9, .8, .7, .6, .6, .5, .5, .4, .4, .3, .2], f, 5)
    for k in (-1, 1): m.plate([(0, 0), (1.4, 0), (1, 4), (-.4, 3)], 1, f, (k * 2, 6.6, 0)).dot((k * 3.4, 4.4, 9), 0xe8e4d0).dot((k * 6.4, 1, 9), b, 2, 1).dot((k * 8.4, -1, 9), b, 2, 1)
    return m.icon((-14, 10, 28), (31, 28))

LEAF = [(0, 0), (1.5, 2), (1.8, 4.4), (0, 8)]
def leaf(m, at, a, l, w, col, tilt=0, vein=None):
    s = Mesh(); 
    for k, c in ((1, 0), (-1, 1)): s.sheet(lambda u, v: (k * v * w * math.sin(math.pi * u ** .8) ** .8, u * l, v * (1.2 if c else -1.2) * w * .5), 5, 1, col)
    if vein: s.line([(0, l * .1, 1), (0, l * .8, 1)], vein)
    return m.add(s, at, (tilt, 0, a))
@draws("herb*")
def herb(t):
    m = Mesh(); g = [0x4a7a2c, 0x6c8a30, 0x3a6a4a, 0x7c9444, 0x2e6e2a, 0x5a8c3c, 0x486c5a, 0x365e2e][t]; stem = [0x5c6a2c, 0x7c7434, 0x3c5a3c, 0x6c6430, 0x3c5c24, 0x5c7030, 0x5a6a5a, 0x44502c][t]
    if t == 0: 
        m.tube(curve((-1, -12), (0, -3), (1, 5)), .8, stem, 5)
        for x, y, a, l in ((0, -6, 62, 10), (0, -5, -58, 10), (0, 0, 42, 11), (0, 0, -38, 11), (1, 4, 2, 10)): leaf(m, (x, y, 0), a, l, 3, g, -15)
    if t == 1:
        m.tube(curve((0, -12), (0, 0), (0, 10)), .8, stem, 5)
        for i, y in enumerate(range(-8, 11, 3)):
            if i % 2 == 0:
                for k in (-1, 1): leaf(m, (0, y, 0), -k * (64 - i * 3), 10.5 - i, 2, g, -10)
        leaf(m, (0, 9, 0), 0, 6, 1.8, g, -10)
    if t == 2:
        for i, (a, l) in enumerate([(56, 19), (30, 23), (6, 25), (-20, 23), (-46, 19)]): leaf(m, (0, -11, i % 2), a, l, 2, g, -10)
    if t == 3:
        for a, l in ((66, 11), (0, 17), (-66, 11)):
            r = math.radians(a + 90); e = np.array([math.cos(r) * l, math.sin(r) * l - 10, 0]); m.tube([(0, -10, 0), e * .5 + (0, -4, 0), e], .7, stem, 4)
            for b in (-70, 0, 70): leaf(m, e * .8 + (0, -1.6, 0), a + b, 8, 3.2, [0x9cac58, g][b == 0], -10)
    if t == 4:
        m.tube(curve((0, -13), (0, -4), (0, 2)), 1, stem, 5)
        for a, l in ((78, 10), (-78, 10), (44, 13), (-44, 13), (0, 14)): leaf(m, (0, -2, 1), a, l, 4, g, -20, 0x5ca044)
    if t == 5:
        m.tube(curve((-2, -13), (0, -2), (1, 10)), .9, stem, 5)
        for x, y, a in ((-1, -8, 60), (0, -7, -60), (0, -2, 55), (0, -2, -55)): leaf(m, (x, y, 0), a, 9, 2.4, g, -10)
        for x, y, c in ((-2, 4, 0xd06020), (3, 6, 0xe08c28), (0, 11, 0xd06020)): m.ball((x, y, 2), (3, 2.3, 2), c, 6, 4, smooth=False).dot((x - 1, y, 5), 0xf0d060)
    if t == 6:
        m.tube(curve((0, -13), (1, -4), (0, 4)), 1, stem, 5)
        for a, l in ((70, 11), (-70, 11), (36, 14), (-36, 14), (0, 14)):
            r = math.radians(a + 90)
            for k in range(1, 5): f = k / 4; m.ball((math.cos(r) * l * f, -3 + math.sin(r) * l * f, 1), (2.6 - k * .3, 2.6 - k * .3, 1.4), g if k % 2 else 0x7ca090, 6, 4, smooth=False)
    if t == 7:
        m.tube(curve((0, -13), (0, -4), (0, 3)), 1, stem, 5)
        for a in (66, -66, 100, -100): leaf(m, (0, -5, 0), a, 11, 3, g, -10)
        for a in (72, 36, 0, -36, -72): leaf(m, (0, 2, 1), a, 9, 2.4, 0x7a3c8c, 20)
        m.ball((0, 3, 3), 2, 0xd8b030, 6, 4)
    return m.icon((0, 0, -26 if t != 2 else -10), (28, 27))

DRINK = [0xd8c828, 0x3c98d0, 0x9c1450, 0xe86818, 0x3a1c0c, 0x3c9c34, 0xd8d8d0, 0x7020a8]
LAMP = [0xb87838, 0xc8a028, 0xe0b820, 0xe8d860]
@draws("lamp*")
def lamp(t): # the genie's, on its foot, with a spout and a handle
    c = LAMP[t % 4]
    m = Mesh().lathe([(1.2, 9), (2, 7.6), (1.4, 6.4), (5, 5), (9, 1.4), (9.4, -1), (6, -4.6), (2.4, -6), (2.4, -7.4), (6, -9.4)], c, 12)
    m.tube(curve((7, -1), (13, 0), (15, 6)), 1.9, c, 7).ring((-10.4, 1, 0), 4, 1.1, c, 9, 5)
    if t == 3: m.dot((15.4, 9, 3), GLOW, 1, 2).dot((-3, 3, 9), 0xffffff, 1, 2)
    return m.icon((18, 0, 4), (32, 25))

@draws("potion*")
def potion(t):
    glass = 0x9ca8ac; c = DRINK[t]
    m = Mesh().lathe([(3.2, 14), (3.2, 11)], 0x9c7444, 8).lathe([(4.2, 11), (4.2, 9.6), (2.8, 9.4), (2.8, 6), (5.4, 3.6)], glass, 10).lathe([(5.4, 3.6), (8, 0), (8.2, -4), (6.4, -8), (4, -8.6)], c, 10)
    m.dot((-4.4, -1, 9), 0xf0f4f4, 1, 2).dot((-4.4, 1.4, 9), 0xf0f4f4); return m.icon((16, 0, -20), (24, 27))

FLETCH = [0xc8c4b8, 0xa89878, 0xd8d8d8, 0x4c58a8, 0x4c8c4c, 0x50b4c0, 0xb03028, 0xe87820]
@draws("arrow*")
def arrow(t):
    m = Mesh(); wood = 0x9c7440 if t < 6 else 0x6c4838 if t == 6 else 0x4c302c; tip = METAL[t] if t < 7 else 0x544440
    for x, y in ((-7, -2), (0, 2), (7, -2)):
        m.tube([(x, -14 + y, 0), (x, 9 + y, 0)], 1.05, wood, 5).plate([(0, 8), (3.6, -1.6), (0, .6), (-3.6, -1.6)], 2.4, tip, (x, 9 + y, 1), bevel=1.2)
        for k in (-1, 1): m.plate([(0, 0), (k * 2.2, -3), (k * 2.2, -8), (0, -5.4)], .5, 0xa8a498 if k < 0 else FLETCH[t], (x, -6.4 + y, 1))
        if t == 7: m.dot((x, 13 + y, 6), GLOW, 1, 2)
    return m.icon((0, 0, -45), (31, 28))
@draws("relic*")
def relic(t):
    m = Mesh()
    if t == 0:
        m.lathe([(8, 12), (8.4, 9), (7, 3), (3, -1), (1.5, -3), (1.5, -6), (4.4, -8)], GOLD, 10, smooth=False, caps=False).ball((0, 11, 0), (7.4, .8, 7.4), 0x5c4410, 10, 4).box((0, -10, 0), (12, 4, 9), 0x4c3420, (.85, .85))
        for k in (-1, 1): m.ring((k * 8.4, 6.4, 0), 3.4, .9, GOLD, 9, 5, (0, 0, 0), *((-100, 100) if k > 0 else (80, 280)))
        m.ball((3.4, 5.4, 6.8), (2.8, 3, 1.2), 0x6a4c0c, 6, 4, smooth=False).line([(3, 3, 9), (6, 9, 9)], 0x4c3408); return m.icon((16, 0, -9), (26, 28))
    if t == 1:
        s = 0xb0b2b8
        f = Mesh().box((0, -6, 0), (2, 16, 1.4), s).box((0, 3.4, 0), (6, 2.6, 1.4), s)
        for x in (-2.3, 0, 2.3): f.box((x, 7.4, 0), (1.2, 7, 1.2), s)
        k = Mesh().box((0, -9, 0), (2.4, 10, 1.6), 0x5a3a20).plate([(-1.4, -4), (1.6, -4), (2, 8), (-1.4, 12)], 1, s, bevel=.4); p = Mesh().box((0, -7, 0), (1.8, 14, 1.4), s).ball((0, 5, 0), (3.6, 5.2, 1.4), s, 9, 5).ball((0, 5, .9), (2.4, 3.8, 1), 0x787a84, 9, 5)
        return m.add(f, (-7, 0, 0), (0, 0, 20)).add(k, (.6, 1.4, 2)).add(p, (8, 0, 4), (0, 0, -20)).box((.6, -8, 3), (13, 3, 3), 0x9c2420).icon((0, 0, 0), (31, 28))
    if t == 2: # a clipping on a cushion, under a halo
        m.ball((0, -7, 0), (13, 4, 9), 0x8c1c2c, 12, 6)
        for x in (-12.4, 12.4): m.ball((x, -7, 3), 1.9, GOLD, 6, 4)
        o = arc(11, 170, 370, 14, 0, 8, 11.4) + arc(9.6, 4, -184, 12, 0, 9.4, 5.6); m.plate(o, 4.4, 0xd8c88c, (0, 1.6, 2), (0, 0, 9), bevel=1.1)
        for x, y in ((-4, 0), (1, -.6), (5, 1.4)): m.line([(x, y, 7), (x * 1.05, y + 2.4, 7)], 0xa08c50)
        m.ring((0, 15, 0), 5.4, 1, 0xf0d850, 16, 5, (74, 0, 0), glow=1.15); return m.icon((10, 0, 0), (29, 28))
    if t == 3:
        m.lathe([(10.4, 7), (10.8, 5.6), (9, 5), (9.6, -1), (8, -6), (5.4, -7), (6.4, -8.6)], [0xd8b030, 0xd8b030, 0xc8ccd4, 0xc8ccd4, 0xc8ccd4, 0xd8b030], 12, caps=False).ball((0, 6.4, 0), (9.6, .7, 9.6), 0x4c5460, 12, 4).ring((10.4, 0, 0), 4.2, 1.2, 0xc8ccd4, 9, 5, (0, 0, 0), -110, 110)
        m.stamp((-1, -1, 10), ["#..#..#", "##.#.##", "#######", "#######"], 0xb08c18); return m.icon((26, 0, 0), (30, 25))
    if t == 4:
        m.box((0, 0, 0), (18, 23, 5.6), 0xb8a878).box((0, 0, 3), (19, 24, 1.2), 0x6c1418).box((0, 0, -3), (19, 24, 1.2), 0x6c1418).box((-9.4, 0, 0), (1.4, 24, 7), 0x54100f)
        for k in (-1, 1): m.tube([(k * 3, 5, 4), (k * 6, 7.6, 4.4), (k * 5.4, 11, 4.6)], [1.7, 1.2, .2], 0xc8b890, 5)
        m.ball((0, 1, 3.8), (4.6, 3.2, 1.4), 0xe0b020, 8, 4).line([(0, 3, 9), (0, -1, 9)], 0x100808).box((9.4, -5, 0), (1.6, 3, 7.4), GOLD); return m.icon((-14, -26, -14), (27, 28))
    if t == 5:
        m.lathe([(6, -4), (4.4, -8), (5.6, -12)], 0xc4c8c4, 10, smooth=False, flat=1.3).lathe([(8.4, 2), (9, .6), (7.4, -4)], 0xd4d8d4, 12, flat=1.5, caps=False).ball((0, .8, 0), (7, .8, 10.6), 0x7030a0, 12, 4)
        m.box((0, 1.4, -11), (11, 4, 4), 0xd4d8d4).tube([(0, 3, -11), (0, 7, -11), (0, 7, -7), (0, 5.4, -6.4)], 1, GOLD, 5)
        for k in (-1, 1): m.ball((k * 4, 4.4, -11), 1.4, GOLD, 6, 4)
        for x, y, z in ((-3, 5, 3), (2, 9, 4), (-1, 13, 2)): m.ball((x, y, z), 1.6 if y < 10 else 1.1, 0xa050d8, 6, 4)
        return m.icon((26, -34, 0), (28, 28))
    if t == 6:
        for s, y in ((1, 3.2), (-1, -3.2)):
            m.tube([(x, y + s * 1.4, z) for x, z in arc(10.5, 0, 180, 9, ry=12)], 2.6, 0xb84854, 6)
            for i, (x, z) in enumerate(arc(10.5, 0, 180, 10, ry=12)): m.lathe([(1.7, 0), (0, -5.4 if i % 5 else -7)], 0xe0dcc4, 5, (x, y, z), (0, 0, 0 if s > 0 else 180), smooth=False)
        return m.icon((16, -14, 0), (30, 26))
    # the bell of bells: winged
    for k in (-1, 1):
        for i, (l, a) in enumerate(((12, 52), (10.4, 74), (8, 98))): m.add(Mesh().ball((0, l / 2, 0), (1.9, l / 2 + .6, 1), [0xe0e0dc, 0xc8ccd0][i % 2], 7, 5), (k * 7.4, 4 - i * 1.6, -2 + i), (0, 0, -k * a))
    m.lathe([(0, 8.4), (4.4, 7.4), (7.4, 4), (8.6, -.4), (9, -2)], 0xe8bc28, 12, caps=False).lathe([(9.2, -1.6), (8, -3.6), (5, -4)], 0xa87c18, 12).ball((0, 9, 0), 1.5, 0xf4e080, 6, 4).box((9, -3, 5), (7, 1.8, 3), 0xb0b4bc, rot=(0, -35, 0)).ring((0, 15, 0), 5, .9, 0xf4e060, 14, 5, (74, 0, 0), glow=1.2)
    return m.icon((14, 0, 0), (32, 27))

@draws("seed*")
def seed(t):
    m = Mesh(); g = np.random.default_rng(t); at = [(-7, 4), (1, 7), (8, 3), (-3, -1), (4, -4), (-8, -6), (-1, -9)]
    for i, (x, y) in enumerate(at):
        a = float(g.uniform(-60, 60)); z = 0
        if t == 0: m.ball((x, y, z), (3.4, 2.6, 2.2), 0xb08c50, 7, 4, (0, 0, a), smooth=False).dot((x + 1, y, 5), 0x6c4c20)
        if t == 1: m.ball((x, y, z), (2.5, 3.2, 2), 0x645a54, 6, 4, (0, 0, a), smooth=False)
        if t == 2: m.ball((x, y, z), 2.1, [0x8c3c24, 0x6c4428][i % 2], 7, 4)
        if t == 3: m.lathe([(2.7, 2.6), (3, 1), (.8, -3)], [0xe0b82c, 0xf0e4b0], 6, (x, y, z), (0, 0, a), smooth=False, flat=.7)
        if t == 4 and i < 7: m.ball((x, y, z), (1.6, 2.4, 1.3), 0xc83c30 if i % 2 else 0xd8a440, 6, 4, (0, 0, a), smooth=False)
        if t == 5: m.lathe([(0, 4), (1.6, 1.6), (2.4, -1), (1.4, -2.8)], 0x1c1814 if i % 2 else 0xe0d8bc, 7, (x, y, z), (0, 0, a), smooth=False, flat=.5)
        if t == 6: m.tube([(x - 2.4, y - 2, 0), (x, y, .5), (x + 2.4, y + 3, 0)], [.3, 1.6, .2], 0x6c9c34, 5, False)
        if t == 7: m.ball((x, y, z), (2.6, 2.4, .9), [0xe05818, 0xf0a028][i % 2], 7, 4, (0, 0, a), smooth=False).dot((x, y, 5), 0x7c1008)
    return m.icon((0, 0, 0), (25, 23))

def pepper(m, at, a, col=0xc82010, s=1):
    q = Mesh().tube(curve((0, 7), (1, 2), (0, -4), (-3.4, -9), n=3), [2.4, 3.2, 3.4, 3.4, 3.1, 2.7, 2.2, 1.6, .9, .1][:10], [col] * 5 + [0xe05810, 0xe88018, 0xf0a820, 0xf0c840], 7).lathe([(1.4, 9), (2.7, 7), (2.4, 6)], 0x3c6c20, 6).tube([(0, 8), (.6, 11), (2, 13)], .8, 0x4c7c28, 4); return m.add(q, at, (0, 0, a), s)
def berry(m, at, s=1, a=0):
    q = Mesh().lathe([(2, 6), (5.4, 4.4), (5.6, 1), (3.4, -4), (0, -7)], 0xc01820, 8)
    for b in range(0, 360, 60): q.plate([(-1.3, 0), (1.3, 0), (0, 4)], .4, 0x3c8428, (0, 6, 0), (0, 0, b - 90))
    q.tube([(0, 6), (.6, 9)], .7, 0x4c8c2c, 4)
    for x, y in ((-2, 3), (1.6, 1.6), (-1, -1), (2.6, 4), (.8, -3.6)): q.dot((x, y, 6), 0xf0c868)
    return m.add(q, at, (0, 0, a), s)
def cob(m, at, a):
    q = Mesh().lathe([(0, 13), (2.6, 11), (3.8, 6), (4, -2), (3.4, -6)], 0xe0b424, 9, smooth=False)
    for y in range(-1, 12, 3):
        for x in (-2, 0, 2): q.dot((x + (y % 2) * .7, y, 5), 0xa87810)
    for s in (-1, 1): q.sheet(lambda u, v: (s * (1.4 + 4.6 * math.sin(math.pi * min(1, .3 + u * .6)) * (.5 + .5 * v)), -10 + u * 15, 4.4 * (1 - v)), 5, 2, 0x5c8c30)
    q.tube([(0, -8), (0, -12)], 1.2, 0x6c8c3c, 5); return m.add(q, at, (0, 0, a))
@draws("crop*")
def crop(t):
    m = Mesh()
    if t == 0:
        for x, y, z, r, s in ((-6, -2, 0, 7.6, 1), (6, -3, 2, 7, 2), (0, 5.4, -3, 7, 3)): m.rock((x, y, z), (r, r * .78, r * .8), [0xa07c48, 0x8c6a3a], s, .07, .25)
        for x, y in ((-7, -1), (-3, -4), (7, -2), (4, -6), (0, 7)): m.dot((x, y, 14), 0x54381c)
        return m.icon((12, 0, 0), (28, 23))
    if t == 1:
        for x, y, z, a in ((-5, -2, 0, 14), (6, -3, 3, -18)): m.lathe([(.8, 12), (1.2, 8.4), (2.2, 6.4), (6.8, 3), (7.8, -.6), (5.8, -4.6), (1, -6.4)], [0x8c9c48, 0xc8b068, 0xc08838, 0xb47828, 0xb47828, 0xd0b080], 10, (x, y, z), (0, 0, a)).line([(x - .4 * k + math.sin(math.radians(-a)) * q, y + p, z + 9) for k in (1,) for p, q in ((5, 5), (0, 0), (-5, -4))], 0x7c4c14).line([(x, y - 6.6, z), (x - 1, y - 9, z)], 0xc8b890).line([(x, y - 6.6, z), (x + 1.6, y - 8.6, z)], 0xc8b890)
        return m.icon((8, 0, 0), (28, 25))
    if t == 2:
        m.ball((0, 0, 0), (9, 8.4, 9), 0xa0c070, 10, 6, smooth=False)
        for i in range(6): a = i * math.pi / 3 + .3; m.sheet(lambda u, v, a=a: ((8 + 3.4 * u) * math.cos(a + (v - .5) * 1.25) * (.55 + .6 * math.sin(.4 + u * 1.5)), -8 + 14 * u + 1.6 * math.cos((v - .5) * 5), (8 + 3.4 * u) * math.sin(a + (v - .5) * 1.25) * (.55 + .6 * math.sin(.4 + u * 1.5))), 4, 4, [0x5c9038, 0x6ca044][i % 2])
        for a, b in ((0, 6), (-5, 3), (5, 3)): m.line([(0, 2, 12), (a, b + 3, 11)], 0xd0dca0)
        return m.icon((34, 0, 0), (28, 25))
    if t == 3: cob(m, (-3, 0, 0), 24); cob(m, (4, -1, 4), -18); return m.icon((0, 0, 0), (28, 28))
    if t == 4: berry(m, (-5, -3, 0), 1, 14); berry(m, (6, -4, 3), 1, -12); berry(m, (0, 6, -3), .95, 4); return m.icon((0, 0, 0), (27, 26))
    if t == 5:
        n = 14; m.add(Mesh().lathe([(math.sin(math.pi * i / 6) * 9.6, math.cos(math.pi * i / 6) * 12.6) for i in range(7)], 0x2f6a28, n, caps=False))
        for i in range(0, n, 2):
            a = 2 * math.pi * i / n; m.line([(math.sin(math.pi * k / 12) * 9.8 * math.cos(a), math.cos(math.pi * k / 12) * 12.8, math.sin(math.pi * k / 12) * 9.8 * math.sin(a)) for k in range(13)], 0x84b04c)
        m.tube([(0, 12, 0), (1.4, 15, 0)], .9, 0x7c7434, 4); return m.icon((24, 0, -58), (30, 25))
    if t == 6:
        for i, a in enumerate((-46, -30, -15, -3, 10, 24, 40)): l = 24 - abs(a) * .1; r = math.radians(a); m.tube(curve((a * .05, -12, i % 3), (a * .05 + l * .45 * math.sin(r), -12 + l * .5, i % 3), (l * math.sin(r) * 1.1, -12 + l * math.cos(r), i % 3), n=3), [1.5, 1.5, 1.4, 1.2, .9, .5, .1], [0x5c8c30, 0x7ca848][i % 2], 4, False)
        m.ring((0, -7, 1), 3.4, 1.1, 0xb09850, 10, 5, (70, 0, 0)); return m.icon((0, 0, -12), (27, 27))
    pepper(m, (-5, 0, 0), 24, 0xb81c10); pepper(m, (5, 0, 3), -20, 0xe05010)
    return m.icon((0, 0, 0), (27, 28))
@draws("pie*")
def pie(t):
    m = Mesh()
    if t == 0:
        m.ball((0, 0, 0), (12, 7, 8), 0x8c5c2c, 10, 6, smooth=False).ball((0, 4.6, 0), (9, 3.6, 3.4), 0xe0d090, 8, 4, smooth=False).box((0, 8.6, 0), (5, 2.6, 4), 0xf0c828, rot=(0, 20, 0)); return m.icon((34, -24, 0), (28, 22))
    if t == 1:
        bowl(m, 0x6c4a30, 0xb87820)
        for x, z, r in ((-4, -2, 3), (4, 0, 3.4), (-2, 5, 2.4)): m.ring((x, 4.7, z), r, .6, 0xf0e4b4, 10, 4, (90, 0, 0))
        return m.icon((40, 0, 0), (28, 23))
    if t == 2:
        plate(m)
        for x, z, y in ((-5, 1, 2.6), (5, 2, 2.6), (0, -1, 6.6)): 
            m.lathe([(2, 6.4), (3.4, 5), (3.6, -5), (2, -6.4)], 0x7ca048, 8, (x, y, z), (90, 0, 0), smooth=False).ball((x, y, z + 6), (1.8, 1.8, .8), 0x8c4c28, 6, 4)
            m.line([(x - 1.4, y + 4, z - 4), (x + 1, y + 4, z + 4)], 0xb0c878)
        return m.icon((36, -22, 0), (30, 24))
    if t == 3:
        bowl(m, 0x3c5888, 0xe8d078)
        for x, z in ((-5, -2), (-1, -5), (4, -3), (-3, 3), (2, 1), (6, 2), (0, 6)): m.box((x, 4.8, z), (2.2, 1.4, 2.2), 0xe0a010)
        m.box((3, 4.8, 5), (1.6, 1.4, 1.6), 0x4c8c30).box((-6, 4.8, 2), (1.6, 1.4, 1.6), 0x4c8c30); return m.icon((40, 0, 0), (28, 23))
    if t == 4:
        m.lathe([(11, 2), (12.4, 2.4), (9.6, -3)], [0xd8a850, 0xb88038], 14, smooth=False).ball((0, 1.8, 0), (10.4, 1.2, 10.4), 0xe8dcb8, 14, 4)
        for x, z in ((0, 0), (-6, -2), (6, -2), (-4, 5), (4, 5), (0, -7)): m.lathe([(0, 5.4), (2.4, 2.4), (3.2, -.6)], 0xc81c24, 7, (x, 3, z), smooth=False).dot((x - 1, 6, z + 2), 0xf0a0a0)
        return m.icon((42, 0, 0), (29, 23))
    if t == 5:
        a = arc(13, 200, 340, 9); m.plate([(x, y + 6) for x, y in a], 5, 0x3c7430, bevel=.3); m.plate([(x * .9, y * .9 + 5.7) for x, y in a], 5.6, 0xd8d8a0, bevel=.2).plate([(x * .8, y * .8 + 5.4) for x, y in a], 6.2, 0xb83428, bevel=.4)
        for x in (-6, -1, 4): m.line([(x, 0, 9), (x + 2.4, -5, 9)], 0x4c140c)
        for x, y in ((-3, -1), (3, 0), (1.6, -5)): m.dot((x, y, 9), 0x180c08)
        return m.icon((-24, 14, 20), (30, 24))
    if t == 6:
        plate(m); m.ball((0, 1, 0), (9, 8, 8), 0x7ca040, 9, 6, smooth=False).ball((-1, 6, 1), (5, 4.4, 5), 0x90b450, 8, 5, smooth=False).tube([(5, 5, 2), (10, 13, 0)], [1, 1], SILVER, 5); return m.icon((28, 0, 0), (29, 24))
    m.lathe([(8.6, 8), (9.6, 7), (8.4, 6), (11, 1), (10, -5), (6, -8)], 0x343234, 12).ball((0, 7.6, 0), (8.2, .9, 8.2), 0xc82c10, 12, 4)
    for x in (-6, 6): m.tube([(x, -6, 5), (x * 1.2, -10.6, 6)], 1.3, 0x343234, 5)
    pepper(m, (-3, 11, 0), 150, 0xe04010, .62); m.ball((4, 9, 2), 1.7, 0xf0a020, 6, 4, glow=1.1).ball((1, 13, 0), 1.2, 0xf0c040, 6, 4, glow=1.1).ring((0, 8, 0), 10, .7, 0x545054, 12, 4, (0, 0, 0), 5, 175, ry=9); return m.icon((26, 0, 0), (28, 28))

@draws("scroll0")
def s0(): return scroll(0)
@draws("scroll1")
def s1(): return scroll(1)
@draws("scroll2")
def s2(): return scroll(2)
@draws("scroll3")
def s3(): return scroll(3)
def scroll(k):
    r = [0x4c9c34, 0x2c78b0, 0x7c30a8, 0xd0a018][k]; m = Mesh().sheet(lambda u, v: ((v - .5) * 17, 9 - u * 18, 1.4 * math.sin(u * 3.14)), 6, 1, 0xd0c090)
    for y in (9.6, -9.6): m.tube([(-10, y, 1), (10, y, 1)], 2.7, PAPER, 8, capcol=0x6c5830)
    for y, a, b in ((5, -6, 6), (2.6, -6, 4), (.2, -6, 6)): m.line([(a, y, 9), (b, y, 9)], 0x7c6434)
    m.plate([(-1.6, 0), (.6, 0), (0, -7), (-3, -6)], .6, r, (3, -4, 2)).plate([(-.6, 0), (1.6, 0), (3.4, -6), (.6, -7)], .6, r, (3, -4, 2)).ball((3, -4, 2.6), (3.9, 3.9, 1.3), r, 9, 5); return m.icon((0, 0, 24), (28, 28))
