"""What the eight bosses leave to show off with: python3 trophies.py OUT [names, by commas]
Hats and capes go on the rider like any gear (gear/NAME/rider_m.glb and rider_f.glb, chosen in Game/Outfit.cs), a bell and a flag on the bike (bike/NAME, Game/Bicycle.cs). Names are the ids of Rules/Items.cs, so
a new one needs no more than its shape here and its baked pack. The other looks are in looks_*.py."""
import sys
from bosses import *
from gear import back_at, bowl, fringe, cape, WHO, Body
import bike

def head(b): g = Suit(b); h = Skull(b); g.hang('Head'); return g, h, h.eye[1], h.r
def hat_toll(b):
    """the cap of the office, far too tall"""
    g, h, y, r = head(b); navy, red = 'cloth#27345C', 'cloth#9E2B25'; y0 = y + r * 2.3; k = 1.0
    rows = [h.ring(y0 + q * k, gr, 32) for q, gr in ((-.004, .013), (.028, .014), (.032, .011), (.070, .034), (.090, .050), (.100, .047))]; rows = [[q + V(0, .030 * max(0, (q[2] - h.z) / h.d) * (i > 2), 0) for q in w] for i, w in enumerate(rows)]
    shell(g, rows[:3], red); shell(g, rows[2:], navy, top=V(0, y0 + .112, h.z)); g.sweep(h.ring(y0 + .004, .020, 32)[:-1], SQUARE(.3), (.010, .012), 'gold', side=UP, closed=True)
    brim = [[q + V(0, .010 * abs(q[0]) / h.x, 0) for q in h.ring(y0 - .002 - .020 * u, .016 + .050 * u, 20, -62, 62, front=.006)] for u in (0, .35, .7, 1)]; shell(g, brim, 'black', .005, closed=False)
    c = V(0, y0 + .050, h.z1 + .040); g.lathe([(.030, -.004), (.032, 0), (.026, .005), (.012, .008), (0, .008)], c, unit(V(0, .25, 1)), 8, 'gold'); g.ball(c + V(0, 0, .010), .008, 'gem#C22A22', n=8); fringe(g, b, y0 + .008); return g
def hat_plume(b):
    """three feathers that belonged on a better helmet, on a band of gold"""
    g, h, y, r = head(b); y0, top = bowl(g, h, 'cloth#6A2C86', .015, .004, high=.014); fringe(g, b, y0 + .008); g.sweep(h.ring(y0 + .006, .018, 36)[:-1], SQUARE(.3), .018, 'gold', side=UP, closed=True); p = h.ring(y0 + .010, .024, 1, 0, 0)[0]; g.ball(p, (.014, .016, .008), 'gem#2E7FC2', n=12)
    root = V(0, top - .002, h.z - .020); g.lathe([(.020, -.012), (.024, 0), (.014, .026), (.020, .036)], root, unit(V(0, 1, -.25)), 14, 'gold')
    for c, sx, L in (('cloth#7A349A', 0, 1.15), ('cloth#F1E6C8', -.05, .95), ('cloth#C9A227', .05, .95)):
        q = curve([root + V(0, .026, -.004), root + V(sx * .6, .130 * L, -.020), root + V(sx * 1.3, .185 * L, -.120 * L), root + V(sx * 1.7, .110 * L, -.230 * L), root + V(sx * 1.6, -.030 * L, -.290 * L)], 5); n = len(q); u = np.linspace(0, 1, n)
        g.sweep(q, SQUARE(.6), [(.018 + .075 * math.sin(min(1, x * 1.35) * math.pi) ** .7, .014 + .030 * math.sin(x * math.pi)) if i < n - 1 and x < .74 else (max(.002, .093 * (1 - x) / .26), .014 + .02 * (1 - x)) for i, x in enumerate(u)], c, side=(1, 0, 0))
    return g
