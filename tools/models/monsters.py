"""Those of the wild who go on two legs: python3 monsters.py OUT [lesser_demon,greater_demon,moss_giant,ice_giant,ankou]
Writes people/NAME/NAME.glb on the same 21 bones as the riders and the bosses, so Game/Bosses.cs moves them too, wind-ups and all. How big each stands in the world is written there."""
import sys
import bosses
from bosses import *
from kit import *

V_ = lambda *k: np.array(k, float)
def flesh(b, mid=None):
    """everything that is the body's own but its head"""
    J = b.joints; y = b.at[:, 1]; return b.piece(~((b.weight('Head', 'Neck') > .5) & (y > J[3][1] - .02)))
def claws(g, b, mat, long=.05, thick=.020, hands=True, feet=True):
    J = b.joints
    for s, sx in (('L', -1), ('R', 1)):
        if hands:
            h, ah, ac, pm = b.palm[s]; g.hang('Hand.' + s)
            for u in np.linspace(-1, 1, 4): q = h + ah * .088 + ac * u * .034; g.sweep(curve([q - ah * .012 - pm * .006, q + ah * long * .55 - pm * .006, q + ah * long + pm * .020], 4), ROUND(8), [thick, thick * .75, .001], mat, side=None)
        if feet:
            a, t = J[B['Foot.' + s]], J[B['Toe.' + s]]; g.hang('Toe.' + s); own_ = b.at[own(b) & (b.weight('Toe.' + s) > .5)]; z1, y1 = own_[:, 2].max(), .022; x0, x1 = own_[:, 0].min(), own_[:, 0].max()
            for u in np.linspace(.12, .88, 4): x = x0 + (x1 - x0) * u; near = own_[np.abs(own_[:, 0] - x) < .012]; z = near[:, 2].max() if len(near) else z1; q = V_(x, y1, z - .012); g.sweep(curve([q, q + V_(0, .008, long * .6), q + V_(0, -.016, long)], 4), ROUND(8), [thick * 1.25, thick, .001], mat, side=None)
def horns(g, b, way, wide, mat, rings=0):
    """way: points from the eye's height and the head's middle, in head widths, for the right side"""
    h, y, e, R = eyes_(b); g.hang('Head')
    for s in (-1, 1):
        pts = curve([V_(s * p[0] * h.x, h.eye[1] + p[1] * h.x, h.z + p[2] * h.x) for p in way], 5); n = len(pts); g.sweep(pts, ROUND(12), [wide * (1 - (i / (n - 1)) ** 1.5) + .001 for i in range(n)], mat, side=None)
        for k in range(rings): i = 1 + k * 2; g.sweep([pts[i], pts[i] + unit(pts[i + 1] - pts[i]) * .010], ROUND(12), wide * (1 - (i / (n - 1)) ** 1.5) * 1.16, mat, side=None, tint=.7)
def stare(g, b, mat='eyeglow', brow=None, wide=1.0):
    """eyes that burn, over the painted ones, and a heavy brow"""
    h, y, e, R = eyes_(b)
    g.hang('Head')
    for s in 'LR':
        c, r = b.eyes[s]; sx = np.sign(c[0]); g.ball(c + V_(0, 0, r * .10), (r * 1.0, r * .98, r * .96), mat, n=14); g.ball(c + V_(0, 0, r * 1.02), (r * .16, r * .5, r * .10), 'plain#1A0503', n=8)
        if brow: g.sweep(curve([c + V_(-sx * r * 1.5 * wide, r * .95, r * 1.35), c + V_(0, r * 1.55, r * 1.35), c + V_(sx * r * 2.0 * wide, r * 2.3, r * .15)], 4), ROUND(10), [(r * 1.0), (r * 1.25), (r * .4)], brow, side=None)
def fangs(g, b, up=False, long=.022, mat='bone'):
    m = b.at[b.weight('Head') > .5]; h, y, e, R = eyes_(b); mouth = h.eye[1] - e * 5.3; g.hang('Head'); near = lambda x: b.at[own(b) & (np.abs(b.at[:, 0] - x) < .006) & (np.abs(b.at[:, 1] - mouth) < .010)][:, 2].max()
    for s in (-1, 1): x = s * e * 1.35; z = near(x); g.sweep(curve([V_(x, mouth - (.004 if up else -.004), z - .006), V_(x * 1.06, mouth + (long * .5 if up else -long * .5), z + .007), V_(x * 1.04, mouth + (long if up else -long), z + .002)], 4), ROUND(8), [.013, .010, .001], mat, side=None)
