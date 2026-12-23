"""Bags on the bike, in three sizes: python3 bags.py OUT
Writes bike/bag0 (a pouch under the saddle), bike/bag1 (that, one in the frame and a roll on the bars) and bike/bag2 (all of it, and a rack with a pannier on either side and a bedroll). Same axes and points as bike.py. bike/roll, the one on the bars, is apart because it turns with them; it is measured from the neck, like the fork."""
import math, sys
from bike import *
import paint

LEA, DARK, CANVAS = 'leather', 'dark_leather', 'cloth#6E6A48'
def strap(g, pts, wide=.014, mat=DARK, side=(1, 0, 0)): g.sweep(pts, SQUARE(.25), (wide, .004), mat, side=side)
def clasp(g, at, out, k=1.0): out = unit(np.array(out, float)); m = basis(out, (0, 1, 0)); g.box((.024 * k, .020 * k, .006), at, 'brass', m, .002); g.box((.013 * k, .009 * k, .008), np.array(at) + out * .001, DARK, m, .001)
def under_saddle(g):
    a = SADDLE + V(0, -.094, -.058); g.sweep([a + V(0, .012, .085), a + V(0, .004, .03), a + V(0, 0, -.05), a + V(0, .006, -.105), a + V(0, .010, -.115)], SQUARE(.35), [(.045, .050), (.070, .072), (.094, .086), (.098, .080), (.080, .060)], LEA, side=(1, 0, 0))
    g.sweep([a + V(0, .047, -.02), a + V(0, .052, -.09), a + V(0, .040, -.120), a + V(0, .002, -.124)], SQUARE(.2), [(.098, .008), (.102, .008), (.100, .008), (.070, .007)], DARK, side=(1, 0, 0)); clasp(g, a + V(0, -.004, -.128), (0, 0, -1))
    for s in (-1, 1): strap(g, [a + V(s * .040, .010, .0), a + V(s * .037, .040, .0), a + V(s * .024, .074, .0), a + V(s * .012, .078, .0)], .012, DARK, (0, 0, 1))
def in_frame(g):
    """between the tubes, thin enough for knees"""
    seat, head, neck, low = SEAT, HEAD, NECK, BOTTOM; mid = (seat + head + neck + low) / 4; q = [seat + (low - seat) * .10, seat + (head - seat) * .88, neck + (low - neck) * .10, neck + (low - neck) * .60, seat + (low - seat) * .62]; q = [p + unit(mid - p) * .030 for p in q]
    poly = [(p[2], p[1]) for p in q]; poly = poly if sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(poly, poly[1:] + poly[:1])) > 0 else poly[::-1]; M = np.stack([V(0, 0, 1), V(0, 1, 0), V(-1, 0, 0)], 1); g.plate(poly, .058, CANVAS, M, (0, 0, 0), .012, bulge=.006); a, b = q[0], q[1]
    for s in (-1, 1): strap(g, [a * (1 - t) + b * t + V(s * .032, -.030, 0) for t in np.linspace(.08, .92, 6)], .010, DARK, (0, 1, 0)); g.tube(a * .2 + b * .8 + V(s * .034, -.030, 0), a * .2 + b * .8 + V(s * .036, -.055, 0), .006, 'brass', n=6)
    for t, (c, d) in ((.2, (seat, head)), (.75, (seat, head)), (.35, (neck, low))): p = c + (d - c) * t; n = unit(d - c); u = np.cross(n, V(1, 0, 0)); r = .025; g.sweep([p + V(math.cos(w) * r, 0, 0) + u * math.sin(w) * r for w in np.arange(14) * math.pi / 7], SQUARE(.25), (.016, .004), DARK, side=n, closed=True)
def on_bars(g):
    c = BARS + V(0, -.045, .062); g.sweep([c + V(w, 0, 0) for w in (-.105, -.098, 0, .098, .105)], ROUND(16), [.055, .078, .082, .078, .055], CANVAS, side=(0, 1, 0))
    for s in (-1, 1): g.sweep([c + V(s * .062, math.sin(w) * .043, math.cos(w) * .043) for w in np.arange(16) * math.pi / 8], SQUARE(.25), (.016, .004), DARK, side=(1, 0, 0), closed=True); strap(g, [c + V(s * .062, .036, -.022), BARS + V(s * .062, .010, .0), BARS + V(s * .062, -.012, -.012)], .013); clasp(g, c + V(s * .062, .012, .043), (0, .2, 1), .8)
