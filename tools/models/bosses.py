"""The eight who hold the gates: python3 bosses.py OUT [names]
Writes people/gate1 ... gate8: whole bodies on the same 21 bones as the riders, weapon in hand. How they move is Game/Bosses.cs."""
import math, os, sys
import numpy as np
from gear import *
from gear import skin as own
import rider, person, gear
from scipy.spatial import cKDTree
from person import PARENT, BONES
from rider import eyes, C, mix, lit, line, smooth
from person import Canvas, part, occlusion, tube, Piece, PICTURES

def painted(g, b, name, tone, pieces, marks=None, size=1024):
    """skin that shows, painted: head and whatever else is bare; and the eyes"""
    done = []
    for tag, p in pieces.items():
        cv = Canvas(p, size if tag == 'head' else size // 2 if len(pieces) > 1 else size, occlusion(p)); col = rider.skin(cv, b, tone, tag == 'head')
        if marks and tag == 'head': col = marks(cv, col)
        done.append((cv, cv.save(f'{name}_{tag}', cv.paint(col, .0035, .45, play=.02))))
    ey, f = eyes(b, tone)
    return lambda M: [part(cv, M.material(f'{name}_{i}', kind='plain', rough=.62, colour_map=pic), cv.piece) for i, (cv, pic) in enumerate(done)] + [part(ey, M.material(f'{name}_eyes', kind='plain', rough=.25, colour_map=f), ey)]
class Suit(gear.Suit):
    """clothes that show an inside at their openings, instead of nothing"""
    reach = .055
    def fit(self, p, mat, trim=None, tint=1.0):
        for ring in p.loops():
            if len(ring) > 8 and p.W is not None:
                for _ in range(4): p.at[ring] = .5 * p.at[ring] + .25 * (p.at[np.roll(ring, 1)] + p.at[np.roll(ring, -1)])
        super().fit(p, mat, trim, tint); rings = [q for q in p.loops() if len(q) > 5]
        if not rings: return self
        d = cKDTree(p.at[np.concatenate(rings)]).query(p.at)[0]; f = p.quads[(d < np.asarray(self.reach))[p.quads].any(1)]; c = np.concatenate([f[:, [0, 1, 2]].ravel(), f[:, [0, 2, 3]].ravel()]); P = p.at - p.normals() * .0012
        return self.add(P[c], P[c][:, :2] * 4, np.arange(len(c)).reshape(-1, 3), mat, .55, False, p.W[c])
gear.__dict__['Suit'], PLAIN = Suit, gear.Suit
def vest(g, b, mat, arm=.5, low=-.03, push=.0035):
    """what shows between a short sleeve and the shirt"""
    x, y, z = b.at.T; J = b.joints; t, _ = limb(b, 'UpperArm'); far = b.weight('LowerArm.L', 'LowerArm.R', 'Hand.L', 'Hand.R'); w = b.weight('UpperArm.L', 'UpperArm.R'); collar = J[3][1] - .30 * (z - J[3][2]) - y - .01 + 1.6 * np.maximum(0, np.hypot(x, np.minimum(z - J[3][2], 0)) - .072); collar = np.where(y > J[3][1] + .035, J[3][1] - y, collar); p = b.cut(collar, y - J[0][1] - low, .4 - far, np.where(w > .3, arm - t, .2)); p.relax(10, .5); p.push(push); return g.fit(p, mat)
def headpiece(b): J = b.joints; return b.piece((b.weight('Head', 'Neck') > .10) & (b.at[:, 1] > J[3][1] - .045) | ((b.at[:, 1] > J[3][1] - .045) & (np.abs(b.at[:, 0]) < .085) & (b.at[:, 1] > J[2][1])))
def who(name, man=True, **k): b = Body(**k); b.who, b.man = name, man; return b

# ---- clothes that several wear

def coat(g, b, mat, trim, low=.05, push=.012, seed=2, collar=.006, open_=0):
    J = b.joints; hip = J[0][1]; p = trunk(b, hip + low, J[3][1] + .002, push, relax=50, folds=.003, seed=seed); edge(b, p, .003, .010, .008, collar); g.fit(p, mat, trim); return p
def on_side(p, way):
    """the point of a piece ahead of (or behind) a place x, y, evened out over its neighbours"""
    N = p.normals(); P = p.at[N[:, 2] * way > .12]; tree = cKDTree(P[:, :2])
    def at(y, x): d, i = tree.query((x, y), 5); w = 1 / (d + .004); return V(x, y, (P[i, 2] * w).sum() / w.sum())
    return at
def on_front(p): return on_side(p, 1)
def on_back(p): return on_side(p, -1)
def sleeves(g, b, mat, cuff, push=.010, end=.90):
    g.fit(sleeve(b, 'UpperArm', .04, .99, push, 12, .002, .004, hard=False, folds=.0025), mat, mat); g.fit(sleeve(b, 'LowerArm', -.02 + .04, end, push * .9, 12, .003, .016, (0, .004), hard=False, folds=.002), mat, cuff)
def trousers(g, b, mat, end=.86, push=.0085, high=.07):
    y = b.at[:, 1]; tl, _ = limb(b, 'LowerLeg'); leg = b.weight('Hips', 'UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R', 'Spine') > .5; q = b.cut(np.where(leg, .2, -.2), end - tl, b.joints[0][1] + high - y); q.relax(12, .5); q.push(push + .0025 * scatter(q.at / [1, .45, 1], 8, .07)); outside(b, q, push * .8); [rider.hem(q, r, .002, (0, -1, 0), push) for r in q.loops() if len(r) > 6 and q.at[r].mean(0)[1] < b.joints[0][1] * .7]; return g.fit(q, mat)
def skirt(g, b, mat, trim, long, wide=.05, parts=((2, 34),), start=.05, sides=False, follow=.55, grow=.014, mid=.04):
    """panels from the hips down; parts in steps of 5 degrees from ahead"""
    hip = b.joints[0][1]
    for s, sx in (('L', -1), ('R', 1)):
        for a0, a1 in parts:
            rows, w = [], []; m = max(5, int((a1 - a0) / 2.5) + 1)
            for t in np.linspace(0, 1, 9):
                yy = hip + start - t * long; r = round_at(b, max(yy, hip - .05), grow + wide * t, 72); K = np.linspace(a0, a1, m) * sx; row, ww = [], []
                for q in K: i = int(math.floor(q)) % 72; f = q - math.floor(q); P = r[i] * (1 - f) + r[(i + 1) % 72] * f; row.append(V(P[0], yy, P[2]) + unit(V(P[0], 0, P[2])) * .010 * math.sin(q * 1.35) * t); ahead = math.cos(math.radians(q * 5)); k = np.clip(.25 + follow * t * (1 if ahead > 0 else .55), 0, .95) * min(1, abs(P[0]) / mid); ww.append(on('Hips', 1 - k) + on('UpperLeg.' + s, k))
                rows.append(row if sx > 0 else row[::-1]); w.append(ww if sx > 0 else ww[::-1])
            cloth(g, rows, np.array(w), mat, .005, trim, sides)
def buttons(g, f, ys, x, mat='brass', r=.009, two=True):
    for y in ys:
        for s in ((-1, 1) if two else (1,)): g.lathe([(r, -.002), (r, .003), (r * .7, .006), (0, .006)], f(y, s * x) + V(0, 0, .002), (0, 0, 1), 12, mat)
def stripes(pole, colours, n): pass
def eyes_(b): h = Skull(b); return h, h.eye[1], h.r, b.eyes['R'][0]
def spectacles(g, b, mat, r=.030, thick=.006, square=False, wing=0.0):
    h, y, e, R = eyes_(b); g.hang('Head'); k = r
    for s in (-1, 1):
        c = V(s * abs(R[0]) * 1.06, y - .002, R[2] + e * 1.35); a = np.arange(14) * 2 * math.pi / 14; way = [c + V(math.cos(q) * k * 1.05, math.sin(q) * k * (.8 if square else 1) + wing * max(0, s * math.cos(q)) * max(0, math.sin(q) + .3), -.10 * k * abs(math.cos(q))) for q in a]; g.sweep(way, ROUND(6), thick, mat, side=(0, 0, 1), closed=True); g.tube(c + V(s * k * 1.05, .004, -.004), V(s * (h.x + .006), y + .004, h.z), thick, mat, n=6)
    c = V(0, y + .002, R[2] + e * 1.55); g.sweep([V(-abs(R[0]) * 1.06 + k, y, c[2] - .006), c + V(0, .004, 0), V(abs(R[0]) * 1.06 - k, y, c[2] - .006)], ROUND(6), thick, mat, side=None)
def tash(g, b, mat, wide=.050, thick=.020, droop=.016, curl=0.0):
    h, y, e, R = eyes_(b); g.hang('Head'); P = b.at[own(b)]; m = P[(np.abs(P[:, 0]) < .008) & (P[:, 1] < y - e * 2.6) & (P[:, 1] > y - e * 4.2)]; c = V(0, y - e * 3.35, m[:, 2].max() + .002)
    for s in (-1, 1): g.sweep(curve([c + V(0, .002, 0), c + V(s * wide * .45, .003, -.004), c + V(s * wide * .85, -droop * .6, -.016), c + V(s * wide * 1.10, -droop + curl, -.024)], 5), SQUARE(.55), [(thick * .7, thick * .8), (thick, thick), (thick * .7, thick * .7), (.002, .002)], mat, side=(0, 1, 0))
def tone(skin_, hair, eye=(.25, .30, .33), lips=(.60, .33, .29)): return dict(skin=skin_, hair=hair, eye=eye, lips=lips)
def letters(g, text, at, size, mat, m=None, thick=.004):
    """flat words out of strokes"""
    F = dict(S='1100 0001 0111 1110 10', O=0)
    x = -len(text) * size * .36; m = np.eye(3) if m is None else m
    PATH = dict(S=[(1, .85), (.7, 1), (.3, 1), (0, .78), (.3, .55), (.7, .47), (1, .24), (.7, 0), (.3, 0), (0, .15)], T=[[(0, 1), (1, 1)], [(.5, 1), (.5, 0)]], O=[(.5, 1), (.95, .8), (1, .5), (.95, .2), (.5, 0), (.05, .2), (0, .5), (.05, .8), (.5, 1)], P=[(0, 0), (0, 1), (.7, 1), (1, .78), (.7, .52), (0, .5)], E=[[(1, 1), (0, 1), (0, 0), (1, 0)], [(0, .5), (.8, .5)]], V=[(0, 1), (.5, 0), (1, 1)], I=[(.5, 0), (.5, 1)], C=[(1, .85), (.6, 1), (.1, .8), (0, .5), (.1, .2), (.6, 0), (1, .15)], N=[(0, 0), (0, 1), (1, 0), (1, 1)], R=[[(0, 0), (0, 1), (.7, 1), (1, .78), (.7, .52), (0, .5)], [(.5, .5), (1, 0)]], D=[(0, 0), (0, 1), (.6, 1), (1, .7), (1, .3), (.6, 0), (0, 0)], U=[(0, 1), (0, .25), (.3, 0), (.7, 0), (1, .25), (1, 1)], **{'1': [(.2, .8), (.5, 1), (.5, 0)], '2': [(0, .8), (.4, 1), (.9, .85), (.8, .5), (0, 0), (1, 0)], '3': [(0, .9), (.5, 1), (.95, .78), (.45, .52), (1, .25), (.5, 0), (0, .1)]})
    for ch in text:
        if ch in PATH:
            q = PATH[ch]; q = q if isinstance(q[0], list) else [q]
            for s in q: g.sweep([np.asarray(at) + m @ V(x + u * size * .55, (v - .5) * size, 0) for u, v in s], SQUARE(.2), (size * .15, thick), mat, side=m @ V(0, 0, 1) if False else None)
        x += size * .74

def wig(g, b, mat, push=.007, top=None, wild=0.0, line_=-.02):
    """hair as the scalp grows it, its edge turned in to the skin; top: only up to this height"""
    s_, *_ = rider.scalp(b); q = b.cut(s_ + line_, *([top - b.at[:, 1]] if top else [])); q.relax(3, .5); N = q.normals(); q.push(push + wild * scatter(q.at, 5, .02)); n0 = q.normals()
    for ring in q.loops():
        if len(ring) > 5: q.rim(ring, [-n0[ring] * (push + .004)], 0)
    q.W[:] = on('Head'); return g.fit(q, mat)
# ---- 1. The Toll Collector: exact change only

def gate1():
    b = who('gate1', tall=1.54, head=1.17, hands=1.18, male=1., old=.62, muscle=.30, weight=1.0, **{'stomach/stomach-tone': -.6, 'nose/nose-scale-horiz': .8, 'nose/nose-volume': .8, 'chin/chin-width': .3, 'cheek/lr-cheek-volume': .9, 'head/head-round': .6, 'head/head-fat': .6, 'torso/torso-scale-horiz': .3}); g = Suit(b); J = b.joints; hip, chest = J[0][1], J[2][1]; t = tone((.82, .56, .45), (.62, .60, .58)); navy, red = 'cloth#27345C', 'cloth#9E2B25'
    under(g, b, 'cloth#1B2442'); trousers(g, b, 'cloth#5C5F66'); p = coat(g, b, navy, red, collar=.016); f = on_front(p); skirt(g, b, navy, red, .17, .03, ((1, 34),)); sleeves(g, b, navy, red); gloves(g, b, 'cloth#ECE6D6', .003); boots(g, b, 'black'); band(g, b, hip + .062, .040, .020, 'dark_leather', .008, w=W(Hips=.6, Spine=.4)); g.hang(W(Hips=.6, Spine=.4)); buckle(g, b, hip + .062, .026, 'brass', (.052, .046))
    g.hang(W(Chest=.6, Spine=.4)); buttons(g, f, np.linspace(J[3][1] - .050, hip + .110, 5), .055, r=.012)
    for s, sx in (('L', -1), ('R', 1)):                                                  # shoulder boards with fringes
        a = J[B['UpperArm.' + s]]; g.hang(W(**{'Shoulder_' + s: .6, 'UpperArm_' + s: .4})); c = a + V(sx * .004, .062, 0); g.lathe([(0, -.006), (.052, -.006), (.056, .002), (.044, .012), (0, .014)], c, unit(V(sx * .35, 1, 0)), 20, 'brass'); [g.tube(c + V(math.sin(q) * .050, -.002, math.cos(q) * .050), c + V(math.sin(q) * .058, -.040, math.cos(q) * .058), .008, 'gold', n=5) for q in np.arange(18) * math.pi / 9]
    # a ticket machine on a strap, a bag of coins
    g.hang('Hips'); q = round_at(b, hip + .02, .050, 72)[8]; g.box((.095, .080, .055), q, 'steel', turn(UP, 38), .008); g.box((.070, .012, .040), q + UP * .046, 'black', turn(UP, 38), .004); g.tube(q + turn(UP, 38) @ V(.050, 0, 0), q + turn(UP, 38) @ V(.072, 0, 0), .012, 'brass'); g.tube(q + turn(UP, 38) @ V(.068, 0, 0), q + turn(UP, 38) @ V(.068, .035, 0), .010, 'brass'); g.box((.036, .060, .002), q + turn(UP, 38) @ V(0, -.030, .030), 'paper', turn(UP, 38), .0005)
    g.hang(W(Hips=.7, UpperLeg_L=.3)); q = round_at(b, hip - .01, .045, 72)[62]; g.ball(q, (.055, .062, .048), 'leather', n=14, rough=.06); g.sweep([q + UP * .050, q + UP * .066, q + UP * .084], ROUND(12), [.040, .034, .066], 'leather', side=(1, 0, 0)); g.lathe([(.021, -.006), (.024, 0), (.021, .006)], q + UP * .064, UP, 12, 'rope')
    # a cap far too tall, with the badge of the office
    h, y, e, R = eyes_(b); g.hang('Head'); y0 = y + e * 2.2; rows = [h.ring(yy, gr, 32) for yy, gr in ((y0, .012), (y0 + .030, .013), (y0 + .034, .010), (y0 + .070, .034), (y0 + .088, .048), (y0 + .098, .046))]; rows = [[q + V(0, .030 * max(0, (q[2] - h.z) / h.d) * (i > 2), 0) for q in r] for i, r in enumerate(rows)]; shell(g, rows[:3], red); shell(g, rows[2:], navy, top=V(0, y0 + .108, h.z)); g.sweep([q for q in h.ring(y0 + .006, .020, 32)[:-1]], SQUARE(.3), (.010, .012), 'gold', side=UP, closed=True)
    brim = [h.ring(y0 + .002 - .020 * u, .016 + .050 * u, 20, -62, 62, front=.006) for u in (0, .35, .7, 1)]; brim = [[q + V(0, .010 * abs(q[0]) / h.x, 0) for q in r] for r in brim]; shell(g, brim, 'black', .005, closed=False); c = V(0, y0 + .050, h.z1 + .040); g.lathe([(.030, -.004), (.032, 0), (.026, .005), (.012, .008), (0, .008)], c, unit(V(0, .25, 1)), 8, 'gold'); g.ball(c + V(0, 0, .010), .008, 'gem', n=8)
    wig(g, b, 'cloth#9A948C', .006, y0 + .012); tash(g, b, 'cloth#A39C92', .062, .026, .006, .022)
    # the barrier itself, weight and all
    s = Shape(); L0, L1 = -.52, 1.55; n = 11; ys = np.linspace(L0, L1, n + 1); [s.sweep([(0, a, 0), (0, c, 0)], SQUARE(.3), (.050, .032), 'cloth#C8322B' if i % 2 else 'cloth#EFE9DC', side=(0, 0, 1)) for i, (a, c) in enumerate(zip(ys, ys[1:]))]; s.box((.075, .150, .110), (0, L0 - .05, 0), 'black', bevel=.012); s.box((.082, .040, .118), (0, L0 - .05, 0), 'brass', bevel=.006); s.sweep([(0, -.075, 0), (0, .075, 0)], ROUND(12), .038, 'dark_leather', side=(1, 0, 0))
    s.lathe([(.135, -.007), (.140, 0), (.135, .007), (0, .007)], (0, .98, .03), (1, 0, 0), 28, 'cloth#EFE9DC'); s.lathe([(0, -.0075), (.135, -.0075)], (0, .98, .03), (1, 0, 0), 28, 'cloth#EFE9DC'); s.lathe([(.118, -.010), (.118, .010), (.098, .010), (.098, -.010), (.118, -.010)], (0, .98, .03), (1, 0, 0), 28, 'cloth#C8322B')
    for sx in (-1, 1): letters(s, 'STOP', (sx * .012, .98, .03), .062, 'black', np.stack([V(0, 0, sx), V(0, 1, 0), V(sx, 0, 0)], 1), .006)
    s.lathe([(0, 0), (.030, .004), (.034, .030), (.024, .052), (0, .058)], (0, L1, 0), UP, 14, 'hot'); held(g, b, s, 'R')
    return b, g, t, dict(head=headpiece(b)), None

FRONT = np.diag([-1., 1, 1])                                                              # letters that are read from ahead
# ---- 2. Sir Reginald the Undrafted: on your left

def gate2():
    b = who('gate2', tall=1.60, head=1.04, hands=1.10, male=1., old=.35, muscle=.62, weight=.38, **{'nose/nose-hump': .9, 'nose/nose-scale-vert': .8, 'chin/chin-prominent': .8, 'chin/chin-width': -.3, 'head/head-scale-vert': .35, 'neck/neck-scale-vert': .3} if False else {'nose/nose-hump': .9, 'nose/nose-scale-vert': .8, 'chin/chin-prominent': .8, 'chin/chin-width': -.3, 'head/head-scale-vert': .35}); J = b.joints; hip, chest = J[0][1], J[2][1]; t = tone((.86, .66, .54), (.72, .56, .30), (.25, .42, .60))
    g = plate(b, 2); own_ = {'tier': 'polish#E9EBF2', 'tier_trim': 'gold', 'dark_leather': 'leather#5B2A6E', 'mail': 'mail'}; g.mat = [own_.get(m, m) for m in g.mat]; plum, cream = 'cloth#6A2C86', 'cloth#F1E6C8'
    # his house's colours over the plate, like a racing jersey: number and all
    PL = np.concatenate(g.at)
    near = lambda yy, xx, back=False: (lambda P: V(xx, yy, (P[:, 2].min() - .008) if back else (P[:, 2].max() + .008)))(PL[(np.abs(PL[:, 1] - yy) < .022) & (np.abs(PL[:, 0] - xx) < .05)])
    for back in (False, True):
        rows, w = [], []; ys = np.linspace(J[3][1] - .050, hip - .24, 13)
        for i, yy in enumerate(ys):
            half = .100 + .035 * (i / 12); z = near(max(yy, hip + .02), 0, back)[2] + (.010 if not back else -.010) * (i > 6); row = [V(u * half, yy, z + (-.030 if not back else .024) * u * u * (1 if i < 7 else .55) + (.008 * math.sin(u * 7) * max(0, i - 6) / 6)) for u in np.linspace(-1, 1, 9)]; rows.append(row)
            ww = []
            for u in np.linspace(-1, 1, 9):
                if yy > hip + .05: f = np.clip((yy - hip - .05) / (chest - hip), 0, 1); ww.append(on('Chest', f) + on('Spine', 1 - f))
                else: k = min(.85, (hip + .05 - yy) / .2) * min(1, abs(u) * 2.5) * (1 if not back else .4); ww.append(on('Hips', 1 - k) + on('UpperLeg.' + ('L' if u < 0 else 'R'), k))
            w.append(ww)
        cloth(g, rows, np.array(w), plum, .005, 'gold', True); c = V(0, chest + .055, near(chest + .055, 0, back)[2] + (.010 if not back else -.010)); g.hang('Chest'); g.plate([(-.062, -.055), (.062, -.055), (.062, .055), (-.062, .055)], .004, 'cloth#F7F3E6', None, c, .001); letters(g, '1', c + V(.0, 0, .004 if not back else -.004), .075, 'black', FRONT if not back else np.eye(3), .004)
    # the helmet, visor up because there is no point in winning unseen; a plume of three
    h, y, e, R = eyes_(b); g.hang('Head'); y0, top = bowl(g, h, 'polish#E9EBF2', .018, .012); g.sweep(h.ring(y0 + .006, .021, 36)[:-1], SQUARE(.3), .015, 'gold', side=UP, closed=True); rows = [h.ring(yy, gr, 24, 74, 286) for yy, gr in ((h.chin - .012, .014), (y - e * 2, .016), (y0 + .006, .018))]; shell(g, rows, 'polish#E9EBF2', closed=False)
    rows = [[q + V(0, .034 * math.cos(a), .012 * math.cos(a) * u) for q, a in zip(h.ring(y0 + .022 + .056 * u, .026 + .020 * math.sin(u * 2.4), 22, -66, 66), np.radians(np.linspace(-66, 66, 23)))] for u in np.linspace(0, 1, 5)]; shell(g, rows, 'polish#E9EBF2', closed=False); g.sweep([q + V(0, 0, .002) for q in rows[-1]], ROUND(6), .009, 'gold', side=UP)
    for s in (-1, 1): g.lathe([(.019, -.006), (.019, 0), (.016, .010), (0, .012)], V(s * (h.x + .022), y0 + .012, h.z + .010), (s, 0, 0), 14, 'gold')
    root = V(0, top + .004, h.z - .030); g.lathe([(.018, -.010), (.022, 0), (.014, .030), (.020, .040)], root, unit(V(0, 1, -.25)), 14, 'gold')
    for k, (c, sx, L) in enumerate(((plum, 0, 1.15), (cream, -.05, .95), ('cloth#C9A227', .05, .95))): q = curve([root + V(0, .030, -.004), root + V(sx * .6, .130 * L, -.020), root + V(sx * 1.3, .185 * L, -.120 * L), root + V(sx * 1.7, .110 * L, -.230 * L), root + V(sx * 1.6, -.030 * L, -.290 * L)], 5); n = len(q); u = np.linspace(0, 1, n); g.sweep(q, SQUARE(.6), [(.018 + .075 * math.sin(min(1, x * 1.35) * math.pi) ** .7 * (1 if x < .75 else 1), .014 + .030 * math.sin(x * math.pi)) if i < n - 1 else (.002, .002) for i, x in enumerate(u)], c, side=(1, 0, 0))
    tash(g, b, 'cloth#B99350', .046, .012, -.004, .020)
    # the lance, striped like a barber's pole
    s = Shape(); L0, L1 = -.50, 1.75; way = np.linspace(L0, L1, 13); th = lambda v: .034 if v < -.05 else .046 - .034 * (v + .05) / (L1 + .05); [s.sweep([(0, a, 0), (0, c, 0)], ROUND(12), [th(a), th(c)], plum if i % 2 else cream, side=(1, 0, 0)) for i, (a, c) in enumerate(zip(way, way[1:]))]; s.lathe([(.022, .085), (.090, .100), (.096, .108), (.030, .190), (.024, .20)], (0, 0, 0), UP, 24, 'gold'); s.sweep([(0, L1 - .01, 0), (0, L1 + .03, 0), (0, L1 + .13, 0)], SQUARE(.5), [(.026, .026), (.034, .034), (.001, .001)], 'gold', side=(1, 0, 0)); s.sweep([(0, -.07, 0), (0, .07, 0)], ROUND(12), .036, 'dark_leather', side=(1, 0, 0)); s.ball((0, L0 - .01, 0), .030, 'gold', n=12)
    pen = [[V(0, L1 - .10 - .11 * (1 - .5 * u) * v - .055 * u * .5, -.02 - u * .30 + 0) + V(.018 * math.sin(u * 7), 0, 0) for v in np.linspace(0, 1, 5)] for u in np.linspace(0, 1, 9)]; held(g, b, s, 'R'); q = Shape(); at, y_, z_ = grip(b); z_ = unit(z_ - y_ * (z_ @ y_)); m = np.stack([np.cross(y_, z_), y_, z_], 1); cloth(g, [[at + m @ p for p in r] for r in pen], on('Hand.R'), plum, .003, 'gold'); return b, g, t, dict(head=headpiece(b)), None

# ---- 3. Barrelchest Barry: never trained legs

def gate3():
    b = who('gate3', tall=1.66, head=.96, hands=1.25, male=1., old=.18, muscle=1., weight=.66, **{'torso/torso-vshape': 1., 'torso/torso-scale-horiz': .9, 'torso/torso-scale-depth': .7, 'arms/lr-upperarm-muscle': 1., 'arms/lr-upperarm-shoulder-muscle': 1., 'arms/lr-lowerarm-muscle': 1., 'arms/lr-upperarm-scale-horiz': .8, 'arms/lr-upperarm-scale-depth': .8, 'legs/lr-upperleg-muscle': -1., 'legs/lr-lowerleg-muscle': -1., 'legs/lr-upperleg-fat': -1., 'legs/lr-lowerleg-fat': -1., 'legs/lr-upperleg-scale-horiz': -.8, 'legs/lr-upperleg-scale-depth': -.8, 'legs/lr-lowerleg-scale-horiz': -.9, 'legs/lr-lowerleg-scale-depth': -.9, 'chin/chin-width': .9, 'chin/chin-prominent': .5, 'head/head-square': .8, 'neck/neck-scale-horiz': .9}); b = bulk(b, 1.32, 1.30, 1.32, .84); J = b.joints; hip, chest = J[0][1], J[2][1]; t = tone((.80, .47, .30), (.20, .13, .09), (.30, .22, .14))
    g = Suit(b); red = 'cloth#C62D22'; x, y, z = b.at.T; pants(g, b, 'cloth#22252E', .42)
    # a vest that is mostly holes
    a = np.abs(x); w = b.weight('UpperArm.L', 'UpperArm.R', 'LowerArm.L', 'LowerArm.R', 'Hand.L', 'Hand.R'); ribs = chest - .015; q = b.cut(ribs - .10 * np.maximum(0, .10 - a) + .25 * np.maximum(0, a - .13) * (z < J[2][2]) - y, y - hip - .02, .1 - w); q.relax(14, .5); q.push(.0065); outside(b, q, .004); [q.rim(r, [V(0, 0, 0), V(0, .006, 0), -unit((q.at[r] - q.at[r].mean(0)) * [1, 0, 1]) * .008], 1) for r in q.loops() if len(r) > 6]; g.fit(q, red, 'cloth#F3EFE4'); f = on_front(q)
    top = b.piece((w < .35) & (b.weight('Head') < .3) & (y > hip)); fr_, bk = on_front(top), on_back(top); crest = lambda xx: top.at[np.argmax(top.at[:, 1] - 8 * np.abs(top.at[:, 0] - xx))]
    for s in (-1, 1):
        c = crest(s * .125) + UP * .010; ys = np.linspace(ribs - .03, c[1] - .035, 9); xs = s * np.linspace(.100, .122, 9); way = curve([fr_(yy, xx) + V(0, 0, .010) for yy, xx in zip(ys, xs)] + [c + V(0, -.002, .018), c + V(0, -.002, -.018)] + [bk(yy, xx) - V(0, 0, .010) for yy, xx in zip(ys[::-1], xs[::-1])], 2)
        for wide, mat, up in ((.052, 'cloth#F3EFE4', 0), (.040, red, .0018)): n = np.gradient(np.array(way), axis=0); g.hang('Chest'); g.sweep([p + unit(np.cross(V(1, 0, 0), t_)) * up for p, t_ in zip(way, n)], SQUARE(.2), (wide, .006), mat, side=(1, 0, 0))
    band(g, b, hip + .055, .070, .014, 'leather#2A2420', .012, w=W(Hips=.5, Spine=.5)); band(g, b, hip + .055, .030, .022, 'leather#B8862B', .006, w=W(Hips=.5, Spine=.5)); g.hang(W(Hips=.5, Spine=.5)); buckle(g, b, hip + .055, .032, 'gold', (.080, .062))
    for s in 'LR':
        for f_, wd in ((.86, .050),): g.hang('LowerArm.' + s); ringed(g, b, 'LowerArm.' + s, f_, .008, wd, 'cloth#F3EFE4')
    for bone, f0, wd, m in (('LowerLeg', .48, .012, red), ('LowerLeg', .42, .012, red)): [(g.hang(f'{bone}.{s}'), ringed(g, b, f'{bone}.{s}', f0, .0075, wd, m)) for s in 'LR']
    g.fit(sleeve(b, 'LowerLeg', .36, .92, .0055, 6, .0025, .006, hard=False), 'cloth#F3EFE4'); boots(g, b, 'cloth#EDEDED', .006, 'cloth#C62D22')
    h, yy, e, R = eyes_(b); g.hang('Head'); rows = [h.ring(yy + e * v, .008, 32) for v in (2.0, 2.8, 3.6)]; shell(g, rows, red, .006); wig(g, b, 'cloth#2B1D14', .010, None, .004)
    # a dumb bell the size of a wheel
    s = Shape(); s.sweep([(0, -.42, 0), (0, .42, 0)], ROUND(12), .030, 'steel', side=(1, 0, 0)); s.sweep([(0, -.07, 0), (0, .07, 0)], ROUND(12), .034, 'black', side=(1, 0, 0))
    for sy in (-1, 1):
        for d, r, th_, m in ((.20, .200, .046, 'black'), (.255, .165, .040, red), (.300, .120, .034, 'black')): s.lathe([(.014, -th_ / 2), (r * .55, -th_ / 2), (r * .60, -th_ * .32), (r * .84, -th_ * .32), (r * .90, -th_ / 2), (r * .97, -th_ / 2), (r, -th_ * .3), (r, th_ * .3), (r * .97, th_ / 2), (r * .90, th_ / 2), (r * .84, th_ * .32), (r * .60, th_ * .32), (r * .55, th_ / 2), (.014, th_ / 2)], (0, sy * d, 0), UP, 32, m)
        s.lathe([(.012, -.02), (.034, -.016), (.034, .016), (.012, .02)], (0, sy * .345, 0), UP, 16, 'brass')
    held(g, b, s, 'R'); skin_ = lambda *k: b.weight(*k)
    bare = b.piece(((b.at[:, 1] > hip - .02) & (b.weight('Hand.L', 'Hand.R') >= 0) & ~((b.weight('Head', 'Neck') > .5) & (y > J[3][1] - .02))) | ((b.weight('LowerLeg.L', 'LowerLeg.R', 'UpperLeg.L', 'UpperLeg.R') > .3) & (y > .16 * b.k / .0945 * .9)))
    return b, g, t, dict(head=headpiece(b), body=bare), None
def bulk(b, wide, deep, arms, legs):
    """a body made broader above the hips and thinner below, from its bones outwards; the joints go along"""
    J = b.joints; E = b.ends; hip, sh = J[0][1], abs(J[B['UpperArm.L']][0]); up = lambda y: smooth(hip - .02, J[2][1] + .08, y) * (1 - smooth(J[3][1] - .01, J[3][1] + .05, y)); P = b.at.copy(); out = P.copy(); W_ = b.W; limbs = W_[:, [B[n + s] for n in ('UpperArm', 'LowerArm', 'Hand') for s in ('.L', '.R')]].sum(1); leg = W_[:, [B[n + s] for n in ('UpperLeg', 'LowerLeg', 'Foot', 'Toe') for s in ('.L', '.R')]].sum(1); f = up(P[:, 1]) * (1 - limbs) + 0
    out[:, 0] += (P[:, 0] * (wide - 1)) * f + np.sign(P[:, 0]) * sh * (wide - 1) * limbs; out[:, 2] += (P[:, 2] - J[2][2]) * (deep - 1) * f
    for n, k in (('UpperArm', arms), ('LowerArm', (arms + 1) / 2 + .06), ('UpperLeg', legs), ('LowerLeg', legs)):
        for s, sx in (('.L', -1), ('.R', 1)): i = B[n + s]; a, d = J[i], unit(E[i] - J[i]); o = P - a; o = o - (o @ d)[:, None] * d; out += o * (k - 1) * W_[:, [i]]
    move = lambda q, i: q + V(np.sign(q[0]) * sh * (wide - 1), 0, 0) * (BONES[i].split('.')[0] in ('UpperArm', 'LowerArm', 'Hand')); b.joints = np.array([move(q, i) for i, q in enumerate(J)]); b.ends = np.array([move(q, i) if BONES[i].split('.')[0] != 'Shoulder' else q + V(np.sign(q[0]) * sh * (wide - 1), 0, 0) for i, q in enumerate(E)]); b.palm = {s: (h + V((-1 if s == 'L' else 1) * sh * (wide - 1), 0, 0), a, c, p) for s, (h, a, c, p) in b.palm.items()}; b.at = out; b.__dict__.pop('own', None); return b
def pants(g, b, mat, end, push=.010):
    """short ones, down to a share of the thigh"""
    y = b.at[:, 1]; t, _ = limb(b, 'UpperLeg'); leg = b.weight('Hips', 'UpperLeg.L', 'UpperLeg.R', 'Spine') > .5; q = b.cut(np.where(leg, .2, -.2), end - t, b.joints[0][1] + .07 - y); q.relax(8, .5); q.push(push + .003 * scatter(q.at, 9, .05)); outside(b, q, push * .6); [rider.hem(q, r, .002, (0, -1, 0), push) for r in q.loops() if len(r) > 6]; return g.fit(q, mat, mat)

# ---- 4. The Curator: wears his own collection

def gate4():
    b = who('gate4', tall=1.68, head=1.10, hands=1.12, male=1., old=.95, muscle=.25, weight=.12, **{'nose/nose-hump': .7, 'nose/nose-scale-vert': 1., 'chin/chin-width': -.6, 'chin/chin-triangle': 0., 'cheek/lr-cheek-volume': -.8, 'cheek/lr-cheek-bones': .7, 'head/head-scale-vert': .5, 'ears/lr-ear-scale': .6}); J = b.joints; hip, chest = J[0][1], J[2][1]; t = tone((.83, .68, .57), (.80, .78, .74), (.35, .45, .50)); g = Suit(b); tweed, dark = 'cloth#7A6A4C', 'cloth#54472F'
    under(g, b, 'cloth#5E5138'); trousers(g, b, 'cloth#4A4438'); p = coat(g, b, tweed, dark, .03); f = on_front(p); skirt(g, b, tweed, dark, .20, .035, ((2.5, 34),)); sleeves(g, b, tweed, dark); gloves(g, b, 'cloth#F4F1E8', .0025); boots(g, b, 'leather#4A2C1C')
    g.hang('Chest'); v = J[3][1] - .010                                                     # shirt, bow tie, lapels, elbow patches
    for s in (-1, 1): g.sweep(curve([f(v - .020, s * .045) + V(0, 0, .012), f(chest + .08, s * .040) + V(0, 0, .012), f(chest - .02, s * .008) + V(0, 0, .012)], 4), SQUARE(.2), [(.020, .006), (.050, .007), (.012, .006)], dark, side=(1, 0, 0)); g.sweep([V(0, v + .006, f(v - .01, 0)[2] + .016), V(s * .030, v + .010, f(v - .01, 0)[2] + .016), V(s * .052, v + .006, f(v - .01, 0)[2] + .010)], SQUARE(.3), [(.012, .012), (.030, .014), (.040, .008)], 'cloth#A5282C', side=(0, 1, 0))
    g.box((.020, .018, .016), V(0, v + .007, f(v - .01, 0)[2] + .018), 'cloth#A5282C', bevel=.004); buttons(g, f, (chest - .04, chest - .09), .0, 'dark_wood', .010, False)
    for s, sx in (('L', -1), ('R', 1)): a = J[B['LowerArm.' + s]]; g.hang(W(**{'UpperArm_' + s: .5, 'LowerArm_' + s: .5})); dome(g, a + V(0, 0, -.006), V(sx * .3, 0, -1), unit(b.ends[B['LowerArm.' + s]] - a), (.034, .044, .036), 'leather', 'dark_leather', 14)
    # a gilded frame round his neck, with the hole he came through; medals; labels on everything
    fr = Shape(); W2, H2 = .235, .200
    for a, c, L in ((V(0, H2, 0), V(1, 0, 0), W2), (V(0, -H2, 0), V(1, 0, 0), W2), (V(W2, 0, 0), V(0, 1, 0), H2), (V(-W2, 0, 0), V(0, 1, 0), H2)): fr.sweep([a - c * (L + .026), a + c * (L + .026)], SQUARE(.35), (.058, .034), 'gold', side=unit(a)); fr.sweep([a * (1 - .030 / np.linalg.norm(a)) - c * L, a * (1 - .030 / np.linalg.norm(a)) + c * L], SQUARE(.4), (.012, .046), 'brass', side=unit(a))
    for sx in (-1, 1):
        for sy in (-1, 1): fr.ball((sx * W2, sy * H2, .008), (.036, .036, .022), 'gold', n=10); fr.plate([(sx * W2, sy * H2), (sx * W2, sy * H2 * .15), (sx * W2 * .62, sy * H2 * .42), (sx * W2 * .48, sy * H2 * .62), (sx * W2 * .12, sy * H2)][:: sx * sy], .004, 'cloth#4F6B4A' if sy < 0 else 'cloth#8FA9B5', None, (0, 0, -.004), .0005)
    fr.box((.090, .024, .008), (0, -H2, .020), 'brass', bevel=.002); at = V(0, J[3][1] + .005, J[3][2] + .015); g.hang('Chest'); g.put(fr, turn((1, 0, 0), -62), at)
    g.hang(W(Chest=.8, Spine=.2))
    for i, c in enumerate(('cloth#B03030', 'cloth#2F5BA8', 'cloth#C9A227')): q = f(chest + .075 - .006 * i, -.085 + .0 * i - .0) + V(-.022 * (i - 1), 0, .005); g.box((.017, .030, .003), q, c, bevel=.0005); g.lathe([(.013, 0), (.014, .002), (.010, .004), (0, .004)], q - UP * .026, (0, 0, 1), 10, 'gold' if i % 2 == 0 else 'steel')
    band(g, b, hip + .050, .012, .024, 'red_cloth', .012, w=W(Hips=.6, Spine=.4)); g.hang(W(Hips=.7, UpperLeg_R=.3)); q = round_at(b, hip + .05, .035, 72)[10]
    vase = Shape(); vase.lathe([(0, -.075), (.030, -.074), (.034, -.066), (.026, -.058), (.052, -.010), (.056, .020), (.040, .048), (.022, .060), (.022, .078), (.034, .088), (.030, .090), (.016, .078), (.016, .06)], (0, 0, 0), UP, 20, 'plain#C0683A'); [vase.lathe([(.0545, -.006), (.0585, 0), (.0545, .006)], (0, yy, 0), UP, 20, 'black') for yy in (.004,)]; [vase.sweep(curve([(s * .024, .070, 0), (s * .062, .066, 0), (s * .050, .030, 0)], 4), ROUND(6), .009, 'plain#C0683A', side=(0, 0, 1)) for s in (-1, 1)]; g.put(vase, turn((0, 0, 1), 8), q - UP * .085); g.sweep([q, q - UP * .010], ROUND(5), .006, 'rope'); label(g, q - UP * .02 + V(.02, 0, .062), turn(UP, 20))
    q = round_at(b, hip + .05, .045, 72)[60]; g.hang(W(Hips=.7, UpperLeg_L=.3)); sk = Shape(); sk.ball((0, 0, 0), (.044, .046, .052), 'bone', n=14); sk.box((.050, .034, .040), (0, -.040, .018), 'bone', bevel=.010); [sk.ball((s * .018, -.006, .045), (.013, .014, .010), 'ink', n=8) for s in (-1, 1)]; sk.ball((0, -.022, .050), (.006, .009, .006), 'ink', n=6); [sk.box((.006, .012, .004), ((i - 2) * .009, -.052, .040), 'plain#F3EAD0', bevel=.001) for i in range(5)]; g.put(sk, turn(UP, -30), q - UP * .055); g.tube(q, q - UP * .015, .006, 'rope')
    # on his head the pride of the collection: a small dragon, or so the label says
    h, y, e, R = eyes_(b); g.hang('Head'); c = V(0, y + e * 3.1, h.z + .010); X = h.x + .016; M = Shape()
    M.sweep([(0, .040, -h.d - .030), (0, .078, -h.d * .4), (0, .082, h.d * .3), (0, .052, h.d + .050), (0, .040, h.d + .130), (0, .034, h.d + .180)], ROUND(16), [(X * 1.5, .080), (X * 2.35, .105), (X * 2.2, .100), (X * 1.45, .070), (X * 1.05, .052), (X * .60, .030)], 'bone', side=(1, 0, 0))
    for s in (-1, 1):
        M.ball((s * X * .74, .072, h.d + .012), (.022, .024, .026), 'ink', n=10); M.sweep(curve([(s * X * .7, .100, h.d * .2), (s * X * 1.05, .170, -.020), (s * X * .95, .235, -.110)], 4), ROUND(8), [.040, .028, .002], 'bone', side=None); M.ball((s * .020, .054, h.d + .172), (.007, .006, .008), 'ink', n=6)
        for i in range(7): z_ = h.d + .165 - i * .024; M.sweep([(s * (.024 + i * .0066), .032, z_), (s * (.025 + i * .0070), .002 if i % 2 else -.010, z_ + .002)], ROUND(6), [.013, .001], 'plain#F3EAD0', side=None)
    [M.sweep([(0, .118 + .010 * math.sin(i), -.09 + i * .035), (0, .146 + .012 * math.sin(i * 1.1), -.11 + i * .035)], ROUND(6), [.018, .002], 'bone', side=None) for i in range(5)]; g.put(M, None, c - V(0, .012, 0)); label(g, c + V(X * 1.02, .010, .0), turn(UP, 60))
    wig(g, b, 'cloth#D8D4CA', .012, y + e * 3.0, .006); spectacles(g, b, 'brass', .026, .005); tash(g, b, 'cloth#D8D4CA', .034, .012, .012)
    # his weapon: the post and rope that say so far and no further
    s = Shape(); s.sweep([(0, -.52, 0), (0, .72, 0)], ROUND(14), .034, 'brass', side=(1, 0, 0)); s.lathe([(.020, .03), (.030, .05), (.030, .085), (.026, .10), (.040, .125), (.030, .15), (0, .16)], (0, .66, 0), UP, 20, 'gold'); s.lathe([(0, -.035), (.150, -.035), (.158, -.026), (.150, -.012), (.060, .012), (.030, .030), (.018, .032)], (0, -.52, 0), UP, 28, 'brass'); s.sweep(curve([(0, .71, .02), (0, .62, .10), (0, .30, .20), (0, -.02, .22), (0, -.22, .16)], 6), ROUND(10), .034, 'cloth#9E1F2E', side=(1, 0, 0)); s.lathe([(0, -.02), (.024, -.012), (.024, .018), (0, .026)], (0, -.225, .158), unit(V(0, 1, .4)), 12, 'gold'); held(g, b, s, 'R')
    return b, g, t, dict(head=headpiece(b)), None
def label(g, at, m=None): m = np.eye(3) if m is None else m; g.box((.044, .030, .002), np.asarray(at) - UP * .020, 'paper', m, .0004); [g.box((.030, .0024, .0008), np.asarray(at) - UP * (.013 + i * .006) + m @ V(0, 0, .0014), 'ink', m, .0002) for i in range(3)]; g.tube(np.asarray(at), np.asarray(at) - UP * .008, .002, 'string', n=4)

# ---- 5. The Landlady: slippers, keys, notices

def gate5():
    b = who('gate5', tall=1.52, head=1.16, hands=1.16, male=0., old=.80, muscle=.45, weight=.98, **{'nose/nose-scale-vert': .5, 'nose/nose-hump': .4, 'chin/chin-prominent': .5, 'cheek/lr-cheek-volume': .7, 'mouth/mouth-scale-horiz': -.3, 'head/head-fat': .5, 'stomach/stomach-tone': -.5}); J = b.joints; hip, chest = J[0][1], J[2][1]; t = tone((.85, .64, .54), (.55, .38, .55), (.28, .42, .30), (.78, .16, .20)); g = Suit(b); pink, deep = 'cloth#C77A93', 'cloth#7E3550'
    under(g, b, 'cloth#8E4A62'); p = coat(g, b, pink, deep, .02, .014, collar=.010); f = on_front(p); skirt(g, b, pink, deep, .44, .075, ((1.5, 35),), .05, True, .45); sleeves(g, b, pink, deep, .013); gl = b.piece(b.weight('Hand.L', 'Hand.R') > .4)
    rows, w = [], []                                                                       # an apron over it, with a pocket full of notices
    for i, tt in enumerate(np.linspace(0, 1, 9)):
        yy = hip + .05 - tt * .30; r = round_at(b, max(yy, hip - .05), .034 + .072 * tt, 72); K = np.arange(-9, 10, 1.5); rows.append([V(*(r[int(math.floor(q)) % 72] * (1 - q % 1) + r[(int(math.floor(q)) + 1) % 72] * (q % 1))) * V(1, 0, 1) + V(0, yy, 0) for q in K]); w.append([on('Hips', 1 - k) + on('UpperLeg.' + ('L' if q < 0 else 'R'), k) for q in K for k in (np.clip(.25 + .45 * tt, 0, .95) * min(1, abs(q) / 4),)])
    cloth(g, rows, np.array(w), 'cloth#EFE7D2', .005, 'cloth#B9A06A', True); R_ = np.array(rows); g.hang(W(Hips=.7, UpperLeg_L=.15, UpperLeg_R=.15)); c = R_[4, len(K) // 2] + V(0, 0, .014); g.box((.150, .085, .012), c, 'cloth#E2D6B8', bevel=.004); [g.box((.062, .085, .002), c + V((i - 1.5) * .032, .045 + .008 * (i % 2), .004 - .002 * i), 'paper', turn((0, 0, 1), (i - 1.5) * -7), .0004) for i in range(4)]; g.box((.034, .016, .003), c + V(-.030, .064, .008), 'cloth#C8322B', turn((0, 0, 1), 8), .0004)
    band(g, b, hip + .055, .030, .026, 'cloth#B9A06A', .007, w=W(Hips=.6, Spine=.4))
    for k in range(4): q = f(chest + .02 - .05 * k + .06, .06 * (-1) ** k) + V(0, 0, .004); g.hang(W(Chest=.6, Spine=.4)) if k < 2 else None; (g.box((.060, .080, .002), q, 'paper', turn((0, 0, 1), 12 * (-1) ** k), .0004), g.box((.042, .012, .001), q + V(0, .024, .0018), 'cloth#C8322B', turn((0, 0, 1), 12 * (-1) ** k), .0002), [g.box((.042, .003, .001), q + V(0, .006 - i * .010, .0018), 'ink', turn((0, 0, 1), 12 * (-1) ** k), .0002) for i in range(3)], g.rivet(q + V(0, .036, .001), (0, 0, 1), .004, 'cloth#C8322B')) if k < 2 else None
    # slippers with something like a rabbit on each
    for s, sx in (('L', -1), ('R', 1)):
        a, bl = J[B['Foot.' + s]], J[B['Toe.' + s]]; ax = unit((bl - a) * V(1, 0, 1)); sd = np.cross(UP, ax); m = np.stack([sd, UP, ax], 1); g.hang(W(**{'Foot_' + s: .6, 'Toe_' + s: .4})); sl = Shape(); sl.sweep([(0, .018, -.070), (0, .020, .0), (0, .020, .090), (0, .020, .150), (0, .020, .175)], ROUND(16), [(.060, .034), (.086, .038), (.100, .038), (.086, .036), (.040, .030)], 'cloth#8A4A5E', side=(1, 0, 0)); sl.ball((0, .046, .105), (.056, .042, .074), 'cloth#F0B9C8', n=18, rough=.10, seed=4)
        for q in (-1, 1): sl.sweep(curve([(q * .020, .075, .085), (q * .034, .115, .070), (q * .046, .120, .020)], 4), SQUARE(.6), [(.020, .014), (.026, .014), (.004, .004)], 'cloth#F0B9C8', side=None); sl.ball((q * .020, .068, .160), .007, 'ink', n=6)
        sl.ball((0, .054, .180), .009, 'cloth#C8506E', n=8); g.put(sl, m, V(a[0], 0, a[2]))
    # curlers, glasses with wings, a string of beads
    h, y, e, R = eyes_(b); g.hang('Head'); wig(g, b, 'cloth#8C5C8E', .012); X, Z = h.x + .020, h.d + .020; c0 = V(0, y + e * 2.0, h.z)
    for el, n, off in ((14, 9, 0), (42, 7, .4), (74, 3, .9)):
        for i in range(n):
            a = (i + off) * 2 * math.pi / n + math.pi / 9; d = V(math.sin(a) * math.cos(math.radians(el)), math.sin(math.radians(el)), math.cos(a) * math.cos(math.radians(el)))
            if d[2] > .72 and el < 20: continue
            q = c0 + d * V(X, h.top - c0[1] + .014, Z); side = unit(np.cross(UP, d) if el < 70 else V(1, 0, 0)); g.lathe([(0, -.028), (.006, -.028), (.007, -.030), (.017, -.030), (.017, -.024), (.0215, -.022), (.0215, .022), (.017, .024), (.017, .030), (.007, .030), (.006, .028), (0, .028)], q, side, 12, ('cloth#63B7B0', 'cloth#F0B9C8', 'cloth#E3C75B')[(i + int(el)) % 3]); [g.lathe([(.0205, -.003), (.0235, 0), (.0205, .003)], q + side * u, side, 12, 'cloth#8C5C8E') for u in (-.011, .003, .015)]
    spectacles(g, b, 'cloth#2B8C86', .030, .008, True, .014); g.hang(W(Chest=.6, Neck=.4)); [g.ball(V(math.sin(a) * .070, J[3][1] + .006 - .030 * max(0, math.cos(a)), J[3][2] + math.cos(a) * (.074 if math.cos(a) > 0 else .06) + .004), .0085, 'plain#F2EADB', n=8) for a in np.linspace(-2.6, 2.6, 22)]
    # the keys to everything, on a chain
    s = Shape(); s.sweep([(0, -.07, 0), (0, .09, 0)], ROUND(12), .036, 'dark_leather', side=(1, 0, 0)); s.lathe([(.018, -.01), (.026, 0), (.024, .016), (0, .02)], (0, .10, 0), UP, 12, 'brass'); n = 8
    for i in range(n): c = V(0, .150 + i * .050, .0); a = np.arange(12) * math.pi / 6; u = V(1, 0, 0) if i % 2 else V(0, 0, 1); s.sweep([c + u * math.cos(q) * .018 + UP * math.sin(q) * .032 for q in a], ROUND(6), .011, 'steel', side=None, closed=True)
    rc = V(0, .150 + n * .050 + .110, 0); a = np.arange(28) * math.pi / 14; s.sweep([rc + V(0, math.sin(q), math.cos(q)) * .125 for q in a], ROUND(8), .018, 'brass', side=(1, 0, 0), closed=True)
    for i in range(9):
        q = math.radians(-30 + i * 30); d = V(.0, math.sin(q), math.cos(q)); d = unit(d + V(.35 * (-1) ** i, 0, 0)); p0 = rc + V(0, math.sin(q), math.cos(q)) * .125; L = .17 + .05 * (i % 3); m = ('gold', 'steel', 'black', 'brass')[i % 4]; a = np.arange(12) * math.pi / 6; sd = unit(np.cross(d, V(1, 0, .2))); s.sweep([p0 + d * .030 + d * math.cos(w_) * .034 + sd * math.sin(w_) * .034 for w_ in a], ROUND(6), .013, m, side=None, closed=True); s.sweep([p0 + d * .062, p0 + d * L], ROUND(7), .015, m, side=None); [s.box((.010, .036 - .010 * k_, .014), p0 + d * (L - .012 - k_ * .026) + sd * .020, m, np.stack([np.cross(sd, d), sd, d], 1), .002) for k_ in range(2)]
    held(g, b, s, 'R'); gl = b.piece((b.weight('Hand.L', 'Hand.R', 'LowerArm.L', 'LowerArm.R') > .5) & (np.where(b.at[:, 0] < 0, b.along('LowerArm.L'), b.along('LowerArm.R')) > .70)); lg = b.piece((b.weight('LowerLeg.L', 'LowerLeg.R') > .5) & (b.at[:, 1] > .02)); lg.push(.005); return b, g, t, dict(head=headpiece(b), hands=gl, legs=lg), None

# ---- 6. Bruin, off his meds: enormous, and sorry about it

def gate6():
    b = who('gate6', tall=1.70, head=1.0, hands=1.5, male=1., old=.3, muscle=.85, weight=1.0, **{'torso/torso-scale-depth': .8, 'torso/torso-scale-horiz': .8, 'stomach/stomach-tone': -1., 'arms/lr-upperarm-fat': 1., 'arms/lr-lowerarm-fat': 1., 'legs/lr-lowerleg-fat': 1., 'neck/neck-scale-horiz': 1.}); b = bulk(b, 1.18, 1.18, 1.30, 1.16); J = b.joints; hip, chest = J[0][1], J[2][1]; g = Suit(b); g.reach = .16; x, y, z = b.at.T; fur, pale, dark = 'fur#6B4427', 'fur#A47A4E', 'fur#3D2718'; foot = b.weight('Foot.L', 'Foot.R', 'Toe.L', 'Toe.R')
    p = b.cut(J[3][1] + .10 - y, .55 - b.finger, np.where(foot > .3, .4, .4) - foot); p.relax(22, .6); n = scatter(p.at / [1, 1.6, 1], 3, .035) + .6 * scatter(p.at, 4, .018); p.push(.026 + .0075 * n); pit = np.min([np.linalg.norm(p.at - J[B['UpperArm.' + s_]] + [0, .12, 0], axis=1) for s_ in 'LR'], 0) < .19; g.reach = np.where(pit, 9, .05); g.fit(p, fur, None, .92 + .10 * np.clip(n, -1, 1)); g.reach = .16
    # tufts at the shoulders, elbows and shins
    r_ = np.random.default_rng(6); P, N = p.at, p.normals(); arm_ = p.W[:, [B['UpperArm.L'], B['UpperArm.R'], B['LowerArm.L'], B['LowerArm.R'], B['LowerLeg.L'], B['LowerLeg.R'], B['Shoulder.L'], B['Shoulder.R']]].sum(1); pick = r_.choice(np.nonzero(arm_ > .6)[0], 150, False)
    for i in pick: g.hang(p.W[i]); d = unit(N[i] * .55 + V(0, -1, 0)); g.sweep([P[i] - N[i] * .012, P[i] + d * .030 + N[i] * .004, P[i] + d * .068], SQUARE(.4), [(.026, .016), (.022, .012), (.002, .002)], fur, side=np.cross(d, N[i]), tint=.80 + .3 * r_.random())
    # paws
    for s, sx in (('L', -1), ('R', 1)):
        h, ah, ac, pm = b.palm[s]; g.hang('Hand.' + s); c = h + ah * .070 + pm * .020; m = np.stack([ac, -pm, ah], 1); m = m * [1, 1, np.sign(np.linalg.det(m))]; g.ball(c - pm * .012, (.082, .062, .092), fur, n=18, m=m, rough=.08, seed=3)
        for i, u in enumerate(np.linspace(-1, 1, 4)): q = c + ac * u * .058 + ah * (.075 - .012 * u * u); g.ball(q, .030, fur, n=10); g.sweep(curve([q + ah * .010 - pm * .010, q + ah * .042 - pm * .008, q + ah * .066 + pm * .020], 4), ROUND(8), [.022, .016, .002], 'plain#E8DEC6', side=None)
        g.ball(c + pm * .040, (.050, .022, .048), 'leather#4A3228', n=12, m=m)
        a, bl = J[B['Foot.' + s]], J[B['Toe.' + s]]; ax = unit((bl - a) * V(1, 0, 1)); sd = np.cross(UP, ax); g.hang(W(**{'Foot_' + s: .6, 'Toe_' + s: .4})); m = np.stack([sd, UP, ax], 1); c = V(a[0], .052, a[2]) + ax * .065; g.ball(c, (.090, .056, .155), fur, n=18, m=m, rough=.06, seed=5)
        for u in np.linspace(-1, 1, 5): q = c + sd * u * .066 + ax * (.140 - .022 * u * u) - UP * .012; g.ball(q, .027, fur, n=10); g.sweep(curve([q + ax * .012, q + ax * .042 + UP * .004, q + ax * .062 - UP * .020], 4), ROUND(8), [.019, .014, .002], 'plain#E8DEC6', side=None)
    # his head: broad, small round ears, a long muzzle, brows that rise in the middle
    c = J[4] + V(0, .105, .045); k = 1.18; H = Shape(); H.ball((0, 0, 0), (.150 * k, .138 * k, .150 * k), fur, n=30, rough=.05, seed=2); H.ball((0, -.105, -.030), (.165 * k, .125 * k, .150 * k), fur, n=24, rough=.07, seed=9)
    for s in (-1, 1): H.ball((s * .105 * k, -.045, .030), (.070 * k, .072 * k, .080 * k), fur, n=16, rough=.06, seed=4); H.lathe([(0, -.026), (.050, -.022), (.060, -.004), (.056, .016), (.040, .012), (0, -.004)], (s * .122 * k, .112 * k, -.010), unit(V(s * .28, .20, 1)), 18, fur); H.ball((s * .122 * k, .112 * k, .000), (.036, .036, .012), 'fur#C08A6A', n=12, m=basis(unit(V(s * .28, .2, 1))))
    H.sweep([(0, -.022, .085), (0, -.030, .150), (0, -.036, .205), (0, -.036, .238), (0, -.036, .250)], ROUND(20), [(.170, .150), (.150, .126), (.126, .106), (.092, .082), (.030, .030)], pale, side=(1, 0, 0)); H.ball((0, .004, .240), (.040, .027, .022), 'plain#1C1614', n=16); [H.ball((s * .014, -.002, .259), (.007, .005, .004), 'plain#050404', n=6) for s in (-1, 1)]; H.tube((0, -.015, .249), (0, -.052, .247), .006, 'plain#2A1C16', n=6)
    H.sweep(curve([(-.054, -.080, .196), (-.030, -.064, .232), (0, -.052, .246), (.030, -.064, .232), (.054, -.080, .196)], 5), ROUND(6), [.004, .009, .008, .009, .004], 'plain#2A1C16', side=None); H.sweep([(0, -.070, .110), (0, -.088, .180), (0, -.086, .214), (0, -.082, .224)], ROUND(16), [(.120, .060), (.092, .046), (.060, .034), (.010, .008)], pale, side=(1, 0, 0), tint=.86)
    [H.sweep([(s * .034, -.072, .222), (s * .035, -.098, .226)], ROUND(7), [.013, .001], 'plain#F2EAD2', side=None) for s in (-1, 1)]
    for s in (-1, 1):
        e = V(s * .060, .040, .148); H.ball(e, (.027, .029, .020), 'plain#F4EFE2', n=16); H.ball(e + V(-s * .003, -.003, .012), (.0155, .0165, .0110), 'plain#5A3014', n=14); H.ball(e + V(-s * .003, -.003, .0165), (.0095, .0105, .0075), 'plain#0A0706', n=12); H.ball(e + V(s * .003, .006, .0225), .0034, 'plain#FFFFFF', n=6)
        H.sweep(curve([e + V(-s * .026, .046, .010), e + V(0, .040, .016), e + V(s * .034, .022, .002)], 4), SQUARE(.6), [(.012, .014), (.022, .020), (.008, .010)], dark, side=None); H.sweep(curve([e + V(-s * .024, .008, .010), e + V(0, .027, .014), e + V(s * .026, .010, .004)], 4), ROUND(7), [.008, .015, .008], fur, side=None); H.sweep(curve([e + V(-s * .022, -.016, .010), e + V(0, -.028, .012), e + V(s * .022, -.016, .004)], 4), ROUND(6), [.005, .010, .005], pale, side=None)
    for i in range(46): a = i * 2.4; u = r_.random(); d = unit(V(math.sin(a), -.25 - .6 * u, -abs(math.cos(a)) * .9 + .25)); q = V(0, -.055, -.02) + d * V(.180, .170, .165); w_ = unit(d * .5 - UP); H.sweep([q - d * .02, q + w_ * .034, q + w_ * .080], SQUARE(.4), [(.044, .020), (.036, .016), (.002, .002)], fur, side=np.cross(w_, d), tint=.8 + .3 * r_.random())
    g.hang('Head'); g.put(H, None, c)
    # the gown of the ward, tied at the back and not well; the band on his wrist; what he should be taking
    teal, dots = 'cloth#9CC7BE', 'cloth#5B8F88'; q = trunk(b, hip + .02, J[3][1] - .02, .046, relax=60, folds=.004, seed=4, inside=.92); edge(b, q, .003, .012, .010); g.fit(q, teal, dots); f = on_front(q); skirt(g, b, teal, dots, .26, .06, ((0, 30),), .05, True, .6, .052); g.hang(W(Chest=.6, Spine=.4))
    for i in range(30): q_ = f(hip + .07 + (i // 5) * .062, -.16 + (i % 5) * .08 + .04 * (i // 5 % 2)); g.lathe([(.011, .0015), (.010, .003), (0, .003)], q_, unit(q_ - V(0, q_[1], J[2][2] - .05)), 10, dots)
    g.box((.095, .060, .003), f(chest + .06, .085) + V(0, 0, .012), 'paper', bevel=.0008); letters(g, 'SORRI'[:4] + 'I', f(chest + .06, .085) + V(0, 0, .009), .022, 'black', FRONT, .002) if False else [g.box((.070 - .018 * i, .004, .001), f(chest + .06, .085) + V(0, .014 - i * .012, .009), 'ink', bevel=.0002) for i in range(3)]
    g.hang('LowerArm.L'); ringed(g, b, 'LowerArm.L', .84, .036, .034, 'plain#F4F2EA'); g.hang(W(Hips=.8, Spine=.2)); q = round_at(b, hip + .03, .085, 72)[9]; g.lathe([(0, -.050), (.030, -.050), (.032, -.046), (.032, .030), (.024, .038), (.024, .042)], q, UP, 18, 'plain#D9772B'); g.lathe([(.029, .040), (.030, .046), (.030, .064), (0, .064)], q, UP, 18, 'plain#F4F2EA'); g.lathe([(.0326, -.030), (.0326, .016)], q, UP, 18, 'paper')
    # a lamp post, pulled up on the way here
    s = Shape(); s.sweep([(0, -.60, 0), (0, .95, 0)], ROUND(12), .050, 'plain#2F4238', side=(1, 0, 0)); [s.lathe([(.024, -.030), (.040, -.020), (.040, .020), (.024, .030)], (0, yy, 0), UP, 14, 'plain#2F4238') for yy in (-.52, -.14, .14, .80)]; s.lathe([(0, -.05), (.05, -.05), (.095, -.02), (.080, .03), (.040, .05), (.026, .09)], (0, -.60, 0), UP, 14, 'field_stone'); s.lathe([(.030, 0), (.070, .02), (.080, .03), (.080, .04), (0, .04)], (0, .95, 0), UP, 6, 'plain#2F4238'); s.lathe([(.062, 0), (.092, .152)], (0, .99, 0), UP, 6, 'plain#FFE6A0'); s.lathe([(0, 0), (.110, .0), (.106, .015), (.050, .075), (.016, .090), (.020, .110), (0, .125)], (0, 1.14, 0), UP, 6, 'plain#2F4238'); [s.tube((math.cos(a) * .064, .985, math.sin(a) * .064), (math.cos(a) * .096, 1.145, math.sin(a) * .096), .010, 'plain#2F4238', n=5) for a in np.arange(6) * math.pi / 3]
    held(g, b, s, 'R'); return b, g, None, None, None

# ---- 7. The Triplets: three brothers, one bike, one mother

def brother(k):
    b = who('gate7' + 'abc'[k - 1], tall=1.44, head=1.20, hands=1.14, male=1., old=.0, muscle=.42, weight=(.55, .85, .30)[k - 1], **{'nose/nose-scale-horiz': .6, 'nose/nose-scale-vert': -.4, 'ears/lr-ear-scale': 1., 'ears/lr-ear-wing': 1., 'head/head-round': .6, 'cheek/lr-cheek-volume': .5, 'chin/chin-prominent': -.4, 'eyes/lr-eye-scale': .6}); J = b.joints; hip, chest = J[0][1], J[2][1]; t = tone((.87, .66, .55), (.68, .32, .12), (.28, .40, .22)); g = Suit(b); c, d = (('cloth#C8352C', 'cloth#F2E8D2'), ('cloth#2D62A8', 'cloth#F2E8D2'), ('cloth#3F8A46', 'cloth#F2E8D2'))[k - 1]
    top_ = J[3][1]; vest(g, b, c)
    pants(g, b, 'cloth#5A4632', .80, .012); p = coat(g, b, c, d, .01, .009, collar=.004); f, r_ = on_front(p), on_back(p); g.fit(sleeve(b, 'UpperArm', .04, .72, .009, 10, .003, .010, (0, .003), hard=False, folds=.002), c, d); g.hang(W(Chest=.6, Spine=.4)); band(g, b, hip + .050, .050, .020, 'cloth#4E3C2A', .004, w=W(Hips=.6, Spine=.4))
    for yy in (top_ - .245, top_ - .300): R_ = round_at(b, yy, .0135, 40); band(g, b, yy, .026, .0125, d, .003, w=W(Chest=.6, Spine=.4)) if R_ is not None else None
    for back in (False, True): q = (r_ if back else f)(top_ - .150, 0); g.plate([(math.cos(a) * .056, math.sin(a) * .056) for a in np.arange(20) * math.pi / 10], .004, d, None if not back else turn(UP, 180), q + V(0, 0, -.009 if back else .009), .001); letters(g, str(k), q + V(0, 0, -.014 if back else .014), .066, 'black', np.eye(3) if back else FRONT, .004)
    for s, sx in (('L', -1), ('R', 1)): g.hang(W(Chest=.7, Spine=.3)); way = [f(yy, sx * .072) + V(0, 0, .0075) for yy in np.linspace(hip + .05, top_ - .055, 9)]; g.sweep(way + [r_(yy, sx * .066) + V(0, 0, -.0075) for yy in np.linspace(top_ - .040, hip + .05, 9)], SQUARE(.2), (.020, .005), 'leather', side=(1, 0, 0)); buttons(g, f, (hip + .062,), .072, 'brass', .012)
    g.fit(sleeve(b, 'LowerLeg', .45, .92, .0055, 6, .003, .008, hard=False), d, c); boots(g, b, 'leather'); wig(g, b, 'cloth#A8501F', .010, None, .006)
    h, y, e, R = eyes_(b); g.hang('Head'); y0 = y + e * 3.0; rows = [[V(q[0] * f_, yy, h.z + (q[2] - h.z) * f_) for q in h.ring(y0, .016, 36)] for yy, f_ in ((y0, 1), (y0 + .028, .99), (y0 + .055, .88), (y0 + .076, .62), (y0 + .085, .30))]
    for i in range(6): sec = [r[i * 6:i * 6 + 7] for r in rows]; shell(g, sec, (c, d)[i % 2], .005, closed=False, top=V(0, y0 + .088, h.z))
    brim = [h.ring(y0 + .004 - .010 * u, .014 + .042 * u, 16, -58, 58) for u in (0, .5, 1)]; shell(g, brim, c, .005, closed=False); t_ = V(0, y0 + .088, h.z); g.tube(t_ - UP * .004, t_ + UP * .040, .007, 'steel'); g.ball(t_ + UP * .042, .008, 'plain#E3C23B', n=8); [g.sweep([t_ + UP * .036, t_ + UP * .036 + turn(UP, a) @ V(.030, .004, 0), t_ + UP * .036 + turn(UP, a) @ V(.078, -.002, 0), t_ + UP * .036 + turn(UP, a) @ V(.088, 0, 0)], SQUARE(.3), [(.006, .008), (.026, .004), (.030, .004), (.006, .003)], 'plain#E3C23B' if a else 'plain#D8432F', side=turn(UP, a) @ V(0, .45, 1)) for a in (15, 195)]
    # each has something of his own to hit with
    if k == 1: s = Shape(); s.sweep([(0, -.10, 0), (0, .10, 0), (0, .34, 0), (0, .60, 0), (0, .66, 0)], ROUND(14), [.030, .034, .056, .066, .050], 'light_wood', side=(1, 0, 0)); s.ball((0, -.105, 0), .022, 'light_wood', n=10); held(g, b, s, 'R')
    elif k == 2: s = Shape(); s.sweep([(0, -.09, 0), (0, .34, 0)], ROUND(10), .024, 'dark_wood', side=(1, 0, 0)); [s.ball((0, .46, 0), (.125, .125, .125), 'plain#C8352C', n=18)]; s.lathe([(.030, -.02), (.050, -.01), (.060, .02)], (0, .345, 0), UP, 14, 'brass'); [s.sweep(curve([V(math.sin(a) * .126 * math.cos(u), .46 + .126 * math.sin(u), math.cos(a) * .126 * math.cos(u)) for u in np.linspace(-1.4, 1.4, 7)], 2), ROUND(5), .010, d, side=None) for a in np.arange(6) * math.pi / 3]; held(g, b, s, 'R')
    else: s = Shape(); s.sweep([(0, -.10, 0), (0, .06, 0)], ROUND(10), .030, 'dark_wood', side=(1, 0, 0)); [s.sweep(curve([(0, .06, 0), (0, .10, q * .035), (0, .16, q * .062), (0, .23, q * .070)], 4), ROUND(8), [.028, .026, .024, .022], 'dark_wood', side=None) for q in (-1, 1)]; [s.tube((0, .222, q * .070), (0, .13, -.085 + .0 * q), .007, 'plain#B8512F', n=5) for q in (-1, 1)]; s.box((.030, .024, .012), (0, .128, -.088), 'leather', bevel=.003); held(g, b, s, 'R')
    x_, y_, z_ = b.at.T; al = np.where(x_ < 0, b.along('UpperArm.L'), b.along('UpperArm.R')); arms = b.piece((b.weight('UpperArm.L', 'UpperArm.R', 'LowerArm.L', 'LowerArm.R', 'Hand.L', 'Hand.R') > .5) & (al > .58)); lg = b.piece((b.weight('LowerLeg.L', 'LowerLeg.R', 'UpperLeg.L', 'UpperLeg.R') > .5) & (y_ < J[B['LowerLeg.L']][1] + .17) & (y_ > .08)); lg.push(.002)
    def freckles(cv, col):
        P_ = cv.P; r2 = np.random.default_rng(1); eye = R
        for _ in range(60): q = V(r2.normal() * .030, y - e * 2.2 + r2.normal() * .012, 0); m = np.hypot(P_[:, 0] - q[0], P_[:, 1] - q[1]) < r2.uniform(.0008, .0017); col[m & (P_[:, 2] > h.z)] *= [.80, .66, .58]
        return col
    return b, g, t, dict(head=headpiece(b), arms=arms, legs=lg), freckles

# ---- 8. The Headwind: weather with a grudge

class Column:
    """bones of something without a body: a pillar of turning rings, two arms and a face"""
    def __init__(self):
        J = np.zeros((21, 3)); y = dict(Hips=.86, Spine=1.02, Chest=1.22, Neck=1.52, Head=1.60)
        for n, v in y.items(): J[B[n]] = (0, v, 0)
        for s, sx in (('L', -1), ('R', 1)):
            for n, p in dict(Shoulder=(.06, 1.44, 0), UpperArm=(.24, 1.42, 0), LowerArm=(.44, 1.22, .04), Hand=(.60, 1.02, .14), UpperLeg=(0, .74, 0), LowerLeg=(0, .46, 0), Foot=(0, .22, 0), Toe=(0, .06, 0)).items(): J[B[f'{n}.{s}']] = np.array(p) * (sx, 1, 1)
        self.joints = J; E = self.ends = J.copy()
        for i, p in enumerate(PARENT):
            if p >= 0: E[p] = J[i]
        E[B['Spine']], E[B['Chest']], E[B['Head']] = J[B['Chest']], J[B['Neck']], J[B['Head']] + [0, .2, 0]
        for s, sx in (('L', -1), ('R', 1)): E[B['Hand.' + s]] = J[B['Hand.' + s]] + V(sx * .07, -.06, .06); E[B['Toe.' + s]] = J[B['Toe.' + s]] + V(0, -.05, .02); E[B['Foot.' + s]] = J[B['Toe.' + s]]
        self.who, self.man = 'gate8', True
def gate8():
    b = Column(); g = Suit(b); r_ = np.random.default_rng(8); pale, mid, deep = 'cloth#C9D3DA', 'cloth#93A5B4', 'cloth#5D7083'
    LEV = [('Toe.L', .02, .10, .09), ('Foot.L', .10, .28, .13), ('LowerLeg.L', .26, .52, .19), ('UpperLeg.L', .48, .80, .26), ('Hips', .76, 1.02, .32), ('Spine', .98, 1.22, .37), ('Chest', 1.18, 1.52, .42)]
    radius = lambda yy: np.interp(yy, [0, .10, .28, .52, .80, 1.05, 1.25, 1.42, 1.55, 1.64], [.03, .08, .12, .17, .23, .29, .34, .34, .24, .12])
    for bone, y0, y1, _ in LEV:                                                             # ribbons of air, each level turning on its own bone
        g.hang(bone); y1 = min(y1, 1.50)
        for j in range(5 if y0 > .4 else 4):
            a0 = j * 2 * math.pi / (5 if y0 > .4 else 4) + y0 * 5; n = 17; rows = []
            for u in np.linspace(0, 1, n): yy = y0 + (y1 - y0) * u; a = a0 + u * 2.6; wide = (.16 * (y1 - y0) + .030) * math.sin(math.pi * (.06 + .88 * u)) ** .6; o = V(math.sin(a), 0, math.cos(a)); rr = radius(yy) * (1 + .05 * math.sin(j * 9)); rows.append([o * (rr + .018 * v * v) + V(0, yy + wide * (v - .5) * 1.3, 0) + V(0, .0, 0) for v in np.linspace(0, 1, 5)])
            cloth(g, rows, on(bone), (pale, mid, deep)[(j + int(y0 * 10)) % 3], .006, None)
        for j in range(3): q = np.linspace(0, 1, 14); a0 = j * 2.1 + y0 * 9; g.sweep([V(math.sin(a0 + v * 4.4) * radius(y0 + (y1 - y0) * v) * 1.16, y0 + (y1 - y0) * v, math.cos(a0 + v * 4.4) * radius(y0 + (y1 - y0) * v) * 1.16) for v in q], ROUND(6), [.002 + .014 * math.sin(math.pi * v) for v in q], pale, side=None)
    g.hang('Spine'); g.sweep([V(0, yy, 0) for yy in np.linspace(.04, 1.50, 16)], ROUND(18), [radius(yy) * 1.55 for yy in np.linspace(.04, 1.50, 16)], deep, side=(1, 0, 0), tint=.75); w_ = g.w[-1]; at = g.at[-1]; g.w[-1] = np.array([on(next((n for n, a, c, _ in LEV if a <= q[1] < c), 'Chest')) for q in at])
    # shoulders of cloud, arms of gusts, hands full of rubbish
    puff = lambda c, r, seed, m=pale: g.ball(c, r, m, n=16, rough=.10, seed=seed)
    g.hang('Chest'); [puff(V(math.sin(a) * .24, 1.45 + .03 * math.sin(a * 3), math.cos(a) * .17), (.15, .11, .14), i, (pale, mid)[i % 2]) for i, a in enumerate(np.arange(9) * 2 * math.pi / 9)]
    for s, sx in (('L', -1), ('R', 1)):
        J = b.joints; pts = [J[B[n + '.' + s]] for n in ('UpperArm', 'LowerArm', 'Hand')]; g.hang(W(**{'Shoulder_' + s: .5, 'UpperArm_' + s: .5})); puff(pts[0], (.155, .140, .150), 21 + sx); puff(pts[0] + V(sx * .07, .07, -.03), .095, 23 + sx, mid)
        for i, (n, r0, r1) in enumerate((('UpperArm', .085, .075), ('LowerArm', .080, .060))):
            A, E = pts[i], pts[i + 1]; d = unit(E - A); L = np.linalg.norm(E - A); M = basis(d); g.hang(f'{n}.{s}'); g.sweep([A, (A + E) / 2, E], ROUND(12), [r0 * 1.3, r0 * 1.25, r1 * 1.4], deep, side=None)
            for j in range(4): q = np.linspace(-.05, 1.08, 13); a0 = j * math.pi / 2; g.sweep([A + d * L * v + M @ V(math.sin(a0 + v * 5), math.cos(a0 + v * 5), 0) * (r0 + (r1 - r0) * v) * 1.05 for v in q], SQUARE(.5), [(.004 + .055 * math.sin(math.pi * (v + .05) / 1.13), .004 + .018 * math.sin(math.pi * (v + .05) / 1.13)) for v in q], (pale, mid)[j % 2], side=d)
        H = pts[2]; d = unit(b.ends[B['Hand.' + s]] - H); M = basis(d); g.hang('Hand.' + s); puff(H + d * .05, (.105, .095, .105), 31 + sx, mid)
        for j, u in enumerate(np.linspace(-1, 1, 4)): f0 = H + d * .09 + M @ V(u * .075, .02, 0); g.sweep(curve([f0, f0 + d * .085 + M @ V(u * .02, .03, 0), f0 + d * .150 + M @ V(u * .02, -.01, 0)], 4), ROUND(8), [.052, .040, .004], pale, side=None)
        f0 = H + d * .04 + M @ V(-sx * .09, .02, 0); g.sweep(curve([f0, f0 + d * .05 + M @ V(-sx * .05, .02, 0), f0 + d * .10 + M @ V(-sx * .05, 0, 0)], 4), ROUND(8), [.050, .038, .004], pale, side=None)
    # a face in the cloud: heavy brows, hollow eyes that glow, and a mouth that blows
    c = V(0, 1.66, .02); g.hang('Head'); puff(c, (.185, .165, .175), 41); puff(c + V(0, .10, -.03), (.150, .120, .150), 42, mid); [puff(c + V(sx * .13, .03 + .05 * j, -.05 * j), (.10, .09, .10), 43 + j * 2 + sx, (pale, mid)[j]) for sx in (-1, 1) for j in range(2)]; [puff(c + V(math.sin(a) * .11, .19 + .02 * math.cos(a * 2), -.04 + math.cos(a) * .08), .075, 60 + i, (pale, mid)[i % 2]) for i, a in enumerate(np.arange(5) * 1.26)]
    for sx in (-1, 1): g.ball(c + V(sx * .068, .020, .148), (.040, .030, .030), 'plain#1E2A36', n=16); g.ball(c + V(sx * .064, .016, .168), (.015, .013, .012), 'slash', n=10); g.sweep(curve([c + V(sx * .012, .036, .180), c + V(sx * .062, .064, .182), c + V(sx * .128, .076, .140)], 5), SQUARE(.6), [(.034, .034), (.050, .040), (.006, .006)], pale, side=None); puff(c + V(sx * .080, -.045, .125), (.050, .042, .050), 50 + sx)
    g.ball(c + V(0, -.012, .182), (.026, .030, .030), pale, n=12); g.lathe([(.02, -.02), (.046, -.010), (.054, .006), (.046, .018), (.030, .012)], c + V(0, -.080, .150), unit(V(0, -.12, 1)), 20, mid); g.ball(c + V(0, -.080, .150), (.036, .034, .014), 'plain#1E2A36', n=14)
    for j in range(5): a = j * 1.2566; o = V(math.sin(a), math.cos(a), 0); g.sweep(curve([c + V(0, -.080, .17) + o * .020, c + V(0, -.090, .25) + o * .040, c + V(0, -.100, .36) + o * .075], 4), ROUND(6), [.004, .016, .002], pale, side=None)
    beard = [(u, -.13 - .05 * math.cos(u * 6)) for u in np.linspace(-.1, .1, 6)]; [g.sweep(curve([c + V(u, -.11, .11), c + V(u * 1.4, v - .05, .13), c + V(u * 1.8 + .02, v - .14, .09)], 4), SQUARE(.6), [(.050, .034), (.044, .030), (.004, .004)], (pale, mid)[i % 2], side=None) for i, (u, v) in enumerate(beard)]
    # what it has picked up on the way
    def thing(bone, yy, a, out, make, turned=None): q = Shape(); make(q); g.hang(bone); m = basis(V(math.sin(a), 0, math.cos(a)), np.cross(UP, V(math.sin(a), 0, math.cos(a)))); g.put(q, m @ (np.eye(3) if turned is None else turned), V(math.sin(a), 0, math.cos(a)) * (radius(yy) + out) + UP * yy)
    def paper(q): cloth(Suit2(q), [[V((u - .5) * .15, (v - .5) * .20, .03 * math.sin(u * 5 + v * 3)) for u in np.linspace(0, 1, 6)] for v in np.linspace(0, 1, 6)], 0, 'paper', .002); [q.box((.10, .006, .001), (0, .05 - i * .025, .030 - .0 * i), 'ink', bevel=.0002) for i in range(0)]
    def leaf(q): q.plate([(0, -.05), (.026, -.02), (.030, .012), (0, .060), (-.030, .012), (-.026, -.02)], .003, ('cloth#B5651D', 'cloth#8A9A3A', 'cloth#C9912B')[int(r_.integers(3))], None, (0, 0, 0), .0008, bulge=.006)
    def bottle(q): q.lathe([(0, -.09), (.034, -.088), (.036, -.08), (.036, .02), (.014, .055), (.013, .085), (.017, .088), (.017, .096), (0, .096)], (0, 0, 0), UP, 16, 'plain#3E7A4A')
    def umbrella(q): q.tube((0, -.30, 0), (0, .16, 0), .010, 'dark_wood'); q.sweep(curve([(0, -.30, 0), (0, -.345, .010), (0, -.350, .040), (0, -.325, .056)], 4), ROUND(8), .014, 'dark_wood', side=None); [q.plate([(0, 0), (math.sin(.39) * .24, -.02), (-math.sin(.39) * .24, -.02)], .003, 'cloth#8E2A2A' if i % 2 else 'cloth#2B2B33', None, (0, 0, 0)) for i in range(0)]; Q = [[V(math.sin(a) * rr, .15 - rr * rr * 1.7 - .012 * (math.cos(a * 4) * .5 + .5) * rr * 8, math.cos(a) * rr) for a in np.linspace(0, 2 * math.pi, 33)] for rr in (.004, .06, .12, .18, .24)]; cloth(Suit2(q), Q, 0, 'cloth#8E2A2A', .004); q.tube((0, .14, 0), (0, .20, 0), .006, 'steel')
    def tophat(q): q.lathe([(0, .02), (.062, .02), (.064, 0), (.110, -.004), (.112, .004), (.108, .010), (.066, .010), (.074, .12), (.070, .13), (0, .13)], (0, 0, 0), UP, 22, 'cloth#22222A'); q.lathe([(.067, .012), (.068, .034)], (0, 0, 0), UP, 22, 'cloth#8E2A2A')
    def boot(q): q.sweep([(0, .13, -.03), (0, .05, -.03), (0, .0, -.02), (0, -.035, .04), (0, -.040, .11)], ROUND(14), [(.090, .090), (.076, .080), (.076, .090), (.076, .060), (.030, .030)], 'leather', side=(1, 0, 0)); q.box((.076, .016, .165), (0, -.074, .030), 'dark_leather', bevel=.006)
    def sign(q): q.box((.030, .42, .024), (0, -.10, 0), 'wood', bevel=.004); q.plate([(-.17, -.05), (.12, -.05), (.18, .01), (.12, .07), (-.17, .07)], .020, 'light_wood', None, (0, .06, .018), .004); letters(q, 'TOUR', (0, .070, .031), .055, 'black', FRONT, .004)
    def wheel(q): a = np.arange(30) * math.pi / 15; q.sweep([V(math.cos(v) * .17, math.sin(v) * .17, 0) for v in a], ROUND(8), .022, 'rubber', side=(0, 0, 1), closed=True); q.sweep([V(math.cos(v) * .155, math.sin(v) * .155, 0) for v in a], ROUND(6), .012, 'steel', side=(0, 0, 1), closed=True); q.lathe([(0, -.03), (.016, -.03), (.016, .03), (0, .03)], (0, 0, 0), (0, 0, 1), 12, 'steel'); [q.tube((math.cos(v) * .014, math.sin(v) * .014, 0), (math.cos(v) * .15, math.sin(v) * .15, 0), .004, 'steel', n=4) for v in np.arange(12) * math.pi / 6 + .1]
    thing('Hips', .92, 2.4, .06, umbrella, turn((0, 0, 1), 60)); thing('Spine', 1.10, .7, .05, tophat, turn((1, 0, 0), 50)); thing('UpperLeg.L', .66, 4.1, .05, boot, turn((0, 0, 1), 30)); thing('Chest', 1.32, 2.9, .06, sign, turn((0, 0, 1), -35)); thing('Hips', .84, 5.6, .06, wheel, turn((0, 1, 0), 40)); thing('LowerLeg.L', .40, 1.2, .05, bottle, turn((0, 0, 1), 70)); thing('Spine', 1.06, 4.9, .05, bottle, turn((0, 0, 1), -50))
    for i in range(12): bone, y0, y1, _ = LEV[2 + i % 5]; thing(bone, r_.uniform(y0, y1), r_.uniform(0, 6.28), .06, paper, turn(unit(r_.normal(size=3)), r_.uniform(10, 60)))
    for i in range(30): bone, y0, y1, _ = LEV[1 + i % 6]; thing(bone, r_.uniform(y0, y1), r_.uniform(0, 6.28), r_.uniform(.03, .12), leaf, turn(unit(r_.normal(size=3)), r_.uniform(0, 80)))
    return b, g, None, None, None
class Suit2:
    """lets cloth() write into a plain shape"""
    def __init__(self, s): self.s = s
    def add(self, at, uv, tris, mat, tint=1.0, flip=False, w=None): self.s.add(at, uv, tris, mat, tint, flip); return self

# ---- 7, their bike: one frame, three saddles, three pairs of cranks; wheels, cranks and pedals are the game's own
STEP = .66
def tandem():
    """points as Game/Bicycle.cs has them, for the last of three; each further one is STEP ahead"""
    g = Shape(); red, cream = 'polish#C8352C', 'polish#EFE4C6'; bot, rear, sad, head, neck, bars = V(0, .265, -.02), V(0, .31, -.40), V(0, .845, -.20), V(0, .735, .385), V(0, .62, .425), V(0, .815, .44); T = lambda a, c, r, m=red: g.tube(a, c, r, m, n=14)
    for i in range(3):
        o = V(0, 0, STEP * i); st = sad + V(0, -.05, .012); T(bot + o, st + o - V(0, .16, -.045), .036, (red, 'polish#2D62A8', 'polish#3F8A46')[i]); T(st + o - V(0, .17, -.05), st + o, .026, 'steel'); g.lathe([(0, -.036), (.026, -.036), (.026, .036), (0, .036)], bot + o, (1, 0, 0), 18, 'steel')
        g.sweep(curve([sad + o + V(0, -.012, -.09), sad + o + V(0, -.004, -.05), sad + o + V(0, -.010, .05), sad + o + V(0, -.018, .125)], 5), SQUARE(.55), [(.150, .030), (.140, .040), (.060, .034), (.034, .022)], 'leather', side=(1, 0, 0)); g.box((.030, .030, .060), st + o + V(0, .012, 0), 'steel', bevel=.004)
        # bars for the two behind stand on the saddle post before them
        if i < 2: q = bars + o; stem = sad + o + V(0, -.10, STEP + .02); T(stem, q + V(0, -.004, .0), .024, 'steel'); g.sweep(curve([q + V(-.19, .012, .02), q + V(-.17, .006, .045), q + V(-.08, 0, .02), q + V(0, 0, 0), q + V(.08, 0, .02), q + V(.17, .006, .045), q + V(.19, .012, .02)], 4), ROUND(10), .022, 'steel', side=None); [g.sweep([q + V(s * .19, .012, .025), q + V(s * .195, .014, -.075)], ROUND(10), .032, 'cloth#7A2C24', side=None) for s in (-1, 1)]
    o2 = V(0, 0, STEP * 2); low = V(0, .52, 0); T(bot, bot + o2, .044); T(neck + o2, bot + o2, .040); up0 = sad + V(0, -.24, .06); T(up0, head + o2 - V(0, .02, 0), .034); T(head + o2, neck + o2, .046, cream); g.lathe([(.026, -.01), (.029, 0), (.026, .01)], head + o2, unit(head - neck), 16, 'gold')
    for s in (-1, 1): T(rear + V(s * .055, 0, 0), bot + V(s * .025, 0, -.02), .018); T(rear + V(s * .055, 0, 0), up0 + V(s * .012, 0, -.01), .016); g.lathe([(0, -.008), (.018, -.008), (.018, .008), (0, .008)], rear + V(s * .058, 0, 0), (1, 0, 0), 12, 'steel')
    front = V(0, .31, .55) + o2                                                            # fork and the first bars, high ones with a basket
    for s in (-1, 1): g.sweep(curve([neck + o2 + V(s * .030, -.03, .004), neck + o2 + V(s * .048, -.16, .020), front + V(s * .050, 0, 0)], 5), ROUND(10), [.026, .020, .016], cream, side=None)
    T(neck + o2 + V(-.036, -.02, .003), neck + o2 + V(.036, -.02, .003), .036, cream); q = bars + o2; T(head + o2, q, .026, 'steel'); g.sweep(curve([q + V(-.19, .012, -.02), q + V(-.18, .02, .03), q + V(-.07, .0, .02), q, q + V(.07, 0, .02), q + V(.18, .02, .03), q + V(.19, .012, -.02)], 4), ROUND(10), .022, 'steel', side=None); [g.sweep([q + V(s * .19, .012, .0), q + V(s * .195, .014, -.075)], ROUND(10), .032, 'cloth#7A2C24', side=None) for s in (-1, 1)]
    c = q + V(0, -.08, .17); [g.sweep([c + V(math.cos(a) * r, yy, math.sin(a) * r * .75) for a in np.arange(24) * math.pi / 12], ROUND(6), .012, 'rope', side=UP, closed=True) for yy, r in ((-.09, .095), (-.045, .110), (0, .125), (.045, .138))]; [g.tube(c + V(math.cos(a) * .095, -.09, math.sin(a) * .071), c + V(math.cos(a) * .138, .045, math.sin(a) * .104), .008, 'rope', n=5) for a in np.arange(16) * math.pi / 8]; g.lathe([(0, -.092), (.094, -.092)], c, UP, 20, 'rope'); g.ball(c + V(.03, .02, 0), .052, 'plain#E0A030', n=12); g.ball(c + V(-.045, .015, .02), .048, 'plain#B8322B', n=12); g.ball(c + V(-.01, .045, -.035), (.040, .06, .040), 'cloth#8A5A34', n=12)
    for y0 in (0, 1): z0 = bot[2]; g.sweep([V(-.040, bot[1] + (.045 if y0 else -.045), z0), V(-.040, bot[1] + (.045 if y0 else -.045), z0 + STEP * 2)], SQUARE(.3), (.012, .010), 'black', side=UP)
    for i, w_ in enumerate((0, 2)):                                                        # mudguards
        cc = rear if i == 0 else front; a = np.radians(np.linspace(-20, 150, 18) if i == 0 else np.linspace(35, 170, 16)); g.sweep([cc + V(0, math.sin(v), -math.cos(v) if i == 0 else -math.cos(v)) * .335 for v in a], SQUARE(.3), (.050, .006), red, side=(1, 0, 0))
    g.box((.090, .060, .006), rear + V(0, .22, -.30), 'paper', turn((1, 0, 0), 20), .002); return g

ALL = dict(gate1=gate1, gate2=gate2, gate3=gate3, gate4=gate4, gate5=gate5, gate6=gate6, gate7a=lambda: brother(1), gate7b=lambda: brother(2), gate7c=lambda: brother(3), gate8=gate8)
def one(a):
    n, to = a; b, g, t, bare, marks = ALL[n](); g.mat = [{'gold': 'gilt', 'brass': 'gilt#C99A45'}.get(m, m) for m in g.mat]; more = painted(g, b, n, t, bare, marks) if bare else None; k = g.save(f'{to}/people/{n}/{n}.glb', more, body=n, smooth=50); return n, k + sum(2 * len(p.quads) for p in (bare or {}).values())
if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else list(ALL)
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'stone', 'mail', 'plain', 'bark', 'rings', 'rubber'): paint.pictures(m)
    if 'triple' in only or len(sys.argv) < 3: tandem().save(f'{to}/bike/triple/triple.glb', reach=.05); only = [n for n in only if n != 'triple']
    with Pool(min(4, len(only))) as p:
        for r in p.imap(one, [(n, to) for n in only]): print(*r, flush=True)