def wings(g, b, size, bone_, skin_, claw, lift=.0):
    """leather wings, half open, on the shoulder blades"""
    J = b.joints; y0 = J[2][1] + .15
    for s, sx in (('L', -1), ('R', 1)):
        m = V_(sx, 1, 1); g.hang('Chest'); S_ = V_(.06, y0, J[2][2] - .075); E_ = S_ + V_(.26, .30 + lift, -.16) * size; H_ = S_ + V_(.52, .42 + lift, -.20) * size; tips = [S_ + np.array(q) * size for q in ((.98, .20 + lift, -.34), (.84, -.18, -.36), (.56, -.42, -.32), (.26, -.50, -.24))]; root = S_ + V_(-.02, -.22, .01) * (.6 + .4 * size)
        g.sweep(curve([S_ * m - V_(0, 0, -.03), (S_ * .5 + E_ * .5 + [0, .02, 0]) * m, E_ * m], 3), ROUND(10), [.070 * size ** .5, .050 * size ** .5, .040 * size ** .5], bone_, side=None); g.sweep([E_ * m, (E_ + H_) / 2 * m, H_ * m], ROUND(10), [.040 * size ** .5, .036, .030], bone_, side=None); g.ball(E_ * m, .026 * size ** .5, bone_, n=10); g.ball(H_ * m, .021, bone_, n=8); g.sweep(curve([H_ * m, (H_ + [.03, .05, .02]) * m, (H_ + [.02, .11, .05]) * m], 4), ROUND(8), [.028, .018, .001], claw, side=None)
        mid = lambda a, c, up: [a, (a + c) / 2 + V_(0, up * size, 0), c]; ribs = [curve(mid(S_, root, 0), 5), curve(mid(E_, tips[3], .02), 5)] + [curve(mid(H_, t, .07), 5) for t in tips[2::-1]]
        for t in ribs[1:]: g.sweep([p * m for p in t], ROUND(7), [.026 - .021 * i / (len(t) - 1) for i in range(len(t))], bone_, side=None); g.sweep([t[-1] * m, (t[-1] + unit(t[-1] - t[-2]) * .035) * m], ROUND(6), [.012, .001], claw, side=None)
        rows = []
        for i in range(len(ribs) - 1):
            for u in np.linspace(0, 1, 6)[: 6 if i == len(ribs) - 2 else 5]:
                row = []
                for v in range(len(ribs[0])): a, c = np.array(ribs[i][v]), np.array(ribs[i + 1][v]); w = v / (len(ribs[0]) - 1); pull = 1 - .22 * math.sin(math.pi * u) * w * w; a0, c0 = np.array(ribs[i][0]), np.array(ribs[i + 1][0]); p = (a0 + (a - a0) * pull) * (1 - u) + (c0 + (c - c0) * pull) * u; row.append((p + V_(0, 0, -.03 * size * math.sin(math.pi * u) * math.sin(math.pi * w))) * m)
                rows.append(row if sx > 0 else row[::-1])
        cloth(g, rows, on('Chest'), skin_, .006, None)
def tail(g, b, mat, tip, long=.62, thick=.075):
    hip = b.joints[0]; y = hip[1] + .01; back = b.at[own(b) & (np.abs(b.at[:, 1] - y) < .02) & (np.abs(b.at[:, 0]) < .02)][:, 2].min(); g.hang('Hips'); k = long; pts = curve([V_(0, y + .03, back + .05), V_(0, y - .06, back - .08), V_(.04, y - .30 * k / .62, back - .20), V_(.12, y - .48 * k / .62, back - .36), V_(.12, y - .38 * k / .62, back - .56), V_(.03, y - .22 * k / .62, back - .64)], 5); n = len(pts); g.sweep(pts, ROUND(12), [thick * (1 - .8 * i / (n - 1)) for i in range(n)], mat, side=None); d = unit(pts[-1] - pts[-2]); g.sweep([pts[-1] - d * .01, pts[-1] + d * .02, pts[-1] + d * .05, pts[-1] + d * .13], SQUARE(.8), [(.018, .016), (.085, .020), (.070, .018), (.002, .002)], tip, side=(1, 0, 0))
def muscle(name, wide=1.16, deep=1.12, arms=1.22, legs=1.08, **k):
    return bulk(who(name, **{**dict(tall=1.66, head=1.0, hands=1.35, male=1., old=.35, muscle=1., weight=.60), **{'torso/torso-vshape': .8, 'arms/lr-upperarm-muscle': 1., 'arms/lr-upperarm-shoulder-muscle': 1., 'arms/lr-lowerarm-muscle': 1., 'legs/lr-upperleg-muscle': .6, 'legs/lr-lowerleg-muscle': .6}, **k}), wide, deep, arms, legs)
FIEND = {'eyebrows/eyebrows-angle': -1., 'chin/chin-prominent': .8, 'chin/chin-triangle': .8, 'head/head-invertedtriangular': .5, 'ears/lr-ear-scale': 1., 'ears/lr-ear-shape-pointed': 1., 'cheek/lr-cheek-bones': 1., 'nose/nose-hump': .6, 'mouth/mouth-angles': -1.}
def slider(k):
    """only those sliders the kit's body has"""
    import os; root = os.environ['MH'] + 'targets/'; ok = {}
    for n, v in k.items():
        d, f = n.split('/'); f = f.replace('lr-', 'l-'); have = os.listdir(root + d)
        if any(x.startswith(f + '.') or x.startswith(f + '-') for x in have): ok[n] = v
    return ok
