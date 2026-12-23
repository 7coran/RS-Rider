"""The rider, a man and a woman, and what they wear before they own anything: python3 rider.py OUT [m|f]
Writes people/rider_m with the head as the body and hair, top, legs, hands and shoes as pieces of its own, each giving way to gear in its slot; hair_2 to hair_5 and the man's beard are other choices.
What a player may colour is painted in light grey, and its material carries the colour: "hair" (brows too), "skin", "jersey" (stripes on shorts and socks too) and "shorts". Another colour in the material is all it takes."""
import json, os, sys
import numpy as np
from scipy.spatial import cKDTree
from person import *
from glb import Model

WHO = dict(
    m=dict(tall=1.57, head=1.07, hands=1.14, male=1., old=.12, muscle=.95, weight=.42, **{'head/head-square': .55, 'chin/chin-width': .5, 'chin/chin-prominent': .45, 'chin/chin-height': .2, 'nose/nose-hump': .25, 'nose/nose-scale-vert': .25, 'eyes/lr-eye-scale': .35, 'neck/neck-scale-horiz': .35, 'cheek/lr-cheek-bones': .45, 'eyebrows/eyebrows-trans': -.3}),
    f=dict(tall=1.50, head=1.08, hands=1.08, male=0., old=.06, muscle=.72, weight=.40, **{'head/head-oval': .3, 'chin/chin-prominent': .2, 'eyes/lr-eye-scale': .6, 'mouth/mouth-scale-vert': .35, 'cheek/lr-cheek-bones': .5, 'nose/nose-scale-horiz': -.2}))
TONE = dict(m=dict(skin=(.74, .535, .40), hair=(.40, .235, .115), eye=(.17, .30, .36), lips=(.62, .36, .29)), f=dict(skin=(.80, .60, .47), hair=(.47, .165, .075), eye=(.22, .45, .27), lips=(.68, .30, .27)))
CLOTH = dict(jersey=(.47, .085, .075), band=(.80, .70, .47), shorts=(.115, .115, .135), sock=(.80, .75, .63), leather=(.345, .195, .10), sole=(.12, .10, .09), lace=(.82, .74, .55))
C = lambda *c: np.array(c, float)
def mix(a, b, t): t = np.asarray(t)[:, None] if np.ndim(t) else t; return np.asarray(a) * (1 - t) + np.asarray(b) * t
lin = lambda c: tuple(float(((x + .055) / 1.055) ** 2.4 if x > .04045 else x / 12.92) for x in c)
# how light the grey is that stands for each colour in the pictures, and the material's colour that brings back what was meant
GREY = dict(skin=.80, hair=.66, jersey=.76, shorts=.62)
def dye(name, colour): return tuple(min(1., a / b) for a, b in zip(lin(colour), lin([GREY[name]] * 3)))
def plain(t): return dict(t, skin=(GREY['skin'],) * 3, hair=(GREY['hair'],) * 3, lips=tuple(np.array(t['lips']) / t['skin'] * GREY['skin']))
JERSEY, SHORTS = (GREY['jersey'],) * 3, (GREY['shorts'],) * 3
def lit(c, cv, top=.20, deep=.55, warm=.06):
    """painted light: from above, darker below and in folds, a warm edge"""
    up = cv.N[:, 1] * .5 + .5; ao = np.clip(cv.light, 0, 1) ** 1.3; v = (1 - deep) + deep * ao; v = v * (1 - top + 2 * top * up); c = np.asarray(c) * v[:, None]; return c * (1 + warm * (ao - .6)[:, None] * C(1, .1, -.8))
def line(d, wide, soft=.5): return 1 - smooth(wide * (1 - soft), wide * (1 + soft), np.abs(d))
def folds(P, seed, size, ax): Q = P / np.array(ax); return scatter(Q, seed, size)


def skin(cv, b, t, face=False, brows=True):
    c = np.tile(C(*t['skin']), (len(cv.P), 1)); P = cv.P; c = c * (1 + .07 * scatter(P, 3, .09) + .04 * scatter(P, 4, .03))[:, None]
    if not face: return lit(c, cv, .16, .5)
    x, y, z = P.T; eye = (b.eyes['L'][0] + b.eyes['R'][0]) / 2; ex = abs(b.eyes['L'][0][0]); r = b.eyes['L'][1]; s = r / .0135; ax = np.abs(x); lips = cv.mask('lips'); lids = cv.mask('eyelids'); man = b.man; front = smooth(0, .5, cv.N[:, 2])
    # sockets, cheeks, nose, under the jaw
    c = mix(c, C(*t['skin']) * C(.62, .50, .50), .55 * np.exp(-(((ax - ex) / (r * 2.0)) ** 2 + ((y - eye[1] - r * .55) / (r * 1.25)) ** 2)) * front)
    c = mix(c, C(*t['skin']) * C(1.02, .74, .70), (.45 if not man else .30) * np.exp(-(((ax - ex * 1.35) / (r * 1.9)) ** 2 + ((y - eye[1] + r * 3.0) / (r * 1.6)) ** 2)))
    c = mix(c, C(*t['skin']) * C(1.0, .76, .70), .35 * np.exp(-((x / (r * 1.1)) ** 2 + ((y - eye[1] + r * 3.2) / (r * .9)) ** 2)) * front)
    c = mix(c, np.minimum(C(*t['skin']) * 1.17, 1), .55 * np.exp(-((x / (r * .42)) ** 2 + ((y - eye[1] + r * 1.4) / (r * 1.8)) ** 2)) * front)            # ridge of the nose
    c = mix(c, np.minimum(C(*t['skin']) * 1.10, 1), .5 * np.exp(-((x / (r * 2.6)) ** 2 + ((y - eye[1] - r * 4.0) / (r * 1.4)) ** 2)))
    m = P[lips > .5].mean(0) if (lips > .5).any() else eye
    if man:                                                                            # a shadow of beard
        jaw = smooth(r * 5.6, r * 3.6, np.hypot(ax * .75, np.maximum(0, y - m[1]) * 1.6)) * smooth(m[1] + r * 2.0, m[1] + r * .6, y) * smooth(b.joints[3][1] + .02, b.joints[3][1] + .05, y) * smooth(-.02, .03, z - eye[2] + r * 5); c = mix(c, C(*t['skin']) * C(.70, .68, .70), .50 * jaw)
    c = mix(c, C(*t['lips']), np.clip(lips * 1.2, 0, 1) * (.75 if man else .95)); mouth = m
    c = mix(c, C(*t['lips']) * .38, line(y - m[1] - r * .02 - ax * .06, r * .10) * smooth(r * 2.0, r * 1.5, ax) * smooth(.2, .8, front) * (z > m[2] - r * 1.6))
    c = lit(c, cv, .13, .52)
    c = mix(c, C(.10, .055, .04), np.clip(lids * 1.0, 0, 1) * smooth(eye[1] - r * .1, eye[1] + r * .5, y) * (.5 if man else .75))
    # brows: strokes, thick by the nose, thin outside
    q = (ax - ex) / r; by = eye[1] + r * (1.62 if man else 1.72) + r * (.22 * q - .27 * q * q) ; thick = r * (.40 if man else .25) * smooth(2.15, .6, q) * smooth(-1.6, -1.1, q) + 1e-6
    if brows: c = mix(c, C(*t['hair']) * .55, (1 - smooth(thick * .6, thick * 1.25, np.abs(y - by))) * (thick > r * .03) * smooth(.05, .3, cv.N[:, 2]) * .95)
    return c

