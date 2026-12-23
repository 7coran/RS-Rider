"""What there is to hunt (Rules/Items.cs, hunt0 to hunt6; the last is the hellhound of creatures.py): python3 prey.py OUT [rabbit,fox,kebbit,swamp_lizard,blue_drake,red_salamander,black_drake]
Writes creatures/NAME/NAME.glb with the clips stand, walk, run and caught. A skeleton for each kind; the four that crawl share the way they are built, not their sizes. Game/Folk.cs says which is which."""
import math, sys
import numpy as np
import paint
from kit import *
import gear
from creatures import Rig, Hide, Moves, leg, sides, paintnoise, UP, rx, ease

V = lambda *a: np.array(a, float)
def big(k, bones): return {n: (p, tuple(np.array(a, float) * k)) for n, (p, a) in bones.items()}
def fat(k, blobs): return [(b, np.array(a, float) * k, np.array(e, float) * k, ra * k, rb * k, *more) for b, a, e, ra, rb, *more in blobs]

class Prey(Moves):
    """how it stands, goes, flees and is caught"""
    def four(self, walk, run, stand=None):
        s, c = math.sin, math.cos; clips = {}
        look = lambda t: math.sin(max(0, math.sin(t * 1.05)) ** .5 * 1.5) if math.sin(t * 1.05) > 0 else -math.sin(max(0, -math.sin(t * 1.05)) ** .5 * 1.5)
        def quiet(t): return {'chest': .012 * s(t * 2.1), 'neck': .03 * s(t * 2.1 + .5), 'jaw': .03 + .02 * s(t * 4.2), 'headY': .45 * look(t), 'y': -.006 * s(t * 2.1), 'tailY': .10 * s(t * 1.05), 'flick': .30 * max(0, s(t * 4.2 + 1)) ** 12, **(stand(t) if stand else {})}
        clips['stand'] = (self.keys(2 * math.pi / 1.05, [(0, {})], quiet), dict(loop=True)); clips['walk'], clips['run'] = self.gait(*walk), self.gait(*run)
        # it trips over its own feet, goes over once and a half and stays on its back, all four in the air
        J, k = self.rig.at, self.tall; hip = J['Hips'][1] / k; low = self.back / k; feet = {}
        for f in ('F.L', 'F.R', 'H.L', 'H.R'): x, y, z = J[f'{f[0]}P.{f[2]}'] / k; up = low + (hip - y) * (.86 if f[0] == 'F' else .92); feet[f] = (-x * 1.7, up - y, (.10 if f[0] == 'F' else -.02), math.pi - .3, math.pi)
        tuck = {f: (0, .30, .05 if f[0] == 'F' else .12, .8, .5) for f in feet}; full = 2 * math.pi
        kick = lambda t: {} if t < 1.15 else {'roll': .06 * s(t * 9) * math.exp(-(t - 1.15) * 1.6), 'tailY': .25 * s(t * 7) * math.exp(-(t - 1.15)), 'ear': .3 * s(t * 8) * math.exp(-(t - 1.15) * 2)}
        clips['caught'] = (self.keys(2.4, [(0, {}), (.14, dict(pitch=.30, y=-.10, neck=.35, z=.2)), (.45, {'pitch': .15, 'roll': math.pi * .9, 'y': low - hip + .55, 'z': .9, 'neck': .5, 'chest': .3, **tuck}), (.75, {'pitch': 0, 'roll': math.pi * 2.1, 'y': low - hip + .20, 'z': 1.7, **tuck}), (1.10, {'roll': math.pi * 3, 'y': low - hip, 'z': 2.3, 'neck': -.15, 'chest': 0, 'head': .25, 'jaw': .35, 'pitch': 0, **feet}), (1.22, dict(y=low - hip + .05)), (1.36, dict(y=low - hip)), (2.4, {})], kick), dict(loop=False))
        return clips

def eye(g, at, way, r, colour='plain#14100E'):
    p, n, w = g.on_skin(V(*at), way); g.ball(p - n * r * .25, r, colour, n=12); g.ball(p + n * r * .62 + V(0, r * .42, r * .25), r * .26, 'plain#F4F1EA', n=6)
