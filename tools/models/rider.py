"""The rider, a man and a woman, and what they wear before they own anything: python3 rider.py OUT [m|f] [look]
Writes people/rider_m with the head as the body and hair, top, legs, hands and shoes as pieces of its own, each giving way to gear in its slot."""
import json, os, sys
import numpy as np
from person import *
from glb import Model

WHO = dict(
    m=dict(tall=1.57, head=1.07, hands=1.14, male=1., old=.12, muscle=.95, weight=.42, **{'head/head-square': .55, 'chin/chin-width': .5, 'chin/chin-prominent': .45, 'chin/chin-height': .2, 'nose/nose-hump': .25, 'nose/nose-scale-vert': .25, 'eyes/lr-eye-scale': .35, 'neck/neck-scale-horiz': .35, 'cheek/lr-cheek-bones': .45, 'eyebrows/eyebrows-trans': -.3}),
    f=dict(tall=1.50, head=1.08, hands=1.08, male=0., old=.06, muscle=.72, weight=.40, **{'head/head-oval': .3, 'chin/chin-prominent': .2, 'eyes/lr-eye-scale': .6, 'mouth/mouth-scale-vert': .35, 'cheek/lr-cheek-bones': .5, 'nose/nose-scale-horiz': -.2}))
TONE = dict(m=dict(skin=(.74, .535, .40), hair=(.40, .235, .115), eye=(.17, .30, .36), lips=(.62, .36, .29)), f=dict(skin=(.80, .60, .47), hair=(.47, .165, .075), eye=(.22, .45, .27), lips=(.68, .30, .27)))
CLOTH = dict(jersey=(.47, .085, .075), band=(.80, .70, .47), shorts=(.115, .115, .135), sock=(.80, .75, .63), leather=(.345, .195, .10), sole=(.12, .10, .09), lace=(.82, .74, .55))
C = lambda *c: np.array(c, float)
def mix(a, b, t): t = np.asarray(t)[:, None] if np.ndim(t) else t; return np.asarray(a) * (1 - t) + np.asarray(b) * t
def lit(c, cv, top=.20, deep=.55, warm=.06):
    """painted light: from above, darker below and in folds, a warm edge"""
    up = cv.N[:, 1] * .5 + .5; ao = np.clip(cv.light, 0, 1) ** 1.3; v = (1 - deep) + deep * ao; v = v * (1 - top + 2 * top * up); c = np.asarray(c) * v[:, None]; return c * (1 + warm * (ao - .6)[:, None] * C(1, .1, -.8))
def line(d, wide, soft=.5): return 1 - smooth(wide * (1 - soft), wide * (1 + soft), np.abs(d))
def folds(P, seed, size, ax): Q = P / np.array(ax); return scatter(Q, seed, size)


def skin(cv, b, t, face=False):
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
    c = mix(c, C(*t['hair']) * .55, (1 - smooth(thick * .6, thick * 1.25, np.abs(y - by))) * (thick > r * .03) * smooth(.05, .3, cv.N[:, 2]) * .95)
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

