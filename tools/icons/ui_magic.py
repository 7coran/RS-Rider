"""Prayers, 30x30: things in gold and white, with more rays the stronger they are. Spells, 24x24. Both again as they look when out of reach."""
from ui_pen import *
from ui_skills import hat, heart, flame, leaf, SKULL
from ui_small import star4

RAY, RAYD = '#ffe98c', '#b8892a'
HOLY = ramp('#6e5a26', '#cdb468', '#fff8d8')


def off(p):
    """Grey and dark, ink stays ink."""
    f = lambda c: (c @ np.array([.3, .55, .15]))[:, None] * np.array([.44, .42, .38]) + (c.sum(1) > 3)[:, None] * np.array([14, 13, 11]); return p.recolour(f)


def rays(tier, x=13, y=13):
    """What shines behind: nothing, four corners, a whole sun."""
    p = Pic()
    if tier == 1: p.star(x, y, 17.5, 7, 4, RAY, '#d6a83c', turn=-45)
    if tier == 2:
        for i in range(12):
            a = math.radians(i * 30); at = lambda r, t: (x + r * math.sin(a + t), y - r * math.cos(a + t)); far = 13.4 if i % 3 == 0 else 15
            p.poly([(x, y), at(9.5, -.26), at(far, 0)], '#ffffff' if i % 2 else RAY); p.poly([(x, y), at(far, 0), at(9.5, .26)], RAY if i % 2 else '#dcb044')
    return p.clear(~p.m_box(0, 0, 26, 26))


def on(q, tier, dx=0, dy=0): return rays(tier).lay(shift(q, dx, dy), over=INK).edge().shadow(30, 30)


def torso(c, plates=False):
    p = Pic(); p.poly([(6, 3), (10, 4), (13, 6), (16, 4), (20, 3), (24, 6), (25, 11), (21, 13), (20, 12), (20, 23), (13, 24), (6, 23), (6, 12), (5, 13), (1, 11), (2, 6)], c, deep=5, speck=.0 if plates else .12)
    p.line([(13, 8), (13, 22)], c[1]); p.line(curve((7, 11), (10, 14), (12, 12)), c[1]); p.line(curve((14, 12), (16, 14), (19, 11)), c[1])
    if plates:
        for y in (16, 19, 22): p.line([(7, y), (19, y)], c[0]); p.line([(7, y + 1), (19, y + 1)], c[4])
        p.box(6, 21, 20, 23, GOLD, deep=2)
    else: p.line([(9, 17), (17, 17)], c[1]); p.line([(9, 20), (17, 20)], c[1])
    return p


def thick_skin(): return on(torso(ramp('#6a4526', '#c49a62', '#ffe4ae')), 0)
def rock_skin(): return on(torso(ramp('#46423a', '#8f887a', '#d4cdbc')), 1)
def steel_skin(): return on(torso(ramp('#3a4450', '#90a0b0', '#f0f6fa'), True), 2)


def arm(c=ramp('#6a4526', '#c89a68', '#ffe0b0')):
    """A bent arm that shows its muscle."""
    p = Pic(); k = '#4a2c14'
    p.poly(curve((2, 14), (8, 13), (13, 11), (17, 13), (18, 18), (15, 22), (8, 23), (2, 22), closed=True), c, deep=5)
    p.limb((16, 18), (19, 9), 3.6, 2.6, c, over=k); p.poly([(8, 13), (10, 10), (14, 10), (16, 14)], c[2:], deep=3)
    p.box(16, 8, 21, 10, GOLD, deep=2, over=k)
    for y in (2, 4, 6): p.limb((14, y), (19, y), 1.2, 1.2, c, over=k)
    p.limb((20, 2), (21, 6), 1.7, 1.5, c, over=k)
    return p


def burst_of_strength(): return on(arm(), 0)
def superhuman(): return on(arm(), 1)
def ultimate_strength(): return on(arm(), 2)