def eyes(b, t):
    """two balls with painted iris, white and light"""
    ps = []
    for g in ('helper-l-eye', 'helper-r-eye'): keep = np.zeros(len(b.at), bool); keep[np.unique(b.G[g][:, :, 0])] = True; q = b.G[g]; ids, inv = np.unique(q[:, :, 0], return_inverse=True); e = Piece(b.at[ids].copy(), inv.reshape(-1, 4), None, b.W[ids]); c, r = b.eyes['L' if g == 'helper-l-eye' else 'R']; e.uv = ((e.at[e.quads] - c)[:, :, :2] / r / 2.1 + .5); ps.append(e)
    e = ps[0] + ps[1]; n = 256; y, x = np.mgrid[0:n, 0:n]; x = (x + .5) / n * 2.1 - 1.05; y = 1.05 - (y + .5) / n * 2.1; d = np.hypot(x, y); im = np.ones((n, n, 3)) * C(.80, .77, .71); im = mix(im.reshape(-1, 3), C(.55, .42, .37), smooth(.45, 1., d).ravel() * .8)
    a = np.arctan2(y, x).ravel(); d = d.ravel(); Y = y.ravel(); R = .50; ir = mix(np.tile(C(*t['eye']) * .75, (n * n, 1)), np.minimum(C(*t['eye']) * 1.9, 1), smooth(.1, -.5, Y / R) * .8) * (1 + .12 * np.sin(a * 23) * np.sin(a * 9 + 1))[:, None]
    im = mix(im, ir, 1 - smooth(R - .03, R + .02, d)); im = mix(im, C(.05, .035, .03), line(d - R, .055)); im = mix(im, C(.03, .02, .02), 1 - smooth(.20, .25, d)); im = mix(im, im * .45, smooth(.12, .55, Y)); im = mix(im, C(1, 1, 1), 1 - smooth(.07, .11, np.hypot(x.ravel() + .17, Y - .20)))
    os.makedirs(PICTURES, exist_ok=True); f = PICTURES + f'rider_eye_{b.who}.png'; Image.fromarray((np.clip(im, 0, 1).reshape(n, n, 3) * 255).astype('uint8')).save(f); e.lo, e.hi = np.zeros(2), np.ones(2); return e, f


def hem(p, ring, out, down, turn_in=.006, tag=None):
    """a rolled edge: out from the skin, along the limb, and back in"""
    n = p.normals()[ring]; mid = p.at[ring].mean(0); o = p.at[ring] - mid; ax = unit(np.asarray(down, float)); o = unit(o - (o @ ax)[:, None] * ax); return p.rim(ring, [ax * .006 + o * out, ax * .006, ax * .002 - o * turn_in * .6, -ax * .010 - o * turn_in], tag)

def top(b):
    """a jersey with short sleeves: laced at the neck, three pockets on the back; bare arms below"""
    y = b.at[:, 1]; J = b.joints; hips = b.weight('Hips', 'Spine', 'Chest', 'Neck', 'Shoulder.L', 'Shoulder.R', 'UpperArm.L', 'UpperArm.R', 'UpperLeg.L', 'UpperLeg.R'); t = np.maximum(np.where(b.at[:, 0] < 0, b.along('UpperArm.L'), 0), np.where(b.at[:, 0] > 0, b.along('UpperArm.R'), 0)); arm = b.weight('UpperArm.L', 'UpperArm.R', 'LowerArm.L', 'LowerArm.R', 'Hand.L', 'Hand.R')
    low = J[0][1] - .015; neck = J[3][1] + (.008 if b.man else .0); front = smooth(-.02, .06, b.at[:, 2]); sleeve = .60 if b.man else .50
    collar = neck + .010 - .30 * (b.at[:, 2] - J[3][2]) - y + 1.6 * np.maximum(0, np.hypot(b.at[:, 0], np.minimum(b.at[:, 2] - J[3][2], 0)) - .072); collar = np.where(y > neck + .035, neck - y, collar); body = np.where(arm < .02, .1, sleeve - t); p = b.cut(np.where(arm > .5, 1., y - low), collar, body); [p.even(g, 14) for g in p.loops() if len(g) > 7 and p.at[g].mean(0)[1] < low + .05]; p.relax(6, .5); p.relax(40, .5 * smooth(low + .16, low + .05, p.at[:, 1]))
    # loose at the waist, close at the shoulders
    q = p.at; waist = smooth(J[2][1] + .05, low + .05, q[:, 1]); arms = smooth(.3, .7, p.W[:, 6] + p.W[:, 10]); a = folds(q, 11, .10, (1, .55, 1)); loose = .0060 + .0065 * waist * (1 - arms) + .0045 * arms + .0030 * a * (waist * .7 + arms * .8 + .15) + .0075 * smooth(low + .14, low + .04, q[:, 1]) * (1 - arms); p.push(loose)
    # pockets: a pouch over the loins
    x, yy, z = p.at.T; back = smooth(-.1, -.6, p.normals()[:, 2]); pk = back * smooth(.118, .100, np.abs(x)) * smooth(low + .018, low + .03, yy) * smooth(low + .125, low + .112, yy); p.push(pk * (.010 + .007 * smooth(low + .05, low + .11, yy)))
    for ring in p.loops():
        c = p.at[ring].mean(0); s = 'L' if c[0] < 0 else 'R'
        if len(ring) < 8: continue
        if c[1] > neck - .06 and abs(c[0]) < .03: o = p.at[ring] - c; o[:, 1] = 0; o = unit(o); p.rim(ring, [C(0, .010, 0) - o * .001, C(0, .012, 0) - o * .002, C(0, .001, 0) - o * .004, C(0, -.016, 0) - o * .003], 1)
        elif c[1] < low + .05: hem(p, ring, .003, (0, -1, 0), tag=2)
        else: hem(p, ring, .004, b.ends[B['UpperArm.' + s]] - J[B['UpperArm.' + s]], tag=3)
    bare = b.cut(np.where(arm > .3, t - sleeve + .10, -1), .62 - b.weight('Hand.L', 'Hand.R')); return p, bare

def laces(p, h0):
    """four crossed laces and the studs that hold them, lying on the breast"""
    skin_ = Ground(p); out = []
    for i in range(4):
        h = h0 + i * .0145
        for s_ in (-1, 1): out.append(skin_.strip([(x, h + s_ * x * .55) for x in np.linspace(-.0135, .0135, 5)], [.0008, .0026, .0026, .0026, .0008], .0016 + .0006 * (s_ > 0), .0012))
        for s_ in (-1, 1): at, n = skin_.at(s_ * .0140, h + s_ * .0077); a = unit(np.cross(n, (0, 1, 0))); u = np.cross(n, a); out.append(tube([[at + n * z + (a * np.cos(q) + u * np.sin(q)) * w for q in np.arange(6) / 6 * 2 * np.pi] for z, w in ((-.001, .0036), (.0022, .0032), (.0034, .0002))], np.tile(p.W[skin_.near(at)], (3, 1))))
    return out
class Ground:
    """what lies in front: puts small things on a piece, seen from ahead"""
    def __init__(self, p):
        import bpy; from mathutils.bvhtree import BVHTree; self.p, self.tree, self.points = p, BVHTree.FromPolygons([tuple(v) for v in p.at], [tuple(t) for t in p.tris.tolist()]), cKDTree(p.at); self.N = p.normals()
    def near(self, at): return self.points.query(at)[1]
    def at(self, x, y):
        a, n, _, _ = self.tree.ray_cast((x, y, 1.), (0, 0, -1.)); a, n = np.array(a), np.array(n); return a, unit(n if n[2] > 0 else -n)
    def strip(self, way, wide, lift, thick, n=6):
        P, N = (np.array(x) for x in zip(*[self.at(*q) for q in way])); N = unit(N + np.roll(N, 1, 0) * .5 * (np.arange(len(N)) > 0)[:, None]); rows = []
        for i, w in enumerate(wide): t = unit(P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]); sd = unit(np.cross(N[i], t)); rows.append([P[i] + N[i] * lift + sd * np.cos(q) * w + N[i] * np.sin(q) * thick for q in np.arange(n) / n * 2 * np.pi])
        return tube(rows, self.p.W[[self.near(a) for a in P]])

