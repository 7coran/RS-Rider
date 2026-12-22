"""What a rider wears and rides: eight tiers, metals for melee and the bike, hides for ranged, cloth for magic."""
import math
import numpy as np
from render import Mesh, arc, curve
from goods import GLOW, GOLD

ALL = {}
def draws(id):
    def keep(f):
        for t in range(8): ALL[f"gear_{id}_{t}"] = lambda t=t: f(t)
        return f
    return keep

LIT = [0x96642e, 0x786c62, 0xa8a8ac, 0x545a96, 0x4e7450, 0x3f98a8, 0x98201a, 0x322a28]
TRIM = [0x6a4420, 0x4c443e, 0x74747c, 0x363c70, 0x2f4c34, 0x246474, 0x5c100c, GLOW]
HIDE = [(0xc0b8a8, 0x54381f), (0x8a5a30, 0x5a3818), (0x70462a, 0xb4b4b8), (0x3c7a34, 0x7cac54), (0x365898, 0x6c90c8), (0x94281e, 0xc85c44), (0x343238, 0x68646c), (0x2e1c1a, 0xe87020)]
CLOTH = [(0x7c6a50, 0xb8a888), (0x2c4898, 0xc8b040), (0x35323a, 0x9c2020), (0x6ca4c4, 0xe4e8ec), (0x2f7050, 0xd0a830), (0xc8bcb0, 0xb84c8c), (0x5c2c84, 0xd8b850), (0x241a28, 0xb040d8)]

@draws("weapon_melee")
def sword(t):
    m = Mesh(); c, d = LIT[t], TRIM[t]; grip = 0x4a3018 if t < 6 else 0x241814
    if t < 6: b = [(0, 20), (2.5, 15), (2.7, -4), (-2.7, -4), (-2.5, 15)]
    elif t == 6: b = [(0, 21), (3, 15), (2, 11), (4.4, 8), (2.4, 4), (4.2, 0), (2.8, -4), (-2.8, -4), (-4.2, 0), (-2.4, 4), (-4.4, 8), (-2, 11), (-3, 15)]
    else: b = [(3, 22), (4.4, 14), (3.4, 6), (3.6, -4), (-3.6, -4), (-3.4, 2), (-5.4, 4), (-3.2, 8), (-2, 15)]
    # both halves of the blade, each with its own light
    for s in (1, -1): m.face([(0, -4, 1.6), (0, b[0][1] if t < 7 else 18, 1.2 if t < 7 else 1)] + [(x, y, 0) for x, y in sorted((p for p in b if (p[0] * s > 0 or p == b[0])), key=lambda p: -p[1])], c if s < 0 else _dim(c, .72))
    if t == 7: m.line([(0, -3, 3), (.6, 4, 3), (-.4, 9, 3), (1.4, 16, 3)], GLOW)
    if t == 6: m.line([(0, -3, 3), (0, 16, 3)], 0xc84838)
    m.plate([(-6.6, -3), (6.6, -3), (7.4, -5), (5, -6.4), (-5, -6.4), (-7.4, -5)] if t < 6 else [(-8.4, 1), (-5, -3), (5, -3), (8.4, 1), (7.4, -5), (3, -7), (-3, -7), (-7.4, -5)], 2.6, d if t < 7 else 0x3c3230, bevel=.6)
    m.tube([(0, -6, 0), (0, -13, 0)], 1.4, grip, 6).ball((0, -14.4, 0), 2.1, d, 7, 4, glow=1 if t == 7 else None)
    if t in (5, 6): m.dot((0, -4.6, 5), 0xe8c838 if t == 6 else 0xe0e8f0)
    return m.icon((0, 0, -45), (30, 28))
def _dim(c, f): return (int((c >> 16) * f) << 16) | (int(((c >> 8) & 255) * f) << 8) | int((c & 255) * f)