def ridge(g, b, mat, ys, size):
    """spikes down the back"""
    J = b.joints
    for i, y in enumerate(ys): z = b.at[own(b) & (np.abs(b.at[:, 1] - y) < .015) & (np.abs(b.at[:, 0]) < .02) & (b.weight('Hand.L', 'Hand.R', 'LowerArm.L', 'LowerArm.R') < .1)][:, 2].min(); g.hang('Neck' if y > J[3][1] else 'Chest' if y > J[2][1] - .04 else 'Spine'); k = size * math.sin(math.pi * (i + 1) / (len(ys) + 1)) ** .6; g.sweep(curve([V_(0, y - .01, z + .02), V_(0, y + .01, z - k * .5), V_(0, y + .05, z - k)], 3), SQUARE(.6), [(.034, .060), (.026, .044), (.018, .030), (.001, .001)] if False else [(.034 * (1 - j / 6) + .001, .060 * (1 - j / 6) + .001) for j in range(7)], mat, side=(1, 0, 0))

def lesser_demon():
    b = muscle('lesser_demon', **slider(FIEND)); J = b.joints; hip, chest = J[0][1], J[2][1]; g = Suit(b); t = tone((.50, .20, .15), (.16, .05, .04), (.9, .6, .1), (.36, .08, .07)); horn = 'plain#3A2A26'
    horns(g, b, [(.62, .55, .55), (1.05, 1.05, .55), (1.25, 1.65, .25), (.95, 2.15, .15)], .046, horn, 2); stare(g, b, brow='hidebody#7E2018'); fangs(g, b); claws(g, b, horn); wings(g, b, .92, 'hidebody#8E241A', 'leather#6E2A20', horn); tail(g, b, 'hidebody#9A2A1C', horn); ridge(g, b, horn, np.linspace(chest - .10, J[3][1] + .03, 6), .055)
    skirt(g, b, 'leather#3E2A1E', 'leather#241812', .34, .03, ((0, 7), (29, 36)), .03, True, 1.4, .022, .015); band(g, b, hip + .035, .050, .014, 'leather#2A1C14', .008); g.hang('Hips'); g.ball(round_at(b, hip + .035, .020, 72)[0] + V_(0, -.004, .006), (.034, .040, .026), 'bone', n=14)
    for s in 'LR': g.hang('LowerArm.' + s); [ringed(g, b, 'LowerArm.' + s, f, .010, .030, 'iron') for f in (.60, .78)]; g.hang('LowerLeg.' + s); ringed(g, b, 'LowerLeg.' + s, .72, .010, .034, 'iron')
    return b, g, t, dict(head=headpiece(b), body=flesh(b)), None
def greater_demon():
    b = muscle('greater_demon', 1.28, 1.24, 1.34, 1.16, **slider({**FIEND, 'neck/neck-scale-horiz': 1.})); J = b.joints; hip, chest = J[0][1], J[2][1]; g = Suit(b); t = tone((.36, .12, .11), (.10, .03, .03), (1., .5, .1), (.24, .05, .05)); horn, dark = 'plain#1F1A1C', 'hidebody#4E1A18'
    horns(g, b, [(.72, .42, .45), (1.45, .55, .55), (2.05, 1.15, .45), (1.90, 2.00, .30), (1.45, 2.45, .35)], .064, horn, 3); horns(g, b, [(.40, .85, .60), (.50, 1.25, .55), (.42, 1.60, .30)], .028, horn); stare(g, b, brow=dark); fangs(g, b); fangs(g, b, True, .034); claws(g, b, horn, .066, .026); wings(g, b, 1.35, dark, 'leather#3C1A20', horn, .06); tail(g, b, dark, horn, .74, .095); ridge(g, b, horn, np.linspace(chest - .14, J[3][1] + .04, 7), .085)
    skirt(g, b, 'leather#241A1C', 'leather#5A2A20', .42, .03, ((0, 8), (28, 36)), .03, True, 1.4, .024, .015); band(g, b, hip + .040, .066, .016, 'iron', .010, 'gilt'); g.hang('Hips'); c = round_at(b, hip + .040, .026, 72)[0]; g.ball(c + V_(0, 0, .004), (.046, .046, .020), 'gilt', n=18); g.ball(c + V_(0, 0, .020), (.026, .026, .012), 'ember', n=12)
    # plates with spikes on its shoulders, held by a strap across the chest
    for s, sx in (('L', -1), ('R', 1)):
        g.hang(W(**{'UpperArm_' + s: .55, 'Shoulder_' + s: .45})); a = J[B['UpperArm.' + s]]; [dome(g, a + V_(sx * (.020 + .030 * i), .050 - .050 * i, 0), unit(V_(sx * (.55 + .35 * i), 1 - .35 * i, 0)), (0, 0, 1), (.125 - .010 * i, .120 - .008 * i, .060), 'iron', 'gilt') for i in range(2)]; [g.sweep([a + V_(sx * .035, .085, z), a + V_(sx * .075, .185 - abs(z) * .5, z * 1.3)], ROUND(8), [.036, .001], horn, side=None) for z in (-.055, 0, .055)]
        g.hang('LowerArm.' + s); ringed(g, b, 'LowerArm.' + s, .66, .012, .110, 'iron'); [ringed(g, b, 'LowerArm.' + s, f, .017, .016, 'gilt') for f in (.44, .88)]; g.hang('LowerLeg.' + s); ringed(g, b, 'LowerLeg.' + s, .66, .012, .090, 'iron')
    return b, g, t, dict(head=headpiece(b), body=flesh(b)), None