def on_rack(g):
    y = .668; z0, z1 = -.62, -.27
    for s in (-1, 1):
        g.sweep(curve([V(s * .022, y + .018, z1 + .055), V(s * .045, y, z1), V(s * .050, y, -.45), V(s * .040, y, z0)], 5), ROUND(8), .011, 'black', side=None); [g.tube(V(s * .048, y, z), REAR + V(s * .066, .012, 0), .009, 'black', n=7) for z in (-.33, -.53)]
        # a pannier: fuller below, its lid over the outer side, two straps
        x0, c = .066, V(s * .115, .47, -.475); L = V(0, 0, 1); g.sweep([c + V(-s * .004, -.150, 0), c + V(0, -.140, 0), c + V(s * .006, -.04, 0), c + V(0, .09, 0), c + V(-s * .004, .155, 0), c + V(-s * .006, .168, 0)], SQUARE(.30), [(.070, .19), (.092, .225), (.112, .245), (.102, .232), (.088, .215), (.066, .19)], LEA, side=(1, 0, 0))
        g.sweep([c + V(-s * .050, .176, 0), c + V(-s * .006, .181, 0), c + V(s * .044, .160, 0), c + V(s * .060, .105, 0), c + V(s * .063, .040, 0)], SQUARE(.2), [(.236, .008), (.240, .009), (.242, .009), (.238, .009), (.205, .008)], DARK, side=L)
        for z in (-.062, .062): strap(g, [c + V(-s * .02, .188, z), c + V(s * .046, .168, z), c + V(s * .066, .108, z), c + V(s * .069, .035, z), c + V(s * .068, -.030, z)], .020, 'leather#8A5A34', L); clasp(g, c + V(s * .071, .004, z), (s, 0, 0))
        g.plate([(-.045, -.026), (.045, -.026), (.045, .026), (-.045, .026)], .020, LEA, basis(V(s, 0, 0), (0, 1, 0)), c + V(s * .062, -.085, 0), .005)
    for z in (z0, -.50, -.38, z1): g.tube(V(-.046, y, z), V(.046, y, z), .009, 'black', n=7)
    c = V(0, y + .066, -.47); g.sweep([c + V(w, 0, 0) for w in (-.150, -.146, 0, .146, .150)], ROUND(18), [.10, .122, .126, .122, .10], 'cloth#8E3B2E', side=(0, 1, 0)); [g.lathe([(.050, 0), (.036, .003), (.034, .001), (.020, .003), (.018, .001), (0, .002)], c + V(s * .150, 0, 0), (s, 0, 0), 18, 'cloth#C9B48C') for s in (-1, 1)]
    for s in (-1, 1): g.sweep([c + V(s * .046, math.sin(w) * .065, math.cos(w) * .065) for w in np.arange(18) * math.pi / 9], SQUARE(.25), (.018, .005), DARK, side=(1, 0, 0), closed=True); clasp(g, c + V(s * .046, .040, -.055), (0, .6, -1), .9); g.sweep([V(s * .046, y, c[2]) + V(math.cos(w) * .010, math.sin(w) * .010, 0) for w in np.arange(10) * math.pi / 5], SQUARE(.25), (.018, .004), DARK, side=(0, 0, 1), closed=True)
    # a tin mug, hung by its handle from the last bar
    m = V(0, y - .012, z0 - .036); g.lathe([(0, -.022), (.024, -.022), (.026, .022), (.023, .022), (.022, -.016), (0, -.016)], m, (0, 1, 0), 16, 'steel'); g.sweep(curve([m + V(0, .016, .024), m + V(0, .020, .046), m + V(0, -.004, .046), m + V(0, -.014, .024)], 4), ROUND(6), .005, 'steel', side=(1, 0, 0))
def bag(k):
    g = Shape(); under_saddle(g)
    if k > 0: in_frame(g)
    if k > 1: on_rack(g)
    return g
if __name__ == '__main__':
    g = Shape(); on_bars(g); r = Shape(); r.put(g, None, -NECK); print('roll', r.save(f'{sys.argv[1]}/bike/roll/roll.glb', reach=.05))
    for k in range(3): print(f'bag{k}', bag(k).save(f'{sys.argv[1]}/bike/bag{k}/bag{k}.glb', reach=.05))