SMALL = dict(reach=.07, rays=24, dark=.55, wear=.12)

def rabbit():
    K = 1.55; rig = Rig(big(K, {'Hips': (None, (0, .150, -.085)), 'Spine': ('Hips', (0, .175, -.02)), 'Chest': ('Spine', (0, .160, .055)), 'Neck1': ('Chest', (0, .185, .100)), 'Neck2': ('Neck1', (0, .215, .120)), 'Head': ('Neck2', (0, .245, .135)), 'Jaw': ('Head', (0, .228, .165)), 'Ear.L': ('Head', (-.022, .290, .125)), 'Ear.R': ('Head', (.022, .290, .125)), 'Tail1': ('Hips', (0, .165, -.165)),
        **leg(True, 1, [(.038, .140, .070), (.046, .092, .045), (.040, .045, .078), (.040, .014, .084)]), **leg(False, 1, [(.045, .150, -.080), (.066, .095, -.010), (.060, .036, -.118), (.060, .016, -.040)])})); J = rig.at; g = Hide(rig)
    g.flesh(sides(fat(K, [('Hips', (0, .150, -.095), (0, .160, -.04), .082, .084, .95), ('Spine', (0, .165, -.04), (0, .160, .03), .080, .068, .95), ('Chest', (0, .150, .05), (0, .160, .075), .062, .056), ('Neck1', (0, .170, .085), (0, .215, .115), .048, .042), ('Head', (0, .250, .130), (0, .245, .165), .050, .044, 1.02), ('Head', (0, .238, .180), (0, .232, .206), .034, .024, 1.10), ('Head', (.018, .232, .180), (.016, .230, .195), .024, .020), ('Head', (-.018, .232, .180), (-.016, .230, .195), .024, .020),
        ('Tail1', (0, .175, -.175), (0, .190, -.190), .030, .026), ('FU.R', (.038, .135, .068), (.045, .092, .048), .030, .020), ('FL.R', (.045, .092, .048), (.040, .045, .078), .019, .015), ('FS.R', (.040, .045, .078), (.040, .018, .084), .015, .015), ('FP.R', (.040, .013, .086), (.040, .012, .106), .015, .013, 1.1),
        ('HU.R', (.050, .135, -.070), (.066, .098, -.020), .058, .036, .72), ('HL.R', (.064, .095, -.015), (.060, .040, -.110), .030, .017), ('HS.R', (.060, .030, -.112), (.060, .016, -.045), .018, .018), ('HP.R', (.060, .014, -.045), (.060, .012, .010), .019, .016, 1.15)])),
        lambda P, N: np.where((P[:, 2] < -.165 * K) | (N[:, 1] < -.55) & (P[:, 1] > .05 * K) | (P[:, 2] > .19 * K) & (P[:, 1] < .238 * K), 'fur#EFE6D6', 'fur#9C7A58'), lambda P, N: np.clip(1.0 + .16 * N[:, 1] + .08 * paintnoise(P * 2.5, 5), .6, 1.25), .0072, .013, .011)
    for s, sx in (('L', -1), ('R', 1)):
        g.on('Ear_' + s); way = curve([(sx * .020, .280, .128), (sx * .030, .335, .108), (sx * .040, .395, .086), (sx * .040, .430, .066)], 4); n = len(way); w = [.012 + .020 * math.sin(math.pi * min(1, (i + 1.2) / n)) for i in range(n)]; w[-1] = .003
        g.sweep([V(*p) * K for p in way], SQUARE(.6), [(2 * x * K, .011 * K) for x in w], 'fur#9C7A58', side=(1, 0, -.25 * sx)); g.sweep([(V(*p) + V(0, .001, .0052)) * K for p in way[1:-1]], SQUARE(.5), [(1.25 * x * K, .004 * K) for x in w[1:-1]], 'cloth#D79A8C', side=(1, 0, -.25 * sx))
        g.on('Head'); eye(g, V(0, .258, .155) * K, (sx, .18, .35), .0105 * K)
        for i in range(3): p = V(sx * .018, .232 - .004 * i, .205) * K; g.sweep([p, p + V(sx * .035, .006 - .008 * i, .004) * K], ROUND(4), [.0016 * K, .0006 * K], 'plain#EDE6DA', side=None)
    g.ball(V(0, .240, .231) * K, V(.008, .006, .005) * K, 'plain#C9746E', n=8); m = Prey(rig, .20 * K, 1); m.back = .078 * K; hop = {'H.L': 0, 'H.R': .02, 'F.L': .52, 'F.R': .56}; s, c = math.sin, math.cos
    return g, m.four((.62, hop, .9, .50, .22, lambda a: dict(y=.03 + .10 * s(a - .6), pitch=.16 * c(a - .3), chest=-.14 * c(a), head=-.10 * c(a), ear=-.12 + .12 * s(a))),
        (.36, hop, 2.6, .26, .55, lambda a: dict(y=.12 + .30 * s(a - .5), pitch=.30 * c(a - .2), chest=-.42 * c(a - .2), neck=.15, head=-.20 * c(a), ear=-.75 + .22 * s(a), tail=.2)), lambda t: dict(ear=.08 * s(t * 2.1)))