@draws("weapon_ranged")
def bow(t):
    m = Mesh(); h, s = HIDE[t]; w = [0x8a5c2c, 0x7a5228, 0x8a744a, 0x7a7c40, 0xa86424, 0x74341c, 0x3c727c, 0x3a2c40][t]
    half = [(5.4, 0), (5, 5), (2.4, 10), (-2, 14.4)] if t < 3 else [(4.6, 0), (6.4, 5), (4, 10.4), (-2, 13.6), (-2.6, 17)] if t < 6 else [(4, 0), (7.4, 4.6), (5.4, 10.4), (-1.6, 13), (-1, 18)]
    p = curve(*[(x, -y) for x, y in reversed(half)], *half[1:], n=4); k = len(p) - 1
    m.tube([(x, y, 0) for x, y in p], [.8 + 1.1 * math.sin(math.pi * i / k) ** .7 for i in range(k + 1)], w, 7)
    m.line([(half[-1][0], half[-1][1] - .6, 0), (half[-1][0], -half[-1][1] + .6, 0)], 0xd0c8b0)
    m.tube([(half[0][0] + .1, -3.4, 0), (half[0][0] + .2, 0, 0), (half[0][0] + .1, 3.4, 0)], 2.5, h, 7)
    for y in (-1, 1):
        m.tube([(half[1][0] * 1.0, y * (half[1][1] + 1.4), 0), (half[1][0] * .92 , y * (half[1][1] + 3.4), 0)], 1.9, s if t != 0 else h, 6, glow=1.1 if t == 7 else None)
        if t >= 6: m.tube([(half[2][0], y * half[2][1], 0), (half[2][0] + 3.4, y * (half[2][1] + 2.6), 0)], [1.4, .1], s if t == 7 else h, 4)
    m.dot((half[0][0], 0, 5), s, 1, 2); return m.icon((0, 0, 45), (30, 28))

@draws("weapon_magic")
def staff(t):
    m = Mesh(); a, b = CLOTH[t]; w = [0x7a5228, 0x6a4824, 0x38303a, 0x8c98a4, 0x5c4424, 0xc0b090, 0x54406c, 0x302430][t]; y = 10
    m.tube([(0, -18, 0), (.4, -8, 0), (-.3, 0, 0), (0, y, 0)], [1.1, 1.3, 1.3, 1.5], w, 6).tube([(0, 0, 0), (0, 2, 0)], 1.9, b, 6)
    if t == 0: m.tube(curve((0, 9), (-3, 12), (-1.6, 16), (2, 15.6), (2, 12.6)), 1.4, w, 6)
    if t == 1: m.ball((0, 14, 0), 3.8, 0x3c70d0, 9, 6).lathe([(3, 11.6), (1.6, 9)], b, 8).dot((-1.2, 15.4, 6), 0xd8e8f8)
    if t == 2:
        m.ball((0, 14, 0), 2.9, 0xb81818, 8, 5)
        for k in (-1, 1): m.tube([(0, 9, 0), (k * 4.6, 12, 0), (k * 3.6, 18.6, 0)], [1.8, 1.4, .1], w, 5)
    if t == 3: m.plate(arc(6, 210, 510, 12, 0, 15) + arc(5, 500, 220, 10, .4, 16.8), 2, 0xe0e8ec, bevel=.5).ball((0, 16.4, 0), 2, 0x50a8e0, 7, 4)
    if t == 4:
        m.lathe([(0, 20), (3.2, 15), (0, 9)], 0x40c060, 6, smooth=False)
        for k in (-1, 1): m.tube([(0, 8, 1), (k * 4, 10, 1), (k * 4.6, 14, 1)], [1.6, 1.2, .3], GOLD, 5)
    if t == 5: m.ring((0, 15, 0), 5, 1.1, GOLD, 14, 5).ball((0, 15, 0), 2.6, 0xd848a0, 8, 5).dot((-.6, 16, 5), 0xf8d8ec)
    if t == 6:
        for k in (-1, 1): m.plate([(0, 9), (k * 6, 12), (k * 8, 19), (k * 3.4, 15), (0, 14)], 1.8, GOLD, bevel=.5)
        m.lathe([(0, 20.4), (2.4, 16.4), (0, 12)], 0xa050e0, 6, (0, 0, 1.4), smooth=False)
    if t == 7:
        m.ball((0, 14, 0), 4, 0xc8b8b0, 9, 6).ball((0, 14, 3), (2.2, 2.2, 1.6), 0xa030d0, 8, 4).stamp((0, 14, 6), ["#", "#"], 0x100810)
        for k, u in ((-1, 0), (1, 0), (-1, 1), (1, 1)): m.tube([(0, 9, 0), (k * (5 - u), 9 + u * 6, 0), (k * (7 - u * 3), 13 + u * 6, 0)], [1.6, 1.2, .2], 0x5c2440, 5)
    return m.icon((0, 0, -45), (31, 28))