def jersey(cv, b):
    P, N = cv.P, cv.N; x, y, z = P.T; J = b.joints; c = np.tile(C(*CLOTH['jersey']), (len(P), 1)); k = CLOTH['band']; low = J[0][1] - .015; chest = J[2][1] + .42 * (J[3][1] - J[2][1])
    side = smooth(.35, .75, np.abs(N[:, 0])) * smooth(.5, .3, cv.W[:, 6] + cv.W[:, 10] + cv.W[:, 5] + cv.W[:, 9]); c = mix(c, C(*CLOTH['jersey']) * .48, side * .85)
    trunk = cv.W[:, 6] + cv.W[:, 10] < .45; d = y - chest - .10 * np.abs(x)                                               # a chevron across the chest and the back
    band = (1 - smooth(.017, .019, np.abs(d))) * trunk; c = mix(c, C(*k), band); c = mix(c, C(*k) * .95, (1 - smooth(.0035, .0050, np.abs(d + .030))) * trunk); c = mix(c, C(*CLOTH['jersey']) * .35, line(np.abs(d) - .0195, .0022) * trunk)
    c = c * (1 + .12 * folds(P, 11, .10, (1, .55, 1)) + .05 * scatter(P, 5, .025))[:, None]
    front = N[:, 2] > .2; neck = J[3][1]; slit = (np.abs(x) < .0035) & front & (y > chest + .028); c = mix(c, C(.10, .03, .03), slit * .9)                                       # the laced slit
    for i in range(4):
        h = chest + .034 + i * .0145
        for s in (-1, 1): c = mix(c, C(*CLOTH['lace']), line((y - h) - s * x * .55, .0022) * (np.abs(x) < .0125) * front); c = mix(c, C(.75, .55, .22), (np.hypot(np.abs(x) - .0135, y - h - .0075) < .0030) * front)
    rear = N[:, 2] < -.1; h = low + .117; inside = (np.abs(x) < .108) & rear                                               # pockets
    c = mix(c, C(*k) * .92, ((np.abs(y - h) < .0050) & inside) * 1.); c = mix(c, C(*CLOTH['jersey']) * .30, line(y - h - .0075, .003) * inside * .9)
    for s in (-.036, .036): c = mix(c, C(*CLOTH['jersey']) * .42, line(x - s, .0022) * inside * (y < h - .004) * (y > low + .02))
    for s in (-.108, .108): c = mix(c, C(*CLOTH['jersey']) * .42, line(x - s, .0022) * rear * (y < h) * (y > low + .02))
    c = mix(c, C(*k), (cv.tag == 1) * 1.); c = mix(c, C(*k), (cv.tag == 3) * 1.); c = mix(c, C(*CLOTH['jersey']) * .5, (cv.tag == 2) * .9)
    return lit(c, cv, .24, .62)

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

def shorts(cv, b):
    P, N = cv.P, cv.N; x, y, z = P.T; s = C(*CLOTH['shorts']); c = np.tile(s, (len(P), 1)); c = c * (1 + .22 * folds(P, 21, .07, (1, .5, 1)) + .10 * scatter(P, 7, .02))[:, None]
    out = smooth(.55, .85, N[:, 0] * np.sign(x)); c = mix(c, C(*CLOTH['jersey']) * .95, out * smooth(b.joints[0][1] + .03, b.joints[0][1] - .03, y)); c = mix(c, s * .4, line(out - .5, .12) * .8); c = mix(c, C(*CLOTH['band']), (cv.tag == 1) * 1.)
    return lit(c, cv, .30, .55)
def socks(cv, b):
    y = cv.P[:, 1]; c = np.tile(C(*CLOTH['sock']), (len(y), 1)) * (1 + .05 * np.sin(np.arctan2(cv.P[:, 2] - np.where(cv.P[:, 0] < 0, b.joints[15][2], b.joints[19][2]), cv.P[:, 0] - np.where(cv.P[:, 0] < 0, b.joints[15][0], b.joints[19][0])) * 26))[:, None]
    h = cv.P[cv.tag == 1][:, 1].min() if (cv.tag == 1).any() else .2; c = mix(c, C(*CLOTH['jersey']), line(y - h + .004, .0045, .2)); c = mix(c, C(*CLOTH['jersey']), line(y - h + .019, .0045, .2)); return lit(c, cv, .2, .6)

def hands(b):
    J = b.joints; w = b.weight('Hand.L', 'Hand.R'); u = np.where(b.at[:, 0] < 0, b.along('LowerArm.L'), b.along('LowerArm.R')); arm = b.weight('LowerArm.L', 'LowerArm.R', 'Hand.L', 'Hand.R') > .5; p = b.cut(np.where(arm, .2, -.2), u - .86); tips = p.of(b.finger); far = np.zeros(len(p.at))
    for s in 'LR': hand, ahead, across, palm = b.palm[s]; m = (p.at[:, 0] < 0) == (s == 'L'); far[m] = (p.at[m] - hand) @ palm
    p.glove = 1 - smooth(.55, .8, tips * smooth(.018, .030, far * 1.0)); p.push(.0022 * p.glove)
    for ring in p.loops():
        c = p.at[ring].mean(0); s = 'L' if c[0] < 0 else 'R'; hem(p, ring, .003, J[B['LowerArm.' + s]] - J[B['Hand.' + s]], tag=1)
    p.glove = np.r_[p.glove, np.ones(len(p.at) - len(p.glove))]; return p