def fox():
    K = .56; rig = Rig(big(K, {'Hips': (None, (0, .80, -.40)), 'Spine': ('Hips', (0, .83, -.12)), 'Chest': ('Spine', (0, .82, .14)), 'Neck1': ('Chest', (0, .90, .34)), 'Neck2': ('Neck1', (0, 1.02, .46)), 'Head': ('Neck2', (0, 1.12, .55)), 'Jaw': ('Head', (0, 1.075, .62)), 'Ear.L': ('Head', (-.075, 1.22, .55)), 'Ear.R': ('Head', (.075, 1.22, .55)), 'Tail1': ('Hips', (0, .82, -.54)), 'Tail2': ('Tail1', (0, .74, -.78)), 'Tail3': ('Tail2', (0, .64, -1.04)),
        **leg(True, 1, [(.095, .74, .26), (.110, .50, .15), (.100, .22, .23), (.100, .055, .25)]), **leg(False, 1, [(.095, .76, -.42), (.120, .52, -.28), (.105, .28, -.52), (.105, .055, -.45)])})); J = {n: a / K for n, a in rig.at.items()}; g = Hide(rig)
    red, white, dark = 'fur#C4622A', 'fur#F1E7D8', 'fur#3A2A26'; n3 = lambda P: .035 * K * paintnoise(P * 2, 3)
    def coat(P, N):
        q = P / K; y, z, x = q[:, 1] + n3(P) / K, q[:, 2], np.abs(q[:, 0]); legs = (y < .40) & (z > -.75); tip = z < -1.18; bib = (N[:, 1] + .8 * N[:, 2] * (z > .2) < -.42) & (y > .5) & (z > -.3) | (z > .30) & (z < .62) & (y < 1.0) & (N[:, 2] > .35); cheek = (z > .56) & (y < 1.11 - .15 * (z - .56))
        return np.select([tip, legs, bib | cheek], [white, dark, white], red)
    g.flesh(sides(fat(K, [('Chest', (0, .76, .25), (0, .79, .02), .172, .165, .84), ('Spine', (0, .80, .02), (0, .81, -.20), .160, .142, .87), ('Hips', (0, .81, -.22), (0, .80, -.46), .142, .138, .92), ('Neck1', (0, .84, .28), (0, .98, .44), .155, .128, .92), ('Neck2', (0, .99, .43), (0, 1.09, .54), .128, .110), ('Head', (0, 1.130, .56), (0, 1.125, .63), .118, .100, 1.12), ('Head', (0, 1.105, .69), (0, 1.070, .86), .056, .026, 1.05), ('Head', (.060, 1.08, .59), (.040, 1.075, .66), .056, .036), ('Head', (-.060, 1.08, .59), (-.040, 1.075, .66), .056, .036), ('Jaw', (0, 1.050, .66), (0, 1.030, .80), .034, .018, 1.2),
        ('Tail1', J['Tail1'], J['Tail2'], .060, .100), ('Tail2', J['Tail2'], J['Tail3'], .105, .132), ('Tail3', J['Tail3'], (0, .58, -1.22), .130, .098), ('Tail3', (0, .58, -1.22), (0, .57, -1.42), .094, .018), ('FU.R', (.095, .74, .25), J['FL.R'], .092, .056, .8), ('FL.R', J['FL.R'], J['FS.R'], .052, .038), ('FS.R', J['FS.R'], J['FP.R'], .038, .036), ('FP.R', (.100, .038, .255), (.100, .032, .315), .046, .040, 1.05),
        ('HU.R', (.095, .73, -.41), J['HL.R'], .118, .070, .76), ('HL.R', J['HL.R'], J['HS.R'], .060, .037), ('HS.R', J['HS.R'], J['HP.R'], .037, .036), ('HP.R', (.105, .038, -.445), (.105, .032, -.38), .046, .040, 1.05)])), coat, lambda P, N: np.clip(1.0 + .16 * N[:, 1] + .09 * paintnoise(P * 1.6, 5), .6, 1.25), .0095, .013, .017)
    for s, sx in (('L', -1), ('R', 1)):
        g.on('Ear_' + s); a = V(sx * .070, 1.19, .555); b = V(sx * .112, 1.42, .535); g.sweep([a * K, (a * .55 + b * .45) * K, b * K], SQUARE(.5), [(.120 * K, .038 * K), (.080 * K, .026 * K), (.004, .003)], dark, side=(1, 0, .35 * sx)); g.sweep([(a + V(0, .02, .018)) * K, (a * .55 + b * .45 + V(0, 0, .014)) * K, (a * .12 + b * .88 + V(0, 0, .003)) * K], SQUARE(.5), [(.080 * K, .016 * K), (.050 * K, .012 * K), (.003, .002)], white, side=(1, 0, .35 * sx))
        g.on('Head'); eye(g, V(0, 1.135, .64) * K, (sx * .62, .30, .70), .0155 * K, 'plain#2A1A10')
    g.ball(V(0, 1.078, .885) * K, V(.020, .016, .014) * K, 'plain#14100F', n=10); m = Prey(rig, .74 * K, 3); m.back = .14 * K; s, c = math.sin, math.cos
    return g, m.four((.80, {'H.L': 0, 'F.L': .75, 'H.R': .5, 'F.R': .25}, .75, .60, .14, lambda a: dict(y=-.02 + .015 * c(2 * a), roll=.03 * s(a), bend=.05 * s(a), neck=.05 * c(2 * a), tailY=.14 * s(a), wave=a)),
        (.44, {'H.L': 0, 'H.R': .10, 'F.L': .50, 'F.R': .60}, 1.55, .30, .34, lambda a: dict(y=.02 + .09 * s(a - .5), pitch=.15 * c(a + .2), chest=-.34 * c(a - .2), neck=.42 + .10 * c(a), head=-.30, ear=-.45, jaw=.12, tail=-.35 + .22 * s(a + .8), tailY=.08 * s(a))))