def tufts(g, b, at, n, mats, long, seed, wide=.03):
    """moss, leaves or fur in bunches: at(points, weights) says where they may grow"""
    r = np.random.default_rng(seed); P, N, W_ = b.shown[1], b.shown[2], None; ids = np.unique(b.quads[:, :, 0]); W_ = b.W[ids]; ok = np.nonzero(at(P, W_))[0]; pick = r.choice(ok, min(n, len(ok)), False)
    for j, i in enumerate(pick): g.hang(W_[i]); d = unit(N[i] * .75 + V_(0, -1, 0) + r.normal(0, .2, 3)); L = long * r.uniform(.6, 1.2); g.sweep([P[i] - N[i] * .008, P[i] + d * L * .4 + N[i] * .006, P[i] + d * L * .8, P[i] + d * L], SQUARE(.4), [(wide, .014), (wide * 1.1, .012), (wide * .6, .008), (.001, .001)], mats[j % len(mats)], side=np.cross(d, N[i]), tint=r.uniform(.75, 1.15))
def beard(g, b, mats, long, seed, n=60, full=1.0):
    h, y, e, R = eyes_(b); own(b); r = np.random.default_rng(seed); chin = h.eye[1] - e * 5.2; g.hang('Head')
    tufts_ = lambda P, W_: (W_[:, B['Head']] > .6) & (P[:, 1] < chin + e * 1.4 + 1.6 * np.maximum(0, np.abs(P[:, 0]) - e * 2.0)) & (P[:, 1] > chin - e * 2.5) & (P[:, 2] > h.z - .01) & ~((np.abs(P[:, 0]) < e * 1.8) & (P[:, 1] > chin + e * .3)); tufts(g, b, tufts_, n, mats, long, seed, .026)
def giant(name, tint, hair, eye, wild=1.0, **k):
    b = muscle(name, 1.22, 1.28, 1.32, 1.22, tall=1.68, weight=.95, old=.55, hands=1.5, **slider({'stomach/stomach-tone': -.5, 'neck/neck-scale-horiz': 1., 'chin/chin-width': 1., 'chin/chin-prominent': .8, 'nose/nose-scale-horiz': 1., 'nose/nose-volume': 1., 'eyebrows/eyebrows-angle': -.7, 'head/head-rectangular': .7, 'ears/lr-ear-scale': .7, **k})); return b, Suit(b), tone(tint, hair, eye, tuple(x * .72 for x in tint))