def trunk(m, col, waist=.86, n=12, long=0):
    """Shoulders to hips, flat as a chest is."""
    return m.lathe([(4, 11.6), (7.4, 10.4), (9.4, 7), (9.2, 2.6), (9 * waist, -4), (9.6 * waist + .4, -10 - long)], col, n, flat=.62, caps=False).face([(4.2 * math.cos(a), 11.5, 2.8 * math.sin(a)) for a in np.linspace(0, 6.28, 10)[:-1]], 0x181210)
@draws("body_melee")
def platebody(t):
    m = Mesh(); c, d = LIT[t], TRIM[t]; trunk(m, c, .82)
    for k in (-1, 1):
        m.ball((k * 11, 7.4, 0), (4.6, 4.6, 5), c, 9, 6).tube([(k * 12, 6, 0), (k * 13.2, 0, 0)], [3.2, 2.9], d if t < 7 else 0x3a302e, 7)
        m.plate([(0, 0), (k * 6.6, .4), (k * 7, -4), (k * 4.6, -7.4), (0, -7.4)], 1.6, c, (k * .5, 8.4, 5.4), (-8, k * 20, 0), bevel=.8)
        if t == 6: m.tube([(k * 12, 10, 0), (k * 15, 15, 0)], [2, .1], 0xb83028, 5)
        if t == 7: m.tube([(k * 11, 10, 0), (k * 15, 13, 0), (k * 15, 17, 0)], [2, 1.4, .1], 0x4c403c, 5)
    line = d if t != 7 else GLOW
    m.lathe([(4.2, 13), (5.4, 10.2)], d if t < 7 else 0x4c403c, 10, flat=.75, caps=False).lathe([(7.4, -4.6), (9.4, -7.4)], d if t < 7 else 0x4c403c, 12, flat=.7, caps=False).lathe([(9, -7.4), (10, -11.4)], c, 12, flat=.7, caps=False)
    for k in (-1, 1): m.line([(k * 14.6, 3.6, 6), (k * 10, 3, 9), (k * 7.6, 5, 9)], line)
    m.line([(-6, -1.4, 8), (0, -2.2, 8), (6, -1.4, 8)], line).line([(0, 8, 8.6), (0, -2, 8.6)], line)
    if t == 7: m.line([(-5, 6, 9), (-3, 3, 9), (-4, 1, 9)], GLOW).line([(5, 6, 9), (3, 3, 9), (4, 1, 9)], GLOW)
    if t in (5, 6): m.dot((0, 9, 9), GOLD, 1, 1)
    return m.icon((16, -14, 0), (30, 27))
