"""Capes, hats, bells and flags that are only for being seen in, and what turns up by the way."""
import math
import numpy as np
from render import Mesh, arc, curve, mirror
from goods import BONE, GOLD, PELT, SILVER, WOOD, leaf

ALL = {}
def draws(id):
    def keep(f): ALL[id] = f; return f
    return keep
BLACK, WHITE, RED = 0x141214, 0xe4e2dc, 0xb02020

# --- capes
def cape(main, trim, sign=None, signcol=None, paint=None, collar=None, wide=1.0):
    m = Mesh(); nu, nv = 10, 9
    def f(u, v): s = 2 * u - 1; return (s * wide * (5.6 + 5.4 * v ** .8), 12 - 24 * v - 1.2 * v * abs(s) ** 2, 1.5 * v * math.sin(u * 22) + 2.6 * (1 - s * s) * (1 - v * .4))
    def c(i, j):
        if paint: q = paint(i, j); return q
        return trim if i in (0, nu - 1) or j == nv - 1 else main
    m.sheet(f, nu, nv, c).tube([(-6, 12, 1), (-3, 13, 3.4), (3, 13, 3.4), (6, 12, 1)], [1.3, 1.7, 1.7, 1.3], collar if collar is not None else trim, 6)
    if sign: m.stamp((0, -.6, 9), sign, signcol, True)
    return m
def hung(m): return m.icon((0, 0, 0), (27, 28))

SIGNS = dict(
    Strength=["...###...", "..#####..", "..##.##..", ".....##..", "....###..", ".##.#####", "#########", "########.", ".######.."], Ranged=["######..#", "..##.#.#.", "....#.#..", "...#.#.#.", "..#...##.", ".#.....##", "##.....##", ".......##", ".......#."],
    Magic=["....#....", "...##....", "...###...", "..####...", "..#####..", "..#####..", ".........", "#########", ".#######."], Defence=["####.####", "#########", "###...###", "###...###", "###...###", ".###.###.", "..#####..", "...###...", "....#...."],
    Hitpoints=[".##...##.", "####.####", "#########", "#########", ".#######.", "..#####..", "...###...", "....#...."], Prayer=["...###...", "...###...", "...###...", "#########", "#########", "...###...", "...###...", "...###...", "...###..."],
    Slayer=[".#######.", "#########", "#..###..#", "#..###..#", "####.####", ".#######.", "..#.#.#..", "..#.#.#.."], Agility=["..####...", "..####...", "..####...", "..#####..", "..######.", ".########", ".########", ".........", ".########"],
    Thieving=[".........", "###...###", "#########", "#..###..#", "#..###..#", "####.####", ".##...##."], Mining=["..#####..", ".#...###.", "#.....##.", ".....#.##", "....#...#", "...#....#", "..#.....#", ".#.......", "#........"],
    Smithing=["..#######", "#########", ".########", "...####..", "....##...", "....##...", "..######.", ".########"], Woodcutting=["....#....", "...####..", "...#####.", "..#######", ".#.######", "...##..#.", "..##.....", ".##......", "##......."],
    Crafting=[".......##", "......#.#", ".....###.", "....##...", "...##....", "..##.....", ".##......", "##.......", "#........"], Cooking=[".##.#.##.", "#########", "#########", ".#######.", ".........", ".#######.", ".#######.", ".#######."],
    Runecraft=["...###...", ".##...##.", ".#..#..#.", "#..#.#..#", "#.#####.#", "#..#.#..#", ".#.#.#.#.", ".##...##.", "...###..."], Attack=["##.....##", "###...###", ".###.###.", "..#####..", "...###...", "#.#####.#", ".###.###.", ".###.###.", "##..#..##"],
    Fishing=["...###...", ".######.#", "##.######", "#######..", ".########", "..####..#"], Firemaking=["....#....", "...##..#.", ".#.###.#.", ".#######.", "####.####", "###..####", "###...###", ".##...##.", "..#...#.."],
    Fletching=["####.....", "###......", "####.....", "#.##.....", "....#....", ".....#.#.", "......##.", ".....####", ".......##"], Herblore=["....#....", "...###...", "#..###..#", "##.###.##", ".#######.", "..#####..", ".###.###.", "....#....", "....#...."],
    Farming=["....#....", "..#.#.#..", "..#####..", "..#.#.#..", "..#####..", "....#....", "....#....", ".#######.", "#########"], Hunter=["..#...#..", ".##...##.", ".##.#.##.", "#..###..#", "##.###.##", "#.#####.#", "..#####..", "..##.##.."],
    Construction=["....#....", "...###...", "..#####..", ".#######.", "#########", ".###.###.", ".##...##.", ".##...##.", ".##...##."])
CAPES = dict(
    Strength=(0x2c6c38, 0xd8d0c0), Ranged=(0x4c5c24, 0xc89c50), Magic=(0x34389c, 0xe0d8a8), Defence=(0x4860a0, 0xe0e0e0), Hitpoints=(0xd0ccc4, 0xb81818), Prayer=(0xc8c4b0, 0xd8b030), Slayer=(0x28262a, 0xa01818), Agility=(0x28307c, 0xb02828), Thieving=(0x54306c, 0x1c181c), Mining=(0x5c6874, 0xb07838),
    Smithing=(0x54504c, 0xd89030), Woodcutting=(0x6c4a24, 0x5c9438), Crafting=(0x94683c, 0xe0c890), Cooking=(0x7c2448, 0xe8c8a0), Runecraft=(0xb8a030, 0x5c5c64), Attack=(0x8c1c18, 0xd8b030), Fishing=(0x4488b0, 0xe0e0c8), Firemaking=(0xc46018, 0xf0c838), Fletching=(0x1c5458, 0xd8b038), Herblore=(0x1c4c24, 0x90b840),
    Farming=(0x6c9830, 0xe8d050), Hunter=(0x7c6c50, 0x34281c), Construction=(0xc0a878, 0x8c4824))
for s, (a, b) in CAPES.items(): ALL["cape_" + s] = lambda s=s, a=a, b=b: hung(cape(a, b, SIGNS[s], {"Thieving": 0xb8a0d0, "Hunter": 0xd8c8a0}.get(s, b)))

@draws("cape_curtain")
def _():
    m = Mesh().tube([(-15, 13, 0), (15, 13, 0)], 1.1, GOLD, 6).ball((-15, 13, 0), 2, GOLD, 6, 4).ball((15, 13, 0), 2, GOLD, 6, 4)
    m.sheet(lambda u, v: ((u - .5) * (24 + 3 * v), 11.6 - 25 * v, 2.4 * math.sin(u * 31)), 15, 6, lambda i, j: 0x98a040 if j < 5 else 0x7a4c84)
    for i in range(5): m.ring((-11 + i * 5.5, 12.6, 0), 1.8, .6, 0xb8b8bc, 8, 4)
    for x, y in ((-8, 6), (1, 7), (9, 4), (-4, 0), (6, -2), (-9, -5), (1, -7)): m.stamp((x, y, 9), [".#.", "#o#", ".#."], {"#": 0xd87098, "o": 0xf0d050})
    return m.icon((0, -10, 0), (31, 28))
@draws("cape_carpet")
def _():
    m = Mesh().sheet(lambda u, v: ((v - .5) * 14, 0, u * 24), 6, 5, lambda i, j: GOLD if j in (0, 4) or i == 5 else 0xa81820)
    for x in range(-6, 7, 3): m.line([(x, 0, 24), (x, 0, 26)], 0xd8b850)
    p = [((5.4 - .42 * a) * math.sin(a), 5 - (5.4 - .42 * a) * math.cos(a)) for a in np.linspace(0, 11, 26)]
    m.sheet(lambda u, v: ((v - .5) * 14, p[min(25, int(round(u * 25)))][1], -p[min(25, int(round(u * 25)))][0]), 25, 5, lambda i, j: GOLD if j in (0, 4) else 0xa81820, smooth=False)
    return m.icon((36, -48, 0), (30, 25))
def framed(m, w, h, inner, frame=GOLD, t=2.4):
    m.box((0, 0, 0), (w, h, 1), inner)
    for k in (-1, 1): m.box((k * (w + t) / 2, 0, .8), (t, h + 2 * t, 3), frame, (1, .5)).box((0, k * (h + t) / 2, .8), (w, t, 3), frame, (1, .5))
    return m
@draws("cape_deposit")
def _():
    m = framed(Mesh(), 21, 14, 0x3a3230, 0x6c4824); m.box((0, 0, .9), (17, 9.4, .6), 0x7ca070).box((0, 0, 1.3), (14, 6.6, .3), 0x5c8458).ball((0, 0, 1.6), (2.8, 3, .5), 0xb8c8a0, 8, 4)
    m.stamp((0, 0, 9), [".##", "#..", ".#.", "..#", "##."], 0x284828); return m.icon((-6, 18, 10), (31, 26))
@draws("cape_bruin")
def _():
    m = Mesh(); c, d = 0x7c3034, 0x3c1c30; m.lathe([(4, 12), (7.6, 10), (9, 5), (8.4, -1), (10, -14)], c, 12, flat=.6, caps=False)
    for k in (-1, 1): m.tube([(k * 7, 9, 0), (k * 11, 4, 0), (k * 12.4, -3, 0)], [3, 3.2, 3.6], c, 8).tube([(k * 12.2, -1.4, 0), (k * 12.5, -3.6, 0)], 3.8, 0xc8a878, 8).sheet(lambda u, v: (k * (4.6 - 4 * u + v * 2.6), 12 - u * 12, 3.6 + 2.8 * math.sin(u * 1.6)), 4, 1, 0xc8a878)
    m.lathe([(8.4, .4), (8.5, -1.6)], d, 12, flat=.68, caps=False).line([(1, -1, 9), (2, -8, 9)], 0xc8a878, 2).line([(0, -2, 9), (0, -14, 9)], d)
    for x, y in ((-5, 5), (5, 4), (-5, -6), (-4, -11), (6, -5), (5, -11)): m.stamp((x, y, 9), ["#.#", ".##"], 0xc05c50)
    return m.icon((10, 10, 0), (28, 28))