def moss_giant():
    b, g, t = giant('moss_giant', (.40, .46, .29), (.16, .24, .08), (.75, .62, .20)); own(b); J = b.joints; hip, chest = J[0][1], J[2][1]; moss = ['cloth#4E6B27', 'cloth#65832F', 'cloth#3C5520']; x, y, z = b.at.T
    # a pelt of moss over the shoulders and the back, hanging in strands
    w = b.W; tufts(g, b, lambda P, W_: (P[:, 1] > J[2][1] + .10 - .25 * (P[:, 2] < J[2][2]) - .02) & (P[:, 1] < J[3][1] + .03) & (W_[:, [B['Hand.L'], B['Hand.R'], B['LowerArm.L'], B['LowerArm.R'], B['Head']]].sum(1) < .2), 250, moss, .125, 3, .046); beard(g, b, moss, .150, 5, 70); wig(g, b, moss[0], .012, None, .016); tufts(g, b, lambda P, W_: W_[:, [B['LowerArm.L'], B['LowerArm.R'], B['LowerLeg.L'], B['LowerLeg.R']]].sum(1) > .8, 70, moss, .060, 8, .030)
    skirt(g, b, 'leather#6B5230', 'leather#46351E', .36, .07, ((0, 36),), .03, follow=1.4, grow=.026); skirt(g, b, moss[2], moss[1], .18, .090, ((0, 36),), .035, follow=1.0, grow=.046); band(g, b, hip + .040, .050, .030, 'rope', .012); r = np.random.default_rng(6)
    for q in (.6, 2.3, 4.6): c = J[2] + V_(math.sin(q) * .17, .155, math.cos(q) * .08 - .02); g.hang('Chest'); g.sweep([c, c + V_(0, .045, 0)], ROUND(8), [.016, .012], 'plain#E4D9BE', side=None); g.lathe([(.040, -.004), (.044, .002), (.036, .018), (.018, .029), (0, .032)], c + V_(0, .043, 0), UP, 14, 'plain#B5432C')
    for s in 'LR': g.hang('LowerLeg.' + s); [ringed(g, b, 'LowerLeg.' + s, f, .010, .018, 'rope') for f in (.62, .70, .78)]; g.hang('LowerArm.' + s); [ringed(g, b, 'LowerArm.' + s, f, .009, .018, 'rope') for f in (.72, .81)]
    # half a young tree
    s = Shape(); s.sweep(curve([(0, -.24, 0), (.01, 0, 0), (0, .30, .01), (-.02, .66, 0), (0, .98, .02)], 4), ROUND(12), [.050, .050, .049, .049, .049, .050, .054, .060, .068, .078, .090, .104, .118, .130, .134, .126, .090][:17], 'bark0', side=(1, 0, 0)); s.ball((0, .99, .02), (.062, .030, .062), 'light_wood', n=14)
    for yy, a, L in ((.52, .4, .15), (.70, 2.6, .17), (.84, 4.4, .14), (.93, 1.2, .16)): d = V_(math.sin(a), .55, math.cos(a)); s.sweep([V_(0, yy, 0), V_(0, yy, 0) + d * L], ROUND(8), [.052, .022], 'bark0', side=None); s.ball(V_(0, yy, 0) + d * L, .011, 'light_wood', n=8)
    for i in range(34): a = r.uniform(0, 6.3); yy = r.uniform(.45, 1.0); o = V_(math.sin(a), 0, math.cos(a)); q = V_(0, yy, 0) + o * (.030 + .045 * (yy - .4)); s.sweep([q, q + o * .020 - UP * .045, q + o * .012 - UP * .10], SQUARE(.4), [(.040, .012), (.036, .010), (.001, .001)], moss[i % 3], side=np.cross(UP, o), tint=r.uniform(.8, 1.1))
    held(g, b, s, 'R'); return b, g, t, dict(head=headpiece(b), body=flesh(b)), None
def ice_giant():
    b, g, t = giant('ice_giant', (.56, .72, .84), (.80, .88, .94), (.30, .55, .80)); own(b); J = b.joints; hip, chest = J[0][1], J[2][1]; fur = ['fur#E9EEF2', 'fur#C6D2DC', 'fur#F6F8FA']; r = np.random.default_rng(12)
    def shard(at, d, L, wide): m = basis(unit(d)); g.sweep([at - unit(d) * .02, at + unit(d) * L * .55, at + unit(d) * L], ROUND(5), [wide, wide * .8, .001], 'frost', side=None)
    tufts(g, b, lambda P, W_: (P[:, 1] > J[3][1] - .115) & (P[:, 1] < J[3][1] + .03) & (W_[:, [B['Hand.L'], B['Hand.R'], B['LowerArm.L'], B['LowerArm.R'], B['Head']]].sum(1) < .2), 210, fur, .095, 3, .046); beard(g, b, ['cloth#DDE8F0', 'cloth#B9CBD8'], .170, 5, 70); beard(g, b, ['frost'], .15, 9, 9)
    # a helmet with horns, rime on it
    h, yy, e, R = eyes_(b); g.hang('Head'); bowl(g, h, 'steel#7E8E9C', .016, .004); rows = [h.ring(h.eye[1] + e * v, .021, 32) for v in (1.0, 1.9, 2.7)]; shell(g, rows, 'gilt#A9B6C2', .008); horns(g, b, [(1.0, .75, .1), (1.6, .95, .15), (1.95, 1.55, .25), (1.80, 2.15, .40)], .050, 'bone', 2); [shard(V_(0, h.top + .005, h.z - .03 * i), (.12 * (-1) ** i, 1, -.4 * i), .10 - .02 * i, .030) for i in range(3)]
    for s, sx in (('L', -1), ('R', 1)):
        a = J[B['UpperArm.' + s]]; g.hang(W(**{'UpperArm_' + s: .5, 'Shoulder_' + s: .5})); [shard(a + V_(sx * .02, .055, z), (sx * (.7 + k_), 1, z * 7), L, .046) for z, L, k_ in ((-.05, .13, .2), (0, .19, .0), (.045, .12, .4), (-.015, .12, .9))]
        g.hang('LowerArm.' + s); ringed(g, b, 'LowerArm.' + s, .66, .011, .120, 'leather#4A4E5C'); [ringed(g, b, 'LowerArm.' + s, f, .016, .018, 'steel') for f in (.46, .86)]; g.hang('LowerLeg.' + s); [ringed(g, b, 'LowerLeg.' + s, f, .012, .020, 'leather#4A4E5C') for f in (.55, .70)]
    tufts(g, b, lambda P, W_: W_[:, [B['LowerLeg.L'], B['LowerLeg.R']]].sum(1) > .55, 170, fur, .085, 15, .040)
    skirt(g, b, 'leather#8A93A0', 'fur#E9EEF2', .36, .07, ((0, 36),), .03, follow=1.4, grow=.026); band(g, b, hip + .040, .060, .024, 'leather#3A3E4C', .012); g.hang('Hips'); buckle(g, b, hip + .040, .036, 'steel', (.08, .07))
    # an axe with ice for a blade
    s = Shape(); s.sweep([(0, -.34, 0), (0, .74, 0)], ROUND(10), .040, 'dark_wood', side=(1, 0, 0)); [s.lathe([(0, -.021), (.020, -.02), (.028, -.012), (.028, .012), (.020, .02), (0, .021)], (0, y_, 0), UP, 12, 'steel') for y_ in (-.33, .44, .70)]; s.plate([(.02, .47), (.10, .45), (.20, .33), (.285, .42), (.315, .56), (.290, .70), (.21, .80), (.10, .68), (.02, .66)], .040, 'frost', None, (0, 0, 0), .012); [s.sweep([V_(-.01, y_, 0), V_(-L, y_ + u, 0)], ROUND(5), [.060, .001], 'frost', side=None) for y_, L, u in ((.50, .13, -.02), (.57, .20, .02), (.64, .12, .06))]; q = Shape(); q.put(s, turn(UP, -90)); held(g, b, q, 'R')
    return b, g, t, dict(head=headpiece(b), body=flesh(b)), None