@draws("body_ranged")
def leathers(t):
    m = Mesh(); c, d = HIDE[t]; cut = 0x3c2614 if t not in (0,) else 0x6c5434; trunk(m, c, .84)
    for k in (-1, 1):
        m.tube([(k * 7.4, 9, 0), (k * 11.4, 6.4, 0), (k * 13, 1.6, 0)], [3.2, 3.4, 3.1], c, 8); m.tube([(k * 12.8, 2.4, 0), (k * 13.1, 1.2, 0)], 3.5, d if t else 0xa89878, 8)
        m.face([(0, 2, 6.6), (k * 3.6, 11, 4.4), (k * 1, 11.4, 4)], 0x20140c)
        m.line([(k * 3.8, 11, 7), (0, 2, 8)], d if t else 0x8c7c60)
    m.lathe([(8.2, -4.4), (8.3, -6.6)], cut if t < 7 else 0x181010, 12, flat=.68, caps=False).box((0, -5.4, 5.6), (3, 2.6, 1), GOLD if t > 2 else 0x9c9ca0)
    m.line([(0, 1, 8), (0, -3.4, 8)], cut)
    if t == 0:
        for x, y, r in ((-5, 1.4, 2.6), (6, -1, 2), (-4, -8.6, 1.8), (5, 6, 1.6)): m.ball((x, y, 4.4), (r, r * .8, 1.4), d, 7, 4, smooth=False)
    if t == 2:
        for x, y in ((-6, 5), (-3.4, 2), (-6, -1), (3.4, 2), (6, 5), (6, -1), (-3, -9), (3, -9), (0, -9), (-6, -9), (6, -9)): m.dot((x, y, 8), d)
    if t >= 3:
        for x, y in ((-6, 4), (-3.4, 0), (-6, -2), (6, 4), (3.4, 0), (6, -2), (-4, -9), (0, -8.4), (4, -9)): m.dot((x, y, 8), d, 2, 1)
    return m.icon((16, 12, 0), (30, 27))
@draws("body_magic")
def robe(t):
    m = Mesh(); c, d = CLOTH[t]; trunk(m, c, .9, 12, 2); glow = 1.1 if t == 7 else None
    for k in (-1, 1):
        m.tube([(k * 6.6, 9, 0), (k * 10.6, 6, 0), (k * 13.6, -1, 0), (k * 15, -6, 0)], [3, 3.3, 3.9, 4.8], c, 8, capcol=0x181018).tube([(k * 14.6, -4.8, 0), (k * 15.1, -6.6, 0)], [4.9, 5.2], d, 8, capcol=0x181018, glow=glow)
        m.sheet(lambda u, v: (k * (4.4 - 3.4 * u + v * 2.2), 11.4 - u * 9, 4.6 + 2.4 * math.sin(u * 1.5)), 4, 1, d)
    m.lathe([(8.6, -2.6), (8.7, -4.8)], d, 12, flat=.68, caps=False, glow=glow).line([(0, 1.6, 9), (0, -2, 9)], _dim(c, .5)).line([(1, -5.4, 9), (2, -11, 9)], d, 1).line([(-6, -6, 8), (-6.6, -11, 8)], _dim(c, .6)).line([(6, -6, 8), (6.4, -11, 8)], _dim(c, .6))
    if t in (1, 3, 6): 
        for x, y in ((-5, 4), (5, 3), (-4, -8.4)): m.stamp((x, y, 9), [".#.", "###", ".#."] if t == 1 else ["#"], d)
    if t == 4: m.ball((0, -3.6, 6), 1.6, 0x40d070, 6, 4)
    if t == 5: m.ball((0, 1.4, 6.6), 1.7, 0xd848a0, 6, 4)
    if t == 7: m.stamp((0, -8.6, 9), ["#...#", ".#.#.", "..#.."], d)
    return m.icon((14, 12, 0), (31, 27))