@draws("cape_headwind")
def _():
    m = Mesh().sheet(lambda u, v: (-7 + u * 22, 6 - v * (9 + 4 * u) + 3.4 * math.sin(u * 7), 3 * math.cos(u * 7)), 11, 4, lambda i, j: 0xb8d0dc if j in (0, 3) else 0x7ca8c4)
    m.ball((-7.6, 2, 0), (2, 5, 2.4), 0xd8b040, 7, 5)
    for y, a, b in ((11, -14, 4), (-10, -10, 8), (-13.4, -3, 13)): m.line([(p[0], p[1], 5) for p in curve((a, y), ((a + b) / 2, y + 1.4), (b, y), n=4)], 0xe4eef4)
    m.line([(4, 11, 5), (7, 12.6, 5), (6, 14.6, 5), (3.6, 14, 5)], 0xe4eef4); return m.icon((0, 0, 0), (31, 27))
@draws("cape_book")
def _():
    m = Mesh().sheet(lambda u, v: ((u - .5) * 19, (.5 - v) * 25 - (.9 * math.sin(u * 40) if v > .99 else 0), 2 * math.sin(u * 3 + v * 2)), 10, 8, 0xd8cca4).sheet(lambda u, v: (-9.4 - v * 1.4 * (1 + math.sin(u * 23)), 12 - u * 24, 0), 14, 1, 0xb8a878)
    for y in (9, 6.4, 3.8): m.line([(-6, y, 9), (7 if y > 4 else 2, y, 9)], 0x6c5c3c)
    m.stamp((0, -2, 9), ["###.#..#.##.", "#...##.#.#.#", "##..#.##.#.#", "#...#..#.#.#", "###.#..#.##."], 0x7c1818); m.line([(-4, -7.4, 9), (4, -7.4, 9)], 0x6c5c3c); return m.icon((-8, 14, 8), (26, 28))