def marked(p, b):
    """the jersey's faces by material: 0 the cloth, 1 what is cream; cut so that the edges are clean"""
    J = b.joints; low = J[0][1] - .015; chest = J[2][1] + .42 * (J[3][1] - J[2][1]); d = lambda: p.at[:, 1] - chest - .10 * np.abs(p.at[:, 0]); arm = lambda: p.W[:, 6] + p.W[:, 10]; back = lambda: p.normals()[:, 2] < -.1; h = low + .117
    for e in (.018, -.018, -.0258, -.0342): p.slice(d() - e, arm() < .45)
    p.slice(.45 - arm(), np.abs(d() + .008) < .028)
    for e in (.005, -.005): p.slice(p.at[:, 1] - h - e, back() & (np.abs(p.at[:, 0]) < .108))
    for e in (-.108, .108): p.slice(p.at[:, 0] - e, back() & (np.abs(p.at[:, 1] - h) < .006))
    m = p.middle; D, x, y = m(d()), m(p.at[:, 0]), m(p.at[:, 1]); trunk = m(arm()) < .45; own = np.isin(p.tag[p.quads].min(1), (1, 3))
    return (own | trunk & ((np.abs(D) < .018) | (np.abs(D + .030) < .0042)) | (np.abs(y - h) < .005) & (np.abs(x) < .108) & (m(p.normals()[:, 2]) < -.1)).astype(int), chest + .034

def jersey(cv, b, cream):
    """cream: which faces, by number"""
    P, N = cv.P, cv.N; x, y, z = P.T; J = b.joints; c = np.tile(C(*JERSEY), (len(P), 1)); low = J[0][1] - .015; chest = J[2][1] + .42 * (J[3][1] - J[2][1])
    side = smooth(.35, .75, np.abs(N[:, 0])) * smooth(.5, .3, cv.W[:, 6] + cv.W[:, 10] + cv.W[:, 5] + cv.W[:, 9]); c = mix(c, C(*JERSEY) * .48, side * .85)
    trunk = cv.W[:, 6] + cv.W[:, 10] < .45; d = y - chest - .10 * np.abs(x); c = mix(c, C(*JERSEY) * .35, line(np.abs(d) - .0195, .0022) * trunk)            # a chevron across the chest and the back
    front = N[:, 2] > .2; slit = (np.abs(x) < .0035) & front & (y > chest + .028); c = mix(c, C(.16, .16, .16), slit * .9)                                       # the laced slit
    rear = N[:, 2] < -.1; h = low + .117; inside = (np.abs(x) < .108) & rear; c = mix(c, C(*JERSEY) * .30, line(y - h - .0075, .003) * inside * .9)             # pockets
    for s in (-.036, .036): c = mix(c, C(*JERSEY) * .42, line(x - s, .0022) * inside * (y < h - .004) * (y > low + .02))
    for s in (-.108, .108): c = mix(c, C(*JERSEY) * .42, line(x - s, .0022) * rear * (y < h) * (y > low + .02))
    c = mix(c, C(*JERSEY) * .5, (cv.tag == 2) * .9); on = cream[cv.face]; c = np.where((on == 1)[:, None], C(*CLOTH['band']), c); c = np.where((on == 2)[:, None], C(*CLOTH['lace']), c)
    return lit(c * (1 + .12 * folds(P, 11, .10, (1, .55, 1)) + .05 * scatter(P, 5, .025))[:, None], cv, .24, .62)

def legs(b):
    J = b.joints; y = b.at[:, 1]; x = b.at[:, 0]; leg = b.weight('UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R', 'Foot.L', 'Foot.R', 'Hips', 'Spine'); t = np.where(x < 0, b.along('UpperLeg.L'), b.along('UpperLeg.R')); end = .76
    p = b.cut(np.where(leg > .5, .2, -.2), end - t, J[0][1] + .055 - y); p.relax(8, .5); p.push((.0060 + .0015 * folds(p.at, 21, .07, (1, .5, 1))) * smooth(J[0][1] + .03, J[0][1] - .035, p.at[:, 1]) - .003 * smooth(J[0][1] - .01, J[0][1] + .03, p.at[:, 1]))
    for ring in p.loops():
        c = p.at[ring].mean(0)
        if len(ring) > 7 and c[1] < J[0][1] - .1: s = 'L' if c[0] < 0 else 'R'; hem(p, ring, .0025, b.ends[B['UpperLeg.' + s]] - J[B['UpperLeg.' + s]], tag=1)
    u = np.where(x < 0, b.along('LowerLeg.L'), b.along('LowerLeg.R')); shin = b.weight('UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R', 'Foot.L', 'Foot.R') > .5; bare = b.cut(np.where(shin, .2, -.2), t - end + .07, .60 - u); bare.push(-.0045 * smooth(end + .02, end - .02, bare.of(t)))
    sock = b.cut(np.where(shin, .2, -.2), u - .52, y - .030); sock.relax(4, .5); sock.push(.0040)
    for ring in sock.loops():
        c = sock.at[ring].mean(0)
        if c[1] > .10: s = 'L' if c[0] < 0 else 'R'; hem(sock, ring, .003, J[B['LowerLeg.' + s]] - b.ends[B['LowerLeg.' + s]], tag=1)
    return p, bare, sock

def striped(p, b):
    """the shorts' faces: 0 the cloth, 1 the stripe in the jersey's colour, 2 the hem"""
    x = p.at[:, 0]; out = p.normals()[:, 0] * np.where(x < 0, -1, 1); q = Piece(np.stack([out, x, x], 1), p.quads, p.uv, p.W); q.relax(6, .5); out = q.at[:, 0]; hip = b.joints[0][1]
    out, = p.slice(out - .72, None, [out]); m = p.middle; hem_ = p.tag[p.quads].min(1) == 1; return np.where(hem_, 2, (m(out) > .72) & (m(p.at[:, 1]) < hip + .045)).astype(int), out
def shorts(cv, b, which):
    P = cv.P; s = C(*SHORTS); on = which[cv.face]; c = np.tile(s, (len(P), 1)); c = c * (1 + .22 * folds(P, 21, .07, (1, .5, 1)) + .10 * scatter(P, 7, .02))[:, None]
    c = np.where((on == 1)[:, None], C(*JERSEY) * (1 + .10 * folds(P, 21, .07, (1, .5, 1)))[:, None], c); c = np.where((on == 2)[:, None], C(*CLOTH['band']), c); return lit(c, cv, .30, .55)
def ringed(p):
    """the socks' faces: 0 cream, 1 two rings in the jersey's colour"""
    h = p.at[p.tag == 1][:, 1].min()
    for e in (.0005, .0085, .0145, .0235): p.slice(p.at[:, 1] - h + e, p.tag != 1)
    y = h - p.middle(p.at[:, 1]); return (((y > .0005) & (y < .0085) | (y > .0145) & (y < .0235)) & (p.tag[p.quads].max(1) < 1)).astype(int)
def socks(cv, b, which):
    c = np.tile(C(*CLOTH['sock']), (len(cv.P), 1)) * (1 + .05 * np.sin(np.arctan2(cv.P[:, 2] - np.where(cv.P[:, 0] < 0, b.joints[15][2], b.joints[19][2]), cv.P[:, 0] - np.where(cv.P[:, 0] < 0, b.joints[15][0], b.joints[19][0])) * 26))[:, None]
    return lit(np.where((which[cv.face] == 1)[:, None], C(*JERSEY), c), cv, .2, .6)