@draws("helm_melee")
def fullhelm(t):
    m = Mesh(); c, d = LIT[t], TRIM[t]
    m.lathe([(0, 12.4), (4.4, 11.4), (7.6, 8), (8.8, 3), (8.8, -3), (8, -8), (9.4, -11)], c, 12, flat=1.1, caps=False).face([(9 * math.cos(a), -10.8, 10 * math.sin(a)) for a in np.linspace(0, 6.28, 13)[:-1]], 0x181412)
    m.tube([(0, 12.6, -8), (0, 14, -2), (0, 13.4, 4), (0, 10, 8.4), (0, 4, 10.4)], [1, 1.5, 1.4, 1.1, .8], d if t < 7 else 0x4a3e3a, 5)
    # visor: a wedge to the front, a slit and holes to breathe
    for k in (-1, 1): m.face([(0, 3.4, 12), (k * 8.8, 4, 4), (k * 8, -7, 4), (0, -9, 12.4)], c)
    eye = 0x0a0808 if t != 7 else GLOW
    m.line([(-8.2, 2, 9), (-1, 1, 14)], eye).line([(1, 1, 14), (8.2, 2, 9)], eye)
    if t != 7: m.line([(-8.2, 1, 9), (-1, 0, 14)], eye).line([(1, 0, 14), (8.2, 1, 9)], eye)
    for y in (-3, -5.4): m.dot((3, y, 14), 0x0a0808).dot((-3, y, 14), 0x0a0808).dot((5, y, 14), 0x0a0808)
    m.line([(0, -1, 15), (0, -8, 15)], d)
    if t in (4, 5): m.tube(curve((0, 13, 1), (0, 19, -4), (0, 17, -14), (0, 6, -20), n=3), [1.4, 2, 2.4, 2.6, 2.6, 2.4, 2, 1.5, 1, .4], [0, 0, 0, 0, 0xc8b428, 0xb02828][t], 6)
    if t == 6:
        for k in (-1, 1): m.tube([(k * 7.4, 6, 0), (k * 11, 10, -1), (k * 10.4, 16, -2)], [2.2, 1.6, .1], 0xc0b090, 6)
    if t == 7:
        for k in (-1, 1): m.tube(curve((k * 7, 7, 0), (k * 13, 8, 0), (k * 15, 14, 0), (k * 11, 18, 0), n=3), [2.4, 2.3, 2.1, 1.9, 1.7, 1.4, 1.1, .8, .5, .1], 0x54463f, 6)
        m.line([(-5, -4, 14), (-3, -7, 14)], GLOW).line([(5, -4, 14), (3, -7, 14)], GLOW)
    return m.icon((12, 28, 0), (28, 27))
@draws("helm_ranged")
def hood(t):
    m = Mesh(); c, d = HIDE[t]
    m.lathe([(0, 13), (4, 12), (7.4, 8), (8.4, 3), (7.6, -3), (7.8, -6), (12, -11), (12.6, -13)], c, 12, flat=.95, caps=False)
    m.ball((0, 2, 4.2), (6, 7.4, 5.4), 0x150f0c, 10, 6).ring((0, 2, 6.2), 5.9, 1.3, d if t not in (0, 2) else 0x5c3c20, 14, 5, (0, 0, 0), ry=7.2, glow=1.1 if t == 7 else None)
    m.line([(0, -6, 10), (-2, -10, 12)], 0xc8b88c).line([(0, -6, 10), (2, -10, 12)], 0xc8b88c)
    if t == 0: m.ball((-6, 9, 3), (2.4, 2.4, 1.6), d, 6, 4, smooth=False).ball((7, -10, 7), (2.8, 1.6, 2), d, 6, 4, smooth=False).ball((-8, -10, 6), (2.4, 1.4, 2), d, 6, 4, smooth=False)
    if t == 2:
        for x, y in ((-8, -11), (-5, -11.6), (5, -11.6), (8, -11), (0, 11), (-4, 10), (4, 10)): m.dot((x, y, 14), d)
    if t >= 3:
        for x, y in ((-8, -10.6), (-4.6, -9), (5, -9), (8, -11), (-3, 11), (3, 11.4)): m.dot((x, y, 14), d, 2, 1)
    if t == 6:
        for k in (-1, 1): m.tube([(k * 5, 10, 0), (k * 8, 14.6, -1)], [1.7, .1], 0x8c8890, 5)
    if t == 7:
        for k in (-1, 1): m.tube([(k * 5, 10, 0), (k * 9, 13, 0), (k * 8, 17.6, 0)], [2, 1.4, .1], 0x6c5c50, 5).dot((k * 2.4, 3, 14), GLOW, 2, 1)
    return m.icon((8, 24, 0), (28, 27))