def hat_triplets(b):
    """three small hats, one on the other, and a string under the chin so that all of them stay"""
    g, h, y, r = head(b); y0 = h.top - .004; at = V(0, y0, h.z); k = 1.0; fringe(g, b, h.top + .05)
    for i, (c, ribbon) in enumerate((('cloth#2E3A5E', 'cloth#D9B23A'), ('cloth#7A2A2A', 'cloth#EDE4CF'), ('cloth#2F5A3C', 'cloth#C8452E'))):
        q = Shape(); q.lathe([(0, .008), (.060, .006), (.063, 0), (.098, -.004), (.102, .004), (.097, .010), (.066, .012), (.062, .060), (.068, .082), (.062, .088), (0, .088)], (0, 0, 0), UP, 26, c); q.lathe([(.0655, .014), (.0665, .032), (.064, .032)], (0, 0, 0), UP, 26, ribbon); m = turn((0, 0, 1), (6, -11, 9)[i]) @ turn((1, 0, 0), (-4, 3, -8)[i]); g.put(q, m * k, at); at = at + m @ UP * .086 * k; k *= .80
    for s in (-1, 1): g.sweep(curve([V(s * .070, y0 + .004, h.z + .010), V(s * (h.x + .010), y + r, h.z + .012), V(s * (h.x + .004), h.chin + .030, h.z + .020), V(s * .030, h.chin - .006, h.eye[2] - .040), V(0, h.chin - .010, h.eye[2] - .030)], 4), ROUND(6), .006, 'dark_leather', side=None)
    return g
def cape_deposit(b):
    """the painter's receipt, framed, on two straps like a rucksack"""
    g = Suit(b); J = b.joints; g.hang('Chest'); z = back_at(b); y = J[2][1] + .015; c = V(0, y, min(z[2], back_at(b, .07)[2], back_at(b, 0, -.10)[2]) - .024); w, t = .150, .190
    g.box((w * 2, t * 2, .012), c, 'dark_wood', bevel=.002); g.box((w * 2 - .04, t * 2 - .04, .004), c - V(0, 0, .0075), 'paper', bevel=.001)
    for s in (-1, 1): g.sweep([c + V(s * (w - .008), -t - .006, -.008), c + V(s * (w - .008), t + .006, -.008)], ROUND(10), (.034, .026), 'gilt#C99A2E', side=(1, 0, 0)); g.sweep([c + V(-w - .006, s * (t - .008), -.008), c + V(w + .006, s * (t - .008), -.008)], ROUND(10), (.034, .026), 'gilt#C99A2E', side=UP); [g.ball(c + V(s * (w - .006), q * (t - .006), -.016), (.024, .024, .014), 'gilt#E0B44A', n=12) for q in (-1, 1)]
    letters(g, 'DEPOSIT', c + V(0, .100, -.011), .042, 'black', np.eye(3), .002); [g.box((.17 - .03 * (i % 2), .005, .001), c + V(-.012 * (i % 2), .045 - .024 * i, -.010), 'plain#6A6460', bevel=.0002) for i in range(4)]
    g.lathe([(0, .004), (.030, .003), (.034, 0), (.034, -.002), (0, -.002)], c + V(.075, -.110, -.012), (0, 0, -1), 14, 'cloth#A32622'); g.sweep([c + V(.062, -.128, -.011), c + V(.052, -.158, -.012)], SQUARE(.2), (.016, .002), 'cloth#A32622', side=(1, 0, 0)); g.sweep([c + V(.088, -.128, -.011), c + V(.096, -.156, -.012)], SQUARE(.2), (.016, .002), 'cloth#A32622', side=(1, 0, 0))
    P = b.at[skin(b)]; top = J[3][1]
    for s in (-1, 1):
        x = s * .085; way = [c + V(x, .150, .008)]; front = lambda yy: P[(np.abs(P[:, 1] - yy) < .02) & (np.abs(P[:, 0] - x) < .02)]
        crown = P[(np.abs(P[:, 0] - x) < .02) & (np.abs(P[:, 2] - J[2][2]) < .03)][:, 1]; crown = crown[crown < top + .05].max(); way += [V(x, crown + .020, J[2][2] - .030), V(x, crown + .018, J[2][2] + .030)] + [V(x * (1 + .25 * i), yy, front(yy)[:, 2].max() + .016) for i, yy in enumerate((top - .075, top - .135, top - .19))] + [V(s * .150, top - .24, J[2][2] + .01), c + V(s * .120, -.120, .010)]
        g.sweep(curve(way, 5), SQUARE(.25), (.030, .007), 'leather', side=(1, 0, 0))
    return g