def hands(b):
    J = b.joints; w = b.weight('Hand.L', 'Hand.R'); u = np.where(b.at[:, 0] < 0, b.along('LowerArm.L'), b.along('LowerArm.R')); arm = b.weight('LowerArm.L', 'LowerArm.R', 'Hand.L', 'Hand.R') > .5; p = b.cut(np.where(arm, .2, -.2), u - .86); tips = p.of(b.finger); far = np.zeros(len(p.at))
    for s in 'LR': hand, ahead, across, palm = b.palm[s]; m = (p.at[:, 0] < 0) == (s == 'L'); far[m] = (p.at[m] - hand) @ palm
    p.glove = 1 - smooth(.55, .8, tips * smooth(.018, .030, far * 1.0)); p.push(.0022 * p.glove)
    for ring in p.loops():
        c = p.at[ring].mean(0); s = 'L' if c[0] < 0 else 'R'; hem(p, ring, .003, J[B['LowerArm.' + s]] - J[B['Hand.' + s]], tag=1)
    p.glove = np.r_[p.glove, np.ones(len(p.at) - len(p.glove))]; return p
def gloves(cv, b, t, bare):
    l = C(*CLOTH['leather']); q = np.tile(l, (len(cv.P), 1)) * (1 + .14 * scatter(cv.P, 8, .03))[:, None]; q = lit(mix(q, l * .5, (cv.tag == 1) * .8), cv, .26, .6); return np.where(bare[cv.face][:, None], skin(cv, b, t), q)

def shoes(b):
    """a leather shoe over the foot, sole and all"""
    out = None
    for s in 'LR':
        a, ball = b.joints[B['Foot.' + s]], b.joints[B['Toe.' + s]]; foot = b.at[(b.weight('Foot.' + s, 'Toe.' + s) > .5) & (b.at[:, 1] < .10)]; ax = ball - a; ax[1] = 0; ax = unit(ax); sd = C(ax[2], 0, -ax[0]); u, v = (foot - a) @ ax, (foot - a) @ sd; lo, hi = u.min() - .008, u.max() + .012; rows, W = [], []; n = 18
        ww = lambda f: sum(np.eye(21)[B[k + '.' + s]] * x for k, x in f.items())
        # sections across the foot, heel to toe: half width, height of the instep, where the middle lies
        for k, f in enumerate(np.linspace(0, 1, 15)):
            at = lo + (hi - lo) * f; near = np.abs(u - at) < (hi - lo) / 9; vv, hh = v[near], foot[near, 1]; wide = (np.percentile(vv, 98) - np.percentile(vv, 2)) / 2 + .0045; mid = (np.percentile(vv, 98) + np.percentile(vv, 2)) / 2; wide = max(wide, .034 * (1 if f > .5 else .82) * b.k / .0945); tall = min(hh.max() + .006, .074) if f < .55 else max(hh.max() + .007, .040)
            e = min(1, np.sqrt(max(0, 1 - (max(0, abs(f - .5) - .40) / .102) ** 2))) if f in (0, 1) or f < .1 or f > .9 else 1; e = max(e, .55); wide *= e; tall = .012 + (tall - .012) * (e * .75 + .25); ring = []
            for j in range(n):
                g = 2 * np.pi * j / n; cx, cy = np.cos(g), np.sin(g); X = np.sign(cx) * abs(cx) ** .72 * wide; Y = tall * .5 + tall * .5 * np.sign(cy) * abs(cy) ** (.55 if cy < 0 else .85)
                if Y < .010: X *= 1.05; Y = max(Y, 0.0 if f < .78 else (f - .78) * .05)
                ring.append(a * [1, 0, 1] + ax * at + sd * (mid + X) + C(0, Y, 0))
            rows.append(ring); toe = smooth(.56, .74, f); W.append(ww(dict(Foot=1 - toe, Toe=toe)))
        p = tube(rows, W, ((0, 0), (.62, 1))); m0, m1 = np.mean(rows[0], 0), np.mean(rows[-1], 0)
        for ring_i, end in ((0, -1), (len(rows) - 1, 1)):                                                   # close heel and toe
            r = np.arange(n) + ring_i * n; mid = p.at[r].mean(0) + ax * end * .004; i = len(p.at); p.at = np.vstack([p.at, mid]); p.W = np.vstack([p.W, p.W[r[0]]]); p.tag = np.r_[p.tag, 0]; q = np.array([[r[j], r[(j + 1) % n], i, i] if end > 0 else [r[(j + 1) % n], r[j], i, i] for j in range(n)]); q = q if np.sum(p.normals()[r] * 1) else q; f = p.uv[:n] if end < 0 else p.uv[-n:]; e = .0 if end < 0 else 1.
            uv = np.array([[((j if end > 0 else j + 1) / n * .62, e), ((j + 1 if end > 0 else j) / n * .62, e), ((j + .5) / n * .62, e), ((j + .5) / n * .62, e)] for j in range(n)]); t = np.cross(p.at[q[0][1]] - p.at[q[0][0]], p.at[i] - p.at[q[0][0]])
            if (-t @ ax) * end < 0: q, uv = q[:, [1, 0, 2, 3]], uv[:, [1, 0, 2, 3]]
            p.quads = np.concatenate([p.quads, q]); p.uv = np.concatenate([p.uv, uv])
        # the cuff round the ankle
        ank = b.at[(b.weight('Foot.' + s, 'LowerLeg.' + s) > .8) & (np.abs(b.at[:, 1] - .078) < .012)]; c = ank.mean(0); rr = np.array([np.percentile(np.abs((ank - c) @ sd), 95), np.percentile(np.abs((ank - c) @ ax), 95)]) + .0045; rows = []
        for h, g, sh in ((.040, 1.06, .0), (.060, 1.05, 0), (.078, 1.03, 0), (.092, 1.08, 0), (.095, 1.03, 0), (.088, .93, 0), (.045, .84, 0)): rows.append([c * [1, 0, 1] + sd * np.cos(q) * rr[0] * g + ax * np.sin(q) * rr[1] * g + C(0, h - .014 * np.sin(q) ** 2 * (h > .07), 0) for q in np.arange(16) / 16 * 2 * np.pi])
        cuff = tube(rows, [ww(dict(Foot=1 - .30 * min(1, max(0, (h - .05) / .04)), LowerLeg=.30 * min(1, max(0, (h - .05) / .04)))) for h in (.04, .06, .078, .092, .095, .088, .045)], ((.66, 0), (1, 1))); cuff.tag[:] = 1; p = p + cuff
        p.uv[:, :, 1] = p.uv[:, :, 1] * .485 + (0 if s == 'L' else .515); p.info = (a, ax, sd, lo, hi); out = (p, [p.info]) if out is None else (out[0] + p, out[1] + [p.info])
    return out
def shoe(cv, info):
    P, N = cv.P, cv.N; l = C(*CLOTH['leather']); c = np.tile(l, (len(P), 1)) * (1 + .16 * scatter(P, 9, .04) + .06 * scatter(P, 10, .012))[:, None]
    for k, (a, ax, sd, lo, hi) in enumerate(info):
        m = (P[:, 0] < 0) == (k == 0); u = ((P - a) @ ax - lo) / (hi - lo); v = (P - a) @ sd; y = P[:, 1]; shoe_ = cv.tag < .5
        c = np.where((m & (u > .74) & shoe_)[:, None], c * .72, c); c = mix(c, l * .3, line(u - .74, .012) * m * shoe_); c = np.where((m & (u < .20) & shoe_)[:, None], c * .78, c)
        for h in (.44, .60): c = mix(c, C(*CLOTH['sole']) * 1.5, line(u - h, .036, .1) * m * shoe_); c = mix(c, l * .3, line(np.abs(u - h) - .037, .006) * m * shoe_); c = mix(c, C(.78, .62, .30), (np.hypot((u - h) * (hi - lo), np.abs(v) - .020) < .0065) * m * (N[:, 1] > .2) * shoe_)
        c = mix(c, l * .35, line(y - .016, .0022) * m * shoe_); c = np.where(((y < .0135) & shoe_ & m)[:, None], C(*CLOTH['sole']), c)
    c = mix(c, l * 1.35, (cv.tag > .5) * smooth(.080, .088, P[:, 1])); return lit(c, cv, .30, .60)


