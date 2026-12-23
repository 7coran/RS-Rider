"""What falls out of foes and lies in bags: python3 loot.py OUT [names, by commas]
Writes loot/ID/ID.glb for the ids of Rules/Items.cs, eight of each kind by tier, a casket besides. All stand on y = 0, face z ahead and are blown up to about 0.35 m across, so that they can be told apart lying on a road."""
import math, sys
import numpy as np
from kit import *
import paint
from paint import TIERS
from things import ORES, rock, bone, coin, UP
import gear

rnd = np.random.default_rng
F = lambda c: 'food#' + c          # soft and matt
G = lambda c: 'gem#' + c           # wet or shiny
P_ = lambda *k: np.array(k, float)
def lay(g, s, at=(0, 0, 0), yaw=0, tip=None, k=1.0):
    """a shape turned about the upright, laid down first with tip: ((axis), degrees)"""
    m = turn(UP, yaw); m = m @ turn(*tip) if tip else m; return g.put(s, m, at, k)
def leaf(g, at, d, L, wide, mat, tint=1.0, sag=.3):
    d = unit(P_(*d)); side = np.cross(d, UP); side = unit(side) if np.linalg.norm(side) > .1 else P_(1, 0, 0); at = P_(*at); n = 7; up = np.cross(side, d)
    g.sweep([at + d * L * t + up * (math.sin(math.pi * t) * L * .10) - UP * sag * L * t * t for t in np.linspace(0, 1, n)], SQUARE(.7), [(wide * w, .006) for w in (.12, .55, .95, 1.0, .80, .42, .02)], mat, side=side, tint=tint)
def grill(g, a, b, r=.012): g.tube(a, b, r, 'light_wood', n=7)
def plate_(g, r=.17, mat='white_cloth', y=0): g.lathe([(0, y + .006), (r * .62, y + .006), (r * .70, y + .012), (r, y + .034), (r * .99, y + .040), (r * .68, y + .020), (r * .60, y + .014), (0, y + .014)], (0, 0, 0), UP, 28, 'plain#E6DDC8' if mat == 'white_cloth' else mat)
def bowl_(g, what, mat='wood', r=.15): g.lathe([(0, 0), (r * .5, 0), (r * .55, .012), (r * .86, .050), (r, .115), (r * .93, .118), (r * .80, .058), (r * .5, .026), (0, .022)], (0, 0, 0), UP, 26, mat); g.lathe([(r * .92, .090), (r * .5, .094), (0, .092)], (0, 0, 0), UP, 26, what)

def coins(t=0):
    g = Shape(); r = rnd(1)
    for i in range(5): coin(g, (-.03 + r.normal() * .004, .006 + i * .0125, r.normal() * .004), .055, np.stack([P_(1, 0, 0), P_(0, 0, 1), UP], 1))
    for i in range(3): coin(g, (.085, .006 + i * .0125, .045), .055, np.stack([P_(1, 0, 0), P_(0, 0, 1), UP], 1))
    for i in range(9): a = i * 2.4; q = .10 + .045 * r.random(); n = unit(UP + r.normal(0, .16, 3)); coin(g, (math.cos(a) * q, .010, math.sin(a) * q), .052, np.stack([P_(1, 0, 0), P_(0, 0, 1), n], 1))
    n = unit(P_(.2, .5, 1)); coin(g, (.02, .046, .085), .055, np.stack([P_(1, 0, 0), UP, n], 1)); return g
def bones(k):
    g = Shape(); r = rnd(k)
    for i, (L, yaw, y) in enumerate(((.30, 25, .02), (.30, -40, .045), (.22, 95, .07)) if k == 0 else ((.40, 20, .032), (.38, -50, .072)) if k == 1 else ((.42, 28, .034), (.40, -38, .080))): bone(g, (0, y, .0), L, turn(UP, yaw) @ turn((0, 0, 1), 4 * (-1) ** i))
    if k == 1: g.ball((.02, .115, .02), (.075, .070, .085), 'bone', n=16); [g.ball((.02 + s * .030, .118, .088), (.020, .022, .016), 'ink', n=10) for s in (-1, 1)]; g.box((.070, .030, .030), (.02, .068, .080), 'bone', bevel=.008); [g.box((.010, .018, .006), (.02 + x * .015, .058, .097), 'plain#EFE6CC', bevel=.002) for x in (-1.5, -.5, .5, 1.5)]
    if k == 2:       # a skull with horns and a row of teeth
        g.sweep([(0, .125, -.07), (0, .130, -.01), (0, .115, .07), (0, .098, .15), (0, .090, .175)], ROUND(14), [(.09, .075), (.145, .115), (.095, .080), (.072, .055), (.030, .025)], 'bone', side=(1, 0, 0))
        for s in (-1, 1): g.ball((s * .050, .142, .035), (.022, .020, .026), 'ink', n=10); g.sweep(curve([(s * .045, .165, -.03), (s * .085, .210, -.08), (s * .090, .255, -.16)], 5), ROUND(9), [.040, .028, .002], 'plain#8A7A62', side=None); g.ball((s * .016, .118, .168), (.007, .006, .008), 'ink', n=6); [g.sweep([(s * (.044 - i * .004), .092, .075 + i * .024), (s * (.044 - i * .004), .060, .080 + i * .024)], ROUND(6), [.015, .001], 'plain#EFE6CC', side=None) for i in range(4)]
    return g
def essence(t=0):
    g = Shape(); rock(g, (0, .02, 0), (.13, .15, .12), 3, 'pale_stone', 18); rock(g, (.11, 0, .06), (.07, .07, .07), 5, 'pale_stone', 14); g.sweep([(-.02, .06, .105), (.02, .11, .098), (-.02, .13, .080)], ROUND(6), [.010, .014, .004], 'slash', side=None); return g
def feather(t=0):
    g = Shape()
    for yaw, y, c in ((15, .010, 'cloth#EDE8DA'), (-35, .020, 'cloth#D8CDB6'), (70, .030, 'cloth#F5F1E6')):
        s = Shape(); s.sweep(curve([(0, 0, -.17), (.006, .006, 0), (.0, .022, .17)], 5), ROUND(6), [.007, .006, .001], 'bone', side=None); [s.plate([(0, -.10), (x * .030, -.075), (x * .040, .02), (x * .026, .11), (0, .165)][::x], .004, c, turn((1, 0, 0), 86), (0, .007, 0), .001) for x in (1, -1)]; lay(g, s, (0, y, 0), yaw)
    return g
def ore(t):
    colour, how, mat = ORES[t]; g = Shape(); r = rnd(t + 3); st = 'dark_stone' if t in (2, 7) else 'field_stone'; col = np.array(paint.lin(*colour)); n0 = 0
    for at, size, seed in (((0, .0, 0), (.145, .17, .125), 4), ((.13, 0, .07), (.075, .08, .07), 9)):
        spots, h, _ = rock(g, at, size, seed, st, 18); r.shuffle(spots); taken = []
        for p, n in spots:
            if len(taken) >= (8 if seed == 4 else 3): break
            if p[1] < .035 or n[1] < -.1 or any(np.linalg.norm(p - q) < .062 for q in taken): continue
            taken.append(p); s = r.uniform(.026, .038); B = basis(n, unit(r.normal(size=3))); c = np.clip(col * r.uniform(.8, 1.25), 0, 1)
            if how == 'lump': g.ball(p, (s * 1.25, s, s * .8), mat, n=9, m=B, rough=.08, seed=len(taken), cut=6, tint=c)
            elif how == 'scale': [g.plate([(0, -.6 * s), (.75 * s, .1 * s), (0, 1.5 * s), (-.75 * s, .1 * s)], .007, mat, B @ turn((0, 0, 1), q * 40 - 40) @ turn((1, 0, 0), 24), p + n * (.006 + q * .004), .002, tint=c * (1 - .13 * q), bulge=.005) for q in range(3)]
            else: [g.sweep([p - n * .01, p + d * L * .7, p + d * L], ROUND(6), [s * .8, s * .7, .001], mat, tint=c if mat != 'hot' else 1.0, side=None) for d, L in ((unit(n + r.normal(size=3) * .35), s * r.uniform(1.8, 2.8)) for _ in range(3))]
    return g