@draws("helm_magic")
def hat(t):
    m = Mesh(); c, d = CLOTH[t]; g = 1.1 if t == 7 else None; brim = 13 if t < 6 else 11
    m.lathe([(7.6, -5), (brim, -8), (brim + .4, -8.8), (7, -8)], c, 16, caps=False)
    p = [(0, -6.4, 0), (0, 0, 0), (.6, 6, 0), (3, 11, 0), (7.4, 12.6, 0)] if t in (0, 1, 2) else [(0, -6.4, 0), (0, 0, 0), (0, 6, 0), (-1.6, 12, 0), (-3, 16.4, 0)] if t < 6 else [(0, -6.4, 0), (0, 1, 0), (0, 8, 0), (0, 13, 0), (0, 18, 0)]
    m.tube(p, [7.6, 6, 4.2, 2.4, .2] if t < 6 else [7.6, 7, 6.4, 3.6, .2], c, 11).tube([(0, -7, 0), (0, -4, 0)], [8, 7.4], d, 11, glow=g)
    if t in (1, 3): 
        for x, y in ((-3, 1), (2.6, 4), (3.4, -1.4)): m.stamp((x, y, 9), [".#.", "###", ".#."], d) if t == 1 else m.dot((x, y, 9), d, 2, 2)
    if t == 2: m.stamp((0, 1, 9), ["#.#", ".#.", "#.#"], d)
    if t == 4: m.lathe([(0, 3.4), (2.2, 0), (0, -3)], 0x40d070, 6, (0, -4.6, 8), smooth=False)
    if t == 5: m.ball((0, -5, 8), 2.2, 0xd848a0, 7, 4).line([(-3, 2, 9), (0, 5, 9), (3, 2, 9)], d)
    if t == 6: m.line([(-6, -1, 9), (0, 6, 9), (6, -1, 9)], d).line([(-6, 3, 9), (0, 10, 9), (6, 3, 9)], d).ball((0, -5.4, 7.6), 1.8, 0xe0e0f0, 7, 4)
    if t == 7:
        m.ball((0, 3, 5.4), (4.6, 3.4, 2), 0xd0c0b8, 9, 6).stamp((0, 3, 12), ["##", "##", "##", "##"], 0x7818b0)
        for k in (-1, 1): m.tube([(k * 6, 2, 0), (k * 11, 4, 0), (k * 11, 11, 0)], [1.8, 1.3, .1], 0x5c2440, 5)
    return m.icon((22, 14, -6 if t < 6 else 0), (29, 27))

@draws("frame")
def frame(t):
    m = Mesh(); c = [0x9c5a2c, 0x8a7e74, 0xb8b8bc, 0x6068b0, 0x588c5c, 0x48b0c0, 0xb42820, 0x3c3230][t]; r = 1.35 + .07 * t; back, bb, seat, top, low, fork = (-14, -6), (-3, -7), (-6.4, 7), (8, 8.4), (9, 4), (14, -7)
    if t >= 6: top, low = (8, 9), (9.4, 3)
    m.tube([seat, top], r, c, 6).tube([bb, seat], r, c, 6).tube([bb, low], r * 1.2, c, 6).tube([back, bb], r * .75, c, 6).tube([back, seat], r * .75, c, 6).tube([(7.4, 10.6), (9.4, 2.4)], r * 1.25, c, 6).tube(curve((9.4, 2.4), (11.6, -3.4), fork, n=3), r * .85, TRIM[t] if t != 7 else c, 6)
    m.tube([(-6.4, 7), (-7.2, 10)], r * .8, 0x3c3838, 6).ball((*bb, 1), 2.4, TRIM[t], 8, 4, glow=1.1 if t == 7 else None).ball((*back, 0), 1.7, TRIM[t], 6, 4, glow=1 if t == 7 else None)
    if t == 0:
        for x, y in ((-3, 7.4), (3, 0), (5, 8), (-4, -1), (-9, -6)): m.dot((x, y, 5), 0x54301c, 2, 1).dot((x + 2, y, 5), 0xc88040)
    if t == 6: 
        for x, y in ((0, 9), (4, 10)): m.tube([(x, y - 1.4), (x - 1, y + 2.4)], [1.4, .1], c, 4)
    if t == 7: m.line([(-5, 7.4, 6), (6, 8.4, 6)], GLOW).line([(-2, -6, 6), (8, 3, 6)], GLOW)
    return m.icon((0, 0, 0), (32, 25))