def scalp(b):
    """how much hair grows at each point of the head, 0 to 1"""
    eye = (b.eyes['L'][0] + b.eyes['R'][0]) / 2; r = b.eyes['L'][1]; crown = b.at[np.unique(b.quads[:, :, 0])][:, 1].max(); x, y, z = b.at.T; ax = np.abs(x); h = (crown - eye[1]); head = b.weight('Head', 'Neck') > .5
    ear = eye[2] - (.082 if b.man else .080) * b.k / .0985 * 1.02; f = np.clip((z - ear) / (eye[2] - ear), -1.5, 1.4)                       # 0 at the ears, 1 at the brow
    lineh = np.where(f > 0, eye[1] + h * (.06 + .55 * smooth(.25, .95, f)) - h * .13 * smooth(.45, .75, ax / (h * .75)) * smooth(.9, .5, f), eye[1] - h * (.06 + .60 * smooth(0, -.75, f))); return np.where(head, smooth(-.004, .014, y - lineh), 0), crown, eye, r, h

def hair(b):
    s, crown, eye, r, h = scalp(b); p = b.cut(s - .02); g = p.of(s); x, y, z = p.at.T; p.relax(3, .5); N = p.normals(); c = C(0, eye[1] + h * .15, eye[2] - .06); d = p.at - c; a = np.arctan2(d[:, 0], d[:, 2]); up = smooth(eye[1] + h * .3, crown, y); W1 = np.eye(21)[B['Head']]
    if b.man:
        # short at the sides, a thick swept top in locks
        lock = np.sin((x * 90 + z * 34)) * .5 + np.sin(x * 47 - z * 60 + 1.7) * .5; thick = .004 + .019 * up + .006 * up * lock + .010 * smooth(.35, .9, N[:, 2]) * up; p.at = p.at + N * (thick * g - .003 * (1 - g))[:, None] + C(.004, .003, .003) * (up * g)[:, None]
        tufts = [((-.034, .86, .050), (.012, .032, .030)), ((-.012, .93, .060), (.014, .036, .026)), ((.014, .92, .060), (.016, .034, .024)), ((.036, .82, .046), (.016, .024, .026))]
    else:
        lock = np.sin(a * 11 + y * 40) * .5 + np.sin(a * 23) * .3; thick = .009 + .011 * up + .0022 * lock; p.at = p.at + N * (thick * g - .003 * (1 - g))[:, None]; tufts = []
    p.W[:] = W1; parts = [p]
    def strand(way, wide, flat=.5, n=8, side=None):
        way = np.array([way[0], *way], float); wide = [.0008, *wide]; way[0] += (way[1] - way[2]) * .15; rows = []
        for i, w in enumerate(way):
            t = unit(way[min(i + 1, len(way) - 1)] - way[max(i - 1, 0)]); sd = C(*side) if side else unit(np.cross(t, C(0, 1, .2) if abs(t[1]) < .9 else C(0, 0, 1))); u = np.cross(sd, t); k = wide[i]; rows.append([w + sd * np.cos(q) * k + u * np.sin(q) * k * flat for q in np.arange(n) / n * 2 * np.pi])
        q = tube(rows, np.tile(W1, (len(rows), 1)), ((.0, .0), (.5, .5))); q.tag[:] = 1; return q
    if b.man:                                                                            # locks swept up and over from the brow
        for i, sx in enumerate(np.linspace(-1, 1, 6)):
            a0 = C(sx * h * .50, eye[1] + h * (.70 - .10 * sx * sx), eye[2] + .012 - .020 * sx * sx); k = 1 + .25 * np.sin(i * 2.7); parts.append(strand([a0 + C(0, -.012, -.016), a0 + C(.003, .012, .002) * k, a0 + C(.010, .030, -.004) * k, a0 + C(.018, .038, -.026) * k, a0 + C(.024, .030, -.050) * k], [.010, .0125, .0120, .0085, .0015], .62, 7))
    if not b.man:
        root = C(0, eye[1] + h * .42, b.at[np.unique(b.quads[:, :, 0])][:, 2][s[np.unique(b.quads[:, :, 0])] > .5].min() - .012)
        b.tie = (root + C(0, .004, -.004), C(0, .15, 1), .0195); parts.append(strand([root + v for v in (C(0, -.004, .022), C(0, .004, .002), C(0, .004, -.016), C(0, -.010, -.036), C(0, -.045, -.054), C(0, -.095, -.060), C(0, -.150, -.055), C(0, -.195, -.044), C(0, -.225, -.034))], [.017, .0165, .019, .026, .031, .031, .026, .016, .002], .80, 12, (1, 0, 0)))
        for sx in (-1, 1): parts.append(strand([C(sx * h * .52, eye[1] + h * .55, eye[2] - .010), C(sx * h * .68, eye[1] + h * .10, eye[2] - .020), C(sx * h * .71, eye[1] - h * .35, eye[2] - .026), C(sx * h * .66, eye[1] - h * .72, eye[2] - .024)], [.009, .013, .011, .0025], .6, 7, (0, 0, 1)))
    out = parts[0]; out.tag[:] = 0
    lo, hi = out.uv.reshape(-1, 2).min(0), out.uv.reshape(-1, 2).max(0); out.uv = (out.uv - lo) / (hi - lo) * [.62, 1]
    for i, q in enumerate(parts[1:]): u = q.uv / .5; f = .98 / (len(parts) - 1); q.uv = u * [.33, f * .92] + [.66, .01 + i * f]; out = out + q
    return out
def locks(cv, b, t):
    P, N = cv.P, cv.N; k = C(*t['hair']); x, y, z = P.T; s, crown, eye, r, h = scalp(b); c = np.tile(k, (len(P), 1)); d = P - C(0, eye[1] + h * .2, eye[2] - .07); a = np.arctan2(d[:, 0], d[:, 2])
    if b.man: u = np.where(N[:, 1] > .45, x + z * .22, z * .9 - y * .35 + x * .3) + .002 * np.sin(z * 90)
    else: u = np.where(cv.tag > .5, np.arctan2(x, z - P[:, 2].min()) * .05 + x * .8, np.arctan2(d[:, 0], d[:, 1] + .02) * .055)
    st = np.sin(u * 620 + 2 * scatter(P, 2, .05)) * .5 + np.sin(u * 1500 + 1.3) * .3 + np.sin(u * 205) * .5; c = c * (1 + .20 * st + .10 * scatter(P, 6, .03))[:, None]; band = np.exp(-((d[:, 1] / np.linalg.norm(d, axis=1) - .62) / .16) ** 2); c = mix(c, np.minimum(k * 1.75 + .03, 1), .42 * band * smooth(-.4, .8, st))
    return lit(c, cv, .26, .60)