def gloves(cv, b, t, g):
    c = mix(skin(cv, b, t) , 0, 0); l = C(*CLOTH['leather']); q = np.tile(l, (len(c), 1)) * (1 + .14 * scatter(cv.P, 8, .03))[:, None]; q = mix(q, l * .5, (cv.tag == 1) * .8); q = lit(q, cv, .26, .6); c = mix(c, l * .35, line(g - .5, .30) * .9); return mix(c, q, smooth(.45, .55, g))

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
        parts.append(strand([root + v for v in (C(0, -.004, .022), C(0, .004, .002), C(0, .004, -.016), C(0, -.010, -.036), C(0, -.045, -.054), C(0, -.095, -.060), C(0, -.150, -.055), C(0, -.195, -.044), C(0, -.225, -.034))], [.017, .0165, .019, .026, .031, .031, .026, .016, .002], .80, 12, (1, 0, 0)))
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
    if not b.man: tie = np.abs(np.linalg.norm(P - C(0, eye[1] + h * .42 + .004, P[cv.tag < .5][:, 2].min() - .004), axis=1)) < .021; c = np.where((tie & (cv.tag > .5))[:, None], C(*CLOTH['band']), c)
    return lit(c, cv, .26, .60)


def make(out, who, size=1024):
    b = Body(**WHO[who]); b.who, b.man = who, who == 'm'; t = TONE[who]; J = b.joints; name = f'rider_{who}'; folder = f'{out}/people/{name}'; os.makedirs(folder, exist_ok=True)
    head = b.piece((b.weight('Head', 'Neck') > .10) & (b.at[:, 1] > J[3][1] - .045) | ((b.at[:, 1] > J[3][1] - .045) & (np.abs(b.at[:, 0]) < .085) & (b.at[:, 1] > J[2][1])))
    tp, arms = top(b); sh, calves, sk = legs(b); hd = hands(b); (so, info) = shoes(b); hr = hair(b); ey, eyefile = eyes(b, t); every = [head, tp, arms, sh, calves, sk, hd, so, hr]; dress = {}
    def lay(p, tag, f, size=size, dab=.006, much=.6, extra=None, along=None, play=.022):
        o = occlusion(p, [q for q in every if q is not p]); cv = Canvas(p, size, o); g = None
        if extra is not None: q = Canvas(p, size, extra); g = q.light
        col = f(cv) if g is None else f(cv, g); col = cv.paint(col, dab, much, play=play, along=None if along is None else np.tile(unit(C(*along)), (len(cv.P), 1))); return cv, cv.save(f'{name}_{tag}', col)
    def write(file, parts, body=False):
        M = Model('engine'); skeleton(M, b); done = []
        for i, (cv, pic, rough) in enumerate(parts): done.append(part(cv, M.material(f'{file}_{i}', kind='plain', rough=rough, colour_map=pic), cv.piece if isinstance(cv, Canvas) else cv))
        M.place(M.mesh(done), name=file, **({} if body else dict(body=name))); M.save(f'{folder}/{file}.glb'); dress[file] = sum(len(d['tris']) for d in done)
    ey.piece = ey
    write(name, [(*lay(head, 'head', lambda cv: skin(cv, b, t, True), size, .0035, .45), .62), (ey, eyefile, .25)], True)
    write('hair', [(*lay(hr, 'hair', lambda cv: locks(cv, b, t), size // 2, .004, .4), .60)])
    write('top', [(*lay(tp, 'top', lambda cv: jersey(cv, b), size, .005, .5), .85), (*lay(arms, 'arms', lambda cv: skin(cv, b, t), size // 2), .62)])
    write('legs', [(*lay(sh, 'shorts', lambda cv: shorts(cv, b), size // 2, .005, .5), .70), (*lay(calves, 'calves', lambda cv: skin(cv, b, t), size // 2), .62), (*lay(sk, 'socks', lambda cv: socks(cv, b), size // 2, .003, .3), .9)])
    write('hands', [(*lay(hd, 'hands', lambda cv, g: gloves(cv, b, t, g), size // 2, .003, .45, extra=hd.glove), .7)])
    write('shoes', [(*lay(so, 'shoes', lambda cv: shoe(cv, info), size // 2, .003, .45), .6)])
    under = dict(hair=['helm'], top=['torso'], legs=['legs'], hands=['arms'], shoes=['boots'])
    json.dump(dict(pieces=[dict(file=k, kind=k, under=v, default=True) for k, v in under.items()]), open(f'{folder}/{name}.json', 'w'), indent=1); print(name, dress, sum(dress.values())); return b

if __name__ == '__main__':
    for w in (sys.argv[2] if len(sys.argv) > 2 else 'mf'): make(sys.argv[1], w)