def wheel(m, at, r, t, c, tyre=0x2c2a2c):
    w = Mesh(); deep = [1, 1, 1.1, 1.5, 1.7, 2.2, 2.8, 3][t]
    w.ring((0, 0, 0), r, 1.25, tyre, 20, 6).ring((0, 0, .2), r - 1.3 - deep * .4, deep * .8, c, 20, 6, glow=None)
    for k in range(8): a = k * math.pi / 4 + .2; w.line([(0, 0, 0), ((r - 2 - deep) * math.cos(a), (r - 2 - deep) * math.sin(a), 0)], 0xa8a8a8 if t < 7 else GLOW)
    w.ball((0, 0, .6), 1.9, TRIM[t], 8, 4)
    if t == 0:
        for a in (20, 100, 200, 290): w.dot(((r - 1.8) * math.cos(math.radians(a)), (r - 1.8) * math.sin(math.radians(a)), 4), 0x54301c, 2, 1)
    if t == 7: w.ring((0, 0, 3), r - 1.6, .6, GLOW, 20, 4, glow=1.1)
    return m.add(w, at)
@draws("wheels")
def wheels(t):
    m = Mesh(); c = [0x9c5a2c, 0x8a7e74, 0xc0c0c4, 0x6068b0, 0x588c5c, 0x48b0c0, 0xb42820, 0x4a3e3a][t]; wheel(m, (-4.6, 2.6, -6), 10, t, c); wheel(m, (4.6, -2.6, 6), 10, t, c); return m.icon((0, 24, 0), (31, 28))
@draws("drivetrain")
def drivetrain(t):
    m = Mesh(); c = [0x9c5a2c, 0x8a7e74, 0xb8b8bc, 0x6068b0, 0x588c5c, 0x48b0c0, 0xb42820, 0x4a3e3a][t]; arm = TRIM[t] if t != 7 else 0x2c2624; T = 16
    teeth = [p for i in range(T) for p in ((9.6 * math.cos(2 * math.pi * (i + d) / T), 9.6 * math.sin(2 * math.pi * (i + d) / T)) if h else (8 * math.cos(2 * math.pi * (i + d) / T), 8 * math.sin(2 * math.pi * (i + d) / T)) for d, h in ((0, 0), (.25, 1), (.5, 1), (.75, 0)))]
    holes = [[(4.9 * math.cos(a) + q * math.cos(b), 4.9 * math.sin(a) + q * math.sin(b)) for b in np.linspace(0, 6.28, 8)[:-1] for q in (1.75,)] for a in [math.pi * (.25 + k / 2) for k in range(4)]]
    m.plate(teeth, 1.6, c, holes=holes).ball((0, 0, 1.2), 2.6, arm, 8, 4)
    m.plate([(-1.3, 0), (1.3, 0), (1.1, -13), (-1.1, -13)], 1.8, arm, (0, 0, 2.6), (0, 0, 28), bevel=.3).box((6.4, -13, 5), (6.6, 2.6, 3.4), 0x34302e)
    # chain to a small cog behind
    m.ring((-15, 5, -1), 3.2, 1.3, c, 10, 5)
    for a, b in (((-15.4, 9), (-1, 10)), ((-14, 1), (-4.4, -8.6))):
        for k in range(8): m.dot((a[0] + (b[0] - a[0]) * k / 7, a[1] + (b[1] - a[1]) * k / 7, 2), 0x8c8a86 if k % 2 else 0x4c4a48, 2, 2)
    if t == 7: m.ring((0, 0, 1.2), 7.4, .5, GLOW, 18, 4, glow=1.1).dot((0, 0, 6), GLOW, 2, 2)
    if t == 0: m.dot((3, 7, 3), 0x54301c, 2, 1).dot((-7, -2, 3), 0x54301c, 1, 2).dot((7, -2, 3), 0xc88040, 1, 2)
    return m.icon((0, 0, 0), (32, 27))