def cape_bruin(b):
    """a bear's dressing gown: far too big, so worn as a cape with its sleeves hanging"""
    g = cape(b); g.mat = [{'cape': 'cloth#7C2338', 'cape_trim': 'fur#D8C49C'}.get(m, m) for m in g.mat]; J = b.joints; P = b.at[skin(b)]; hip = J[0][1]
    for s in (-1, 1):
        a = J[B['UpperArm.' + ('R' if s > 0 else 'L')]]; z = back_at(b, s * .08)[2]; way = [V(s * .125, a[1] + .02, z - .030), V(s * .165, a[1] - .12, z - .070), V(s * .175, a[1] - .30, z - .110), V(s * .165, a[1] - .46, z - .135)]; g.hang(W(Chest=.6, Spine=.4)); g.sweep(curve(way, 4), ROUND(14), [(.080, .040), (.105, .055), (.115, .060), (.120, .064)], 'cloth#8C2B42', side=(1, 0, 0)); g.sweep([way[-1] + V(0, .012, 0), way[-1] - V(s * .001, .034, .004)], ROUND(14), [(.140, .082), (.134, .076)], 'fur#D8C49C', side=(1, 0, 0))
    # its cord, tied in front of the throat, with tassels
    top = J[3][1]; g.hang('Chest'); z = P[(np.abs(P[:, 1] - top + .055) < .02) & (np.abs(P[:, 0]) < .03)][:, 2].max(); g.ball(V(0, top - .045, z + .016), (.018, .016, .014), 'rope', n=12)
    for s in (-1, 1): g.sweep(curve([V(s * .075, top + .004, J[3][2] + .050), V(s * .040, top - .030, z + .010), V(0, top - .045, z + .016)], 4), ROUND(8), .013, 'rope', side=None); L = .12 + .03 * s; z2 = P[(np.abs(P[:, 1] - top + .045 + L) < .03) & (np.abs(P[:, 0]) < .05)][:, 2].max(); g.sweep(curve([V(0, top - .045, z + .016), V(s * .022, top - .045 - L * .5, max(z, z2) + .020), V(s * .028, top - .045 - L, z2 + .018)], 4), ROUND(8), .011, 'rope', side=None); g.lathe([(0, -.052), (.016, -.050), (.011, -.012), (.012, 0), (0, .006)], V(s * .028, top - .045 - L, z2 + .018), UP, 12, 'fur#D8C49C')
    return g
def cape_headwind(b):
    """a piece of the storm, kept: it blows from behind now"""
    g = Suit(b); J = b.joints; top = J[3][1] - .005; z = back_at(b)[2]; r = np.random.default_rng(8); mats = ['cloth#DCE9EE', 'cloth#B4CDD8', 'frost']
    for j in range(9):
        x = -.15 + .30 * j / 8; L = .66 + .16 * math.sin(j * 2.1); ph = j * 1.3; way = []; n = 15
        for u in np.linspace(0, 1, n): curl = max(0, u - .70) / .30; way.append(V(x * (1 + .9 * u) + .030 * math.sin(u * 7 + ph) * u, top - .010 - .012 * abs(x) / .15 - L * 1.0 * u ** .9 + .08 * curl ** 2 + .035 * math.sin(u * 8 + ph) * u, z - .016 - L * .26 * u ** 1.35 + .05 * math.sin(u * 6 + ph * 1.7) * u + .10 * curl ** 2.2))
        wide = [(.082 * math.sin(min(1, .30 + u * .75) * math.pi) ** .6 + .003) if u < 1 else .003 for u in np.linspace(0, 1, n)]; g.hang(W(Chest=.8, Spine=.2)); g.sweep(way, SQUARE(.5), [(w, .010 * (1 - .8 * i / n)) for i, w in enumerate(wide)], mats[j % 3], side=(1, 0, 0), tint=r.uniform(.9, 1.1))
    # a small cloud holds them together, round the neck and over the shoulders
    for q in np.radians(np.linspace(40, 320, 15)): back = math.cos(q) < 0; g.hang(W(Chest=.75, Neck=.25)); g.ball(V(math.sin(q) * .112, top + .004 + .018 * (1 - abs(math.sin(q))) * back, J[3][2] - .005 + math.cos(q) * .088), .034 + .008 * math.sin(q * 7), 'cloth#EEF5F7', n=14, rough=.10, seed=int(q * 10))
    return g