def bar(t):
    g = Shape(); m = TIERS[t]
    def one(at, yaw):
        s = Shape(); L, w, h = .26, .10, .055; a = lambda k, y: [(-L / 2 * k, y, -w / 2 * k), (L / 2 * k, y, -w / 2 * k), (L / 2 * k, y, w / 2 * k), (-L / 2 * k, y, w / 2 * k)]
        s.sweep([(0, 0, 0), (0, h * .92, 0), (0, h, 0)], SQUARE(.12), [(L, w), (L * .86, w * .74), (L * .83, w * .68)], m, side=(1, 0, 0)); s.box((L * .45, .004, w * .32), (0, h, 0), m, bevel=.0015, tint=.72); lay(g, s, at, yaw)
    one((0, 0, -.062), 0); one((.005, 0, .062), 2); one((0, .056, 0), 88); return g
def log(t):
    g = Shape()
    for x, y, yaw in ((-.062, .058, 0), (.062, .058, 3), (0, .160, -4)):
        s = Shape(); s.sweep([(0, 0, -.17), (.004, .003, 0), (0, 0, .17)], ROUND(12), [.118, .112, .115], f'bark{t}', side=(1, 0, 0)); [s.lathe([(.056, 0), (.050, .004), (0, .005)], (0, 0, z), (0, 0, z), 12, 'cut_wood') for z in (-.169, .169)]; s.sweep([(.05, .02, .05), (.085, .045, .075)], ROUND(8), [.034, .024], f'bark{t}', side=None); lay(g, s, (x, y, 0), yaw)
    return g
WOOD = ['C69B63', 'A87B49', 'B9A56E', 'B9764E', '8E4E33', '7E93B8', 'D8CDB2', '4B3A44']
def load(t):
    g = Shape(); r = rnd(t); m = 'wood#' + WOOD[t]
    if t in (2, 4, 6): [g.box((.085, .075, .46), (x, y + .038, r.normal() * .01), m, turn(UP, r.normal() * 2), .006, r.uniform(.85, 1.1)) for x, y in ((-.092, 0), (0, 0), (.092, 0), (-.046, .078), (.046, .078))]
    else: [g.box((.115, .024, .46), (x, y * .026 + .013, r.normal() * .012), m, turn(UP, r.normal() * 1.6), .003, r.uniform(.82, 1.12)) for y in range(5) for x in ((-.06, .06) if y < 4 else (0,))]
    top = .158 if t in (2, 4, 6) else .112; w = .142 if t in (2, 4, 6) else .122; [g.sweep([(-w, .004, z), (-w, top * .5, z), (-w * (.70 if t in (2, 4, 6) else 1), top * .92, z), (0, top + .022, z), (w * (.70 if t in (2, 4, 6) else 1), top * .92, z), (w, top * .5, z), (w, .004, z)], ROUND(7), .016, 'rope', side=(0, 0, 1)) for z in (-.13, .13)]; return g
def hide(t):
    g = Shape(); a, b = f'hide_{t}', f'hide_{t}_trim'; n = 44; s = np.linspace(0, 1, n); an = s * 2.6 * 2 * math.pi; rad = .022 + .062 * s; ring = np.stack([0 * s, .088 + np.sin(an - 1.2) * rad, np.cos(an - 1.2) * rad], 1)
    rows = [[P_(x + .006 * math.sin(v * 9), *ring[i, 1:]) for x, v in ((-.16, 0), (-.05, .3), (.05, .6), (.16, 1))] for i, v_ in enumerate(s)]; gear.cloth(_W(g), rows, 0, a, .008, None)
    tight = lambda u: .029 + .062 * (1 - ((an[-1] - 1.2 - u) % (2 * math.pi)) / an[-1])      # lies on the last turn all the way round
    for x in (-.085, .085): q = np.linspace(0, 2 * math.pi, 21)[:-1]; g.sweep([(x, .088 + math.sin(u) * tight(u), math.cos(u) * tight(u)) for u in q], SQUARE(.3), (.022, .008), b, side=(1, 0, 0), closed=True); g.box((.030, .024, .010), (x, .105, .094), 'brass', bevel=.003)
    return g
class _W:
    def __init__(self, g): self.g = g
    def add(self, at, uv, tris, mat, tint, flip, w=None): self.g.add(at, uv, tris, mat, tint, flip)