@draws("cape_complaints")
def _():
    pap = [0xd8d0b0, 0xc8bc90, 0xb8c0c4, 0xd8b8a0, 0xe0dcc8]
    m = cape(0, 0, None, None, lambda i, j: pap[(i // 3 * 2 + (j + i // 3) // 3 * 3) % 5], 0x8c6c4c, 1.15)
    for x, y in ((-4, 8), (3, 7), (-1, 2), (6, 0), (-7, -1), (-3, -6), (4, -7)): m.line([(x - 1.4, y, 8), (x + 1.4, y, 8)], 0x54483c).line([(x - 1.4, y - 2, 8), (x + .4, y - 2, 8)], 0x54483c)
    for x, y in ((-2, 9), (-2.4, 5), (-3, 1), (-3.2, -3), (-3.8, -8), (2, 9), (2.4, 5), (3, 1), (3.2, -3), (3.8, -8)): m.stamp((x, y, 9), ["##"], 0xa82420)
    return hung(m)
@draws("cape_towel")
def _():
    st = [0xd8d4c8, 0x3c78a8, 0xd8d4c8, 0xc04c30, 0xd8d4c8, 0x3c78a8, 0xd8d4c8]
    m = Mesh()
    for k, z in ((0, 0), (1, 3.4), (2, 6.8)): m.box((0, z, 0), (22, 3, 15), 0xc8c4b4)
    m.sheet(lambda u, v: ((u - .5) * 22, 8.5 if v < .5 else 8.5 - (v - .5) * 22, -7.6 + v * 31 if v < .5 else 7.9), 7, 4, lambda i, j: st[i])
    for x in np.arange(-10, 11, 2.2): m.line([(x, -2.5, 8), (x, -4.6, 8)], 0xe4e0d4)
    return m.icon((34, -30, 0), (30, 25))
@draws("cape_fur")
def _():
    m = Mesh().plate([(x, y * .92 - 1) for x, y in PELT], 2, 0x6c4424, bevel=1.6, edge=0x4c2e18)
    m.ball((0, 8.4, 2), (4.6, 4.2, 3.4), 0x7c5030, 8, 5).ball((0, 6.6, 5), (2.2, 1.9, 1.6), 0xb08c5c, 7, 4)
    for k in (-1, 1): m.ball((k * 3.8, 12, 1.4), 1.8, 0x54341c, 6, 4).dot((k * 2, 9.4, 9), BLACK)
    m.dot((0, 7.4, 9), BLACK, 2, 1)
    for x, y in ((-12.4, 10), (12.6, 10.4), (-12, -12), (12.2, -12)): m.dot((x, y, 5), 0xd8d0b0, 1, 1)
    for x, y in ((-4, 0), (3, 1), (-1, -4), (5, -5), (-5, -6), (0, -9)): m.line([(x, y, 5), (x, y - 1.6, 5)], 0x4c2e18)
    return m.icon((-10, 0, 0), (31, 28))
@draws("cape_season")
def _():
    m = Mesh().box((0, 0, 0), (26, 17, 1.6), GOLD).box((0, 0, .6), (23, 14, 1.4), 0x7c1c38).box((-6.4, 0, 1), (7.4, 9, 1.4), 0xc8c0a8).ball((-6.4, 1.4, 1.8), (2, 2.2, .7), 0xc89070, 7, 4).ball((-6.4, -3, 1.8), (3, 1.8, .7), 0x3c5c8c, 7, 4)
    for y, l in ((4, 9), (1, 7), (-2, 9)): m.line([(0, y, 9), (l, y, 9)], 0xe8d8a0)
    m.stamp((8, -4.4, 9), [".#.", "###", ".#."], 0xf0d040)
    m.tube(curve((-10, 9, 0), (-6, 14, 0), (2, 15, 0), (8, 12, 0), (10, 9, 0), n=4), .7, 0x2c58a0, 5); return m.icon((-10, 16, 12), (31, 28))
@draws("cape_dots")
def _():
    m = cape(0xd8d4cc, 0xd8d4cc, collar=0xc02020)
    for x, y in ((-2.6, 8), (2.6, 8), (0, 4), (-5, 3.4), (5, 3.4), (-3, -1), (3, -1), (-7.4, -2), (7.4, -2), (0, -5.4), (-5.6, -6.4), (5.6, -6.4), (-2.6, -10), (3, -10), (9.4, -8.4), (-9.4, -8.4)): m.dot((x, y, 9), 0xc02020, 2, 2)
    return hung(m)
@draws("cape_yellow")
def _():
    m = cape(0xe0bc18, 0xe0bc18, collar=0x1c1c20)
    for x, y in ((0, 0),): m.stamp((x, y, 9), [".#######.", "#.#...#.#", ".#######.", "...###...", "....#....", "..#####.."], 0x2c2410)
    return hung(m)
@draws("cape_ermine")
def _():
    m = cape(0, 0, None, None, lambda i, j: 0xe0dcd4 if i in (0, 1, 8, 9) or j >= 7 or j < 2 else 0x9c1428, 0xe0dcd4, 1.1)
    for x, y in ((-4, 9), (0, 8), (4, 9), (-6.6, 3), (6.6, 3), (-8, -3), (8, -3), (-9.6, -9), (-5, -10), (0, -10.6), (5, -10), (9.6, -9)): m.dot((x, y, 9), BLACK, 1, 2)
    m.ball((0, 12.4, 4), 1.8, GOLD, 6, 4); return hung(m)
@draws("cape_parcel")
def _():
    f = lambda u, v: ((u - .5) * 24, (.5 - v) * 22, 3 * math.sin(u * 4) + 2 * math.sin(v * 5)); m = Mesh().sheet(f, 8, 7, 0x8cacb8)
    for j in range(6):
        for i in range(6 - j % 2): u, v = (i + .6 + .5 * (j % 2)) / 6.2, (j + .6) / 6.2; x, y, z = f(u, v); m.ball((x, y, z + .4), (1.65, 1.6, 1.4), 0xb8d4dc, 7, 4).dot((x - .6, y + .6, z + 4), 0xf0f8f8)
    return m.icon((0, 16, 16), (30, 28))

# --- hats
@draws("hat_cone")
def _():
    return Mesh().box((0, -11, 0), (21, 2.6, 21), 0xd05414, rot=(0, 30, 0)).lathe([(1.4, 13), (3.2, 7), (4.8, 2), (6.4, -3), (8.4, -10)], [0xe06018, 0xe0e0dc, 0xe06018, 0xe0e0dc], 14).lathe([(8.4, -9.4), (8.6, -10)], 0xe06018, 12).icon((20, 0, 0), (27, 28))
@draws("hat_shower")
def _():
    m = Mesh().lathe([(0, 9), (5, 8.2), (9.6, 5), (11.6, 0), (10.4, -4)], 0x78b8c8, 14).lathe([(10, -3.6), (12.8, -6.4)], 0xb0d8e0, 14, caps=False)
    for a in range(0, 360, 24): m.ball((12 * math.cos(math.radians(a)), -5.6 + (a // 24 % 2) * .9, 12 * math.sin(math.radians(a))), 1.8, 0xc0e0e8, 6, 4)
    for x, y in ((-6, 3), (0, 1), (6, 3), (-3, 6), (4, 6.6), (-8, -1.4), (8, -1.4)): m.dot((x, y, 14), 0xe880a8, 2, 2)
    return m.icon((14, 0, -8), (30, 24))
@draws("hat_colander")
def _():
    m = Mesh().lathe([(0, 9), (5, 8), (9, 4.4), (11, -1), (11.6, -5), (13.4, -5.4), (13.4, -6.6)], 0xa8acb0, 14)
    for j, (r, y) in enumerate(((10.8, -2.4), (9.8, 1.6), (7, 5.4))):
        for k in range(12): a = (k + .5 * (j % 2)) * math.pi / 6; m.dot((r * math.cos(a), y, r * math.sin(a)), 0x30302c)
    for k in (-1, 1): m.ring((k * 13.6, -5.4, 0), 2.6, .9, 0x888c90, 8, 5, (70, 0, 0))
    m.ring((0, 14.4, 0), 7, 1.1, 0xf0d850, 18, 5, (76, 0, 0), glow=1.15); return m.icon((16, 0, -6), (30, 27))
@draws("hat_crown")
def _():
    m = Mesh(); n = 5; out = []
    for i in range(20): a = 2 * math.pi * i / 20; b = 2 * math.pi * (i + 1) / 20; h = lambda q: 2 + 8.4 * abs(math.cos(q * n / 2)) ** 1.4; m.face([(10 * math.cos(a), -7, 10 * math.sin(a)), (10 * math.cos(b), -7, 10 * math.sin(b)), (11.4 * math.cos(b), h(b), 11.4 * math.sin(b)), (11.4 * math.cos(a), h(a), 11.4 * math.sin(a))], 0xd0a020)
    for k in range(n): a = 2 * math.pi * k / n; m.ball((11.6 * math.cos(a), 11.4, 11.6 * math.sin(a)), 1.8, [0xc02020, 0x3060c0, 0x30a040][k % 3], 6, 4)
    m.lathe([(10.6, -5), (10.8, -8.4)], 0xe8c448, 20, caps=False)
    for a, c in ((60, 0xc02020), (90, 0x3060c0), (120, 0xc02020)): m.dot((10.8 * math.cos(math.radians(a)), -6.6, 10.8 * math.sin(math.radians(a))), c, 2, 2)
    m.plate([(0, 0), (4, 1.4), (4, -3.4), (0, -2)], .4, 0xe0dcc8, (7, -6, 12)).line([(7, -7, 12), (5, -5, 12)], WHITE); return m.icon((20, 18, 0), (29, 26))
@draws("hat_horns")
def _():
    m = Mesh().tube([(x, y, 0) for x, y in arc(9, 200, 340, 10, 0, 6)], 1, 0x3c2420, 5)
    for k in (-1, 1): m.tube([(x * k, y) for x, y in curve((6.4, -2), (9.4, 1), (10, 6), (7, 11), (3, 13), n=3)], [3.1, 3, 2.8, 2.7, 2.5, 2.3, 2, 1.7, 1.4, 1, .7, .4, .1], [0xb02418, 0x942018] * 6, 7).ball((k * 6.4, -2.4, 0), (3.4, 2, 3.2), 0x54281c, 7, 4)
    return m.icon((10, 10, 0), (29, 25))
def skull(m, at=(0, 0, 0), s=1, c=BONE, eyes=BLACK):
    q = Mesh().ball((0, 3, 0), (8.4, 7.6, 8.4), c, 10, 7).box((0, -5, 3.6), (9, 6, 7), c, (1.25, 1.1)).ball((-3.4, 1, 6.4), (2.5, 2.4, 2.4), eyes, 7, 5, glow=.9).ball((3.4, 1, 6.4), (2.5, 2.4, 2.4), eyes, 7, 5, glow=.9).plate([(0, 0), (1.4, -2.6), (-1.4, -2.6)], 2, eyes, (0, -.6, 7.6))
    for x in (-2.6, 0, 2.6): q.line([(x, -5, 9), (x, -8, 9)], 0x5c5440)
    return m.add(q, at, (0, 0, 0), s)
@draws("hat_skull")
def _(): return skull(Mesh()).icon((8, -22, 0), (25, 26))
@draws("hat_bear")
def _():
    m = Mesh(); c = 0x74492a; m.lathe([(0, 11), (6, 9.6), (10, 5), (11, -1), (10.4, -6)], c, 12, caps=False).ball((0, -1, 9.4), (4.6, 3.6, 3.4), 0xb08a5c, 8, 5).dot((0, .6, 15), BLACK, 3, 2)
    for k in (-1, 1): m.ball((k * 8.4, 10, 0), (3.8, 3.8, 2.4), c, 8, 5).ball((k * 8.4, 9.8, 1.6), (2.1, 2.1, 1.4), 0xc89878, 7, 4).dot((k * 4.4, 4, 14), BLACK, 2, 2).tube([(k * 10, -5, 0), (k * 10.6, -10, 1), (k * 9, -14, 2)], [3, 2.6, 2.8], c, 7)
    m.line([(0, -1, 15), (0, -3, 15)], BLACK); return m.icon((8, 0, 0), (28, 28))
@draws("hat_toll")
def _():
    m = Mesh().lathe([(0, 7.4), (9, 7), (12.4, 4.4), (12, 2.4), (9, 0), (9, -4.4)], [0x34406c, 0x34406c, 0x34406c, 0x2c365c, 0x1c1c20], 14, caps=False)
    m.sheet(lambda u, v: ((9 + 4 * v) * math.cos(math.pi * (.12 + .76 * u)), -4.2 - 3 * v, (9 + 5.4 * v) * math.sin(math.pi * (.12 + .76 * u))), 8, 2, 0x202024)
    m.line([(9 * math.cos(math.pi * (.12 + .076 * i)), -2, 9.6 * math.sin(math.pi * (.12 + .076 * i))) for i in range(11)], GOLD); m.ball((0, 2.6, 11.4), (3.2, 3.2, 1), GOLD, 8, 4).stamp((0, 2.6, 15), ["##", ".#", ".#"], 0x5c3c08); return m.icon((18, -18, 0), (30, 24))
@draws("hat_plume")
def _():
    m = Mesh(); spine = curve((-4, -10), (-5, 0), (-1, 9), (6, 12), (11, 7), n=5)
    for i in range(3, len(spine) - 1):
        (x, y), (a, b) = spine[i], spine[i + 1]; l = math.hypot(a - x, b - y); nx, ny = -(b - y) / l, (a - x) / l; w = 5.4 * math.sin(math.pi * min(1, .15 + i / len(spine) * .9)) ** .6
        for k in (1, -1): m.tube([(x, y, 0), (x + nx * w * k * .7 - (a - x) * .4, y + ny * w * k * .7 - (b - y) * .4, k), (x + nx * w * k - (a - x) * 2, y + ny * w * k - (b - y) * 2, 0)], [1.3, 1.3, .3], 0xa01c50 if i % 2 else 0xc03068, 5)
    m.line([(x, y, 4) for x, y in spine], 0xe8b0c8).lathe([(2.6, 0), (3, -1.6), (1.6, -5)], SILVER, 8, (-4, -9, 0)); return m.icon((0, 0, 0), (28, 28))
def tophat(m, at, c, band, s=1, rot=(0, 0, 0)): return m.add(Mesh().lathe([(4.6, 8), (4, 4), (4.2, 0), (7.4, -.4), (7.4, -1.6)], [c, c, c, c], 11).lathe([(4.3, 2.6), (4.4, .3)], band, 11, caps=False), at, rot, s)
@draws("hat_triplets")
def _():
    m = Mesh(); tophat(m, (-7, -5, 0), 0xa82420, 0xe0c840, 1, (0, 0, 8)); tophat(m, (7, -5, 0), 0x2c5ca8, 0xe0c840, 1, (0, 0, -8)); tophat(m, (0, 6, -4), 0x3c8434, 0xe0c840, 1); return m.icon((18, 0, 0), (30, 28))
@draws("hat_chicken")
def _():
    m = Mesh().ball((0, -3, 0), (10, 7, 7.4), 0xd8d4c8, 10, 6).tube([(7, -1, 0), (12, 4, 0), (13, 7, 0)], [4, 2.8, .4], 0xc0bcb0, 7).ball((1, -3, 5.4), (6, 4, 3), 0xc0bcb0, 8, 5).ball((-7.4, 3.4, 1), (4.2, 4.2, 3.8), 0xd8d4c8, 8, 6)
    m.lathe([(1.6, 0), (0, 4)], 0xe09820, 5, (-11, 2.6, 1), (0, 0, 100)).ball((-10, 0, 1.6), (1.2, 1.9, 1), RED, 6, 4)
    for x, y in ((-9, 7.4), (-7, 8.4), (-5, 7.6)): m.ball((x, y, 1), 1.6, RED, 6, 4)
    m.line([(-9, 3.6, 9), (-7, 3.6, 9)], BLACK).stamp((-1, 10.6, 5), ["###", ".#.", "###"], 0xb0c8e0).stamp((4.4, 14, 5), ["####", "..#.", ".#..", "####"], 0xd0e0f0); return m.icon((8, 14, 0), (30, 27))
@draws("hat_hivis")
def _():
    m = Mesh().lathe([(0, 9), (5, 8.2), (9.4, 4.6), (10.8, -1), (10.8, -4)], 0xc0dc20, 14, caps=False).lathe([(10.9, 1), (11.1, -2)], 0xc8ccd0, 14, caps=False).ball((0, -4.4, 3), (12.6, 1.2, 13.4), 0xa8c018, 14, 4).tube([(0, 8.4, -6), (0, 10.4, 0), (0, 8.4, 6), (0, 4, 9.6)], [1.3, 1.5, 1.4, 1], 0xe06818, 5)
    m.dot((0, -.6, 15), 0xe06818, 2, 2); return m.icon((16, 24, 0), (30, 24))
def rat(m, c, ear=0xc88c88, tail=True):
    m.ball((2, -3, 0), (8.6, 6, 5.6), c, 10, 6).ball((-7.4, -1, 1), (4.6, 3.8, 3.6), c, 8, 5).lathe([(2.6, 0), (.5, 4.4)], c, 6, (-10.4, -1.4, 1.4), (0, 0, 100)).ball((-14.4, -2.2, 1.4), 1.2, ear, 6, 4)
    for z, x in ((3, -6), (-2, -4.4)): m.ball((x, 3.6, z), (2.4, 2.8, 1), c, 7, 4).ball((x - .2, 3.4, z + .7), (1.5, 1.8, .8), ear, 6, 4)
    m.dot((-9.4, .4, 9), BLACK, 1, 2)
    if tail: m.tube(curve((10, -5), (14, -3), (14, 3), (17, 7), n=4), [1.2, 1.1, 1, 1, .9, .9, .8, .8, .7, .6, .5, .4, .3], ear, 5)
    for x in (-6, -2.4, 5): m.tube([(x, -7, 3), (x - 1.6, -9.4, 4)], [1.3, .9], ear, 5)
    return m
@draws("hat_timothy")
def _():
    m = rat(Mesh(), 0x6c5c50);
    m.line([(-13, -2, 9), (-14, 1, 9)], 0xc8c0b8).line([(-13, -3, 9), (-15, -5, 9)], 0xc8c0b8).box((-4, -5.4, 4), (2.4, 3, 1), GOLD); m.tube([(-4.4, 2, 3), (-3.8, -1, 4.6), (-4, -4.4, 3)], 1, 0x9c2020, 5); return m.icon((10, 14, 0), (31, 24))
@draws("hat_halo")
def _():
    m = Mesh().ring((0, 3, 0), 11, 2.2, 0xf0d040, 20, 7, (62, 0, 0), glow=1.12).ring((0, 3.5, 0), 10.6, .7, 0xf8f0b0, 20, 4, (62, 0, 0), glow=1.25)
    m.plate([(0, 4), (3.6, 1.6), (3.6, -6), (-3.6, -6), (-3.6, 1.6)], 1, 0xd8c8a0, (6, -7, 8), (0, 0, 16)).line([(7, -3.6, 9), (8, 0, 9)], WHITE).stamp((6, -8, 14), ["##.", ".#.", ".##"], 0x9c2020); return m.icon((0, 0, 0), (30, 26))
@draws("hat_understudy")
def _():
    m = Mesh().plate(arc(11, 0, 360, 18, 0, 0, 12.4)[:-1], 5, 0xc89468, bevel=2).plate([(-10.6, 3), (-11.4, 8), (-7, 13), (0, 15), (7, 13), (11.4, 8), (10.6, 3), (7, 7.4), (0, 6), (-7, 8)], 6, 0x5c3418, bevel=.8)
    for k in (-1, 1): m.ball((k * 4.4, 1.6, 3), (2.2, 2.2, 1), 0x2c2824, 8, 4).dot((k * 4.4 - .5, 2, 9), WHITE).ball((k * 11.4, 0, 0), (1.8, 3, 1.4), 0xb8845c, 6, 4).ball((k * 6.6, -3.4, 2.4), (1.9, 1.4, .8), 0xc86c5c, 6, 4)
    m.ball((0, -1.4, 3), (1.5, 2.2, 1.6), 0xb8845c, 6, 4).line([(-4, -5.4, 9), (-2, -7, 9), (2, -7, 9), (4, -5.4, 9)], 0x8c1c1c)
    for a in range(200, 345, 20): m.dot((10 * math.cos(math.radians(a)), 11.2 * math.sin(math.radians(a)), 9), 0xe8dcc0)
    return m.icon((0, 8, 8), (27, 28))
@draws("hat_apple")
def _():
    m = Mesh().lathe([(1, 5.4), (4, 7), (8, 5.4), (9.6, 1), (8, -5), (4, -8), (1, -7)], 0xb81c18, 12).tube([(0, 5, 0), (.6, 9, 0), (2.4, 12, 0)], .9, 0x54381c, 5); leaf(m, (1, 8.6, 1), -68, 8, 2.6, 0x4c8c2c, 30); m.dot((-4, 3, 12), 0xf0b0a0, 2, 2).dot((-5, .6, 12), 0xe08070)
    # the arrow, beside it
    m.tube([(9.6, -11, 6), (17, 3, 6)], .7, 0x9c7440, 5).plate([(0, 4), (2, 0), (-2, 0)], 1, SILVER, (17.4, 3.4, 6), (0, 0, -28)).plate([(-1.8, 0), (1.8, 0), (1.8, 4), (-1.8, 4)], .6, 0xd8d0c0, (9.8, -11, 6), (0, 0, -28)); return m.icon((10, 0, 0), (30, 28))
@draws("hat_egg")
def _():
    m = Mesh().lathe([(0, 13), (3.4, 11.6), (6.6, 7), (7.8, 1.4), (6.6, -3.4), (4, -5.4)], 0xd8b890, 12).lathe([(8, -1), (7.6, -4), (3.4, -7.6), (2.4, -10), (5.6, -12.6)], [0x3c68a0, 0xd8d8d4, 0x3c68a0, 0x3c68a0], 12, caps=False)
    for x, y in ((-3, 8), (2, 4), (4, 8), (-5, 2), (0, 10.4)): m.dot((x, y, 12), 0xa87c50)
    m.line([(5, 3, 12), (3, 5, 12), (3.6, 7, 12), (1.6, 8.4, 12)], 0x4c3424);
    m.lathe([(1.4, 0), (0, 3)], 0xe09820, 5, (4.6, 6, 6.4), (0, 0, -70)); return m.icon((12, 0, 0), (22, 28))
def nest(m, seed=0):
    g = np.random.default_rng(seed); m.lathe([(10.4, 2.4), (12, .4), (10.4, -3.6), (6, -6)], 0x5c3c1c, 12, smooth=False).ball((0, 2, 0), (9.6, .8, 9.6), 0x2c1c10, 12, 4)
    for k in range(46):
        a = g.uniform(0, 6.28); y = g.uniform(-4, 3); r = 11.6 - max(0, -y) * .8; b = a + g.uniform(.3, .75); m.tube([(r * math.cos(a), y, r * math.sin(a)), (r * 1.08 * math.cos((a + b) / 2), y + g.uniform(-1, 1), r * 1.08 * math.sin((a + b) / 2)), (r * math.cos(b), y + g.uniform(-1.4, 1.4), r * math.sin(b))], .75, [0x8c6030, 0x6c4824, 0xa87c44, 0x7c5428][k % 4], 4)
    return m
@draws("hat_nest")
def _():
    m = nest(Mesh(), 4); m.ball((0, 5, 0), (6, 5.4, 5), 0x4c7ca8, 9, 6).ball((-3, 11, 1), 4, 0x4c7ca8, 8, 6).ball((-1.4, 4, 4), (4, 3.6, 2.4), 0xc87840, 7, 5).lathe([(1.4, 0), (0, 4)], 0xe0a828, 5, (-6.4, 10.6, 2), (0, 0, 95)).dot((-4.6, 12, 9), BLACK, 1, 1).dot((-3.6, 12.6, 9), WHITE).tube([(5, 6, 0), (10, 10, 0)], [2.4, .8], 0x38608c, 5); return m.icon((20, 0, 0), (29, 28))
@draws("hat_fez")
def _():
    m = Mesh().lathe([(7, 9), (9.6, -8)], 0x9c1820, 14).face([(7 * math.cos(a), 9.1, 7 * math.sin(a)) for a in np.linspace(0, 6.28, 15)[:-1]], 0xb82830).lathe([(9.5, -6.6), (9.8, -8.4)], 0x74101a, 14, caps=False)
    m.ball((0, 9.6, 0), 1.2, 0x282428, 6, 4).tube([(0, 10, 0), (6, 9.4, 3.4), (8.6, 5, 5), (9.8, 1, 5.6)], .7, 0x302a24, 4).lathe([(1.2, 2), (1.7, 0), (2.4, -6)], [0x302a24, 0xd0a428], 6, (10.4, .6, 6)); return m.icon((24, 0, 0), (26, 26))
@draws("hat_ears")
def _():
    m = Mesh().tube([(x, y, 0) for x, y in arc(9.6, 10, 170, 12, 0, -12)], 1.2, 0x34303c, 6)
    for k, a in ((-1, 12), (1, -16)): m.add(Mesh().ball((0, 8, 0), (3.8, 9.6, 1.8), 0xc06830, 9, 7).ball((0, 7.6, 1.2), (2.2, 7.4, 1.2), 0xe0c8a8, 8, 6).ball((0, 16, .3), (1.7, 2.2, 1.6), 0x2c2018, 7, 5), (k * 5, -4.4, 0), (0, 0, a))
    return m.icon((0, 8, 0), (28, 28))
@draws("hat_peg")
def _():
    m = Mesh(); o = [(-1.2, 12), (1.8, 11), (2, 4), (1, 2), (2, -2), (1.4, -12), (-1, -12)]
    m.plate([(x + 2, y) for x, y in o], 5, 0xc89c5c, rot=(0, 0, -7)).plate([(-x - 2, y) for x, y in o], 5, 0xb08448, rot=(0, 0, 7)); m.ring((0, 2.4, 1), 3.4, 1.1, SILVER, 10, 5, (0, 30, 0)).tube([(-5, 2.4, 3), (5, 2.4, 3)], 1, SILVER, 5); return m.icon((10, -24, -36), (28, 27))
@draws("hat_wig")
def _():
    m = Mesh(); c, d = 0xd4d0c4, 0xb8b4a8; m.ball((0, 5, -1), (8.6, 8, 8), c, 10, 6).ball((0, 1.6, 5.4), (5, 6, 5), 0x1c1614, 9, 6)
    for k in (-1, 1):
        for i, (x, y) in enumerate(((8, 5), (9, 1), (9.6, -3), (10, -7), (10.2, -11))): m.lathe([(1.4, 2.6), (2.3, 1.4), (2.3, -1.4), (1.4, -2.6)], c if i % 2 else d, 8, (k * x, y, 2), (0, 0, 90)).dot((k * x, y, 9), 0x8c887c)
    for x, y in ((-5, 9), (0, 10), (5, 9)): m.lathe([(1.4, 2.6), (2.2, 1.4), (2.2, -1.4), (1.4, -2.6)], d, 8, (x, y, 5), (0, 0, 90))
    return m.icon((8, 0, 0), (27, 27))
@draws("hat_gold")
def _():
    o = curve((-13, -3), (-12, 3), (-6, 8.6), (3, 9), (11, 5), (15, 0), (12, -2.6), (5, -3.4), (-4, -4), (-13, -3), n=4)[:-1]; m = Mesh()
    for d, k in ((3, 1), (7, .93), (10.4, .8), (12.6, .6)): m.plate([(x * k, y * k + (1 - k) * 1) for x, y in o], d, 0xd8a818, bevel=1.2)
    for p in (((-9.4, 1), (-6, 4.6), (-1, 6)), ((1, 6.4), (6, 5), (10, 2.4)), ((-8.4, -1.4), (-3, 1.4), (1, 2)), ((3, 2), (7, 1), (10.4, -.4))): m.tube([(*p[0], 6), (*p[1], 6.4), (*p[2], 6)], [.5, 1.3, .4], 0x3c2408, 5, glow=.8)
    m.line([(-6, -4, 6), (-2, -11, 6)], 0x34302c).line([(4, -4, 6), (-2, -11, 6)], 0x34302c).box((-2.4, -11, 6), (4, 1.6, 1), 0x34302c).stamp((-6, 8, 14), [".#.", "###", ".#."], 0xf8f4d0, True); return m.icon((0, 0, 6), (31, 25))

# --- bells
def bell(m, at, r, h, c, rim=None, n=12, at_rot=(0, 0, 0), clap=0x3c3430):
    q = Mesh().lathe([(0, h * .5), (r * .45, h * .47), (r * .66, h * .28), (r * .74, -h * .2), (r * .98, -h * .46), (r, -h * .5)], [c, c, c, c, rim or c], n, caps=False).ball((0, -h * .46, 0), (r * .92, .6, r * .92), 0x2c1c0c, n, 4).ball((0, -h * .56, 0), r * .24, clap, 7, 5); return m.add(q, at, at_rot)
@draws("bell_goat")
def _():
    m = Mesh(); bell(m, (0, -4, 0), 7.4, 13, 0x8c7450, 0x6c5838); m.box((0, 3.4, 0), (4, 3, 3), 0x5c4c34).tube([(x, y, 0) for x, y in arc(10, 0, 360, 14, 0, 11.6, 6.4)], 1.5, 0x5c3418, 6).box((-7, 6.6, 1), (3, 3, 2), SILVER); return m.icon((14, 10, -10), (24, 27))
@draws("bell_cow")
def _():
    m = Mesh().box((0, -3, 0), (17, 14, 10), 0xb88c2c, (.62, .5), topcol=0xd8b048).box((0, -10, 0), (18, 1.6, 11), 0x94701c).ball((0, -11, 0), 2.6, 0x3c3430, 7, 5).tube([(-3.4, 4, 0), (-3, 7, 0), (3, 7, 0), (3.4, 4, 0)], 1.2, 0x7c5c18, 5)
    for x, y in ((-3, -1), (3, -1), (0, -5)): m.stamp((x, y, 9), ["##", "##"], WHITE)
    m.box((0, 8.6, 0), (26, 3.4, 4), 0x8c1c1c); return m.icon((16, -24, 0), (30, 27))
@draws("bell_church")
def _():
    m = Mesh(); bell(m, (0, -4, 0), 11, 19, 0x7c6430, 0x9c8040); m.box((0, 8.6, 0), (25, 5, 5), 0x54381f)
    for k in (-1, 1): m.box((k * 6, 8.6, 0), (1.8, 6, 6), 0x4c4c50)
    m.line([(-7, 0, 14), (0, -1, 14), (7, 0, 14)], 0x54421c).stamp((0, -4.6, 14), [".#.", "###", ".#.", ".#."], 0xb89c50); return m.icon((12, -14, 0), (30, 28))
@draws("bell_crier")
def _():
    m = Mesh(); bell(m, (0, -6, 0), 8, 13, 0xd0a020, 0xe8c448); m.tube([(0, 0, 0), (0, 3, 0)], 1.9, 0xa87c18, 7).tube([(0, 3, 0), (0, 6, 0), (0, 10, 0), (0, 14, 0)], [1.5, 2.4, 1.8, 2.3], 0x6c3c1c, 7).ball((0, 14.4, 0), 2.4, 0x7c4822, 7, 5); return m.icon((10, 0, -34), (29, 28))
def shopbell(m, c, rim):
    """The plain one everybody draws, with a loop to hang it by."""
    bell(m, (0, -3, 0), 10.4, 19, c, rim, 14); return m.ring((0, 8.6, 0), 2.8, 1.1, rim, 10, 5, (0, 24, 0)).lathe([(9.2, -8.4), (9.6, -9.6)], rim, 14, caps=False)
@draws("bell_brass")
def _(): return shopbell(Mesh(), 0x9c7434, 0x74542c).icon((14, 0, -16), (26, 28))
@draws("bell_gold")
def _():
    m = shopbell(Mesh(), 0xe8b81c, 0xf4d850); m.ball((0, 5, 6), (2, 1.8, 1.2), RED, 7, 4)
    for k in (-1, 1): m.plate([(0, 0), (k * 6, 3.4), (k * 6.4, -2.4)], 2, RED, (0, 5, 5.4), bevel=.5).plate([(0, 0), (k * 3.6, -6), (k * 1, -6.6)], 1, 0x8c1818, (0, 4.6, 5.6))
    for a, c in ((55, 0x3060c0), (90, 0x30a040), (125, 0x3060c0)): m.dot((9.6 * math.cos(math.radians(a)), -8, 9.6 * math.sin(math.radians(a)) + 2), c, 2, 2)
    return m.stamp((-9.4, 6, 9), ["..#..", "..#..", "#####", "..#..", "..#.."], 0xf8f4d0, True).stamp((10, 2, 9), [".#.", "###", ".#."], 0xf8f4d0, True).icon((14, 0, -16), (27, 28))
def duck(m, c=0xe8c020, beak=0xf07820):
    m.ball((1, -4, 0), (10, 6.4, 7), c, 10, 6).tube([(8, -3, 0), (12.6, 1.6, 0), (13, 4, 0)], [4, 2, .3], c, 6).ball((-5, 5, 0), (5.6, 5.4, 5), c, 9, 6).ball((2, -3, 5.4), (5.4, 3.4, 2.4), _dark(c), 7, 5).lathe([(2.6, 0), (2, 3), (.6, 4.4)], beak, 6, (-9.4, 4, 0), (0, 0, 92), flat=1.2).dot((-6.6, 7, 9), BLACK, 2, 2).dot((-7, 7.4, 10), WHITE); return m
def _dark(c, f=.85): return (int((c >> 16) * f) << 16) | (int(((c >> 8) & 255) * f) << 8) | int((c & 255) * f)
@draws("bell_duck")
def _(): return duck(Mesh()).icon((10, 18, 0), (28, 26))
@draws("bell_rat")
def _():
    m = rat(Mesh(), 0x9ca0a8, 0xe0a0a8); m.box((3, -9.4, 0), (15, 1.6, 9), 0x7c4c28)
    for x in (-3, 9): m.lathe([(2.8, 1), (2.8, -1)], RED, 9, (x, -10, 5), (90, 0, 0))
    m.stamp((-15, 7, 5), ["#..", ".#.", "..#"], 0xf0e8a0, True).stamp((-17, 2, 5), ["##"], 0xf0e8a0, True); return m.icon((10, 14, 0), (31, 24))
@draws("bell_dumbbell")
def _():
    m = Mesh().tube([(-7, 0, 0), (7, 0, 0)], 1.5, SILVER, 7)
    for k in (-1, 1): m.lathe([(7, 2), (7.6, 1), (7.6, -1), (7, -2)], 0x3c3c42, 6, (k * 8, 0, 0), (0, 0, 90), smooth=False).lathe([(5.4, 1.4), (5.4, -1.4)], 0x4c4c54, 6, (k * 11.4, 0, 0), (0, 0, 90), smooth=False).ball((k * 13, 0, 0), 1.9, SILVER, 7, 4)
    return m.icon((20, -28, 32), (31, 28))
@draws("bell_tag")
def _():
    o = [(x - 6.6, y + 2.8) for x, y in arc(3.4, 20, 230, 5)] + [(x - 6.6, y - 2.8) for x, y in arc(3.4, 130, 340, 5)] + [(x + 6.6, y - 2.8) for x, y in arc(3.4, 200, 410, 5)] + [(x + 6.6, y + 2.8) for x, y in arc(3.4, -50, 160, 5)]
    m = Mesh().plate(o, 2, 0xb8bcc4, bevel=.5).ring((0, 5.4, 0), 2.6, .8, GOLD, 10, 5, (0, 40, 0)).tube(curve((-13, 9, -2), (-7, 11, -2), (0, 9, -2), (8, 11, -2), (13, 8, -2), n=3), 1.5, 0xa02020, 6).stamp((0, -.4, 5), [".#.#.", "#####", "#####", ".###.", "..#.."], 0xb02020); return m.icon((0, 0, -10), (30, 25))
@draws("bell_squeak")
def _():
    m = Mesh().ball((0, 0, 0), (5.4, 7, 5), 0x8c8078, 9, 6).ball((0, 0, 3), (3.4, 5, 3), 0xb8aca0, 8, 5).ball((0, 8, 1), (5, 4.4, 4.6), 0x8c8078, 9, 6).ball((0, 6.8, 5), (2, 1.5, 1.8), 0xb8aca0, 6, 4).dot((0, 7.4, 9), 0xd87880, 2, 1)
    for k in (-1, 1): m.ball((k * 5, 12.4, 0), (3.6, 3.6, 1), 0x8c8078, 8, 5).ball((k * 5, 12.2, .8), (2.4, 2.4, .8), 0xd89c9c, 7, 4).dot((k * 2.2, 9.4, 9), BLACK, 1, 2).tube([(k * 4.6, 3, 2), (k * 7.6, 0, 5), (k * 7, -3.4, 7)], [1.6, 1.4, 1.4], 0x8c8078, 6)
    m.tube([(-12, -6, 7), (-10, -3.4, 7), (0, -4, 7), (10, -3.4, 7), (12, -6, 7)], 1.3, SILVER, 6).tube([(-13, -8, 7), (-12, -5.4, 7)], 1.8, BLACK, 6).tube([(13, -8, 7), (12, -5.4, 7)], 1.8, BLACK, 6).tube([(0, -4, 7), (0, -11, 5)], 1.6, SILVER, 6); return m.icon((0, 0, 0), (29, 28))
def crystals(m, at, r, cols, n, seed, tall=5):
    g = np.random.default_rng(seed)
    for k in range(n):
        q = r * ((k + .5) / n) ** .5; a = k * 2.4; h = tall * g.uniform(.7, 1.3) * (1.1 - .5 * q / r); m.lathe([(0, h), (1.3, h * .6), (1.6, 0)], cols[k % len(cols)], 5, (at[0] + q * math.cos(a), at[1], at[2] + q * math.sin(a)), (math.sin(a) * 22, 0, -math.cos(a) * 22), smooth=False)
    return m
@draws("bell_geode")
def _():
    m = Mesh().lathe([(10.6, 2), (11, 0), (9, -5), (4, -8)], 0x7c7468, 9, smooth=False, caps=False).lathe([(10.6, 2), (8.4, 2.2), (6, -1)], [0xb8b0c4, 0x7c40a0], 9, smooth=False, caps=False); crystals(m, (0, -1.4, 0), 7.4, [0x8c48b8, 0xa868d0, 0xc898e0], 15, 3, 6)
    m.line([(-13, 8, 9), (-14, 11, 9)], 0xf0e080).line([(13, 8, 9), (15, 11, 9)], 0xf0e080).line([(0, 13, 9), (0, 16, 9)], 0xf0e080) ; return m.icon((36, 0, -4), (29, 27))
@draws("bell_glove")
def _():
    m = Mesh(); c = 0x3c5c88; m.box((0, 0, 0), (12, 11, 5), c, (1.06, .9)).box((0, -8, 0), (11, 5, 6), 0x28406c)
    for i, (x, h) in enumerate(((-4.8, 6), (-1.6, 8), (1.6, 7.6), (4.8, 5.6))): m.tube([(x, 4, 0), (x * 1.12, 5 + h, 0)], [1.7, 1.6], c, 6).ball((x * 1.12, 5 + h, 0), 1.6, c, 6, 4)
    m.tube([(6, -2, 0), (10, 2, 1), (11, 5, 1)], [2.2, 2, 1.7], c, 6).ball((11, 5, 1), 1.7, c, 6, 4); bell(m, (-.6, -.6, 5), 4, 7, GOLD, 0xe8c448, 9); return m.icon((10, 0, 12), (27, 28))

# --- flags
def flag(paint, nu=8, nv=6, w=17, h=12, pole=WOOD, wave=1.7, cut=None):
    """A cloth on a pole to its left."""
    m = Mesh().tube([(-9, -15, 0), (-9, 13, 0)], 1, pole, 6).ball((-9, 13.6, 0), 1.8, GOLD, 7, 5)
    f = lambda u, v: (-8.4 + u * w, 12 - v * h * (1 if cut is None else 1 - cut * u) - (0 if cut is None else cut * u * h / 2) + 1.1 * math.sin(u * 5.4), wave * math.sin(u * 7)); return m.sheet(f, nu, nv, paint), f
@draws("flag_white")
def _(): return flag(0xdcdad4)[0].icon((0, 10, -10), (29, 28))
@draws("flag_finish")
def _():
    m = Mesh()
    for x in (-14, 14): m.tube([(x, -14, 0), (x, 11, 0)], 1.2, RED, 6).ball((x, 12, 0), 2, GOLD, 7, 5)
    m.sheet(lambda u, v: ((u - .5) * 27, 9 - v * 10 - 1.6 * math.sin(u * math.pi), 1.4 * math.sin(u * 9)), 9, 4, lambda i, j: 0x1c1a1c if (i + j) % 2 else 0xdcdad4); return m.icon((0, 0, 0), (32, 26))
def pants(m, c, dot):
    o = [(-10, 7), (10, 7), (11, -1), (8, -6), (3.4, -6.4), (0, -1.6), (-3.4, -6.4), (-8, -6), (-11, -1)]
    m.plate(o, 2.4, c, bevel=.7).box((0, 6.4, .3), (20.6, 2.4, 3), WHITE)
    for x, y in ((-6.6, 2), (0, 2.6), (6.6, 2), (-7, -3), (7, -3)): m.stamp((x, y, 9), ["#.#", "###", ".#."], dot)
    return m
@draws("flag_pants")
def _(): return pants(Mesh(), 0xd8d0c4, 0xc02840).icon((-10, 12, -10), (31, 24))
@draws("flag_ghost")
def _():
    m = Mesh(); f = lambda u, v: ((3 + 7.6 * v ** .5 + .8 * math.cos(u * 50) * v) * math.cos(u * 6.283), 12 - 25 * v ** 1.2 + 1.4 * math.cos(u * 31) * (v > .9), (3 + 6 * v ** .5) * math.sin(u * 6.283)); m.sheet(f, 20, 7, 0xd0d4d8, smooth=True).ball((0, 11.4, 0), (4.4, 2.4, 4.4), 0xd0d4d8, 9, 5)
    for k in (-1, 1): m.ball((k * 3, 4, 7), (1.6, 2.2, 1), BLACK, 7, 5, glow=.9)
    m.ball((0, -1, 8), (1.4, 1.8, 1), BLACK, 7, 5, glow=.9).stamp((4, -7, 14), ["#.#", ".#.", "#.#"], 0x5c7ca0); return m.icon((6, 0, -8), (25, 28))
@draws("flag_painting")
def _():
    m = framed(Mesh(), 15, 19, 0x5c7850, GOLD, 3); m.ball((0, -6, 1), (6, 5.4, .8), 0x2c2420, 10, 5).ball((0, 2, 1.4), (3.6, 4.4, 1), 0x3c2818, 9, 6).ball((0, 2, 2.1), (2.6, 3.4, .8), 0xd8a878, 8, 5).dot((-1, 3, 9), BLACK).dot((1.2, 3, 9), BLACK).line([(-1, .4, 9), (1, .4, 9)], 0x8c2c20).dot((0, -4.4, 9), 0xd8a878, 4, 2); return m.icon((0, 18, 8), (28, 28))
def shield(m, a, b, w=11, h=13):
    o = mirror([(0, h), (w * .5, h * .9), (w, h * .95), (w * .96, 0), (w * .62, -h * .6), (0, -h)]); m.plate(o, 3, 0xc89c1e, bevel=.4); m.plate([(x * .84, y * .84) for x, y in o], 3.8, a, bevel=.6); return m
@draws("flag_duck")
def _():
    m = shield(Mesh(), 0x982020, 0); m.add(duck(Mesh(), 0xe8c428), (.6, 1, 2.4), (0, 0, 0), (.62, .62, .1)); m.line([(-7, -6, 9), (7, -6, 9)], WHITE); return m.icon((-6, 14, 0), (26, 28))
@draws("flag_mop")
def _():
    m = Mesh().tube([(0, 0, 0), (0, 22, 0)], 1.1, 0xa87c44, 6).box((0, -1, 0), (8, 3, 4), 0x3c6490); g = np.random.default_rng(1)
    for k in range(13): x = -4.6 + k * .77; m.tube([(x, -2, g.uniform(-1, 1.4)), (x * 1.5 + g.uniform(-.8, .8), -7, g.uniform(-1, 2)), (x * 1.9 + g.uniform(-1, 1), -12 + abs(x) * .4, g.uniform(-1, 2))], 1.05, [0xc8c4b4, 0xa8a494, 0xd8d4c8, 0x8c8a70][k % 4], 5)
    return m.icon((0, 0, 30), (30, 28))
@draws("flag_pen")
def _():
    m = Mesh().lathe([(1.5, 13), (1.7, 11), (1.8, -4), (1.6, -6), (.2, -10)], [0x202c5c, 0x34489c, 0x34489c, 0xb8bcc0], 8, (3, 1, 2), (0, 0, -40)).line([(6, 10, 9), (9.6, 9, 9), (7, 5, 9)], 0xc8ccd0)
    p = curve((11.4, 11), (15, 4), (10, -3), (12, -10), (3, -12), (-6, -10), (-13, -12), n=6)
    for i, (x, y) in enumerate(p): m.dot((x, y, 0), [0xc8ccd0, 0x787c84][i % 2], 2 if i % 2 else 1, 1 if i % 2 else 2)
    m.box((-13, -11.6, 0), (5, 5, 2), GOLD); return m.icon((0, 0, 0), (31, 28))
@draws("flag_lantern")
def _():
    m = Mesh().lathe([(5, 2), (6.4, 0), (6.8, -.6)], 0x4c4840, 8, (0, 8, 0), smooth=False).lathe([(6.6, 0), (6.8, -2)], 0x4c4840, 8, (0, -8, 0), smooth=False).lathe([(4.8, 6.4), (5.2, 0), (4.8, -7.4)], 0xe07818, 8, glow=1.0, smooth=False).lathe([(0, 5), (2.4, 0), (2, -3), (0, -5)], 0xf8d860, 7, (0, -1.4, 4), glow=1.2)
    for a in range(45, 400, 90): m.tube([(6 * math.cos(math.radians(a)), 7.4, 6 * math.sin(math.radians(a))), (6.2 * math.cos(math.radians(a)), -8, 6.2 * math.sin(math.radians(a)))], .8, 0x5c584c, 5)
    m.ring((0, 12.4, 0), 4, .8, 0x5c584c, 12, 5).dot((0, 16.6, 3), RED, 2, 1); return m.icon((14, 14, 0), (22, 28))
@draws("flag_sandwich")
def _():
    m = Mesh(); tri = [(-13, -8), (13, -8), (-1, 9)]
    m.plate(tri, 3, 0xb0a070, (0, 0, 6), edge=0x6c5030).plate([(x * 1.04, y * 1.04) for x, y in tri], 1.8, 0x5c8c30, (0, 0, 3.4)).plate([(x * .98, y) for x, y in tri], 1.6, 0xc87c70, (0, 0, 1.6)).plate([(x * 1.02, y) for x, y in tri], 1, 0xd8b030, (0, 0, .2)).plate(tri, 3, 0xb0a070, (0, 0, -2), edge=0x6c5030)
    for x, y, r in ((-6, -4, 2.6), (4, -3, 2.2), (-1, 3, 1.9)): m.ball((x, y, 7.4), (r, r * .8, .8), 0x4c8c6c, 7, 4).dot((x, y, 12), 0xa8d0b0)
    return m.icon((-52, 0, 14), (30, 26))
@draws("flag_potato")
def _():
    m = framed(Mesh(), 18, 13, 0x2c4c3c, 0x8c5c2c, 2.8); m.plate([(-6, -2), (-5, 2.4), (-1, 4.4), (4.4, 3.4), (6, 0), (4, -3.6), (-2, -4)], 1.6, 0x8c6838, (0, 0, 1)).plate([(-4.8, -1.6), (-4, 1.6), (-.8, 3.2), (3.6, 2.4), (4.8, 0), (3, -2.6), (-1.6, -2.9)], 2, 0xe0cc88, (0, 0, 1.4)); m.dot((-1, 1, 9), 0xb89c58).dot((2, 0, 9), 0xb89c58).box((0, -8, 2.6), (6, 1.6, 1), 0xd8b848); return m.icon((-6, 16, 8), (31, 27))
@draws("flag_vote")
def _():
    m = Mesh().lathe([(11.4, 1), (12, 0), (12, -.8)], 0x2c4c9c, 18, rot=(90, 0, 0)).lathe([(9.8, .6), (9.8, 0)], 0xe0dcd4, 18, (0, 0, .8), (90, 0, 0)); m.line([(-5, 0, 9), (-2, -4, 9), (6, 5, 9)], 0xb01c1c, 2).line([(-5, -1, 9), (-2, -5, 9), (6, 4, 9)], 0xb01c1c, 2);
    for a in range(205, 340, 22): m.dot((10.9 * math.cos(math.radians(a)), 10.9 * math.sin(math.radians(a)), 2), 0xe8e4dc)
    for a in range(25, 160, 22): m.dot((10.9 * math.cos(math.radians(a)), 10.9 * math.sin(math.radians(a)), 2), 0xe8e4dc)
    return m.icon((-14, 16, 8), (27, 27))
@draws("flag_correction")
def _():
    m = Mesh().sheet(lambda u, v: ((u - .5) * 21, (.5 - v) * 25, 1.4 * math.sin(u * 5)), 6, 6, 0xc8c4b4).sheet(lambda u, v: ((u - .5) * 21 + 1.6, (.5 - v) * 25 - 1.6, -2), 6, 1, 0xa8a494)
    m.stamp((0, 9, 9), ["#.#.###.#.#.##", "###.##..###.#.", "###.###.###.##"], 0x28261f).box((-5, 1.4, 1), (7.6, 7, 1), 0x7c7c78)
    for y in (4, 2, 0, -2): m.line([(1.4, y, 9), (9, y, 9)], 0x6c6a60)
    for y in (-5, -7, -9.4): m.line([(-9, y, 9), (9 if y > -9 else 3, y, 9)], 0x6c6a60)
    m.line([(-9, 5, 9), (-1, -2, 9)], 0xc01818, 2).line([(-1, 5, 9), (-9, -2, 9)], 0xc01818, 2).line([(1, 2.6, 9), (9, 1.6, 9)], 0xc01818).line([(-9, -7, 9), (2, -6.4, 9)], 0xc01818); return m.icon((0, 12, 8), (28, 28))
@draws("flag_sock")
def _():
    m = Mesh(); p = curve((-2, 13), (-2, 5), (-1, -3), (3, -8), (10, -10), n=3); m.tube(p, [4, 4, 4, 4, 4, 4, 4.1, 4.4, 4.6, 4.4, 4.2, 4, 3.2], [0x9c2c38, 0xd0c8b8] * 6, 9).tube([(-2, 14, 0), (-2, 11.4, 0)], 4.5, 0x34406c, 9).ball((1, -7, 0), (4.4, 4.2, 4), 0x34406c, 8, 5).ball((11, -10, 0), (3.2, 3.6, 3.6), 0x34406c, 8, 5).stamp((3.6, -4, 9), ["##", "##"], 0xb88c60); return m.icon((8, -14, 0), (26, 28))
@draws("flag_scarecrow")
def _():
    m = Mesh(); a, b = 0x8c3428, 0x4c2c3c; p = [(-11 + i * 2.2, 6 - i * .9, 0) for i in range(8)]; m.tube(p, [4, 4.4, 4.7, 4.9, 5, 5.2, 5.4, 5.7], [a, b, a, a, b, a, a], 9).tube([(-14, 7.6, 0), (-10, 5.6, 0)], [4.4, 4.4], 0xb08c50, 8)
    for y in (2, 5): m.line([(-9, y + 2.4, 9), (4, y - 3, 9)], 0xc8a040)
    m.box((-3, 3.4, 5), (4, 4, 1.4), 0x4c7ca0, rot=(0, 0, -22)); g = np.random.default_rng(2)
    for k in range(16): t = g.uniform(-1, 1); m.tube([(4, .2, 0), (9, -2 + t * 3, t * 2), (13 + g.uniform(-2, 2), -4 + t * 7, t * 3)], [.9, .8, .3], [0xe0bc48, 0xc89c30][k % 2], 4)
    return m.icon((0, 0, -12), (31, 26))
@draws("flag_bounty")
def _():
    m = Mesh().sheet(lambda u, v: ((u - .5) * 21, (.5 - v) * 26, 1.4 * math.sin(v * 5)), 5, 8, 0xc8b480).tube([(-11, 13, 0), (11, 13, 0)], 1.4, 0xb09c68, 6).tube([(-11, -13, 0), (11, -13, 0)], 1.4, 0xb09c68, 6)
    for x, c, h in ((-5, 0xd8a880, 0x54301c), (5, 0x8ca860, 0x2c2c2c)):
        for y in (6, -6): m.stamp((x, y, 9), [".hhh.", "hoooh", "o#o#o", "ooooo", ".ooo.", "#####"], {"#": 0x3c3438, "o": c if y > 0 else 0xc89060 if x > 0 else 0xd0ccc0, "h": h})
    for x in (-5, 5):
        for y in (6, -6): m.line([(x - 3.4, y - 4, 10), (x + 3.4, y + 4, 10)], 0xc01818).line([(x - 3.4, y + 4, 10), (x + 3.4, y - 4, 10)], 0xc01818)
    return m.icon((0, 12, 6), (27, 28))
@draws("flag_silk")
def _():
    m, f = flag(lambda i, j: 0xd8b040 if j in (0, 5) else 0x8c3ca0, 10, 6, 23, 12, 0x3c2418, 2.2, .92); m.ball((-3, 6.4, 3), (2, 2, .8), 0xe8c448, 7, 4).tube([(-9, 12, 1), (-11, 7, 1), (-11, 3, 1)], .6, GOLD, 4).ball((-11, 2, 1), 1.3, GOLD, 6, 4); return m.icon((0, 8, 4), (31, 28))

# --- what turns up by the way
@draws("find_geode")
def _():
    m = Mesh().rock((0, 0, 0), (11, 9.4, 10), [0x7c7468, 0x8c8478, 0x686058], 11, .1, .4)
    m.line([(-3, 9, 10), (-1, 5, 11), (-3, 1, 11), (1, -3, 11), (0, -7, 10)], 0x9c50c8, 2).line([(1, -3, 12), (5, -4, 12)], 0xc890e8).dot((-2, 1, 12), 0xf0d8f8, 2, 1); return m.icon((8, 10, 0), (27, 25))
@draws("find_nest")
def _():
    m = nest(Mesh(), 7)
    for x, z, a in ((-3.4, 0, 20), (3, -2, -20), (1, 4, 70)): m.ball((x, 2.6, z), (3.6, 2.8, 2.8), 0xa8c8c8, 8, 5, (0, a, 0))
    return m.icon((38, 0, 0), (30, 24))
@draws("find_box")
def _():
    m = Mesh().box((0, 0, 0), (22, 13, 14), 0x4c4a34).box((0, 8, 0), (23, 3.4, 15), 0x5c5a40)
    for x in (-8, 8): m.box((x, 1, 0), (2.6, 16.6, 16), 0x3c4c48)
    m.box((0, 5, 7.4), (4, 5, 1.6), 0x7c6c30).tube(curve((-11, 9, 8), (-6, 4, 8.4), (-7, -1, 8.4), (-3, -6, 8.4), n=3), 1.1, 0x4c8c3c, 5).tube(curve((3, 10, 6), (6, 7, 8.4), (4, 2, 8.4), n=3), 1, 0x3c7c34, 5)
    for x, y in ((9.4, -2), (6, -5)): m.ball((x, y, 8), (1.8, 1.8, .9), 0xc8b8a8, 6, 4, smooth=False)
    m.dot((-13, 14, 5), 0xa0d0e0, 2, 2).dot((-9.6, 18, 5), 0xa0d0e0).dot((12, 15, 5), 0xa0d0e0, 2, 2); return m.icon((26, -26, 0), (30, 27))
@draws("find_purse")
def _():
    m = Mesh().lathe([(4.4, 5), (7, 2.4), (10, -3), (9.4, -8), (5, -10)], 0x84304c, 12, flat=.75).lathe([(4.6, 7), (4.8, 5)], GOLD, 10, flat=.75, caps=False).ball((-1.4, 8, 1), 1.6, 0xe8c848, 7, 5).ball((1.4, 8, 1), 1.6, 0xe8c848, 7, 5).ring((0, 9, 0), 6, .8, 0x5c2034, 12, 5, (0, 20, 0), 0, 180)
    m.stamp((0, -4, 12), [".#.", "#.#", ".#."], 0xe0b840); return m.icon((14, 0, -10), (25, 28))
@draws("find_pannier")
def _():
    m = Mesh().box((0, -2, 0), (19, 18, 8), 0x3c6c4c, (.94, .9)).box((0, 6, 1), (20, 6, 9.4), 0x2c5038, (.96, .8)).box((0, -6, 4.6), (12, 7, 2), 0x346044)
    for x in (-5.6, 5.6): m.box((x, 2, 5.6), (2, 12, 1.2), 0x8c5c2c).box((x, -.6, 6.4), (3, 2.4, 1), SILVER)
    m.box((0, -7, 5.8), (6, 2, .6), 0xd8dce0).tube([(-6, 9, -3), (-6, 12, -4), (6, 12, -4), (6, 9, -3)], 1, 0x28282c, 5); return m.icon((16, -26, 8), (27, 27))
@draws("find_lunch")
def _():
    m = Mesh().box((0, -3, 0), (18, 13, 9), 0xb02c24, (1, 1)).box((0, 4.4, 0), (18.6, 2, 9.6), 0xd8d4c8).tube([(-5, 5, 0), (-5, 9, 0), (5, 9, 0), (5, 5, 0)], 1.1, 0x34343a, 6)
    for x in (-5, 5): m.box((x, 3.4, 5), (2.4, 3.4, 1), SILVER)
    # what the fox has had of it already
    m.face([(-9, -9.6, 4.7), (-9, -3, 4.7), (-7, -5, 4.7), (-5.4, -4, 4.7), (-5, -7, 4.7), (-3, -7.6, 4.7), (-3, -9.6, 4.7)], 0x201410)
    m.ball((3, -3.4, 4.8), (3.2, 3, .6), 0xe0dcd0, 9, 4).stamp((3, -3.4, 12), ["#.#", "...", "###"], 0x404040); return m.icon((22, 24, 0), (28, 27))
@draws("find_jar")
def _():
    m = Mesh().lathe([(4.8, 13), (6, 11.4), (4.4, 9), (8.6, 4.6), (9.6, 0), (8, -6), (5, -9.6)], [0xb87848, 0xa86c40, 0xb87848, 0xb87848, 0xa86c40, 0x8c5434], 11, smooth=False).ball((0, 13, 0), (4.4, .7, 4.4), 0x2c1c10, 9, 4).ball((0, -9.4, 0), (13, 3.4, 9), 0x3c2c1c, 9, 4, smooth=False)
    m.line([(-9, 2, 14), (-4, .4, 14), (0, 2, 14), (5, .4, 14), (9, 2, 14)], 0xd8b070)
    for x, y in ((-6, -4), (3, -6), (7, -3), (-3, 7)): m.ball((x, y, 7), (2, 1.4, 1), 0x4c3420, 6, 4, smooth=False)
    m.tube([(-10, -9, 5), (-13, -6, 5)], [.8, .3], 0x5c8c30, 4); return m.icon((18, 0, 8), (26, 28))
@draws("find_parcel")
def _():
    m = Mesh().box((0, 0, 0), (21, 13, 16), 0xa07c4c).box((0, 0, 0), (2, 13.6, 16.6), 0xc8b890).box((0, 0, 0), (21.6, 13.6, 2), 0xc8b890)
    for k in (-1, 1): m.ring((k * 3, 7.8, 0), 2.6, .8, 0xc8b890, 8, 4, (70, 0, k * 10))
    m.box((6, 1, 8.2), (6, 5, .4), 0xe0dcd0).stamp((6, 1, 14), ["##.#", "....", "#.##"], 0x504840); return m.icon((30, -32, 0), (30, 26))

# --- from the chessboard: four things to be seen in, and a trophy from each of the eight (ids: trophy_ and Rules/Chess/Players.cs)
CREAM, BROWN = 0xe0c898, 0x6c4428
def pawn(m, col, at=(0, 0, 0), k=1.0, trim=None):
    p = Mesh().lathe([(3.2, 3), (3.4, -1), (5.6, -6), (7.6, -8), (7.6, -10.4)], col, 14).lathe([(5, 4.4), (5.4, 3.4), (4, 2.4)], trim or col, 12).ball((0, 7.4, 0), 4.6, col, 12, 8)
    return m.add(p, at, scale=k)
@draws("bell_pawn")
def _():
    m = pawn(Mesh(), 0xd8a828, trim=0xf0d060).ball((0, -11.4, 0), 2.2, 0x40342c, 8, 6)
    for s in (-1, 1): m.line([(s * 11, -4, 6), (s * 13.6, -2, 6)], 0xf0e0a0).line([(s * 11.4, -8, 6), (s * 14.4, -8, 6)], 0xf0e0a0)
    return m.icon((14, 0, 0), (28, 28))
@draws("flag_fallen")
def _():
    m = Mesh().box((0, 0, 0), (26, 15, 7), 0x7a4a26, (.96, 1)).box((-7, 8.4, 0), (4, 2, 3), GOLD).box((7, 9.4, 0), (4, 3.6, 3), GOLD)
    for x in (-6.4, 6.4): m.ball((x, 0, 3.4), (5.6, 5.6, .8), GOLD, 16, 6).ball((x, 0, 4), (4.6, 4.6, .8), WHITE, 16, 6)
    m.line([(-6.4, 0, 8), (-6.4, 4, 8)], BLACK).line([(-6.4, 0, 8), (-3.8, 1.6, 8)], BLACK).line([(6.4, 0, 8), (6.4, 4, 8)], BLACK).line([(6.4, 0, 8), (3.6, 0, 8)], BLACK)
    m.plate([(6, -1), (13.6, -7), (9.4, -12.4), (4.8, -5)], 1, RED, (0, 0, 9)); return m.icon((12, -14, 0), (31, 26))
@draws("hat_knight")
def _():
    m = Mesh().lathe([(9.4, -6), (9.8, -9), (11, -10)], 0xb8bec6, 16).lathe([(9.9, -6.4), (9.9, -8)], GOLD, 16)
    m.plate([(-6, -6), (-4.6, -1), (-2, 2.4), (-6, 1.6), (-9.6, .6), (-12, 2.4), (-11.4, 6), (-7, 9.4), (-4.4, 13), (0, 15), (5, 13), (8, 7), (8.4, 0), (7, -6)], 7, 0xd4d8dc, bevel=1.6)
    m.plate([(-1, 16), (3, 16.6), (7, 14.2), (9.4, 10.6), (10, 6), (10.4, 0), (8.6, -5), (6.8, -2), (6.4, 6), (4, 11.6)], 8.6, 0xb0282c, bevel=.8)
    m.plate([(-2.6, 13), (1, 13.6), (-1.4, 19)], 3, 0xd4d8dc, bevel=.5).dot((-4.4, 8.6, 12), BLACK, 3, 2).dot((-10.4, 4, 12), 0x504c50, 2, 1).line([(-11.4, 2, 12), (-7.4, 3, 12)], 0x504c50); return m.icon((6, 14, 0), (28, 29))
@draws("cape_board")
def _(): return hung(cape(0, 0, None, None, lambda i, j: CREAM if (i + j) % 2 else BROWN, GOLD, 1.06))

@draws("trophy_chicken")
def _():
    m = Mesh()
    for s in (-1, 1): m.plate([(s * 1, 1), (s * 5, 1), (s * 9, 13), (s * 4, 13)], 1, 0x2c50a0 if s > 0 else 0xb02828)
    m.ball((0, -5, 1), (8.8, 8.8, 1.6), 0xb07a28, 18, 6).ball((0, -5, 2), (7, 7, 1.4), 0xe0b050, 18, 6)
    m.stamp((0, -5, 9), ["..#.#..", "..###..", "##.##..", ".#####.", "..####.", "...#...", "..##..."], 0x5c3410, True); return m.icon((0, 0, 0), (26, 29))
@draws("trophy_charlie")
def _():
    m = pawn(Mesh(), 0xd8d4c4, trim=0xb8b0a0); m.stamp((3, -4, 12), ["####", "#oo#", "#oo#", "####"], {"#": 0x4c5c34, "o": 0x7c8c4c}, True).line([(-3, 10, 12), (-1, 7, 12), (-2.4, 4.6, 12)], 0x484440); return m.icon((12, 0, -8), (24, 29))
@draws("trophy_romeo")
def _():
    m = Mesh().lathe([(5, 6), (3, 1), (3.2, -3), (6, -8), (7.8, -9.4), (7.8, -11.6)], 0xd8dce0, 14).lathe([(5.4, 7.4), (5.4, 6)], GOLD, 12)
    for a in range(5): x = (a - 2) * 3.2; m.tube([(x * .8, 7, 2), (x * 1.2, 12 - abs(a - 2) * .6, 2)], [1.6, .5], GOLD, 6).ball((x * 1.2, 12.6 - abs(a - 2) * .6, 2), 1.1, WHITE, 6, 4)
    m.stamp((0, -4, 12), [".##.##.", "#######", "#######", ".#####.", "..###..", "...#..."], 0xc8203c, True); return m.icon((12, 0, 0), (24, 30))
@draws("trophy_gunthor")
def _():
    m = Mesh(); q = 4.4
    for i in range(5):
        for j in range(4):
            if i + (j % 2) * .8 < 3.4: m.box(((i - 2) * q, 0, (j - 1.5) * q), (q, 1.4, q), CREAM if (i + j) % 2 else BROWN)
    m.box((-1.6, -1.2, 0), (q * 4.2, 1.2, q * 4.2), 0x5a3418)
    for z in (-6, 6): m.tube([(-9, -1, z), (-9.6, -13, z)], 1.3, 0x5a3418, 6)
    for x, z, a in ((8.6, -4, 20), (10.4, 2, -30), (8, 6.6, 50)): m.box((x, -4, z), (4.6, 1, 1.4), 0xa87444, rot=(0, a, 40))
    return m.icon((32, -24, 8), (31, 28))
@draws("trophy_banker")
def _():
    m = framed(Mesh(), 20, 15, 0xe8e0c8, 0x8c5c28, 2.6)
    m.stamp((0, 1, 9), ["...........", "....###....", "...#...#...", "##.#...#.##", "...#...#...", "....###....", "..........."], 0xb81c1c).line([(-7, 5, 9), (7, 5, 9)], 0x807860).line([(-7, -5.4, 9), (5, -5.4, 9)], 0x807860); return m.icon((8, -16, 0), (31, 28))
@draws("trophy_lawrence")
def _():
    m = Mesh().box((0, -2, 0), (15, 18, 6), 0xa8acb4, (.9, .8)).box((0, 7.6, 0), (12, 2, 5), 0x8c9098).lathe([(2.4, 14), (2.6, 9)], 0x6c7078, 10).lathe([(3, 13.6), (3, 11.6)], GOLD, 10).box((0, -4, .1), (15.4, 8, 6.2), 0x5c3420)
    m.stamp((0, -3.4, 9), ["..#..", "..#..", "#####", "..#..", "..#..", "..#.."], GOLD); return m.icon((10, -16, 14), (25, 29))
@draws("trophy_reldo")
def _():
    m = Mesh().box((0, 0, 0), (17, 22, 5), 0x1f4c5c).box((1.2, 0, 0), (16, 20.6, 4), 0xe4dcc0).box((0, 0, 2.4), (17, 22, .8), 0x2c6474)
    for y in (-7, 7): m.box((-8.2, y, 0), (1.6, 1.4, 5.8), GOLD)
    m.stamp((0, 1, 9), ["...##....", "..####...", ".#####...", "#######..", "##.####..", "...####..", "..#####..", ".#######."], GOLD); return m.icon((14, -28, 6), (26, 29))
@draws("trophy_duck")
def _():
    m = Mesh(); mid = curve((-9, -11, 0), (-4, -4, 0), (2, 3, 0), (9, 12, 0), n=5); t = np.linspace(0, 1, len(mid)); w = [0 if q < .22 else 4.8 * math.sin(min(1, (q - .22) / .78) * math.pi * .92) ** .7 for q in t]
    up = [(p[0] - .72 * k, p[1] + .7 * k) for p, k in zip(mid, w)]; dn = [(p[0] + .72 * k, p[1] - .7 * k) for p, k in zip(mid, w)]
    for i in range(len(mid) - 1): a, b = mid[i], mid[i + 1]; m.face([(a[0], a[1], 1.4), (*up[i], 0), (*up[i + 1], 0), (b[0], b[1], 1.4)], 0xf4d850 if i % 4 else 0xd8b030).face([(a[0], a[1], 1.4), (b[0], b[1], 1.4), (*dn[i + 1], 0), (*dn[i], 0)], 0xe0b838 if i % 4 else 0xc09820)
    m.tube(mid, .8, 0xf4f0e0, 5); return m.icon((0, 0, 0), (28, 29))