class Head:
    """the skull to grow things on: at(az, el, off) is a point over the skin, az 0 ahead and 90 to the side where x grows, el up, in degrees"""
    def __init__(self, b):
        import bpy; from mathutils.bvhtree import BVHTree; self.b = b; self.grow, self.crown, self.eye, self.r, self.h = scalp(b); self.c = C(0, self.eye[1] + self.h * .20, self.eye[2] - .080); q = b.quads[(b.weight('Head', 'Neck')[b.quads[:, :, 0]] > .5).all(1)][:, :, 0]; t = np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]])
        self.tree = BVHTree.FromPolygons([tuple(v) for v in b.at], [tuple(v) for v in t.tolist()]); ids = np.unique(q); self.known = cKDTree(b.at[ids]); self.g = self.grow[ids]; self.W = np.eye(21)[B['Head']]
    def way(self, az, el): a, e = np.radians(az), np.radians(el); return C(np.sin(a) * np.cos(e), np.sin(e), np.cos(a) * np.cos(e))
    def on(self, d, off=0.): d = unit(np.asarray(d, float)); a, n, _, _ = self.tree.ray_cast(tuple(self.c + d * .4), tuple(-d)); n = np.array(n); n = n if n @ d > 0 else -n; return np.array(a) + unit(n + d) * off
    def at(self, az, el, off=0.): return self.on(self.way(az, el), off)
    def hairy(self, p): return self.g[self.known.query(p)[1]]
    def over(self, a, b, off, n=6):
        """a way over the skull from one direction to another"""
        off = np.broadcast_to(off, n); a, b = unit(a), unit(b); w = np.arccos(np.clip(a @ b, -1, 1)); return [self.on(a * np.sin((1 - f) * w) + b * np.sin(f * w), o) for f, o in zip(np.linspace(0, 1, n), off)]
    def lay(self, a, b, off, wide, flat):
        """a lock that lies flat on that way"""
        return lock(self.over(a, b, off, len(off)), wide, flat, 7, np.cross(a, b))
def lock(way, wide, flat=.5, n=7, side=None, W=None, root=True):
    way = [np.asarray(w, float) for w in way]; wide = list(wide)
    if root: way = [way[0] + (way[0] - way[1]) * .15, *way]; wide = [.0008, *wide]
    elif wide[0] > .0015: way = [way[0] + (way[0] - way[1]) * .02, *way]; wide = [.0003, *wide]; W = W and [W[0], *W]
    if wide[-1] > .0015: way.append(way[-1] + (way[-1] - way[-2]) * .06); wide.append(.0003); W = W and [*W, W[-1]]
    rows = []
    for i, w in enumerate(way):
        t = unit(way[min(i + 1, len(way) - 1)] - way[max(i - 1, 0)]); sd = side[i] if np.ndim(side) == 2 else C(*side) if side is not None else np.cross(t, C(0, 1, .2) if abs(t[1]) < .9 else C(0, 0, 1)); sd = unit(sd - t * (sd @ t)); u = np.cross(sd, t); rows.append([w + sd * np.cos(q) * wide[i] + u * np.sin(q) * wide[i] * flat for q in np.arange(n) / n * 2 * np.pi])
    W = np.tile(np.eye(21)[B['Head']], (len(rows), 1)) if W is None else np.asarray([W[0], *W] if root else W); q = tube(rows, W); q.tag[:] = 1; return q
def ring(at, axis, wide, thick=.0045, W=None):
    """what ties hair"""
    ax = unit(np.asarray(axis, float)); a = unit(np.cross(ax, (0, 1, .01) if abs(ax[1]) < .9 else (0, 0, 1))); u = np.cross(ax, a); rows = [[at + ax * z + (a * np.cos(q) + u * np.sin(q)) * (wide + o) for q in np.arange(12) / 12 * 2 * np.pi] for z, o in ((-.007, -.003), (-.005, thick * .8), (0, thick), (.005, thick * .8), (.007, -.003))]; return tube(rows, np.tile(np.eye(21)[B['Head']] if W is None else W, (5, 1)))
def cap(b, H, thick, up=0., field=None, rough=0.):
    """what lies close to the skull; its edge goes into the skin"""
    f = H.grow if field is None else field; p = b.cut(f - .02); g = np.clip(p.of(f), 0, 1); p.relax(3, .5); N = p.normals(); high = smooth(H.eye[1] + H.h * .3, H.crown, p.at[:, 1]); p.push((thick + up * high + rough * scatter(p.at, 12, .03)) * g - .003 * (1 - g)); p.W[:] = H.W; return p

def curls(H, points, size, off, seed=3):
    rng = np.random.default_rng(seed); out = []
    for d in points:
        a = H.on(d, off * rng.uniform(.6, 1.25)); n = unit(d); s = unit(np.cross(n, rng.normal(size=3))); u = np.cross(n, s); k = size * rng.uniform(.8, 1.2); turn_ = np.linspace(0, 4.8, 5); way = [a + (s * np.cos(q) + u * np.sin(q)) * k * .62 + n * k * (.35 * q / 5.2 - .1) for q in turn_]; out.append(lock(way, [k * w for w in (.30, .50, .54, .44, .03)], .9, 5, side=n, root=False))
    return out
def spread(n):
    i = np.arange(n) + .5; y = 1 - 2 * i / n; a = i * 2.39996; k = np.sqrt(1 - y * y); return np.stack([k * np.cos(a), y, k * np.sin(a)], 1)