def raw(t):
    g = Shape(); red, fat = G('B4473F'), F('EAD7C0')
    def steak(poly, c=red, th=.045): s = Shape(); s.plate(poly, th, c, bevel=.012, bulge=.006); s.plate([(x * 1.07, y * 1.07) for x, y in poly], th * .72, fat, None, (0, 0, -.002), .010); lay(g, s, (0, th * .55, 0), 20, ((1, 0, 0), -90))
    oval = lambda a, b, n=18, k=0: [(math.cos(u) * a * (1 + k * math.cos(2 * u + 1)), math.sin(u) * b * (1 + k * math.sin(3 * u))) for u in np.arange(n) * 2 * math.pi / n]
    if t == 0: g.sweep([(-.10, .04, 0), (-.04, .05, 0), (.06, .06, 0), (.12, .05, 0)], ROUND(12), [.04, .09, .11, .05], G('B96A5E'), side=None); g.sweep(curve([(.11, .05, 0), (.18, .06, .05), (.17, .03, .13), (.10, .015, .17)], 5), ROUND(7), [.022, .018, .012, .004], F('D79A8E'), side=None); [g.sweep([(x, .04, z), (x + .02, .012, z * 1.9)], ROUND(7), [.036, .016], G('B96A5E'), side=None) for x in (-.05, .06) for z in (-.04, .04)]
    elif t == 1: steak(oval(.16, .115, k=.10)); lay(g, Shape().plate(oval(.035, .024), .050, 'bone', bevel=.004), (.07, .026, -.02), 0, ((1, 0, 0), -90))
    elif t == 2: r = rnd(2); [g.sweep(curve([P_(*r.normal(0, .045, 3)) * (1, .5, 1) + P_(0, .045, 0) for _ in range(4)], 4), ROUND(7), .026, G(('B5524A', 'A8443E', 'C4685C')[i % 3]), side=None) for i in range(16)]; g.box((.30, .010, .24), (0, .005, 0), 'paper', bevel=.003)
    elif t == 3: r = rnd(3); [g.box((.062, .055, .060), (math.cos(i * 2.4) * .10 * (i > 0) * r.uniform(.6, 1), .030 + .050 * (i > 5), math.sin(i * 2.4) * .10 * r.uniform(.6, 1)), (red, G('9C3A36'), fat)[i % 5 // 2], turn(unit(r.normal(size=3)), 25), .012) for i in range(9)]
    elif t == 4: g.sweep([(-.13, .07, 0), (-.06, .085, 0), (.04, .08, 0), (.11, .055, 0)], ROUND(16), [(.10, .09), (.19, .15), (.15, .13), (.07, .06)], G('C9708A'), side=(0, 0, 1)); g.lathe([(.050, 0), (.040, .006), (0, .007)], (-.127, .07, 0), (-1, 0, 0), 14, fat); bone(g, (.15, .05, 0), .12, np.eye(3)); g.ball((-.137, .07, 0), .018, 'bone', n=8)
    elif t == 5: g.sweep([(-.15, .09, 0), (-.08, .10, 0), (.02, .09, 0), (.10, .06, 0), (.13, .05, 0)], ROUND(16), [(.12, .11), (.21, .19), (.17, .15), (.07, .06), (.045, .04)], G('C0594C'), side=(0, 0, 1)); g.lathe([(.056, 0), (.046, .008), (0, .009)], (-.147, .09, 0), (-1, 0, 0), 16, fat); g.ball((-.160, .09, 0), .026, 'bone', n=10); bone(g, (.18, .045, 0), .15, turn((0, 0, 1), -6))
    elif t == 6: g.sweep(curve([(-.15, .07, -.03), (-.03, .07, .04), (.09, .045, .02), (.17, .025, -.06)], 5), ROUND(14), [.135, .115, .075, .012], 'scales#5C8240', side=None); g.lathe([(.066, 0), (.056, .008), (0, .010)], (-.150, .07, -.030), (-1, 0, -.5), 16, red); [g.sweep([(x, y, z), (x - .02, y + .055, z)], ROUND(6), [.026, .001], 'bone', side=None) for x, y, z in ((-.10, .125, .0), (-.03, .120, .035), (.04, .095, .035), (.10, .070, .012))]
    else: g.sweep([(-.15, .055, 0), (0, .075, 0), (.15, .055, 0)], SQUARE(.25), [(.20, .040), (.21, .046), (.18, .040)], G('8E2A2A'), side=(0, 0, 1)); [g.sweep(curve([(x, .05, -.13), (x, .105, -.04), (x, .10, .06), (x, .05, .16)], 4), ROUND(8), .026, 'plain#3A2A2A', side=None) for x in np.linspace(-.12, .12, 5)]
    return g
def food(t):
    g = Shape(); cooked, dark = F('9A5B33'), F('5E351F')
    if t == 0: plate_(g); [(grill(g, (-.20, .055, z), (.20, .062, z)), [g.ball((x, .058, z), (.034, .030, .032), (cooked, F('7FA046'), dark, F('C2452F'))[i % 4], n=10, rough=.08, seed=i) for i, x in enumerate(np.linspace(-.13, .13, 6))]) for z in (-.04, .045)]
    elif t == 1: plate_(g); s = Shape(); s.plate([(math.cos(u) * .11 * (1 + .1 * math.cos(2 * u)), math.sin(u) * .08) for u in np.arange(18) * math.pi / 9], .045, cooked, bevel=.012, bulge=.005); [s.box((.012, .13, .004), (x, 0, .029), dark, turn((0, 0, 1), 20), .001) for x in (-.05, 0, .05)]; lay(g, s, (0, .042, 0), 25, ((1, 0, 0), -90)); [leaf(g, (.09, .045, .06), (math.cos(a), .5, math.sin(a)), .06, .03, F('4F8A35')) for a in (0, 1.4, 2.8)]
    elif t == 2: g.lathe([(0, 0), (.115, 0), (.150, .060), (.156, .064), (.150, .070)], (0, 0, 0), UP, 26, 'iron'); g.lathe([(.158, .058), (.160, .076), (.120, .092), (.05, .104), (0, .106)], (0, 0, 0), UP, 26, F('D09A52')); [g.ball((math.cos(a) * .150, .074, math.sin(a) * .150), (.022, .014, .022), F('BE8442'), n=8) for a in np.arange(20) * math.pi / 10]; [g.box((.055, .005, .010), (math.cos(a) * .04, .104, math.sin(a) * .04), dark, turn(UP, -math.degrees(a)), .002) for a in np.arange(5) * 1.2566]
    elif t == 3: bowl_(g, F('8A4E27')); r = rnd(1); [g.ball((r.uniform(-.09, .09), .097, r.uniform(-.09, .09)), .022, F(('D9822B', 'E2C27A', '6B3A20', '5E8F3C')[i % 4]), n=8, cut=4, seed=i) for i in range(12)]; g.sweep([(.05, .10, .03), (.13, .17, .06), (.21, .23, .09)], ROUND(8), [(.03, .02), (.014, .014), (.018, .018)], 'light_wood', side=None)
    elif t == 4: g.lathe([(0, 0), (.115, 0), (.125, .018), (.118, .034), (0, .034)], (0, 0, 0), UP, 24, F('C98F4B')); r = rnd(2); [g.sweep(curve([P_(math.cos(a) * q, .045 + r.uniform(0, .03), math.sin(a) * q), P_(math.cos(a + .5) * q, .06 + r.uniform(0, .03), math.sin(a + .5) * q), P_(math.cos(a + 1) * q, .045, math.sin(a + 1) * q)], 3), ROUND(6), .020, F(('A45A62', '8C4650', 'BE747C')[i % 3]), side=None) for i, (a, q) in enumerate(zip(r.uniform(0, 6.28, 26), r.uniform(.03, .125, 26)))]; g.lathe([(.122, .076), (.126, .090), (.100, .125), (.05, .146), (0, .150)], (0, 0, 0), UP, 24, F('C98F4B')); g.lathe([(0, .078), (.120, .078)], (0, 0, 0), -UP, 24, F('E6C58E')); g.sweep([(0, .147, 0), (.0, .20, 0), (.0, .23, .0)], ROUND(7), [.022, .040, .002], 'bone', side=None)
    elif t == 5: s = Shape(); s.sweep([(-.17, 0, 0), (-.13, .0, 0), (-.05, 0, 0), (.04, 0, 0), (.09, 0, 0)], ROUND(16), [.03, .15, .185, .105, .045], F('A8632F'), side=None); bone(s, (.16, 0, 0), .18, np.eye(3)); lay(g, s, (0, .092, 0), 20, ((0, 0, 1), -6))
    elif t == 6: r = rnd(6); [lay(g, Shape().sweep(curve([(-.15, 0, 0), (-.05, .012, .01), (.05, -.006, -.008), (.15, .008, 0)], 4), SQUARE(.3), [(.045, .014), (.06, .018), (.055, .016), (.03, .010)], F(('7A3622', '6A2C1E', '8C4228')[i % 3]), side=(0, 0, 1)), (r.normal() * .012, .016 + i * .018, r.normal() * .02), i * 37 - 60) for i in range(6)]
    else: plate_(g, .18, 'iron'); g.sweep([(-.13, .055, 0), (0, .078, 0), (.13, .055, 0)], SQUARE(.25), [(.16, .040), (.17, .046), (.14, .040)], F('4A231A'), side=(0, 0, 1)); [g.sweep(curve([(x, .05, -.10), (x, .100, -.03), (x, .098, .05), (x, .06, .13)], 4), ROUND(8), .022, 'bone', side=None) for x in np.linspace(-.10, .10, 5)]; [g.ball((x, .108, z), (.030, .008, .022), 'hot', n=8) for x, z in ((-.05, .02), (.05, -.03), (.0, .05))]
    return g
FISH = ['E79A86', '7D8F6A', 'E0836A', 'B5402F', '5E7894', '8A7B6A', '6F7F8C', '4C5968']
def swimmer(g, colour, belly, L=.36, high=.10, wide=.055, y=.06, tail=.07, fin=.05, nose=0.0, spots=None):
    x = np.array([-.50, -.44, -.30, -.10, .12, .30, .40]) * L; k = np.array([.16, .52, .90, 1.0, .72, .34, .22]); g.sweep([(a, y, 0) for a in x], ROUND(14), [(high * q, wide * q) for q in k], colour, side=(0, 1, 0)); g.sweep([(a, y - high * .16 * q, 0) for a, q in zip(x, k)], ROUND(14), [(high * q * .72, wide * q * 1.03) for q in k], belly, side=(0, 1, 0))
    e = .38 * L; g.plate([(0, -.010), (tail, -tail * .95), (tail * .66, 0), (tail, tail * .95), (0, .010)], .008, colour, None, (e, y, 0), .002, tint=.8); g.plate([(-.18 * L, 0), (.12 * L, 0), (.06 * L, fin * .55), (-.06 * L, fin)], .007, colour, None, (0, y + high * .44, 0), .002, tint=.8)
    for s in (-1, 1): g.ball((-.385 * L, y + high * .12, s * wide * .33), (.0095, .0095, .007), 'plain#F2EEDC', n=8); g.ball((-.388 * L, y + high * .12, s * wide * .40), (.0055, .0055, .005), 'ink', n=6); g.plate([(0, 0), (.05, -.012), (.045, -.030), (.0, -.016)], .005, colour, turn(UP, -s * 28), (-.20 * L, y - .005, s * wide * .47), .001, tint=.8)
    if spots: r = rnd(3); [g.ball((r.uniform(-.3, .25) * L, y + high * r.uniform(.05, .3), s * wide * .33), (.007, .007, .010), spots, n=6) for s in (-1, 1) for _ in range(8)]
    if nose: g.sweep([(-.48 * L, y + .004, 0), (-.48 * L - nose, y + .012, 0)], ROUND(8), [(.022, .016), (.002, .002)], colour, side=(0, 1, 0))
def fish(t, cooked=False):
    g = Shape(); K = (lambda c: F('%02X%02X%02X' % tuple(int(int(c[i:i + 2], 16) * a + b) for i, (a, b) in zip((0, 2, 4), ((.45, 92), (.45, 42), (.40, 12)))))) if cooked else G; c = K(FISH[t]); pale = K('D9D3C0'); y0 = .030 if cooked else 0
    if cooked: plate_(g, .20)
    if t == 0:
        for i in range(5): s = Shape(); a = np.linspace(-.6, 2.7, 9); s.sweep([(math.cos(u) * .045, math.sin(u) * .045, 0) for u in a], ROUND(9), [.012, .024, .032, .034, .032, .028, .022, .016, .010], c if not cooked else F('E8875A'), side=(0, 0, 1)); s.plate([(0, 0), (.03, .012), (.034, -.008)], .006, c if not cooked else F('D8703F'), turn((0, 0, 1), -60), (.036, -.03, 0), .001); [s.tube((-.040, .02, 0), (-.085, .05 + .02 * q, .01 * q), .0025, 'ink', n=4) for q in (-1, 1)]; lay(g, s, (math.cos(i * 1.257) * .075, .020 + y0, math.sin(i * 1.257) * .075), i * 72, ((1, 0, 0), 82))
    elif t == 3:     # a lobster, boiled or not
        col = G('C23A22') if cooked else G('34506E'); y = .045 + y0; g.sweep([(-.09, y, 0), (-.03, y + .006, 0), (.03, y, 0)], ROUND(14), [(.05, .045), (.085, .070), (.065, .055)], col, side=(0, 0, 1)); [g.lathe([(0, -.013), (.034 - i * .003, -.013), (.037 - i * .003, 0), (.030 - i * .003, .014), (0, .015)], (.045 + i * .025, y - .004 * i, 0), (1, 0, 0), 14, col, tint=1 - .06 * (i % 2)) for i in range(5)]; [g.plate([(0, -.010), (.05, -.020), (.058, 0), (.05, .020), (0, .010)], .008, col, turn(UP, q) @ turn((1, 0, 0), 90), (.165, y - .02, 0), .002) for q in (-35, 0, 35)]
        for s in (-1, 1): g.sweep(curve([(-.07, y, s * .03), (-.10, y + .01, s * .10), (-.16, y, s * .10)], 4), ROUND(8), [.020, .018, .022], col, side=None); g.ball((-.195, y, s * .095), (.045, .020, .030), col, n=12); g.sweep([(-.22, y, s * .108), (-.265, y, s * .095)], ROUND(7), [.026, .003], col, side=None); g.sweep([(-.215, y, s * .076), (-.25, y, s * .082)], ROUND(7), [.018, .002], col, side=None); [g.sweep(curve([(x, y - .01, s * .03), (x + .01, y + .015, s * .075), (x + .015, .004 + y0, s * .115)], 3), ROUND(6), [.010, .009, .003], col, side=None) for x in (-.05, -.02, .01)]; g.ball((-.118, y + .018, s * .016), .007, 'ink', n=6); g.sweep(curve([(-.115, y + .012, s * .01), (-.18, y + .06, s * .04), (-.13, y + .07, s * .13)], 4), ROUND(5), [.005, .004, .002], col, side=None)
    elif t == 7:     # a ray, wings out
        y = .030 + y0; L = [(-.13, 0), (-.10, .05), (-.02, .20), (.03, .195), (.06, .09), (.10, .03), (.11, 0)]; s = Shape(); s.plate([(a, b) for a, b in L] + [(a, -b) for a, b in L[-2:0:-1]], .022, c, bevel=.008, bulge=.022); s.plate([(a * .96, b * .96) for a, b in L] + [(a * .96, -b * .96) for a, b in L[-2:0:-1]], .012, pale, None, (0, 0, -.009), .003); g.put(s, turn((1, 0, 0), -90), (0, y, 0)); g.sweep(curve([(.09, y, 0), (.18, y + .01, .02), (.27, y - .01, -.02)], 5), ROUND(7), [.022, .012, .002], c, side=None); [g.sweep([(-.115, y, q * .030), (-.165, y - .004, q * .034)], SQUARE(.5), [(.020, .010), (.010, .006)], c, side=UP) for q in (-1, 1)]; [g.ball((-.095, y + .026, q * .045), .009, 'ink', n=6) for q in (-1, 1)]
    else:
        k = {1: dict(high=.095, spots=K('4B4636')), 2: dict(L=.40, high=.115), 4: dict(L=.36, high=.085, nose=.15, fin=.09), 5: dict(L=.34, high=.13, wide=.12, tail=.05), 6: dict(L=.42, high=.12, wide=.085, fin=.10, tail=.095)}[t]; s = Shape(); swimmer(s, c, pale, **k); s_ = Shape(); s_.put(s, None, (0, -.06, 0)); lay(g, s_, (.02 if t != 4 else .06, k.get('wide', .055) * .55 + y0 + .006, 0), 14, ((1, 0, 0), -74)) if cooked or t != 6 else g.put(s, turn(UP, 14), (0, .005, 0))
    if cooked: [g.lathe([(0, -.005), (.034, -.005), (.036, 0), (.034, .005), (0, .005)], (.10 - .03 * i, .046 + .006 * i, .115), unit(P_(.1, 1, .4)), 16, F('EDD24A')) for i in range(2)]; [leaf(g, (-.12, .045, .10), (math.cos(a), .45, math.sin(a)), .06, .028, F('4F8A35')) for a in (0, 1.2, 2.4)]
    return g
HERB = ['6E9A3C', '4C8A4E', '8FA63A', 'B08A3A', '3F9A7A', 'B24A3C', '5A7FB0', '8A5AB0']
def herb(t):
    g = Shape(); r = rnd(t + 20); c = F(HERB[t]); n = 9 + t % 3 * 2
    for i in range(n):
        a = (i / (n - 1) - .5) * 1.5; d = P_(math.sin(a) * .8, .10 + .30 * r.random(), math.cos(a)); base = P_(math.sin(a) * .02, .025 + .012 * (i % 3), -.13); tip = base + unit(d) * r.uniform(.20, .30); g.sweep(curve([base, (base + tip) / 2 + UP * .02, tip], 3), ROUND(5), [.009, .007, .004], F('6B7F3A'), side=None)
        for u in (.45, .65, .85, 1.0):
            p = base + (tip - base) * u
            for s in ((-1, 1) if u < 1 else (0,)): q = unit(d) + np.cross(unit(d), UP) * s * 1.1; leaf(g, p, q, (.07, .055, .085, .065)[t % 4], (.030, .042, .020, .034)[t % 4], c, r.uniform(.75, 1.15), .25)
        if t in (4, 5, 7) and i % 2: g.ball(tip + UP * .008, (.016, .013, .016), F(('F2EFE0', 'E8622C', 'F0C04A')[(4, 5, 7).index(t)]), n=8, rough=.15, seed=i)
    g.sweep([(math.cos(a) * .034, .034 + math.sin(a) * .030, -.10) for a in np.arange(12) * math.pi / 6], ROUND(7), .014, 'rope', side=(0, 0, 1), closed=True); return g
BREW = ['E6D24A', '58B8D8', 'B02A5E', 'F07A28', '3C2418', '6FC23E', 'E8E8F4', '9A3AE0']
def potion(t):
    g = Shape(); c = G(BREW[t]); glass, k = 'plain#BFD6D2', t % 4
    body = [[(.0, 0), (.085, 0), (.105, .030), (.105, .085), (.080, .130), (.034, .165)], [(0, 0), (.070, 0), (.076, .012), (.076, .155), (.066, .176), (.034, .190)], [(0, 0), (.112, 0), (.118, .012), (.050, .150), (.034, .175)], [(0, 0), (.050, 0), (.088, .030), (.104, .075), (.088, .120), (.040, .150), (.034, .165)]][k]; top = body[-1][1]; g.lathe(body, (0, 0, 0), UP, 24, c)
    g.lathe([(.034, top), (.030, top + .012), (.030, top + .045), (.042, top + .050), (.042, top + .060), (.028, top + .062)], (0, 0, 0), UP, 18, glass); g.lathe([(.027, top + .056), (.030, top + .086), (.026, top + .092), (0, top + .092)], (0, 0, 0), UP, 14, F('B98A55'))
    if t < 4: a = np.linspace(-50, 50, 9); r_ = (.107, .078, .098, .1065)[k]; y = (.055, .085, .045, .075)[k]; gear.shell(g, [[P_(math.sin(math.radians(q)) * rr, yy, math.cos(math.radians(q)) * rr) for q in a] for yy, rr in ((y - .026, r_ + (.010 if k == 2 else 0)), (y + .026, r_ - (.010 if k == 2 else 0)))], 'paper', .002, closed=False); g.box((.060, .012, .002), (0, y + .004, r_ + .002), c, bevel=.0005)
    else: g.sweep([(math.cos(a) * .037, top + .006, math.sin(a) * .037) for a in np.arange(16) * math.pi / 8], ROUND(6), .010, 'gilt', side=UP, closed=True); s = Shape(); s.plate([(-.022, -.03), (.022, -.03), (.022, .016), (0, .032), (-.022, .016)], .004, 'gilt' if t > 5 else 'paper', bevel=.001); g.put(s, turn((1, 0, 0), -16), (.0, top - .035, (.066, .078, .062, .080)[k] + .012)); g.tube((0, top + .004, .038), (0, top - .010, (.066, .078, .062, .080)[k] + .010), .003, 'rope', n=5)
    if t == 7: [g.ball((math.cos(a) * .10, .07 + .02 * math.sin(3 * a), math.sin(a) * .10), .008, 'curse', n=6) for a in np.arange(7) * .9]
    return g
RUNE = ['DDEBF2', '9A6B3A', 'F0702A', 'E8C23A', '4FBF4A', 'EDEDED', 'D8262E', 'C04AF0']
def rune(t):
    g = Shape(); r = rnd(40 + t); n = 14; edge = [(math.cos(a) * .145 * r.uniform(.93, 1.05), math.sin(a) * .16 * r.uniform(.93, 1.05)) for a in np.arange(n) * 2 * math.pi / n]; s = Shape(); s.plate(edge, .075, 'stone#8C8B88' if t != 5 else 'stone#5E5D60', bevel=.022, bulge=.008); m = G(RUNE[t]); z = .046
    L = lambda pts, w=.022: s.sweep([(x * .1, y * .1, z) for x, y in pts], SQUARE(.3), (w, .010), m, side=None)
    ring = lambda q, a0=0, a1=360, k=16, cx=0, cy=0: [(cx + math.sin(math.radians(a)) * q, cy + math.cos(math.radians(a)) * q) for a in np.linspace(a0, a1, k)]
    if t == 0: [L([(-.8, y), (.35, y)] + ring(.28, 180, -60, 8, .35, y + .28)) for y in (-.35, .30)]; L([(-.5, -.75), (.5, -.75)])
    elif t == 1: L([(-.8, -.55), (0, .85), (.8, -.55), (-.8, -.55)]); L([(-.42, .08), (.42, .08)])
    elif t == 2: L([(0, -.85), (-.6, -.45), (-.5, .15), (-.15, -.1), (0, .95), (.32, .2), (.55, .45), (.65, -.4), (0, -.85)])
    elif t == 3: [L([(0, 0), (math.sin(a) * .95, math.cos(a) * .95)]) for a in np.arange(8) * math.pi / 4]; s.ball((0, 0, z), (.026, .026, .012), m, n=12)
    elif t == 4: L([(0, -.95), (0, .1)]); L([(0, .95), (-.55, .45), (-.55, -.05), (0, -.4), (.55, -.05), (.55, .45), (0, .95)]); L([(0, -.1), (-.3, .3)]); L([(0, .1), (.3, .45)])
    elif t == 5: s.ball((0, .022, z), (.060, .056, .014), m, n=16); s.box((.062, .038, .018), (0, -.040, z), m, bevel=.005); [s.ball((q * .024, .018, z + .011), (.016, .018, .008), 'ink', n=9) for q in (-1, 1)]; [s.box((.005, .024, .004), (q * .012, -.048, z + .009), 'ink', bevel=.001) for q in (-1, 0, 1)]
    elif t == 6: s.plate([(math.sin(a) * .052, -.030 + math.cos(a) * -.052) for a in np.linspace(-2.3, 2.3, 13)] + [(0, .095)], .014, m, None, (0, 0, z), .004)
    else: L(ring(.85, 0, 360, 22)); [L([(math.sin(a) * .85, math.cos(a) * .85), (math.sin(a + 2.513) * .85, math.cos(a + 2.513) * .85)], .014) for a in np.arange(5) * 1.2566]
    g.put(s, turn((1, 0, 0), -18), (0, .155, 0)); return g
def arrow(t):
    g = Shape()
    for i in range(7):
        s = gear.arrow(); s.mat = [TIERS[t] if m == 'tier' else m for m in s.mat]; a = i * 1.05; q = .015 * (i > 0); lay(g, s, (math.cos(a) * q, .034 + math.sin(a) * q, 0), math.sin(a * 2) * 3, ((1, 0, 0), 90))
    for z in (-.06, .06): g.sweep([(math.cos(a) * .0205, .034 + math.sin(a) * .0205, z) for a in np.arange(12) * math.pi / 6], ROUND(7), .010, 'leather', side=(0, 0, 1), closed=True)
    return g
def crop(t, k=1.0):
    g = Shape(); r = rnd(60 + t); green = F('4F8A35')
    if t == 0: [g.ball((math.cos(a) * q, .048 + y, math.sin(a) * q), (.075, .050, .058), F('B98B52'), n=14, rough=.07, seed=i, m=turn(UP, i * 70), tint=r.uniform(.85, 1.1)) for i, (a, q, y) in enumerate(((0, .08, 0), (2.1, .08, 0), (4.2, .08, 0), (1, .01, .075)))]
    elif t == 1:
        for a, q in ((0, .085), (2.1, .085), (4.2, .085)): p = P_(math.cos(a) * q, 0, math.sin(a) * q); g.lathe([(0, 0), (.03, .004), (.066, .035), (.070, .062), (.050, .096), (.016, .120), (.010, .150), (0, .152)], p, unit(UP + r.normal(0, .12, 3)), 16, F('C98A3E')); [g.sweep([p + P_(math.cos(b) * .02, .004, math.sin(b) * .02), p + P_(math.cos(b) * .05, -.0, math.sin(b) * .05)], ROUND(4), [.003, .001], F('E8DCB8'), side=None) for b in np.arange(6)]
    elif t == 2: g.ball((0, .12, 0), (.115, .112, .115), F('9CC46A'), n=20, rough=.03); [g.sweep(curve([P_(math.cos(a) * .045, .010, math.sin(a) * .045), P_(math.cos(a) * w, .07, math.sin(a) * w), P_(math.cos(a) * w * .96, .15 + h, math.sin(a) * w * .96), P_(math.cos(a) * (w * (.5 if w < .14 else 1.15)), .22 + h, math.sin(a) * (w * (.5 if w < .14 else 1.15)))], 4), SQUARE(.6), [(.05, .010), (.11, .010), (.13, .010), (.05, .006)], F(c), side=P_(-math.sin(a), 0, math.cos(a))) for a, w, h, c in [(i * 1.047, .125, .015, '86B45A') for i in range(6)] + [(i * 1.047 + .5, .148, -.03, '5F9440') for i in range(6)]]
    elif t == 3:
        for yaw, y in ((20, .040), (-32, .095)):
            s = Shape(); s.sweep([(-.13, 0, 0), (-.06, 0, 0), (.06, 0, 0), (.15, 0, 0)], ROUND(12), [.050, .066, .060, .012], F('E2B83A'), side=None); [s.ball((-.10 + i * .0215, math.sin(a) * rr, math.cos(a) * rr), (.0115, .0095, .0095), F('F2CE52'), n=6) for i in range(11) for rr in (float(np.interp(i, [0, 3, 7, 10], [.029, .033, .030, .014])),) for a in np.arange(10) * math.pi / 5 + i * .3]; [leaf(s, (-.14, math.sin(a) * .02, math.cos(a) * .02), (1, math.sin(a) * .45, math.cos(a) * .45), .15, .055, F('86AE4C'), 1, -.0) for a in np.arange(4) * 1.57 + .4]; lay(g, s, (0, y, 0), yaw)
    elif t == 4:
        for i, (x, z, y) in enumerate(((-.075, -.03, 0), (.075, -.03, 0), (0, .085, 0), (0, .01, .085))): p = P_(x, y, z); g.lathe([(0, .0), (.020, .010), (.050, .058), (.052, .082), (.034, .100), (0, .103)], p, UP, 16, G('D42F35')); [g.ball(p + P_(math.cos(a) * rr, yy, math.sin(a) * rr), .004, F('F2D27A'), n=5) for yy, rr in ((.030, .031), (.052, .046), (.076, .051)) for a in np.arange(6) * 1.047 + yy * 40]; [leaf(g, p + UP * .100, (math.cos(a), .15, math.sin(a)), .045, .018, green) for a in np.arange(5) * 1.2566]
    elif t == 5: g.ball((0, .125, 0), (.165, .125, .125), F('3F7F35'), n=26); [g.sweep([P_(math.cos(u) * .1665, .125 + math.sin(u) * .1265 * math.sin(a), math.sin(u) * .1265 * math.cos(a)) for u in np.linspace(.15, 2.99, 14)], SQUARE(.5), [(.018 + .010 * math.sin(i * 2.1), .004) for i in range(14)], F('9CC25C'), side=None) for a in np.arange(9) * 2 * math.pi / 9]; g.sweep([(.160, .125, 0), (.185, .14, 0), (.195, .165, 0)], ROUND(6), [.016, .012, .008], F('7A6A3A'), side=None)
    elif t == 6: [leaf(g, (math.cos(a) * .02, .02, -.12), (math.sin(b), .35 + .5 * r.random(), 1.0), r.uniform(.24, .34), .020, F(('6E9A4C', '8AB05A', '557F3C')[i % 3]), 1, .45) for i, (a, b) in enumerate(zip(r.uniform(0, 6.28, 26), r.uniform(-.6, .6, 26)))]; [g.sweep([(math.cos(a) * .04, .035 + math.sin(a) * .034, -.08) for a in np.arange(12) * math.pi / 6], ROUND(7), .014, 'rope', side=(0, 0, 1), closed=True)]
    else: [(g.sweep(curve([P_(math.cos(a) * .03, .10, math.sin(a) * .03), P_(math.cos(a) * .11, .085, math.sin(a) * .11), P_(math.cos(a) * .15, .035, math.sin(a) * .15), P_(math.cos(a) * .20, .030, math.sin(a) * .20)], 4), ROUND(10), [.030, .055, .040, .002], G(('C41E1E', 'E0521C')[i % 2]), side=None), g.sweep([P_(0, .125, 0), P_(math.cos(a) * .035, .100, math.sin(a) * .035)], ROUND(6), [.010, .030], green, side=None)) for i, a in enumerate(np.arange(6) * 1.047)]; g.ball((0, .128, 0), .014, green, n=8)
    return g
def seed(t):
    g = Shape(); col = ['B98B52', 'C98A3E', '86B45A', 'F2CE52', 'D42F35', '3F7F35', '8AB05A', 'E0521C'][t]; r = rnd(t); g.lathe([(0, 0), (.070, .0), (.100, .030), (.098, .080), (.060, .125), (.034, .140), (.052, .165), (.060, .175), (.046, .172), (.026, .145), (0, .143)], (0, 0, 0), UP, 20, 'cloth#B99A6A'); g.sweep([(math.cos(a) * .040, .140, math.sin(a) * .040) for a in np.arange(14) * math.pi / 7], ROUND(7), .014, 'cloth#' + col, side=UP, closed=True); s = Shape(); s.plate([(math.cos(a) * .040, math.sin(a) * .040) for a in np.arange(16) * math.pi / 8], .006, 'cloth#' + col, bevel=.002); g.put(s, turn((1, 0, 0), 8), (0, .062, .101)); [g.ball((.05 + r.uniform(-.06, .11), .008, .10 + r.uniform(-.02, .08)), (.014, .007, .009), F(col), n=7, m=turn(UP, r.uniform(0, 180))) for _ in range(11)]; return g
def pie(t):
    g = Shape(); green = F('4F8A35'); r = rnd(t)
    if t == 0: plate_(g); g.sweep([(-.12, .062, 0), (-.06, .066, 0), (.06, .066, 0), (.12, .062, 0)], ROUND(16), [(.05, .04), (.12, .080), (.12, .080), (.05, .04)], F('A8763E'), side=(0, 0, 1)); g.sweep([(-.075, .100, 0), (0, .108, 0), (.075, .100, 0)], ROUND(10), [(.02, .02), (.055, .030), (.02, .02)], F('F0DFA8'), side=(0, 0, 1)); g.box((.036, .020, .030), (.005, .126, 0), F('F5DB6A'), turn(UP, 18), .004); [g.ball((r.uniform(-.05, .05), .124, r.uniform(-.018, .018)), .005, green, n=5) for _ in range(9)]
    elif t in (1, 3, 6, 7):
        c, bits = {1: ('C58A3A', ('EAD9A8', 'D9B468')), 3: ('EBD27A', ('F2C43A', 'D9822B')), 6: ('6F9A45', ('9CC46A', 'C8D88A')), 7: ('B5321C', ('E0521C', '3A1410'))}[t]; bowl_(g, F(c), ('plain#C9BBA0', 'wood', 'plain#A7B79C', 'iron')[(1, 3, 6, 7).index(t)])
        [g.ball((math.cos(a) * q, .096, math.sin(a) * q), (.020, .009, .020), F(bits[i % 2]), n=8, seed=i, rough=.1) for i, (a, q) in enumerate(zip(np.arange(14) * 2.4, np.sqrt(np.linspace(.02, 1, 14)) * .11))]
        if t == 1: [g.sweep([(math.cos(a) * .035 + .02, .100, math.sin(a) * .035) for a in np.arange(12) * math.pi / 6], ROUND(5), .008, F('F0E4C0'), side=UP, closed=True)]
        if t == 7: [g.sweep(curve([(x, .09, z), (x * 1.4, .14, z * 1.4), (x * 2.0, .15, z * 2.2)], 3), ROUND(8), [.030, .024, .002], G('C41E1E'), side=None) for x, z in ((.05, .02), (-.05, .03), (.0, -.05))]; [g.ball((math.cos(a) * .06, .100, math.sin(a) * .06), .012, 'hot', n=8) for a in (1, 3.2, 5)]
        if t in (3, 6): [leaf(g, (0, .10, 0), (math.cos(a), .4, math.sin(a)), .055, .026, green) for a in (0, 2.1, 4.2)]
    elif t == 2: plate_(g); [(g.sweep([(-.055, .054 + y, z), (0, .056 + y, z), (.055, .054 + y, z)], ROUND(12), [(.035, .030), (.060, .052), (.035, .030)], F('8FB25A'), side=(0, 0, 1)), g.sweep([(-.03, .080 + y, z), (.03, .080 + y, z)], ROUND(6), .008, F('B9D27E'), side=None)) for z, y in ((-.062, 0), (0, 0), (.062, 0), (-.031, .047), (.031, .047))]
    elif t == 4: g.lathe([(0, 0), (.120, 0), (.150, .045), (.156, .048), (.148, .052), (.130, .030), (0, .030)], (0, 0, 0), UP, 28, F('CB944E')); g.lathe([(.140, .036), (.10, .042), (0, .044)], (0, 0, 0), UP, 28, F('F3E3B4')); [g.lathe([(.030, 0), (.028, .014), (.012, .040), (0, .046)], (math.cos(a) * q, .038, math.sin(a) * q), UP, 12, G('D42F35')) for a, q in [(0, 0)] + [(i * 1.047, .062) for i in range(6)] + [(i * .571, .112) for i in range(11)]]
    else: plate_(g); s = Shape(); a = np.linspace(-1.25, 1.25, 15); s.plate([(math.sin(u) * .15, .15 - math.cos(u) * .15 - .02) for u in a] + [(0, .15)], .040, G('E0464E'), bevel=.004); s.sweep([(math.sin(u) * .154, .15 - math.cos(u) * .154 - .02, 0) for u in a], SQUARE(.2), (.046, .016), F('3F7F35'), side=(0, 0, 1)); s.sweep([(math.sin(u) * .143, .15 - math.cos(u) * .143 - .02, 0) for u in a], SQUARE(.2), (.043, .010), F('E8EEC2'), side=(0, 0, 1)); [s.ball((x, y, z * .021), (.005, .009, .003), 'ink', n=6) for z in (-1, 1) for x, y in ((-.05, .05), (0, .035), (.05, .05), (-.025, .085), (.025, .085))]; [s.box((.010, .14, .003), (x, .06, .0225), F('8E2A2A'), turn((0, 0, 1), 18), .001) for x in (-.03, .03)]; lay(g, s, (0, .042, .05), 0, ((1, 0, 0), -90))
    return g
def scroll(t):
    g = Shape(); c = ('4F9A45', '3A78C0', '8A3AB0', 'D8A82A')[t]; g.sweep([(-.16, .045, 0), (.16, .045, 0)], ROUND(16), .080, 'paper', side=UP, ends=False); [g.lathe([(.040, 0), (.030, .001), (.030, .003), (.020, .001), (.020, .003), (.010, .001), (0, .001)], (s * .160, .045, 0), (s, 0, 0), 16, 'paper', tint=.8) for s in (-1, 1)]; gear.shell(g, [[P_(x, y, z) for x in np.linspace(-.158, .158, 5)] for y, z in ((.006, .015), (.005, .060), (.007, .095), (.018, .115))], 'paper', .003, closed=False)
    g.sweep([(0, .045 + math.sin(a) * .043, math.cos(a) * .043) for a in np.arange(18) * math.pi / 9], SQUARE(.2), (.030, .006), 'cloth#' + c, side=(1, 0, 0), closed=True); g.lathe([(.026, -.004), (.028, .004), (.018, .008), (0, .007)], (0, .060, .042), unit(P_(0, .4, 1)), 16, 'wax#' + ('A82A24' if t != 2 else 'D8A82A')); [g.sweep([(s * .008, .050, .046), (s * .022, .020, .060), (s * .026, .010, .085)], SQUARE(.2), [(.016, .003)] * 3, 'cloth#' + c, side=(1, 0, 0)) for s in (-1, 1)]
    if t == 3: [g.lathe([(.038, 0), (.046, .006), (.040, .018), (.016, .024), (0, .034)], (s * .160, .045, 0), (s, 0, 0), 14, 'gilt') for s in (-1, 1)]
    return g
def casket(t=0):
    g = Shape(); w, d, h = .30, .19, .12; g.box((w, h, d), (0, h / 2, 0), 'dark_wood', bevel=.008); q = np.linspace(0, math.pi, 13); s = Shape(); s.plate([(math.cos(a) * d / 2, math.sin(a) * .075) for a in q], w, 'dark_wood', bevel=.006); g.put(s, turn(UP, 90), (0, h + .002, 0))
    for x in (-.115, 0, .115): g.sweep([(x, .002, d / 2 + .003), (x, h, d / 2 + .003)] + [(x, h + math.sin(a) * .080, math.cos(a) * (d / 2 + .004)) for a in q[1:-1]] + [(x, h, -d / 2 - .003), (x, .002, -d / 2 - .003)], SQUARE(.2), (.026, .006), 'gilt', side=(1, 0, 0)); [g.rivet((x, y, d / 2 + .006), (0, 0, 1), .006, 'gilt') for y in (.03, .09)] if x else None
    [g.ball((x * w / 2, .004, z * d / 2), (.022, .018, .022), 'gilt', n=10) for x in (-1, 1) for z in (-1, 1)]; g.box((.060, .070, .014), (0, h - .004, d / 2 + .010), 'gilt', bevel=.004); g.lathe([(0, 0), (.009, 0), (.009, .003), (0, .003)], (0, h, d / 2 + .0165), (0, 0, 1), 12, 'ink'); g.box((.006, .022, .003), (0, h - .012, d / 2 + .0175), 'ink', bevel=.001); g.ball((0, h + .076, .0), (.020, .010, .020), G('C42F4A'), n=12)
    [g.sweep([(s * (w / 2 + .002), .085, -.035), (s * (w / 2 + .028), .080, -.030), (s * (w / 2 + .030), .080, .030), (s * (w / 2 + .002), .085, .035)], ROUND(7), .012, 'gilt', side=UP) for s in (-1, 1)]; return g
def relic(t):
    g = Shape()
    if t == 0:       # dented trophy
        g.lathe([(0, 0), (.075, 0), (.078, .030), (.062, .036), (.060, .050), (.020, .060), (.016, .095), (.030, .110), (.070, .140), (.092, .200), (.096, .250), (.088, .250), (.080, .200), (.055, .150), (0, .135)], (0, 0, 0), UP, 28, 'gilt'); g.bend(lambda p: p + P_(0, 0, 1) * (-.045 * np.exp(-(((p[:, 0] - .02) / .045) ** 2 + ((p[:, 1] - .20) / .04) ** 2)) * (p[:, 2] > 0))[:, None]); [g.sweep(curve([(s * .088, .225, 0), (s * .145, .235, 0), (s * .140, .170, 0), (s * .066, .145, 0)], 5), ROUND(8), .016, 'gilt', side=(0, 0, 1)) for s in (-1, 1)]; g.box((.070, .020, .004), (0, .016, .078), 'black', bevel=.001)
    elif t == 1:     # stolen cutlery, in a napkin
        [lay(g, s, (x, .020 + y, 0), yaw, ((1, 0, 0), -90)) for s, x, y, yaw in ((_fork(), -.05, 0, 12), (_spoon(), 0, .010, 0), (_knife(), .05, 0, -12), (_spoon(), .02, .022, 28), (_fork(), -.02, .022, -30))]; g.sweep([(math.cos(a) * .075, .028 + math.sin(a) * .030, -.05) for a in np.arange(16) * math.pi / 8], SQUARE(.3), (.080, .010), 'cloth#B8382E', side=(0, 0, 1), closed=True); g.box((.030, .040, .040), (0, .062, -.05), 'cloth#B8382E', turn((0, 0, 1), 20), .010)
    elif t == 2:     # a saint's toenail, under glass
        g.lathe([(0, 0), (.095, 0), (.100, .016), (.080, .028), (.082, .040), (0, .044)], (0, 0, 0), UP, 28, 'gilt'); g.lathe([(0, .044), (.052, .044), (.056, .058), (.040, .070), (0, .072)], (0, 0, 0), UP, 20, 'cloth#8A1F3A'); s = Shape(); s.sweep([(-.028, 0, 0), (-.016, .012, 0), (0, .017, 0), (.016, .012, 0), (.028, 0, 0)], SQUARE(.3), [(.020, .004), (.036, .006), (.042, .006), (.036, .006), (.020, .004)], F('E8D9A0'), side=(0, 0, 1)); g.put(s, turn((1, 0, 0), 20), (0, .078, 0))
        a_ = np.arange(6) * math.pi / 3; [g.sweep(curve([(math.cos(a) * .084, .040, math.sin(a) * .084), (math.cos(a) * .086, .13, math.sin(a) * .086), (math.cos(a) * .050, .195, math.sin(a) * .050), (0, .218, 0)], 4), ROUND(6), .008, 'gilt', side=None) for a in a_]; g.ball((0, .228, 0), .016, 'gilt', n=10); g.box((.010, .050, .008), (0, .262, 0), 'gilt', bevel=.002); g.box((.034, .010, .008), (0, .268, 0), 'gilt', bevel=.002)
    elif t == 3:     # royal chamber pot
        g.lathe([(0, 0), (.070, 0), (.075, .012), (.110, .050), (.122, .095), (.108, .135), (.130, .150), (.128, .157), (.100, .148), (.108, .095), (.095, .055), (0, .025)], (0, 0, 0), UP, 30, 'plain#EEF0EC'); [g.sweep([(math.cos(a) * r_, y, math.sin(a) * r_) for a in np.arange(28) * math.pi / 14], ROUND(6), w, 'gilt', side=UP, closed=True) for r_, y, w in ((.129, .154, .010), (.078, .012, .008))]; g.sweep(curve([(.112, .130, 0), (.180, .125, 0), (.180, .070, 0), (.118, .070, 0)], 5), ROUND(9), .020, 'plain#EEF0EC', side=(0, 0, 1)); s = Shape(); s.plate([(-.034, -.016), (.034, -.016), (.040, .026), (.018, .006), (0, .034), (-.018, .006), (-.040, .026)], .006, 'gilt', bevel=.0015); g.put(s, None, (0, .090, .122))
    elif t == 4:     # demon's diary
        s = Shape(); s.box((.20, .27, .050), (0, 0, 0), 'paper', bevel=.004); [s.box((.216, .286, .010), (.002, 0, z), 'leather#4A1420', bevel=.004) for z in (-.030, .030)]; s.sweep([(-.106, -.143, 0), (-.106, .143, 0)], ROUND(12), (.030, .070), 'leather#4A1420', side=(1, 0, 0)); [s.box((.030, .030, .014), (x, y, .032), 'gilt', bevel=.004) for x in (-.09, .096) for y in (-.128, .128)]; s.ball((0, .02, .034), (.050, .034, .014), 'eyeglow', n=16); s.ball((0, .02, .046), (.008, .028, .006), 'ink', n=8); [s.sweep(curve([(-.066, .02, .036), (0, .02 + w * .052, .040), (.066, .02, .036)], 4), ROUND(7), [.008, .018, .008], 'leather#6A2430', side=None) for q, w in ((1, 1), (1, -1))]; s.box((.050, .034, .080), (.104, 0, 0), 'gilt', bevel=.005); lay(g, s, (0, .040, 0), 16, ((1, 0, 0), -90))
    elif t == 5:     # cursed bidet
        c = 'plain#E8ECE8'; g.sweep([(0, 0, -.01), (0, .03, -.01), (0, .10, 0), (0, .15, .01), (0, .165, .01)], ROUND(26), [(.13, .20), (.11, .17), (.13, .21), (.21, .31), (.215, .315)], c, side=(1, 0, 0)); g.sweep([(math.sin(a) * .088, .168, .010 + math.cos(a) * .138) for a in np.arange(26) * math.pi / 13], ROUND(8), (.034, .018), c, side=UP, closed=True); g.sweep([(0, .1655, .010), (0, .168, .010)], ROUND(24), [(.150, .245), (.145, .24)], 'curse', side=(1, 0, 0)); g.box((.15, .035, .055), (0, .178, -.135), c, bevel=.012); [g.lathe([(.012, 0), (.014, .010), (.008, .014), (.008, .024), (0, .026)], (s * .045, .195, -.135), UP, 12, 'gilt') for s in (-1, 1)]; g.sweep(curve([(0, .19, -.135), (0, .245, -.130), (0, .235, -.085), (0, .215, -.080)], 4), ROUND(8), .016, 'gilt', side=None); [g.sweep(curve([(x, .17, z), (x * 1.2 + .01, .22, z), (x * .8, .27, z + .01)], 3), ROUND(6), [.016, .012, .001], 'curse', side=None) for x, z in ((-.04, .05), (.04, .01), (0, .09))]
    elif t == 6:     # a dragon's dentures
        for up in (0, 1):
            s = Shape(); a = np.linspace(-1.75, 1.75, 17); s.sweep([(math.sin(u) * .12, 0, math.cos(u) * .13) for u in a], ROUND(9), [(.044, .038)] * 17, G('D8707A'), side=UP); [s.sweep([(math.sin(u) * .122, .012, math.cos(u) * .132), (math.sin(u) * .118, L, math.cos(u) * .128)], ROUND(7), [.032 if L > .06 else .028, .002 if L > .05 else .012], 'plain#F2EBD2', side=None) for i, u in enumerate(np.linspace(-1.6, 1.6, 11)) for L in (.085 if i in (3, 7) else .052,)]; g.put(s, turn((1, 0, 0), 180 - 24) if up else None, (0, .165 if up else .022, -.03 if up else 0))
        [g.lathe([(0, -.012), (.014, -.012), (.014, .012), (0, .012)], (s * .122, .075, -.055), (1, 0, 0), 12, 'gilt') for s in (-1, 1)]; [g.tube((s * .122, .030, -.03), (s * .122, .118, -.07), .012, 'gilt', n=7) for s in (-1, 1)]
    else:            # God's own bicycle bell
        g.lathe([(.118, .070), (.124, .078), (.118, .110), (.090, .155), (.045, .182), (0, .190)], (0, 0, 0), UP, 32, 'gilt'); g.lathe([(0, .072), (.116, .072)], (0, 0, 0), -UP, 32, 'gilt', tint=.5); g.lathe([(.022, .186), (.024, .196), (.012, .206), (0, .208)], (0, 0, 0), UP, 16, 'gilt'); g.lathe([(0, .030), (.080, .030), (.086, .040), (.086, .066), (0, .066)], (0, 0, 0), UP, 24, 'steel'); g.sweep([(.070, .050, .03), (.150, .055, .05), (.172, .060, .055)], SQUARE(.4), [(.022, .010), (.026, .012), (.044, .014)], 'steel', side=(0, 0, 1)); g.sweep([(math.cos(a) * .026, .016 + math.sin(a) * .0, math.sin(a) * .026) for a in np.arange(12) * math.pi / 6], ROUND(8), .030, 'steel', side=UP, closed=True)
        g.sweep([(math.cos(a) * .115, .262, math.sin(a) * .115) for a in np.arange(28) * math.pi / 14], ROUND(8), .014, 'fire_core', side=UP, closed=True); [g.plate([(0, 0), (s * .06, .055), (s * .13, .075), (s * .115, .035), (s * .12, .005), (s * .085, -.010), (s * .08, -.035), (s * .04, -.03)][::s], .012, 'plain#F6F3E8', turn(UP, s * -22), (s * .095, .120, -.045), .004) for s in (-1, 1)]
    return g
def _fork(): s = Shape(); s.sweep([(0, -.15, 0), (0, -.03, 0), (0, .05, 0), (0, .075, 0)], SQUARE(.5), [(.026, .008), (.012, .007), (.014, .007), (.040, .006)], 'polish#D9DCE2', side=(1, 0, 0)); [s.sweep([(x, .070, 0), (x, .14, .006)], ROUND(5), [.009, .005], 'polish#D9DCE2', side=None) for x in (-.016, -.0053, .0053, .016)]; return s
def _spoon(): s = Shape(); s.sweep([(0, -.15, 0), (0, -.03, 0), (0, .06, 0)], SQUARE(.5), [(.026, .008), (.012, .007), (.014, .007)], 'polish#D9DCE2', side=(1, 0, 0)); s.ball((0, .095, 0), (.028, .042, .010), 'polish#D9DCE2', n=14); return s
def _knife(): s = Shape(); s.sweep([(0, -.15, 0), (0, -.02, 0)], SQUARE(.5), [(.022, .010), (.018, .010)], 'plain#EFE6CC', side=(1, 0, 0)); s.put(gear.blade([(-.012, -.02), (-.013, .08), (-.006, .135), (0, .145), (.006, .140), (.012, .10), (.012, .03), (.012, -.02)], .006, 'polish#D9DCE2')); return s

EIGHT = dict(ore=ore, bar=bar, log=log, load=load, hide=hide, raw=raw, food=food, fish=fish, dish=lambda t: fish(t, True), herb=herb, potion=potion, rune=rune, arrow=arrow, crop=crop, seed=seed, pie=pie, relic=relic)
ALL = {'coins': coins, 'bones': lambda: bones(0), 'big_bones': lambda: bones(1), 'dragon_bones': lambda: bones(2), 'essence': essence, 'feather': feather, 'casket': casket, **{f'scroll{t}': (lambda t=t: scroll(t)) for t in range(4)}, **{f'{n}{t}': (lambda f=f, t=t: f(t)) for n, f in EIGHT.items() for t in range(8)}}
def one(a):
    n, to = a
    try: return n, ALL[n]().save(f'{to}/loot/{n}/{n}.glb', smooth=45, reach=.06, dark=.55, rays=20, wear=.15)
    except Exception as e: import traceback; return n, 'FAILED', traceback.format_exc().splitlines()[-3][:200], repr(e)
if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else None
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'stone', 'rings', 'bark', 'plain', 'scales'): paint.pictures(m)
    with Pool(4) as p:
        for r in p.imap(one, [(n, to) for n in ALL if not only or n in only or n.rstrip('0123456789') in only]): print(*r, flush=True)