def ankou():
    b = who('ankou', tall=1.68, head=1.0, hands=1.1, male=1., old=.6, muscle=.4, weight=.3); J = b.joints; E_ = b.ends; g = Suit(b); g.reach = .3; bone, dark = 'bone', 'cloth#2A2630'; hip, chest, top = J[0][1], J[2][1], J[3][1]; r = np.random.default_rng(7)
    def long_(name, w0, w1, a=None, c=None): i = B[name]; a = J[i] if a is None else a; c = E_[i] if c is None else c; g.hang(name); d = c - a; g.sweep([a, a + d * .10, a + d * .28, a + d * .72, a + d * .90, c], ROUND(10), [w0, w0 * .9, w0 * .55, w1 * .55, w1 * .9, w1], bone, side=None)
    for i in range(13):
        y = hip - .02 + (top + .06 - hip) * i / 12; k = i / 12; z = np.interp(y, [J[0][1], J[1][1], J[2][1], J[3][1]], [J[0][2], J[1][2], J[2][2], J[3][2]]) - .035; g.hang('Hips' if k < .12 else 'Spine' if y < chest else 'Chest' if y < top else 'Neck'); g.lathe([(0, -.017), (.022, -.016), (.018, 0), (.022, .016), (0, .017)], (0, y, z), UP, 12, bone); g.sweep([(0, y, z - .012), (0, y - .012, z - .046)], ROUND(6), [.014, .005], bone, side=None)
    for i in range(8):
        y = chest + .165 - .043 * i; wide = (.085, .115, .132, .140, .142, .138, .128, .112)[i]; g.hang('Chest' if i < 5 else W(Chest=.5, Spine=.5)); zc = J[2][2] - .012
        for s in (-1, 1): A_ = np.linspace(180, 14 if i < 6 else 62, 12); g.sweep([V_(s * math.sin(math.radians(a)) * wide, y + .012 - .045 * (1 - (a / 180)) - .010 * i * (1 - a / 180), zc + math.cos(math.radians(a)) * wide * .78 + .012) for a in A_], ROUND(7), [(.013, .019)] * 11 + [(.008, .012)], bone, side=None)
    g.hang('Chest'); g.sweep([(0, chest + .150, zc + .095), (0, chest + .05, zc + .118), (0, chest - .075, zc + .112), (0, chest - .10, zc + .106)], ROUND(8), [(.036, .012), (.026, .012), (.030, .012), (.010, .006)], bone, side=(1, 0, 0))
    for s, sx in (('L', -1), ('R', 1)):
        sh = J[B['UpperArm.' + s]]; g.hang(W(**{'Shoulder_' + s: .7, 'Chest': .3})); g.sweep(curve([V_(sx * .018, chest + .155, zc + .098), V_(sx * .08, top + .008, zc + .075), sh + V_(0, .022, 0)], 4), ROUND(8), [.018, .014, .020], bone, side=None)
        g.hang('Hips'); g.ball(J[B['UpperLeg.' + s]] + V_(-sx * .012, .045, -.025), (.050, .064, .020), bone, n=14, m=turn(UP, sx * 38)); g.sweep(curve([J[B['UpperLeg.' + s]] + V_(-sx * .005, .02, .005), V_(sx * .035, hip - .055, .030), V_(0, hip - .045, .042)], 3), ROUND(7), .022, bone, side=None)
        long_('UpperArm.' + s, .050, .044); long_('LowerArm.' + s, .034, .030, None, J[B['Hand.' + s]]); g.sweep([J[B['LowerArm.' + s]] + V_(0, 0, -.022), J[B['Hand.' + s]] + V_(0, 0, -.018)], ROUND(7), [.022, .018], bone, side=None); long_('UpperLeg.' + s, .062, .058); long_('LowerLeg.' + s, .052, .038); g.hang('LowerLeg.' + s); g.ball(J[B['LowerLeg.' + s]] + V_(0, .005, .030), (.024, .027, .014), bone, n=10); g.sweep([J[B['LowerLeg.' + s]] + V_(sx * .024, -.02, -.01), E_[B['LowerLeg.' + s]] + V_(sx * .020, .01, 0)], ROUND(6), .014, bone, side=None)
        h, ah, ac, pm = b.palm[s]; g.hang('Hand.' + s); g.ball(h + ah * .012, (.026, .020, .026), bone, n=10)
        for u in np.linspace(-1, 1, 4): a = h + ah * .020 + ac * u * .016; c = h + ah * .080 + ac * u * .032; g.sweep([a, a * .5 + c * .5, c], ROUND(6), [.015, .010, .015], bone, side=None); g.sweep(curve([c, c + ah * .030 + pm * .016, c + ah * .020 + pm * .050, c - ah * .010 + pm * .056], 3), ROUND(6), [.014, .011, .010, .010, .011, .010, .009, .008, .007, .004][:10], bone, side=None)
        a = h + ah * .020 + ac * .030 + pm * .008; g.sweep(curve([a, a + ah * .030 + ac * .022 + pm * .020, a + ah * .055 + pm * .040], 3), ROUND(6), [.014, .012, .011, .010, .010, .008, .005], bone, side=None)
        f, tt = J[B['Foot.' + s]], J[B['Toe.' + s]]; g.hang('Foot.' + s); g.ball(V_(f[0], .034, f[2] - .030), (.024, .030, .034), bone, n=10); [g.sweep([f + V_(u * .010, -.020, .01), V_(tt[0] + u * .030, .018, tt[2])], ROUND(6), [.018, .013], bone, side=None) for u in (-1, -.4, .3, 1)]; g.hang('Toe.' + s); [g.sweep([V_(tt[0] + u * .030, .016, tt[2]), V_(tt[0] + u * .036, .020, tt[2] + .030), V_(tt[0] + u * .038, .007, tt[2] + .058 - abs(u) * .010)], ROUND(6), [.014, .011, .003], bone, side=None) for u in (-1, -.4, .3, 1)]
    # the skull, its jaw hanging, a cold light in it
    H = Shape(); H.ball((0, .055, -.012), (.078, .082, .094), bone, n=24); H.sweep([(0, .045, .045), (0, .000, .058), (0, -.040, .056), (0, -.052, .052)], ROUND(14), [(.120, .060), (.104, .056), (.070, .050), (.054, .040)], bone, side=(1, 0, 0)); H.sweep([V_(x_, -.098 + abs(x_) * .85, .060 - abs(x_) * 1.1 - x_ * x_ * 4) for x_ in np.linspace(-.062, .062, 11)], ROUND(9), (.026, .016), bone, side=(0, 1, 0))
    for s in (-1, 1): H.ball((s * .034, .030, .070), (.023, .021, .020), 'plain#120E14', n=14); H.ball((s * .034, .029, .082), (.0095, .0095, .008), 'slash', n=10); H.sweep(curve([(s * .010, .050, .088), (s * .036, .060, .086), (s * .066, .040, .052)], 3), ROUND(8), [.014, .018, .012], bone, side=None); H.sweep(curve([(s * .050, .004, .068), (s * .070, .010, .040), (s * .074, .022, .000)], 3), ROUND(7), [.018, .013, .012], bone, side=None); H.sweep([(s * .060, -.050, .008), (s * .066, .010, -.008)], ROUND(7), [.022, .016], bone, side=None)
    H.sweep([(0, .022, .086), (0, -.006, .090)], SQUARE(.8), [(.005, .008), (.022, .010)], 'plain#120E14', side=(1, 0, 0)); [H.box((.0085, .015, .007), (x_, -.057, .077 - x_ * x_ * 9), 'plain#E9DFC4', bevel=.002) for x_ in np.linspace(-.030, .030, 7)]; [H.box((.0085, .014, .007), (x_, -.080, .064 - x_ * x_ * 9), 'plain#E9DFC4', bevel=.002) for x_ in np.linspace(-.028, .028, 6)]; g.hang('Head'); g.put(H, None, J[4] + V_(0, .075, .015))
    # what is left of a shroud: a hood, a cowl, strips from the belt
    # the hood: one horseshoe after another from the face to the back of the head, its ends down in the cape
    c, foot = J[4] + V_(0, .125, .005), top + .015; rows, ww = [], []
    for z_, k in ((.098, .93), (.092, 1.0), (.060, 1.04), (.010, 1.05), (-.040, 1.0), (-.080, .86), (-.108, .62), (-.122, .34), (-.128, .03)):
        up = [V_(math.sin(a) * .106 * k, c[1] + math.cos(a) * (.106 * k + .012 * (z_ < 0)) * (1 + .10 * math.exp(-(a / .35) ** 2)), 0) for a in np.linspace(0, math.pi / 2, 9)]; drop = [V_((.106 + .010 * math.sin(math.pi * t) - .012 * t) * k, c[1] * (1 - t) + foot * t, 0) for t in np.linspace(0, 1, 9)[1:]]; half = up + drop
        line = [p * V_(-1, 1, 1) for p in half[:0:-1]] + half; low = [max(0., 1 - (p[1] - foot) / .09) for p in line]; rows.append([p + V_(0, 0, c[2] + z_ - .012 * l * (z_ > .05)) for p, l in zip(line, low)]); ww.append([on('Head', 1 - .85 * l) + on('Neck', .85 * l) for l in low])
    cloth(g, rows, np.array(ww), dark, .007, None)
    rows = []; ww = []
    for u in np.linspace(0, 1, 9): rows.append([V_(math.sin(a) * (.085 + .135 * u ** .8), top + .055 - .175 * u - (.05 * math.sin(a * 7) * (u > .9)), J[3][2] + math.cos(a) * (.085 + .075 * u) - .005) for a in np.linspace(0, 2 * math.pi, 37)]); ww.append([on('Neck', .6 * (1 - u)) + on('Chest', 1 - .6 * (1 - u) - .35 * u * abs(math.sin(a)) ) + on('Shoulder.' + ('R' if math.sin(a) > 0 else 'L'), .35 * u * abs(math.sin(a))) for a in np.linspace(0, 2 * math.pi, 37)])
    cloth(g, rows, np.array(ww), dark, .006, None)
    for j in range(13):
        a = 2 * math.pi * (j + .5) / 13; o = V_(math.sin(a), 0, math.cos(a)); d_ = np.cross(UP, o); L = r.uniform(.34, .62); s = 'R' if o[0] > 0 else 'L'; rows = []; ww = []
        for u in np.linspace(0, 1, 8): c = V_(o[0] * (.125 + .06 * u), hip + .075 - L * u, o[2] * (.105 + .06 * u) - .01); wd = .036 * (1 - .75 * max(0, u - .55) / .45); rows.append([c + d_ * x_ * wd + o * .010 * math.sin(u * 7 + j + x_) for x_ in (1, .33, -.33, -1)]); k = min(.7, .9 * u) * min(1, abs(o[0]) * 2.5); ww.append([on('Hips', 1 - k) + on('UpperLeg.' + s, k)] * 4)
        cloth(g, rows, np.array(ww), (dark, 'cloth#3A3442')[j % 2], .005, None)
    g.hang('Hips'); a_ = np.linspace(0, 2 * math.pi, 25); g.sweep([V_(math.sin(a) * .130, hip + .072, math.cos(a) * .110 - .01) for a in a_[:-1]], ROUND(8), .024, 'rope', side=(0, 1, 0), closed=True)
    # a scythe
    s = Shape(); s.sweep(curve([(0, -.62, .02), (0, -.1, 0), (0, .4, .01), (0, .86, -.02)], 4), ROUND(9), .034, 'dark_wood', side=(1, 0, 0)); s.sweep([(0, -.02, 0), (0, .05, 0)], ROUND(9), .040, 'leather', side=(1, 0, 0)); pts = curve([(0, .84, -.03), (0, .90, .12), (0, .86, .32), (0, .70, .50), (0, .52, .58)], 5); n = len(pts); s.sweep(pts, SQUARE(1.), [(.075 * (1 - (i / (n - 1)) ** 2) + .003, .016 * (1 - i / n) + .002) for i in range(n)], 'steel', side=(0, 1, .4)); s.lathe([(0, -.041), (.018, -.04), (.028, -.03), (.028, .03), (.018, .04), (0, .041)], (0, .84, -.02), UP, 12, 'iron'); held(g, b, s, 'R')
    return b, g, None, None, None

bosses.ALL.update(ALL := dict(lesser_demon=lesser_demon, greater_demon=greater_demon, moss_giant=moss_giant, ice_giant=ice_giant, ankou=ankou))
if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else list(ALL)
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'stone', 'plain', 'bark', 'mail', 'rings'): paint.pictures(m)
    with Pool(min(4, len(only))) as p:
        for r in p.imap(bosses.one, [(n, to) for n in only]): print(*r, flush=True)