def kebbit():
    K = .92; rig = Rig(big(K, {'Hips': (None, (0, .270, -.170)), 'Spine': ('Hips', (0, .290, -.04)), 'Chest': ('Spine', (0, .275, .10)), 'Neck1': ('Chest', (0, .285, .180)), 'Neck2': ('Neck1', (0, .310, .225)), 'Head': ('Neck2', (0, .330, .260)), 'Jaw': ('Head', (0, .295, .300)), 'Ear.L': ('Head', (-.060, .395, .255)), 'Ear.R': ('Head', (.060, .395, .255)), 'Tail1': ('Hips', (0, .245, -.310)), 'Tail2': ('Tail1', (0, .200, -.420)),
        **leg(True, 1, [(.085, .225, .125), (.110, .150, .085), (.100, .075, .130), (.100, .022, .140)]), **leg(False, 1, [(.090, .235, -.175), (.120, .155, -.105), (.108, .080, -.200), (.108, .022, -.170)])})); J = {n: a / K for n, a in rig.at.items()}; g = Hide(rig); coat, pale, dark = 'fur#7E8794', 'fur#EFEBDF', 'fur#2F333C'
    def fur(P, N):
        q = P / K; x, y, z = np.abs(q[:, 0]) + .006 * paintnoise(P * 2, 4), q[:, 1], q[:, 2]; mask = (z > .235) & (x > .030) & (x < .085) & (y > .310); return np.select([(y < .085) | (z < -.33), mask, (z > .235) | (N[:, 1] < -.45), (x < .040) & (N[:, 1] > .3)], [dark, dark, pale, pale], coat)
    g.flesh(sides(fat(K, [('Hips', (0, .255, -.17), (0, .270, -.06), .148, .152, 1.02), ('Spine', (0, .270, -.06), (0, .265, .05), .152, .140, 1.02), ('Chest', (0, .250, .07), (0, .255, .14), .134, .115), ('Neck1', (0, .270, .16), (0, .305, .225), .108, .092), ('Head', (0, .325, .255), (0, .320, .305), .098, .078, 1.12), ('Head', (0, .305, .34), (0, .292, .390), .052, .036, 1.12), ('Head', (.055, .300, .275), (.040, .295, .325), .052, .038), ('Head', (-.055, .300, .275), (-.040, .295, .325), .052, .038), ('Jaw', (0, .270, .31), (0, .262, .355), .040, .026, 1.2), ('Tail1', J['Tail1'] + V(0, 0, .05), J['Tail2'], .062, .060, 1.3), ('Tail2', J['Tail2'], (0, .170, -.500), .058, .040, 1.6),
        ('FU.R', (.080, .220, .12), J['FL.R'], .062, .044), ('FL.R', J['FL.R'], J['FS.R'], .042, .034), ('FS.R', J['FS.R'], J['FP.R'], .034, .034), ('FP.R', (.100, .024, .145), (.100, .022, .185), .036, .030, 1.15), ('HU.R', (.090, .220, -.17), J['HL.R'], .085, .056, .85), ('HL.R', J['HL.R'], J['HS.R'], .050, .034), ('HS.R', J['HS.R'], J['HP.R'], .034, .034), ('HP.R', (.108, .024, -.165), (.108, .022, -.115), .037, .031, 1.15)])), fur, lambda P, N: np.clip(1.0 + .15 * N[:, 1] + .09 * paintnoise(P * 1.6, 5), .6, 1.25), .0095, .015, .02)
    # spines down its back, laid back when it is calm
    r = np.random.default_rng(3)
    for i in range(46):
        z = .10 - .36 * (i // 4) / 11 + r.normal(0, .006); x = ((i % 4) - 1.5) * .046 + (.012 if (i // 4) % 2 else -.012); p, n, w = g.on_skin(V(x * .4, .26, z) * K, (x * 7, 1, 0)); L = (.090 + .03 * r.random()) * (1 - .35 * abs(x) / .08) * K; d = unit(n * .75 + V(x * 2, .10, -1)); g.hang(w); g.sweep([p - n * .008, p + d * L * .5, p + d * L * .78, p + d * L], ROUND(5), [.013 * K, .011 * K, .008 * K, .001], 'plain#E9DFC8', side=None); g.sweep([p + d * L * .42, p + d * L * .66], ROUND(5), [.0135 * K, .0115 * K], 'plain#4A3B32', side=None)
    for s, sx in (('L', -1), ('R', 1)):
        g.on('Ear_' + s); g.ball(V(sx * .068, .400, .250) * K, V(.030, .034, .014) * K, dark, n=12); g.ball(V(sx * .068, .398, .262) * K, V(.018, .021, .006) * K, 'cloth#C98F84', n=10); g.on('Head'); eye(g, V(0, .335, .32) * K, (sx * .60, .22, .72), .0135 * K, 'plain#0F0C0B'); g.on('Jaw' if False else 'Head'); g.sweep([V(sx * .007, .262, .408) * K, V(sx * .007, .236, .410) * K], SQUARE(.4), [(.013 * K, .006 * K), (.012 * K, .003 * K)], 'plain#F2E8C8', side=(1, 0, 0))
    g.ball(V(0, .306, .425) * K, V(.021, .016, .014) * K, 'plain#171211', n=10); m = Prey(rig, .25 * K, 2); m.back = .16 * K; s, c = math.sin, math.cos
    return g, m.four((.70, {'H.L': 0, 'F.L': .75, 'H.R': .5, 'F.R': .25}, .85, .60, .20, lambda a: dict(y=.02 * c(2 * a), roll=.09 * s(a), bend=.08 * s(a), tailY=.18 * s(a), wave=a)), (.36, {'H.L': 0, 'H.R': .12, 'F.L': .50, 'F.R': .62}, 2.0, .34, .40, lambda a: dict(y=.05 + .17 * s(a - .5), pitch=.20 * c(a), chest=-.30 * c(a - .2), roll=.05 * s(a), neck=.10, ear=-.4, jaw=.15, tail=.25 * s(a))))

def crawler(K, body, belly, mark, horn, drake=False, wet=False, eyes='plain#E8C23A'):
    """a lizard, a salamander or, higher on its legs, with horns and plates, a drake"""
    up = .13 if drake else 0; w = 1.0 if drake else 1.12
    rig = Rig(big(K, {'Hips': (None, (0, .235 + up, -.36)), 'Spine': ('Hips', (0, .245 + up, -.10)), 'Chest': ('Spine', (0, .245 + up, .16)), 'Neck1': ('Chest', (0, .265 + up * 1.2, .34)), 'Neck2': ('Neck1', (0, .295 + up * 1.7, .43)), 'Head': ('Neck2', (0, .315 + up * 2.1, .51)), 'Jaw': ('Head', (0, .285 + up * 2.1, .56)), 'Tail1': ('Hips', (0, .225 + up, -.54)), 'Tail2': ('Tail1', (0, .175 + up * .8, -.80)), 'Tail3': ('Tail2', (0, .120 + up * .5, -1.08)), 'Tail4': ('Tail3', (0, .075 + up * .3, -1.36)),
        **leg(True, 1, [(.115, .225 + up, .22), (.245 - up * .5, .215 + up * .55, .17), (.265 - up * .5, .090, .25), (.270 - up * .5, .028, .275)]), **leg(False, 1, [(.105, .225 + up, -.36), (.250 - up * .5, .225 + up * .5, -.28), (.265 - up * .5, .095, -.40), (.270 - up * .5, .028, -.36)])})); J = {n: a / K for n, a in rig.at.items()}; H = J['Head']; g = Hide(rig); fl = w * 1.18
    def under(P, N): q = P / K; return N[:, 1] + .35 * N[:, 2] * (q[:, 2] > .3) < -.38
    def skin_(P, N):
        q = P / K; x, z = np.abs(q[:, 0]), q[:, 2]; n = paintnoise(P * 1.2, 6)
        if wet: spots = (n > .62) & (N[:, 1] > .1) | (x < .030 + .012 * n) & (N[:, 1] > .4)
        else: spots = (np.sin(z * 27 + 2.2 * x * 8 + 1.3 * n) > .62) & (N[:, 1] > -.05) & (z < .42) & (q[:, 1] > .10)
        return np.select([under(P, N), spots], [belly, mark], body)
    g.flesh(sides(fat(K, [('Chest', (0, .220 + up, .24), (0, .225 + up, .06), .112, .125, fl), ('Spine', (0, .220 + up, .04), (0, .220 + up, -.20), .130, .124, fl), ('Hips', (0, .220 + up, -.22), (0, .222 + up, -.42), .118, .100, fl), ('Neck1', J['Neck1'] + V(0, -.02, -.06), J['Neck2'], .098, .080, w), ('Neck2', J['Neck2'], H, .080, .078, w), ('Head', H + V(0, .000, .01), H + V(0, .004, .08), .084, .074, 1.30), ('Head', H + V(0, -.014, .13), H + V(0, -.030, .235), .052, .034 if not wet else .044, 1.50), ('Head', H + V(.052, .040, .075), H + V(.044, .040, .105), .030, .024), ('Head', H + V(-.052, .040, .075), H + V(-.044, .040, .105), .030, .024), ('Jaw', H + V(0, -.050, .06), H + V(0, -.066, .200), .040, .026, 1.75),
        ('Tail1', J['Tail1'] + V(0, 0, .08), J['Tail2'], .092, .070), ('Tail2', J['Tail2'], J['Tail3'], .070, .046), ('Tail3', J['Tail3'], J['Tail4'], .046, .026), ('Tail4', J['Tail4'], J['Tail4'] + V(0, -.030, -.30), .026, .008),
        ('FU.R', J['FU.R'], J['FL.R'], .062, .044), ('FL.R', J['FL.R'], J['FS.R'], .043, .030), ('FS.R', J['FS.R'], J['FP.R'], .030, .030), ('FP.R', J['FP.R'] + V(0, .002, 0), J['FP.R'] + V(.012, -.004, .045), .032, .026, 1.4), ('HU.R', J['HU.R'], J['HL.R'], .080, .054), ('HL.R', J['HL.R'], J['HS.R'], .052, .034), ('HS.R', J['HS.R'], J['HP.R'], .034, .032), ('HP.R', J['HP.R'] + V(0, .002, 0), J['HP.R'] + V(.014, -.004, .050), .034, .027, 1.4)])), skin_, lambda P, N: np.clip(1.0 + .20 * N[:, 1] + .08 * paintnoise(P, 5), .55, 1.25), .0125 * K ** .8, .018 * K, .025 * K)
    for f in 'FH':
        for s, sx in (('L', -1), ('R', 1)):
            g.on(f'{f}P_{s}'); p = J[f'{f}P.R']
            for u in (-1, -.35, .35, 1): a = V(p[0] + .012 + u * .026, .024, p[2] + .055 - abs(u) * .010); d = V(u * .030 + .006, 0, .058 - abs(u) * .012); q = V(sx, 1, 1); g.sweep([a * q * K, (a + d * .7) * q * K, (a + d + V(0, -.008, 0)) * q * K], ROUND(7), [.024 * K, .020 * K, .012 * K], body, side=None, tint=.9); (g.ball((a + d + V(0, -.010, 0)) * q * K, .0125 * K, mark, n=8) if wet else g.sweep([(a + d * .95 + V(0, -.006, 0)) * q * K, (a + d * 1.45 + V(0, -.016, 0)) * q * K], ROUND(6), [.013 * K, .001], horn, side=None))
    g.on('Head')
    for sx in (-1, 1):
        p, n, _ = g.on_skin((H + V(0, .040, .085)) * K, (sx, .45, .25)); r = .021 * K; g.ball(p - n * r * .3, r, eyes, n=14); q = p + n * r * .50; g.ball(q, V(.35, .80, .35) * r * .72, 'plain#0B0908', n=8); g.ball(p + n * r * .72 + V(0, r * .40, r * .2), r * .20, 'plain#F4F1EA', n=6); g.ball((H + V(sx * .020, -.012, .262)) * K, .005 * K, 'plain#14100E', n=6)
        if drake:
            g.sweep([v * K for v in curve([H + V(sx * .045, .060, .02), H + V(sx * .075, .115, -.055), H + V(sx * .080, .130, -.150), H + V(sx * .062, .165, -.220)], 4)], ROUND(9), [.046 * K, .038 * K, .025 * K, .001], horn, side=None); g.sweep([v * K for v in curve([H + V(sx * .085, .000, .00), H + V(sx * .125, .005, -.060), H + V(sx * .135, .025, -.120)], 3)], ROUND(7), [.030 * K, .020 * K, .001], horn, side=None)
            for i in range(6): z = .235 - i * .026; g.sweep([(H + V(sx * (.026 + i * .007), -.046, z)) * K, (H + V(sx * (.027 + i * .007), -.076 if i == 1 else -.064, z + .002)) * K], ROUND(5), [.011 * K, .001], 'bone', side=None)
    # along the spine: plates on a drake, a low comb on a lizard, nothing on a salamander
    if not wet:
        n = 22 if drake else 30
        for i in range(n):
            f = i / (n - 1); z = .44 - 1.72 * f; b = 'Neck2' if z > .40 else 'Neck1' if z > .30 else 'Chest' if z > .05 else 'Spine' if z > -.22 else 'Hips' if z > -.5 else 'Tail1' if z > -.8 else 'Tail2' if z > -1.08 else 'Tail3'; zs = [-1.4, -1.08, -.80, -.54, -.36, .16, .34, .51]; ys = [.07 + up * .3, .12 + up * .5, .175 + up * .8, .225 + up, .22 + up, .22 + up, J['Neck1'][1] - .01, H[1]]
            p, N_, wt = g.on_skin(V(0, np.interp(z, zs, ys), z) * K, UP); h = (.085 if drake else .040) * (math.sin(math.pi * min(1, .18 + f * .95)) ** .7 + .12) * K; g.hang(wt); g.sweep([p - UP * h * .3, p + V(0, h * .55, -h * .25), p + V(0, h, -h * .75)], SQUARE(.7), [(.016 * K, h * 1.15), (.012 * K, h * .75), (.002, .003)], horn if drake else mark, side=(1, 0, 0))
    else: [g.on('Head') and g.sweep([v * K for v in curve([H + V(sx * .075, -.01 + .022 * i, -.02), H + V(sx * .130, .010 + .034 * i, -.055), H + V(sx * .165, .012 + .050 * i, -.110)], 3)], ROUND(6), [.018 * K, .014 * K, .003 * K], mark, side=None) for sx in (-1, 1) for i in range(3)]
    g.on('Jaw'); g.sweep([v * K for v in curve([H + V(0, -.040, .08), H + V(0, -.040, .16), H + V(0, -.044, .225)], 3)], SQUARE(.5), [(.050 * K, .010 * K), (.040 * K, .010 * K), (.012 * K, .006 * K)], 'cloth#C0504E', side=(1, 0, 0))
    m = Prey(rig, (.235 + up) * K, 4); m.back = .135 * K; s, c = math.sin, math.cos; trot = {'H.L': 0, 'F.R': .04, 'H.R': .5, 'F.L': .54}; q = .8 if drake else 1
    return g, m.four((.85, trot, .95 * q, .62, .16, lambda a: dict(y=.015 * c(2 * a), bend=.22 * s(a), yaw=-.12 * s(a), headY=.10 * s(a), roll=.03 * s(a), tailY=.34 * s(a + .6), wave=a)),
        (.34, trot, 2.1 * q, .36, .34, lambda a: dict(y=.08 + .05 * c(2 * a), bend=.34 * s(a), yaw=-.20 * s(a), headY=.12 * s(a), roll=.07 * s(a), pitch=-.05, neck=-.12 if not drake else .10, jaw=.22, tailY=.50 * s(a + .6), wave=a, tail=.12)), lambda t: dict(tailY=.22 * s(t * 1.05), wave=t * 1.05, jaw=.03 + (.18 * max(0, s(t * 2.1)) ** 6)))

ALL = dict(rabbit=rabbit, fox=fox, kebbit=kebbit, swamp_lizard=lambda: crawler(1.0, 'scales#5F7A3C', 'scales#C9C184', 'scales#2F4427', 'bone'), blue_drake=lambda: crawler(1.45, 'scales#3E6FA8', 'scales#D8CFA4', 'scales#274874', 'bone', True),
    red_salamander=lambda: crawler(1.25, 'hidebody#B4301F', 'hidebody#E9A04A', 'hidebody#F0B23C', 'bone', False, True, 'plain#F2D14A'), black_drake=lambda: crawler(1.75, 'scales#3B3A45', 'scales#97604F', 'scales#1D1B22', 'plain#B9A98C', True, False, 'eyeglow'))
def one(a): n, to = a; g, clips = ALL[n](); return n, g.save(f'{to}/creatures/{n}/{n}.glb', clips, **SMALL)
if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else list(ALL)
    for m in ('bark', 'leather', 'cloth', 'plain', 'scales', 'stone'): paint.pictures(m)
    with Pool(min(3, len(only))) as p:
        for r in p.imap(one, [(n, to) for n in only]): print(*r, flush=True)