def upright():
    """A sword standing on its point, a clear eye in the hilt."""
    p = Pic(); p.poly([(11, 9), (15, 9), (15, 21), (13, 25), (11, 21)], '#d8dde2'); p.line([(11, 9), (11, 21), (12, 23)], '#ffffff'); p.poly([(14, 9), (15, 9), (15, 21), (13, 25)], '#8c959e'); p.line([(13, 10), (13, 22)], '#a9b2ba')
    p.box(6, 6, 20, 8, GOLD, deep=2); p.ball(6, 7, 1.7, GOLD); p.ball(20, 7, 1.7, GOLD); p.box(12, 2, 14, 6, WOOD, deep=2); p.ball(13, 1.6, 2, BLUE, over='#5e3f06')
    return p


def clarity(): return on(upright(), 0)
def improved_reflexes(): return on(upright(), 1)
def incredible_reflexes(): return on(upright(), 2)


def sharp_eye():
    p = Pic(); up = curve((1, 13), (7, 7), (13, 5.4), (19, 7), (25, 13)); dn = curve((25, 13), (19, 18), (13, 19.6), (7, 18), (1, 13))
    p.poly(up + dn, WHITE, deep=5); p.oval(8, 7, 18, 18, GREEN, deep=4, over='#4a4430'); p.oval(11, 10, 15, 15, INK); p.dots('#ffffff', (11, 9), (11, 10), (12, 10))
    p.line(up, HOLY[1], w=2); p.line(curve((3, 6), (9, 2), (16, 1.4), (23, 5)), HOLY[3], w=2); p.line(dn, HOLY[1])
    for x, y in ((6, 20), (13, 22), (20, 20)): p.line([(x, y), (x + (x - 13) // 4, y + 3)], HOLY[3], w=2)
    return on(p, 0)


def bird(crown, body, tier):
    """A bird of prey's head, looking left."""
    p = Pic(); p.poly(curve((8, 6), (14, 2), (20, 4), (23, 11), (25, 20), (24, 25)) + [(20, 23), (18, 25), (15, 23), (12, 25), (12, 18), (8, 13)], body, deep=5)
    p.poly(curve((7, 7), (13, 2), (19, 4), (21, 10), (19, 15), (13, 17), (8, 13), closed=True), crown, deep=5)
    p.poly(curve((9, 7), (4, 8), (1, 12), (2, 18), (5, 14), (10, 13)), GOLD, deep=3, over='#3a2408'); p.line([(3, 12), (9, 12)], GOLD[1])
    p.dots(INK, (12, 9), (13, 9), (12, 10), (13, 10)); p.dots('#ffd83a', (11, 9), (11, 10)); p.line([(10, 7), (15, 8)], body[0]); p.dots('#ffffff', (12, 9))
    for y in (17, 20): p.line([(16, y), (18, y + 2), (20, y)], body[1])
    return on(p, tier)


def hawk_eye(): return bird(ramp('#4a2c10', '#94602c', '#d8a462'), ramp('#3a200a', '#7c4c20', '#bd8748'), 1)
def eagle_eye(): return bird(WHITE, ramp('#3a200a', '#6e4420', '#a87842'), 2)


def bighat(): return hat(Pic(), ramp('#1a2460', '#4662c0', '#a4c0ff'))
def starred(q): q.dots('#fff6b0', (11, 6), (10, 7), (11, 7), (12, 7), (11, 8), (14, 12), (8, 13)); return q
def mystic_will(): return on(starred(bighat()), 0, 2, 2)


def mystic_lore():
    p = Pic(); c = ramp('#1a2460', '#4662c0', '#a4c0ff')
    p.poly([(1, 7), (25, 7), (25, 23), (14, 23), (13, 24), (12, 23), (1, 23)], c, 'slope'); page = ramp('#a89a6c', '#efe6c4', '#ffffff')
    p.poly(curve((3, 5), (8, 4), (13, 7)) + [(13, 22)] + curve((13, 22), (8, 19), (3, 20)), page[1:], 'slope'); p.poly(curve((13, 7), (18, 4), (23, 5)) + [(23, 20)] + curve((23, 20), (18, 19), (13, 22)), page[:4], 'slope'); p.line([(13, 7), (13, 22)], '#7c6c40')
    for y in (15, 17): p.line([(5, y), (11, y + 1)], '#a08c58'); p.line([(15, y + 1), (21, y)], '#8c7a48')
    p.star(13, 11, 7.4, 2.8, 4, '#5a86e8', '#24409a'); p.dots('#ffffff', (13, 11), (12, 11), (13, 10), (12, 10))
    return on(p, 1)


def mystic_might(): return on(starred(bighat()), 2, 2, 2)


def quick(p):
    for i in range(3):
        y = 20 - i * 6; p.poly([(20, y - 4), (26, y + 1), (26, y + 4), (20, y), (14, y + 4), (14, y + 1)], ramp('#b8892a', '#ffe98c', '#ffffff', n=3), 'slope', over=INK)
    return p


def rapid_restore():
    p = Pic(); g = ramp('#31566a', '#86b4c8', '#f0fcff'); p.box(6, 2, 10, 9, g, deep=2); p.box(5, 0, 11, 2, WOOD, deep=2); p.poly(curve((6, 8), (1, 14), (1, 21), (5, 25), (12, 25), (16, 21), (16, 14), (11, 8)), g, deep=4)
    p.poly([(2, 15), (15, 15), (15, 21), (12, 24), (5, 24), (2, 21)], ramp('#2a4ab0', '#5a8cf0', '#b8d8ff'), deep=5); p.dots('#ffffff', (4, 13), (4, 14), (3, 16), (4, 17)); return quick(p).edge().shadow(30, 30)


def rapid_heal(): p = heart(Pic(), 0, 4, 20, 20); p.dots('#ffd8cc', (4, 8), (5, 8), (4, 9)); return quick(p).edge().shadow(30, 30)


def protect_item():
    """A chest under a halo of light."""
    p = rays(1); q = Pic(); q.poly([(3, 12), (4, 7), (8, 5), (18, 5), (22, 7), (23, 12)], WOOD, deep=5); q.box(3, 13, 23, 23, WOOD, deep=4, over=WOOD[0])
    for x in (4, 20): q.box(x, 6 if x > 4 else 6, x + 2, 23, GOLD, deep=2)
    q.box(3, 12, 23, 13, GOLD, deep=2); q.box(11, 10, 15, 16, GOLD, deep=2, over=WOOD[0]); q.dots(INK, (13, 13), (13, 14)); return p.lay(shift(q, 0, 1), over=INK).edge().shadow(30, 30)


def ward(sign, w=26, h=26, face=ramp('#8c8460', '#e6dfc4', '#ffffff')):
    """A shield of light that bears what it stops."""
    p = Pic(); c, H = w / 2, h
    out = [(0, 3), (c * .55, 2), (c, 0), (w - c * .55, 2), (w, 3), (w, H * .52), (w - c * .3, H * .8), (c, H), (c * .3, H * .8), (0, H * .52)]
    p.poly(out, ramp('#8a6a1c', '#e8c860', '#ffffff'), deep=2.2); k = [(c + (x - c) * .82, H * .46 + (y - H * .46) * .84) for x, y in out]; p.poly(k, face, deep=7, lift=.7, over='#5e4a18'); return p.lay(sign, over=INK)


def s_hat(): q = Pic(); q.poly([(6, 16), (9, 9), (12, 5), (16, 5), (16, 8), (17, 16)], BLUE, deep=4); q.oval(4, 14, 20, 19, BLUE, deep=2, over=BLUE[0]); q.line([(7, 15), (16, 15)], GOLD[3]); q.dots('#fff6b0', (12, 10), (11, 11), (12, 11), (13, 11), (12, 12)); return q
def s_arrow():
    q = Pic(); q.rod(25, -9, 9, ['#8a5a28', '#5a3618']); q.poly([(20, 5), (14, 6), (19, 11)], STEEL, 'slope')
    for i in range(3): q.line([(5 + i * 2, 17 - i), (7 + i * 2, 19 - i)], RED[3]); q.line([(8 + i * 2, 20 - i), (9 + i * 2, 21 - i)], RED[1])
    return q
def s_swords():
    a = Pic(); a.rod(24, -5, 15, ['#ffffff', '#9aa4ae', '#5c666e']); a.line([(6, 13), (11, 18)], GOLD[3]); a.line([(6, 14), (10, 18)], GOLD[1]); a.rod(24, -13, -7, ['#a87842', '#5a3618'])
    p = Pic(); p.lay(shift(a.mirror(), -14, 0)); p.lay(a, over=INK); return shift(p, 0, -1)


def protect_magic(): return ward(s_hat()).edge().shadow(30, 30)
def protect_missiles(): return ward(s_arrow()).edge().shadow(30, 30)
def protect_melee(): return ward(s_swords()).edge().shadow(30, 30)


def skullpic(k=None): return Pic().art(SKULL, k or dict(w='#fff8e0', b='#cfc398', d='#8a7e5a', K='#14100c', R='#14100c'))


def retribution():
    p = Pic(); p.star(13, 13, 15, 7, 8, '#ff9a3c', '#c0300c'); p.star(13, 13, 11.5, 7, 8, '#ffe06a', '#f08c1c', turn=-67.5); p.clear(~p.m_box(0, 0, 26, 26)); p.lay(shift(skullpic(), 7, 6), over='#4a1004'); return p.edge().shadow(30, 30)


def wing(p, x, y, c, k=1.0):
    """A left wing whose root is at x,y."""
    for i, (a, b) in enumerate(((-6, 6), (-9, 3), (-11, -1), (-11, -5))): p.limb((x, y - i * .8), (x + a * k, y + b * k), 1.9, 1.3, c, over=c[0])
    return p


def redemption():
    p = Pic(); w = wing(Pic(), 10, 13, WHITE, .86); p.lay(w); p.lay(shift(w.mirror(), -14, 0)); heart(p, 6, 7, 14, 15); p.dots('#ffd8cc', (9, 10), (10, 10))
    p.line(curve((8, 2), (13, 0), (18, 2), (13, 4), closed=True), RAY); return p.edge().shadow(30, 30)


def smite():
    p = Pic(); p.star(12, 20, 9, 4, 4, '#c8a0f0', '#6a3aa0', turn=-45); p.star(12, 20, 11, 3, 4, '#e8d0ff', '#8a50c8')
    p.poly([(13, 0), (22, 0), (16, 9), (21, 9), (11, 23), (13, 13), (8, 13)], ramp('#c89018', '#ffe05a', '#ffffff'), deep=3, over=INK); p.clear(~p.m_box(0, 0, 26, 26)); return p.edge().shadow(30, 30)


def helm(c, plume, wings=None):
    p = Pic()
    if wings:
        w = Pic()
        for x, y in ((4, 19), (1.4, 14), (.6, 9), (1.4, 4), (3, .4)): w.limb((8, 17 - (19 - y) * .3), (x, y), 2.1, 1.5, wings, over=wings[0])
        p.lay(w); p.lay(shift(w.mirror(), -14, 0))
    p.poly(curve((13, 6), (13, 2), (18, 0), (23, 3), (24, 9), (21, 6), (17, 5)), plume, deep=3) if not wings else p.poly([(12, 0), (14, 0), (15, 7), (11, 7)], plume, deep=2)
    p.poly(curve((13, 4), (19, 6), (21, 12), (20, 20)) + [(18, 24), (13, 25), (8, 24)] + curve((6, 20), (5, 12), (7, 6), (13, 4)), c, deep=5, over=INK)
    p.box(7, 12, 19, 13, INK); p.box(12, 5, 14, 25, c[2:], deep=2); p.box(13, 12, 13, 13, c[1])
    for x in (9, 10, 16, 17): p.dots(INK, (x, 17), (x, 20))
    return p


def chivalry(): return on(helm(ramp('#3e4650', '#8a96a4', '#eef4f8'), RED), 0, 0, 0)
def piety(): return on(helm(ramp('#6e4a08', '#d8a828', '#fff4a8'), RED, WHITE), 0)


def rigour():
    p = Pic(); c = ramp('#12401c', '#3c9048', '#a8e88c'); a = curve((4, 3), (11, 2), (18, 6), (23, 13), (23, 21), n=14)
    p.line([(5, 4), (22, 20)], '#fff6d0'); b = Pic()
    for q in a: b.ball(q[0], q[1], 2.1, c[2])
    b.line([(x - .8, y - 1.2) for x, y in a], c[4]); b.line([(x + .6, y + 1.5) for x, y in a], c[0])
    for x, y in ((4, 3), (23, 21), (15.6, 4), (21.4, 10)): b.ball(x, y, 2.2, GOLD)
    q = Pic(); q.rod(25, -17, 17, ['#fff4c0', '#c09030', '#7a5510']); q.poly([(24, 1), (16, 2), (23, 9)], STEEL, 'slope')
    for i in range(3): q.line([(2 + i * 2, 20 - i), (4 + i * 2, 22 - i)], '#ffffff'); q.line([(5 + i * 2, 23 - i), (6 + i * 2, 24 - i)], '#a8b0b8')
    p.lay(b, over=INK).lay(q, over=INK)
    return p.edge().shadow(30, 30)


def augury():
    p = Pic(); p.rod(26, -20, 6, ['#c8924a', '#8a5a24', '#4a2c10']); c = ramp('#3a1470', '#8a4ad8', '#eac8ff')
    p.limb((14, 13), (13, 6), 1.5, 1.2, GOLD); p.limb((14, 13), (21, 13), 1.5, 1.2, GOLD); p.ball(18, 8, 5.4, c, over=INK); p.dots('#ffffff', (15, 5), (16, 5), (15, 6)); p.ball(12.6, 5, 1.4, GOLD); p.ball(21.6, 13.4, 1.4, GOLD); return on(p, 2)


def preserve():
    p = Pic(); g = ramp('#4a7088', '#a8ccd8', '#ffffff')
    p.poly([(6, 4), (20, 4), (19, 9), (14, 13), (19, 17), (20, 22), (6, 22), (7, 17), (12, 13), (7, 9)], g, deep=4)
    p.poly([(9, 8), (17, 8), (13, 12)], GOLD[3]); p.line([(13, 12), (13, 19)], GOLD[3]); p.poly([(8, 22), (18, 22), (13, 17)], GOLD[3]); p.poly([(14, 19), (18, 22), (14, 22)], GOLD[2])
    for y in (1, 22): p.box(4, y, 22, y + 3, GOLD, deep=2, over=INK)
    for x in (4, 21): p.box(x, 5, x + 1, 21, GOLD[2])
    return on(p, 0)


PRAYERS = '''thick_skin burst_of_strength clarity sharp_eye mystic_will rock_skin superhuman improved_reflexes rapid_restore rapid_heal protect_item hawk_eye mystic_lore steel_skin
ultimate_strength incredible_reflexes protect_magic protect_missiles protect_melee eagle_eye mystic_might retribution redemption smite chivalry piety rigour augury preserve'''.split()


# --- spells ---------------------------------------------------------------------------------------------------------

def bolt(c, head, core, tails=3):
    """Something thrown to the upper right with streaks behind it."""
    p = Pic()
    for a, b, r in ((( 1, 20), (13, 8), 2.6), ((0, 13), (11, 6), 1.5), ((8, 21), (15, 10), 1.5))[:tails]: p.limb(a, b, .4, r, c)
    p.ball(14.5, 6.5, head, c); p.ball(15.4, 5.6, head * .5, core); return p


def wind_strike():
    p = Pic(); c = ramp('#6c7880', '#c0ccd4', '#ffffff')
    for pts, w in ((((0, 7), (8, 8), (15, 7), (17, 3), (13, 1), (11, 4)), 1.2), (((1, 12), (10, 12), (18, 12), (20, 8.6), (17, 8)), 1.2), (((3, 17), (10, 16), (16, 17), (16, 20), (12, 20)), 1.2)):
        q = curve(*pts, n=12)
        for i, (x, y) in enumerate(q): p.ball(x, y, .5 + .9 * math.sin(math.pi * min(1, (i + 8) / len(q))), c[3])
        p.line([(x, y - .6) for x, y in q[4:-4]], c[4]); p.line([(x, y + .9) for x, y in q[8:-10]], c[2])
    return p.edge().shadow(24, 24)


def earth_strike():
    p = Pic(); c = ramp('#33200c', '#80582a', '#c89c5c')
    def rock(x, y, k): q = Pic(); q.poly([(x + a * k, y + b * k) for a, b in ((3, 0), (9, 0), (12, 5), (10, 10), (4, 12), (0, 7))], c, deep=4, speck=.12); q.line([(x + 4 * k, y + 2 * k), (x + 6 * k, y + 6 * k), (x + 5 * k, y + 9 * k)], c[0]); return q
    for a, b, r in (((0, 16), (7, 11), 1.4), ((4, 21), (11, 16), 1.6)): p.limb(a, b, .3, r, GREEN)
    p.lay(rock(9, 0, 1.02), over=INK); p.lay(rock(1, 1, .5), over=INK); p.lay(rock(14, 14, .58), over=INK); p.dots(GREEN[3], (12, 0), (13, 0), (15, 0), (16, 0), (17, 1), (13, 1), (16, 1)); return p.edge().shadow(24, 24)


def fire_strike(): return bolt(ramp('#8a1c06', '#e8640c', '#ffc42a'), 5.6, ['#ffd83a', '#fff3a0', '#ffffff']).edge().shadow(24, 24)


def chaos_bolt():
    p = Pic(); p.star(14, 7, 7.4, 3, 4, '#e0a0f0', '#7a2a9a', turn=-45); p.star(14, 7, 8, 3, 4, '#f0c0ff', '#a040c0')
    p.poly([(15, 5), (17, 8), (11, 12), (13, 14), (5, 18), (0, 21), (6, 13), (4, 11), (10, 7), (9, 5)], ramp('#b07010', '#ffd83a', '#ffffff'), deep=2, over=INK); p.clear(~p.m_box(0, 0, 21, 21)); return p.edge().shadow(24, 24)


def nature_blast():
    p = Pic(); p.star(10.5, 10.5, 12, 6, 8, '#a8d868', '#3a7a20'); p.star(10.5, 10.5, 8, 5, 8, '#f0ffb0', '#a8d868', turn=-67.5); p.clear(~p.m_box(0, 0, 21, 21)); q = leaf(Pic(), (5, 16), (17, 4), 4.2); q.line([(3, 18), (6, 15)], WOOD[2]); p.lay(q, over='#16300c'); return p.edge().shadow(24, 24)


def death_wave():
    p = Pic(); c = ramp('#101828', '#33507c', '#9cc0e4')
    p.poly(curve((0, 21), (0, 12), (5, 4), (13, 0), (20, 4), (20, 10), (17, 7), (14, 9), (16, 15), (20, 21)), c, deep=5)
    for r in (8, 5): p.line(curve((2, 19), (4, 21 - r * 1.6), (12, 12 - r), (18, 13 - r)), c[4 if r == 8 else 3])
    q = skullpic().scale(.72); p.lay(shift(q, 5, 10), over=INK); return p.edge().shadow(24, 24)


def blood_blitz():
    p = Pic()
    def drop(x, y, k): q = Pic(); q.poly([(x + a * k, y + b * k) for a, b in curve((10, 0), (8, 5), (4, 10), (4, 15), (10, 19), (16, 15), (16, 10), (12, 5), closed=True)], RED, deep=5); q.dots('#ffc8b8', (round(x + 6.4 * k), round(y + 11 * k)), (round(x + 6.4 * k), round(y + 12 * k + .6))); return q
    p.lay(drop(4, 2, 1.0)); p.lay(drop(-2, 0, .5), over=INK); p.lay(drop(13, 0, .44), over=INK); return p.edge().shadow(24, 24)


def wrath_surge():
    p = Pic(); y, x = np.mgrid[0:p.h, 0:p.w] - MARGIN; dx, dy = x - 10.5, y - 10.5; r = np.hypot(dx, dy); a = np.arctan2(dy, dx)
    v = np.sin(a * 3 + r * .75); p.tone((r < 11.2) & ((v > -.55) | (r < 7)), .5 + .5 * v - r * .035, ramp('#2a0404', '#a01808', '#ff7a1c', '#ffd85a')); p.ball(10.5, 10.5, 3, ['#ffd83a', '#fff8c0', '#ffffff']); return p.edge().shadow(24, 24)


def portal():
    """The swirl every teleport stands before."""
    p = Pic(); y, x = np.mgrid[0:p.h, 0:p.w] - MARGIN; dx, dy = x - 10.5, y - 10.5; r = np.hypot(dx, dy); a = np.arctan2(dy, dx)
    v = np.sin(a * 2 - r * .9 + .6); p.tone(r < 11.1, .55 + .42 * v - np.maximum(0, r - 9) * .12, ramp('#2c1450', '#6a3ab0', '#c8a4f4', n=4)); return p


STONE = ramp('#46423c', '#969082', '#dcd6c6')
def through(q, dx=0, dy=0): return portal().lay(shift(q, dx, dy), over=INK).edge().shadow(24, 24)


def varrock():
    p = Pic(); p.box(6, 6, 15, 20, STONE, deep=5)
    p.box(5, 3, 16, 7, STONE, deep=3); p.clear(p.m_box(8, 3, 8, 4) | p.m_box(13, 3, 13, 4)); p.box(9, 9, 11, 12, INK); p.poly([(8, 20), (8, 16), (10, 14), (11, 14), (13, 16), (13, 20)], WOOD, deep=2, over=STONE[0])
    p.line([(7, 10), (7, 10)], STONE[1]); p.dots(STONE[1], (14, 9), (14, 12), (7, 13), (13, 11)); return through(p)


def wilderness():
    q = skullpic(); p = Pic()
    for m in (0, 1): b = Pic(); b.limb((3, 18), (17, 11), 1.3, 1.3, BONE); b.ball(2, 17, 1.6, BONE); b.ball(3, 19.4, 1.6, BONE); b.ball(17, 9.8, 1.6, BONE); b.ball(18.4, 12, 1.6, BONE); p.lay(shift(b.mirror(), -20, 0) if m else b, over=INK)
    p.lay(shift(q, 4, 1), over=INK); return through(p)


def church():
    p = Pic(); p.box(6, 11, 19, 20, STONE, 'slope'); p.poly([(5, 12), (9, 7), (17, 7), (20, 12)], ramp('#3a2a52', '#6d5a94', '#a894cc'), 'slope'); p.box(2, 8, 8, 20, STONE, deep=3, over=INK); p.poly([(1, 8), (5, 3), (9, 8)], ramp('#3a2a52', '#6d5a94', '#a894cc'), 'slope')
    p.line([(5, -1), (5, 3)], GOLD[4]); p.line([(4, 0), (6, 0)], GOLD[4]); p.box(4, 15, 6, 20, WOOD[1]); p.box(5, 10, 5, 12, INK)
    for x in (11, 15): p.box(x, 14, x + 1, 17, '#ffd83a')
    return through(p, 0, 1)


def exchange():
    p = Pic()
    p.line([(10, 1), (10, 19)], GOLD[3]); p.line([(11, 2), (11, 19)], GOLD[1]); p.line([(2, 4), (19, 4)], GOLD[4]); p.line([(2, 5), (19, 5)], GOLD[1]); p.box(6, 19, 15, 20, GOLD, deep=2); p.ball(10.5, 1.5, 1.5, GOLD)
    for c in (4, 17): p.line([(c, 5), (c - 3, 12)], GOLD[3]); p.line([(c, 5), (c + 3, 12)], GOLD[3]); p.poly([(c - 4, 12), (c + 4, 12), (c + 2, 15), (c - 2, 15)], GOLD, deep=2)
    return through(p)


def home():
    p = Pic(); p.box(4, 10, 17, 19, ramp('#7a6a48', '#c0ac7c', '#ece0b8'), 'slope'); p.poly([(10, 2), (11, 2), (20, 11), (1, 11)], RED, 'slope'); p.line([(10, 2), (1, 11)], RED[4]); p.box(9, 13, 12, 19, LEATHER, 'slope', over='#3a2a18'); p.box(14, 13, 15, 15, '#8ea8e0'); return through(p)


def bones_to_bananas():
    p = Pic(); b = Pic(); b.limb((3, 9), (12, 3), 1.5, 1.5, BONE); b.ball(1.6, 8, 1.8, BONE); b.ball(3, 10.6, 1.8, BONE); b.ball(12, 1.4, 1.8, BONE); b.ball(13.6, 3.6, 1.8, BONE); p.lay(b)
    q = Pic(); q.poly(curve((20, 5), (21, 13), (16, 19), (8, 21), (4, 18.5)) + curve((4, 18.5), (10, 17), (15, 13), (17, 6)), ramp('#8a6206', '#ecc020', '#fff48a'), deep=3); q.box(17, 3, 19, 6, WOOD[1]); q.dots('#4a3008', (4, 18), (3, 18), (4, 19)); q.line(curve((19, 8), (18, 14), (12, 18)), '#b8880e'); p.lay(q, over=INK); return p.edge().shadow(24, 24)


def coins(p, x, y, n):
    for i in range(n):
        p.oval(x, y - i * 2, x + 8, y - i * 2 + 4, GOLD[1]); p.oval(x, y - i * 2 - 1, x + 8, y - i * 2 + 3, GOLD[3], over='#4a3004')
    p.oval(x + 2, y - n * 2 + 2, x + 6, y - n * 2 + 3, GOLD[4]); return p


def low_alchemy(): p = Pic(); coins(p, 1, 15, 2); coins(p, 11, 15, 3); coins(p, 6, 17, 1); star4(p, 5, 5, 5, 2.4, '#ffe4a0', '#c86a1c'); return p.edge().shadow(24, 24)
def high_alchemy():
    p = Pic(); coins(p, 0, 16, 5); coins(p, 12, 16, 6); coins(p, 6, 17, 4); star4(p, 5, 5, 5, 2.4, '#ffffff', '#f0c030'); star4(p, 11, 7, 3, 1.8, '#ffffff', '#f0c030'); return p.edge().shadow(24, 24)


def superheat():
    p = Pic(); flame(p, 0, -1, 1.0); q = Pic(); q.poly([(1, 16), (5, 12), (20, 12), (17, 16)], ['#ffb040', '#ffd870', '#fff4b0'], 'slope'); q.poly([(1, 16), (17, 16), (16, 20), (0, 20)], ramp('#a02008', '#f07018', '#ffb040'), 'slope'); q.poly([(17, 16), (20, 12), (21, 16), (17, 20)], '#a02008'); p.lay(q, over=INK); return p.edge().shadow(24, 24)


def enchant():
    p = Pic(); y, x = np.mgrid[0:p.h, 0:p.w] - MARGIN; r = np.hypot(x - 9, y - 13.5)
    ring = (r <= 7.6) & (r > 4.6); p.paint(ring, GOLD, deep=1.6); p.poly([(5, 5), (7, 2), (12, 2), (14, 5), (9.5, 10)], ramp('#123a8a', '#3a8cf0', '#d8f4ff'), deep=3, over=INK); p.line([(5, 5), (14, 5)], '#d8f4ff'); star4(p, 17, 5, 4.4, 2, '#ffffff', '#86b8f0'); star4(p, 18, 17, 3, 1.6, '#ffffff', '#86b8f0'); return p.edge().shadow(24, 24)


SPELLS = 'home wind_strike earth_strike fire_strike chaos_bolt nature_blast death_wave blood_blitz wrath_surge varrock wilderness church exchange bones_to_bananas low_alchemy high_alchemy superheat enchant'.split()


def pictures():
    out = {}
    for kind, names, size in (('prayer', PRAYERS, 30), ('spell', SPELLS, 24)):
        for n in names: p = globals()[n]().few(); out[f'{kind}_{n}'] = p, size, size; out[f'{kind}_{n}_off'] = off(p), size, size
    return out