def style(b, k):
    """hair_2 to hair_5: the cap, its locks, and what ties them"""
    H = Head(b); h, eye, r = H.h, H.eye, H.r; tie = []; at, way = H.at, H.way
    if b.man and k == 2: return cap(b, H, .0042, .0050, rough=.0008), [], []                                                                     # cropped
    if b.man and k == 3:                                                                                                                         # long, tied at the neck
        root = way(180, -22); p = H.on(root, .010); L = [H.lay(way(a, 50 - abs(a) * .30), root, [-.004, .003, .006, .0075, .008, .008, .0075, .006, .004], [.010, .015, .018, .019, .018, .016, .013, .010, .007], .36) for a in (-80, -57, -34, -11, 11, 34, 57, 80)]
        L.append(lock([p + C(0, *v) for v in ((.010, .012), (.004, -.004), (-.008, -.022), (-.040, -.036), (-.080, -.040), (-.120, -.034), (-.150, -.024))], [.013, .0125, .018, .023, .022, .015, .002], .75, 10, (1, 0, 0))); return cap(b, H, .0060, .0030), L, [ring(p + C(0, .002, -.008), (0, .55, 1), .0125)]
    if k == 4:                                                                                                                                   # curls
        d = spread(230); e = [H.on(v) for v in d]; g = np.array([H.hairy(v) for v in e]); face = (d[:, 2] > .45) & (d[:, 1] < .35); keep = (g > .55) & ~face
        if not b.man:                                                                                                                            # hers go down past the jaw
            low = (d[:, 1] < .1) & (d[:, 1] > -.85) & (d[:, 2] < .10); keep |= low & (np.array(e)[:, 1] > eye[1] - h * 1.10)
        L = curls(H, d[keep], .0180 if b.man else .0235, .0095 if b.man else .017); return cap(b, H, .0070, .0060), L, []
    if b.man and k == 5:                                                                                                                         # a crest, shaved at the sides
        L = []
        for i, e in enumerate(np.linspace(42, 205, 15)):
            d = C(0, np.sin(np.radians(e)), np.cos(np.radians(e))); t = C(0, np.cos(np.radians(e)), -np.sin(np.radians(e))); a = H.on(d); f = i / 14; tall = .052 * np.sin(np.pi * (.22 + .66 * f)) + .012
            for x in (-1, 0, 1): v = a + C(x * .0085, 0, 0); q = d + C(x * .10, 0, 0) + t * .30; L.append(lock([v - d * .006, v + q * tall * .35, v + q * tall * .72 + t * .004, v + q * tall * (1.02 + .10 * np.sin(i * 2.3 + x)) + t * .014], [.0105, .0115, .0085, .0010], .62, 6, side=t))
        return cap(b, H, .0042, .0022), L, []
    if k == 2:                                                                                                                                   # hers cropped, swept over the brow
        L = [H.lay(way(-50 + 9 * i, 74 - i), way(8 + 13 * i, 20 + 1.4 * i), [-.002, .007, .010, .010, .009, .004], [.008, .013, .015, .014, .010, .0015], .42) for i in range(7)]
        L += [H.lay(way(-70 + 20 * i, 80), way(-150 + 50 * i, 34), [-.002, .007, .009, .008, .003], [.009, .016, .018, .014, .002], .36) for i in range(1, 7)]; return cap(b, H, .0070, .0065, rough=.0010), L, []
    if k == 3:                                                                                                                                   # to the jaw, with a fringe
        L = []
        for a in np.linspace(62, 298, 17):
            top_, s = at(a, 58, .010), at(a, 12, .015); out = unit(C(s[0], 0, s[2] - H.c[2])); e = eye[1] - h * (.92 if abs(a - 180) > 90 else 1.0); L.append(lock([top_, at(a, 36, .015), s, C(0, eye[1] - h * .40, 0) + (s + out * .004) * [1, 0, 1], C(0, e + .012, 0) + (s + out * .002) * [1, 0, 1], C(0, e - .006, 0) + (s - out * .010) * [1, 0, 1]], [.012, .018, .0205, .0205, .0190, .0080], .36, 7, side=np.cross(out, C(0, 1, 0))))
        L += [H.lay(way(a * .55, 72), way(a, 10 + abs(a) * .06), [.004, .012, .014, .012, .009], [.008, .012, .0130, .0115, .0060], .36) for a in np.linspace(-52, 52, 11)]; return cap(b, H, .0090, .0070), L, []
    # two plaits, parted in the middle
    L = []
    for s in (-1, 1):
        root = at(s * 122, -26, .012); L += [H.lay(way(s * a, e), root - H.c, [-.004, .002, .006, .008, .009, .008, .006], [.010, .016, .018, .018, .016, .013, .010], .36) for a, e in ((12, 66), (22, 46), (48, 36), (150, 80), (172, 58), (172, 30))]; J = b.joints; end = C(s * .088, J[3][1] - .075, J[3][2] + .078); mid = C(s * .098, J[3][1] + .012, J[3][2] + .040); way_ = curve3(root, mid, end, 10); on_ = lambda f: H.W * (1 - .7 * smooth(.35, 1, f)) + np.eye(21)[B['Chest']] * .7 * smooth(.35, 1, f)
        for i in range(9):
            f = i / 9; t = unit(way_[i + 1] - way_[i]); u = unit(np.cross(t, C(0, 0, 1))); w = .0170 - .0050 * f; q = (1 if i % 2 else -1) * u; a = way_[i] - t * .008
            L.append(lock([a - q * w * .45 - t * .003, a + q * w * .10 + t * .007, a + q * w * .36 + t * .018, a - q * w * .10 + t * .031], [w * .40, w * .92, w * .92, w * .25], .85, 6, W=[on_(f)] * 4, root=False))
        e = way_[-1]; t = unit(way_[-1] - way_[-2]); tie.append(ring(e - t * .004, t, .0068, .0036, on_(1))); L.append(lock([e, e + t * .012, e + t * .026, e + t * .040], [.0060, .0110, .0085, .0008], .8, 7, W=[on_(1)] * 4, root=False))
    return cap(b, H, .0060, .0035), L, tie
def curve3(a, m, e, n): f = np.linspace(0, 1, n)[:, None]; k = m * 2 - (a + e) / 2; return a * (1 - f) ** 2 + k * 2 * f * (1 - f) + e * f * f

def beard(b):
    H = Head(b); eye, r = H.eye, H.r; at = b.at; ax = np.abs(at[:, 0]); y, z = at[:, 1], at[:, 2]; G = Ground(b.cut(b.weight('Head', 'Neck') - .5)); m = np.array(lips_at(b)); mid = (ax < .012) & (b.weight('Head') > .5) & (y < m[1]) & (z > m[2] - .022); chin = y[np.intersect1d(np.where(mid)[0], np.unique(b.quads[:, :, 0]))].min()
    ear = eye[2] - .078; back = np.clip((m[2] - z) / (m[2] - ear), 0, 1); up = m[1] + r * (1.05 + .1 * smooth(.6, 0, ax / r) ) + (eye[1] - m[1] - r * .4) * smooth(.30, 1., back) - r * .75 * np.exp(-((ax / r - 2.6) / .9) ** 2); low = chin - .010 + (m[1] - chin - r * .1) * back ** 1.5
    lips = np.hypot(ax / (r * 1.95), (y - m[1] + r * .04) / (r * .66)) - 1; f = np.minimum(np.minimum(up - y, y - low) / .006, np.minimum(lips * r / .004, (z - ear - .004) / .006)); f = np.where(b.weight('Head', 'Neck') > .5, f, -1)
    p = b.cut(f - .02); g = np.clip(p.of(f), 0, 1); p.relax(2, .4); q = p.at; down = smooth(m[1] - r * .8, chin, q[:, 1]) * smooth(.75, .2, (m[2] - q[:, 2]) / (m[2] - ear)); p.push((.0036 + .0075 * down + .0009 * scatter(q, 5, .018)) * g - .0025 * (1 - g)); p.at[:, 1] -= .012 * down * g; p.W[:] = H.W; L = []
    for i, x in enumerate(np.linspace(-1, 1, 7)): a = C(x * .030, chin + .006 + .012 * x * x, m[2] - .010 - .024 * x * x); L.append(lock([a + C(0, .012, .002), a + C(0, -.006, .006), a + C(-x * .004, -.022, .003), a + C(-x * .010, -.036 + .010 * x * x, -.004)], [.007, .0100, .0085, .001], .75, 6, (1, 0, 0)))
    for s in (-1, 1): L.append(G.strip([(s * r * u, m[1] + r * v) for u, v in ((.05, .92), (.7, .95), (1.4, .72), (2.05, .20), (2.35, -.55))], [.0030, .0060, .0062, .0050, .0010], .0030, .0042)); L[-1].tag[:] = 1; L[-1].W[:] = H.W
    return p, L, []
def lips_at(b): cv = Canvas(b.piece(b.weight('Head') > .5), 512); m = cv.mask('lips') > .5; return cv.P[m].mean(0)
def brows(b, head):
    """a strip of hair over each eye, where skin() would paint it"""
    G = Ground(head); eye = (b.eyes['L'][0] + b.eyes['R'][0]) / 2; r = b.eyes['L'][1]; ex = abs(b.eyes['L'][0][0]); out = []
    for s in (-1, 1):
        q = np.array([-1.25, -1.08, -.6, 0, .7, 1.35, 1.95]); k = np.array([.35, .85, 1., 1., .85, .55, .10]) * r * (.29 if b.man else .19); y = eye[1] + r * (1.62 if b.man else 1.72) + r * (.17 * q - .19 * q * q) - r * .05; o = G.strip([(s * (ex + a * r), c) for a, c in zip(q, y)], k, .0002, .0012 if b.man else .0009, 8); o.W[:] = np.eye(21)[B['Head']]; o.tag[:] = 1; out.append(o)
    return out