def bell_dumbbell():
    """Barry's: a weight that rings, measured from the neck of the fork like all that turns with the bars"""
    g = Shape(); c = bike.BARS + V(-.060, .040, .004); g.tube(c - V(.040, 0, 0), c + V(.040, 0, 0), .013, 'steel'); g.sweep([bike.BARS + V(-.060, .006, 0), c], ROUND(10), .012, 'steel', side=(1, 0, 0)); g.sweep([bike.BARS + V(-.066, 0, 0), bike.BARS + V(-.054, 0, 0)], ROUND(14), .038, 'black', side=UP)
    for s in (-1, 1): g.lathe([(0, -.014), (.022, -.014), (.026, -.009), (.026, .009), (.022, .014), (0, .014)], c + V(s * .032, 0, 0), (1, 0, 0), 6, 'metal#4A4E58'); g.lathe([(0, 0), (.012, 0), (.012, .003), (0, .003)], c + V(s * .046, 0, 0), (s, 0, 0), 12, 'brass')
    r = Shape(); r.put(g, None, -bike.NECK); return r
def flag_painting():
    """the Curator's favourite, on a pole behind the saddle: a duck, by somebody who had never seen one"""
    g = Shape(); a, e = V(-.058, .780, -.255), V(-.058, 1.62, -.47); up = unit(e - a); g.tube(a, e, .011, 'light_wood', n=9); g.ball(e, .014, 'gold', n=10); [g.box((.050, .016, .024), a + up * t + V(.018, 0, 0), 'steel', bevel=.003) for t in (.012, .050)]
    c = a + up * .70 + V(0, 0, -.142); w, t = .125, .098; M = np.stack([V(0, 0, 1), UP, V(-1, 0, 0)], 1)      # its picture on both sides
    g.box((w * 2, t * 2, .010), c, 'dark_wood', M, .002)
    for s in (-1, 1): g.sweep([c + V(0, s * (t - .004), -w - .008), c + V(0, s * (t - .004), w + .008)], ROUND(9), (.026, .030), 'gilt#C99A2E', side=UP); g.sweep([c + V(0, -t - .008, s * (w - .004)), c + V(0, t + .008, s * (w - .004))], ROUND(9), (.026, .030), 'gilt#C99A2E', side=(0, 0, 1)); g.sweep([c + V(0, s * .06, w), c + V(0, s * .06, w) + V(0, 0, .024)], ROUND(7), .009, 'steel', side=None)
    for s in (-1, 1):
        f = c + V(s * .0065, 0, 0); g.box((w * 2 - .03, .100, .002), f + V(0, .034, 0), 'plain#8DB4C4', M, .0004); g.box((w * 2 - .03, .072, .002), f - V(0, .050, 0), 'plain#6E8B4A', M, .0004); d = f + V(s * .002, -.020, 0)
        g.ball(d, (.003, .034, .054), 'plain#E8C53A', n=16); g.ball(d + V(0, .042, .034), (.003, .026, .025), 'plain#E8C53A', n=14); g.ball(d + V(s * .001, .038, .062), (.003, .008, .016), 'plain#D8692A', n=10); g.ball(d + V(s * .003, .048, .040), (.002, .007, .007), 'plain#FFFFFF', n=8); g.ball(d + V(s * .0045, .048, .042), (.001, .003, .003), 'black', n=6); g.ball(d + V(s * .002, .002, -.012), (.002, .016, .026), 'plain#C9A227', n=10); [g.tube(d + V(0, -.030, z_), d + V(0, -.056, z_), .004, 'plain#D8692A', n=5) for z_ in (-.012, .012)]
    return g
WORN = dict(hat_toll=hat_toll, hat_plume=hat_plume, hat_triplets=hat_triplets, cape_deposit=cape_deposit, cape_bruin=cape_bruin, cape_headwind=cape_headwind); ON_BIKE = dict(bell_dumbbell=bell_dumbbell, flag_painting=flag_painting)
if __name__ == '__main__':
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else [*WORN, *ON_BIKE]
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'plain'): paint.pictures(m)
    for w in 'mf':
        b = Body(**WHO[w]); b.who, b.man = w, w == 'm'
        for n in only: n in WORN and print(w, n, WORN[n](b).save(f'{to}/gear/{n}/rider_{w}.glb'), flush=True)
    for n in only: n in ON_BIKE and print(n, ON_BIKE[n]().save(f'{to}/bike/{n}/{n}.glb', reach=.05), flush=True)