def strands(cv, b, whose, many, fine=1.):
    """hair of the other styles: strokes along each lock, round the crown on the cap. whose: 0 the cap, then the locks, then the ties"""
    P, N = cv.P, cv.N; k = C(*[GREY['hair']] * 3); s, crown, eye, r, h = scalp(b); d = P - C(0, eye[1] + h * .2, eye[2] - .07); on = whose[cv.face]; q = cv.piece.uv; lo = np.array([q[whose == i].reshape(-1, 2).min(0) for i in range(whose.max() + 1)]); hi = np.array([q[whose == i].reshape(-1, 2).max(0) for i in range(whose.max() + 1)]); along = (cv.UV - lo[on]) / (hi - lo)[on]
    u = np.where(on == 0, np.arctan2(d[:, 0], d[:, 1] + .02) * .055 * fine, np.abs(along[:, 0] - .5) * .055 + on * .017); st = np.sin(u * 620 + 2 * scatter(P, 2, .05)) * .5 + np.sin(u * 1500 + 1.3) * .3 + np.sin(u * 205) * .5
    if not many: st = scatter(P * [1, .5, .6], 21, .0045) * .75 + scatter(P * [1, .5, .5], 22, .012) * .45
    c = np.tile(k, (len(P), 1)) * (1 + .18 * st + .10 * scatter(P, 6, .03))[:, None]; own = np.random.default_rng(4).normal(size=whose.max() + 1); own[0] = 0; c = c * (1 + .06 * own[on])[:, None]
    shine = np.where(on == 0, np.exp(-((d[:, 1] / np.linalg.norm(d, axis=1) - .62) / .16) ** 2), np.exp(-((along[:, 1] - .45) / .20) ** 2)); c = mix(c, k * 1.45, .42 * shine * smooth(-.4, .8, st)); c = np.where((on > 0)[:, None], c * (.80 + .20 * smooth(0, .25, along[:, 1]))[:, None], c * (.90 if many else 1))
    return lit(np.where((on > many)[:, None], C(*CLOTH['band']), c), cv, .26, .60)


def joined(a, b): return dict(a, tris=np.concatenate([a['tris'], b['tris'] + len(a['at'])]), **{k: np.concatenate([a[k], b[k]]) for k in ('at', 'normal', 'uv', 'joints', 'weights')})

def make(out, who, size=1024):
    b = Body(**WHO[who]); b.who, b.man = who, who == 'm'; mine = TONE[who]; t = plain(mine); J = b.joints; name = f'rider_{who}'; folder = f'{out}/people/{name}'; os.makedirs(folder, exist_ok=True)
    head = b.piece((b.weight('Head', 'Neck') > .10) & (b.at[:, 1] > J[3][1] - .045) | ((b.at[:, 1] > J[3][1] - .045) & (np.abs(b.at[:, 0]) < .085) & (b.at[:, 1] > J[2][1])))
    tp, arms = top(b); sh, calves, sk = legs(b); hd = hands(b); (so, info) = shoes(b); hr = hair(b); ey, eyefile = eyes(b, t); every = [head, tp, arms, sh, calves, sk, hd, so, hr]; dress = {}
    # what has a material of its own is cut out along clean lines
    cream, high = marked(tp, b); more = tp.beside(laces(tp, high)); cream = np.where(more > 0, 2, np.r_[cream, np.zeros(len(more) - len(cream), int)]); stripe, _ = striped(sh, b); rings = ringed(sk); g, = hd.slice(hd.glove - .5, None, [hd.glove]); bare = hd.middle(g) < .5
    brow = head.beside(brows(b, head), .05, 4) > 0; tied = hr.beside([ring(*b.tie)] if not b.man else [], .05, 6) > 0
    DYE = dict(skin=mine['skin'], hair=mine['hair'], jersey=CLOTH['jersey'], shorts=CLOTH['shorts'])
    def lay(p, tag, f, size=size, dab=.006, much=.6, play=.022):
        # the head has to look right under any hair, or none
        o = occlusion(p, [q for q in every if q is not p and not (p is head and q is hr)]); cv = Canvas(p, size, o); return cv, cv.save(f'{name}_{tag}', cv.paint(f(cv), dab, much, play=play))
    def write(file, parts, body=False):
        """parts: canvas, picture, roughness and the faces of each material"""
        M = Model('engine'); skeleton(M, b); done = []; made = {}
        for cv, pic, rough, split in parts:
            for m, faces in split.items():
                if faces is not None and not faces.any(): continue
                key = (m, pic); made[key] = made.get(key) or [M.material(m, kind='plain', rough=rough, colour_map=pic, **(dict(colour=dye(m, DYE[m])) if m in DYE else {}))]; done.append(part(cv, made[key][0], cv.piece, slice(None) if faces is None else faces))
                if 'shorts' in split and m != 'cream' and (under := tucked(cv.piece, faces)) and under[1] is not None: done[-1] = joined(done[-1], part(cv, made[key][0], under[0], under[1], cv.piece.normals()))
        M.place(M.mesh(done), name=file, **({} if body else dict(body=name))); M.save(f'{folder}/{file}.glb'); dress[file] = sum(len(d['tris']) for d in done)
    ey.piece = ey; bald = lambda cv: skin(cv, b, t)
    def scalped(cv): c = skin(cv, b, t, True, False); on = brow[cv.face]; q = C(*t['hair']) * .62 * (1 + .25 * np.sin(cv.P[:, 0] * 2600 + cv.P[:, 1] * 1500))[:, None]; return np.where(on[:, None], q, c)
    write(name, [(*lay(head, 'head', scalped, size, .0035, .45), .62, dict(skin=~brow, hair=brow)), (ey, eyefile, .25, dict(eyes=None))], True)
    def tuft(cv): c = locks(cv, b, t); return np.where(tied[cv.face][:, None], lit(np.tile(C(*CLOTH['band']), (len(c), 1)), cv, .26, .6), c)
    write('hair', [(*lay(hr, 'hair', tuft, size // 2, .004, .4), .60, dict(hair=~tied, cream=tied))])
    for file, (p, L, ties) in {**{f'hair_{k}': style(b, k) for k in (2, 3, 4, 5)}, **({'beard': beard(b)} if b.man else {})}.items():
        n = len(L); whose = p.beside(L + ties, .55 if n else .1, 12 if n > 40 else 6); every = [head, tp, p]; write(file, [(*lay(p, file, lambda cv: strands(cv, b, whose, n), size if n > 12 else size // 2, .003, .12), .60, dict(hair=whose <= n, cream=whose > n))])
    every = [head, tp, arms, sh, calves, sk, hd, so, hr]
    write('top', [(*lay(tp, 'top', lambda cv: jersey(cv, b, cream), size, .005, .5), .85, dict(jersey=cream == 0, cream=cream > 0)), (*lay(arms, 'arms', bald, size // 2), .62, dict(skin=None))])
    write('legs', [(*lay(sh, 'shorts', lambda cv: shorts(cv, b, stripe), size // 2, .005, .5), .70, dict(shorts=stripe == 0, jersey=stripe == 1, cream=stripe == 2)), (*lay(calves, 'calves', bald, size // 2), .62, dict(skin=None)), (*lay(sk, 'socks', lambda cv: socks(cv, b, rings), size // 2, .003, .3), .9, dict(cream=rings == 0, jersey=rings == 1))])
    write('hands', [(*lay(hd, 'hands', lambda cv: gloves(cv, b, t, bare), size // 2, .003, .45), .7, dict(gloves=~bare, skin=bare))])
    write('shoes', [(*lay(so, 'shoes', lambda cv: shoe(cv, info), size // 2, .003, .45), .6, dict(shoes=None))])
    under = dict(hair=['helm'], top=['torso'], legs=['legs'], hands=['arms'], shoes=['boots'])
    json.dump(dict(pieces=[dict(file=k, kind=k, under=v, default=True) for k, v in under.items()]), open(f'{folder}/{name}.json', 'w'), indent=1); print(name, dress, sum(dress.values())); return b

if __name__ == '__main__':
    for w in (sys.argv[2] if len(sys.argv) > 2 else 'mf'): make(sys.argv[1], w)
