"""The 23 skills, 25x25 with their outline, and the sum of them."""
from ui_pen import *


def attack():
    p = Pic()
    p.rod(19, -4, 20, ['#eef2f4', '#c3c9ce', '#8b9298', '#5c6268'])
    p.dots('#eef2f4', (21, 0)); p.rod(19, 19, 21, [None, '#c3c9ce', '#8b9298', None])
    p.poly([(3, 10), (4, 9), (13, 18), (12, 19)], GOLD, 'slope'); p.line([(3, 10), (12, 19)], '#c1901b'); p.line([(4, 9), (13, 18)], '#ffe873')
    p.dots('#5e3f06', (12, 19), (11, 18), (13, 18))
    p.rod(20, -17, -9, ['#a87842', '#6b4320', '#3a220c'])
    p.ball(2, 20, 1.6, GOLD)
    return p.edge().shadow()


def strength():
    p = Pic()
    p.poly([(7, 14), (18, 14), (17, 22), (8, 22)], SKIN, deep=5)
    for x in (4, 8, 12, 16): p.poly([(x, 3), (x + 1, 2), (x + 3, 2), (x + 4, 3), (x + 4, 11), (x, 11)], SKIN, over='#4f2c16', deep=2.5)
    p.limb((5, 13), (14, 12.5), 2.8, 2.2, SKIN, over='#4f2c16')
    p.line([(18, 12), (19, 14)], '#6d3f22')
    p.box(8, 20, 17, 22, GOLD, deep=2, over='#4f2c16')
    return p.edge().shadow()


def shield(p, x0, y0, x1, y1, face, rim):
    c, w = (x0 + x1) / 2, (x1 - x0) / 2; h = y1 - y0
    out = [(x0, y0 + 2), (x0 + w * .55, y0 + 1.4), (c, y0), (x1 - w * .55, y0 + 1.4), (x1, y0 + 2), (x1, y0 + h * .5), (x1 - w * .35, y0 + h * .8), (c, y1), (x0 + w * .35, y0 + h * .8), (x0, y0 + h * .5)]
    p.poly(out, rim, deep=2)
    k = [(c + (x - c) * .74, y0 + h * .47 + (y - y0 - h * .47) * .78) for x, y in out]
    p.poly(k, face, deep=6, lift=.8, over=rim[0])
    return k


def defence():
    p = Pic(); shield(p, 1, 0, 21, 21.5, BLUE, STEEL)
    m = (p.m_box(10, 3, 12, 18) | p.m_box(4, 8, 18, 10)) & p.a; p.paint(m, STEEL, deep=2)
    p.ball(11, 9, 2.6, GOLD, over='#33363b')
    return p.edge().shadow()


def ranged():
    p = Pic()
    p.line([(2, 2), (19, 19)], '#d8caa0')
    a = curve((1, 2), (5, 0), (10, .6), (15, 3.4), (18, 7), (20.4, 12), (20.6, 17), (19, 20), n=14)
    for q in a[8:-8]: p.ball(q[0], q[1], 1.4, WOOD[2])
    p.line(a, WOOD[2]); p.line([(x - .5, y - .9) for x, y in a[6:-10]], WOOD[4]); p.line([(x + .3, y + 1.1) for x, y in a[8:50]], WOOD[0])
    q = Pic(); q.rod(21, -16, 19, ['#c79a5a', '#7a4e20'])
    q.poly([(21, 1), (15, 2), (20, 7)], STEEL, 'slope'); q.dots('#33363b', (18, 6), (19, 6), (20, 7))
    for i in range(3): q.line([(1 + i * 2, 16 - i), (3 + i * 2, 18 - i)], '#d8543c'); q.line([(4 + i * 2, 19 - i), (6 + i * 2, 21 - i)], '#7c1c10')
    p.lay(q, over='#1a1208')
    return p.edge().shadow()


def prayer():
    p = Pic()
    p.star(11, 11, 8.6, 3.6, 4, '#e8dfb8', '#a89a63', turn=-45)
    p.star(11, 11, 11, 2.6, 4, '#ffffff', '#cfc58f')
    p.ball(11, 11, 2.2, ['#fff6c0', '#fffbe4', '#ffffff'])
    return p.edge().shadow()


def hat(p, body=BLUE, band=GOLD):
    p.oval(0, 14, 22, 21, body, deep=2.5)
    p.poly(curve((5, 17), (7, 11), (9, 5), (13, 1), (18, 1), (19, 4), (16, 5), (17, 11), (18, 17)), body, deep=5, over=body[0])
    p.poly([(5, 15), (8, 17), (14, 17), (18, 15), (18, 17), (14, 19), (8, 19), (5, 17)], band, deep=2, over=body[0])
    return p


def magic():
    p = hat(Pic()); y = '#ffe873'
    p.dots(y, (11, 7), (10, 8), (11, 8), (12, 8), (11, 9), (14, 12), (8, 13), (14, 5)); p.dots('#ffffff', (11, 8))
    return p.edge().shadow()


STONE = ramp('#3c3832', '#7e776a', '#c2bba9')


def runestone(p, sign, col='#f0d25a'):
    p.poly([(5, 1), (13, 0), (19, 3), (21, 10), (19, 18), (12, 21), (4, 19), (1, 12), (2, 5)], STONE, deep=5, speck=.16)
    for a in sign: p.line([(x + 1, y + 1) for x, y in a], '#3c3832', w=2)
    for a in sign: p.line(a, col, w=2)
    return p


def runecraft():
    p = runestone(Pic(), [[(10, 3), (15, 9)], [(15, 9), (10, 15)], [(10, 15), (5, 9)], [(5, 9), (10, 3)], [(10, 9), (10, 18)]])
    return p.edge().shadow()


def heart(p, x0, y0, w, h, col=RED):
    s = lambda x, y: (x0 + x * w / 20, y0 + y * h / 18)
    p.poly([s(*q) for q in curve((10, 18), (3, 11), (0, 5), (2, 1), (6, 0), (10, 3.4), (14, 0), (18, 1), (20, 5), (17, 11), closed=True)], col, deep=5)
    return p


def hitpoints():
    p = heart(Pic(), 1, 2, 20, 19); p.dots('#ffc7b8', (5, 5), (6, 5), (5, 6)); p.dots('#ffffff', (5, 5))
    return p.edge().shadow()


def agility():
    p = Pic(); shirt, legs = ramp('#5e2408', '#c8641c', '#ffb45a'), BLUE; k = '#140c06'
    p.limb((13, 7), (17, 10), 1.4, 1.3, SKIN[:4]); p.limb((17, 10), (20, 7), 1.3, 1.2, SKIN[:4])
    p.limb((10, 14), (5, 17), 2, 1.6, legs[:4]); p.limb((5, 17), (1, 16), 1.5, 1.2, SKIN[:4]); p.limb((1, 16), (.6, 18), 1.1, 1, LEATHER)
    p.limb((11, 14), (16, 15), 2.1, 1.7, legs, over=k); p.limb((16, 15), (15, 20), 1.6, 1.2, SKIN); p.limb((15, 20.4), (18, 20.4), 1.1, 1, LEATHER)
    p.limb((13, 7), (10.5, 13), 2.7, 2.2, shirt, over=k)
    p.limb((11, 7), (7, 10), 1.5, 1.3, SKIN, over=k); p.limb((7, 10), (4, 7), 1.3, 1.2, SKIN)
    p.ball(15, 3, 2.7, SKIN, over=k); p.poly([(12, 3), (13, 1), (16, 0), (18, 2), (14, 2), (13, 5)], '#4a2c10')
    return p.edge().shadow()


def leaf(p, a, b, wide, col=GREEN, vein='#b8e47a'):
    """A leaf from its stalk a to its tip b."""
    dx, dy = b[0] - a[0], b[1] - a[1]; at = lambda t, o: (a[0] + dx * t - dy * o, a[1] + dy * t + dx * o)
    w = wide / math.hypot(dx, dy)
    up = curve(at(0, 0), at(.2, .75 * w), at(.45, w), at(.75, .6 * w), at(1, 0)); dn = curve(at(1, 0), at(.75, -.6 * w), at(.45, -w), at(.2, -.75 * w), at(0, 0))
    p.poly(up + dn, col[1:4], deep=3, bias=-.1); p.poly(dn + [a], col[2:], deep=3, bias=.12)
    p.line([a, at(.92, 0)], vein)
    for t in (.3, .5, .7): p.line([at(t, 0), at(t + .13, .5 * w)], col[1]); p.line([at(t, 0), at(t + .13, -.5 * w)], col[1])
    return p


def herblore():
    p = Pic(); leaf(p, (3, 19), (20, 2), 6.5); p.line([(0, 22), (4, 18)], '#7a5a20', w=2); return p.edge().shadow()


MASK = '''
..ppPPPP.....PPPPPq..PP.
.pppPPPPPPPPPPPPPPPqPPPq
ppPPPPPPPPPPPPPPPPPPPqq.
pPPKKKKPPPPPPKKKKPPPqqPP
PPKwwwwKPPPPKwwwwKPPqqqq
PPKwwwwwKPPKwwwwwKPq.qq.
PPPKwwwKPPPPKwwwKPqq....
qPPPKKKPPqqPPKKKPPq.....
.qPPPPPqq..qqPPPqq......
..qqqqq......qqqq.......
'''


def thieving():
    p = Pic().art(MASK, dict(p='#9a92b4', P='#5a5474', q='#383348', K='#14121a', w='#f4eed8'))
    p.dots(INK, (6, 4), (6, 5), (15, 4), (15, 5)); p.clear(p.m_box(23, 0, 23, 9))
    return p.edge().shadow()


def hammer(p, head=STEEL):
    p.rod(20, -17, 6, ['#b98644', '#7a4e20', '#3a220c'])
    p.poly([(9, 4), (13, 0), (21, 8), (17, 12)], head, 'slope'); p.line([(9, 4), (13, 0)], head[4]); p.line([(13, 0), (21, 8)], head[3]); p.line([(17, 12), (21, 8)], head[0])
    return p


def crafting():
    p = Pic(); q = Pic()
    q.poly([(0, 2), (2, 0), (12, 10), (10, 12)], STEEL, 'slope'); q.line([(0, 2), (2, 0)], '#ffffff'); q.line([(3, 5), (10, 12)], STEEL[0])
    q.limb((14, 14), (20, 20), 2.4, 2.0, ramp('#5a1c10', '#a84a24', '#e89a5c')); q.line([(10, 13), (13, 10)], GOLD[4], w=2); q.line([(12, 14), (14, 12)], GOLD[1])
    p.lay(q); p.lay(hammer(Pic()), over='#1a1208')
    return p.edge().shadow()


def arrow_up(tint=RED):
    """An arrow, point down left, feathers up right."""
    q = Pic(); q.rod(21, -16, 14, ['#c79a5a', '#7a4e20'])
    q.poly([(0, 21), (1, 15), (6, 20)], STEEL, 'slope')
    for i in range(3): q.line([(14 + i * 2, 6 - i * 2), (14 + i * 2, 3 - i)], tint[4]); q.line([(16 + i * 2, 7 - i * 2), (18 + i, 7 - i * 2)], tint[2])
    return q


def fletching():
    p = Pic(); a = arrow_up(BLUE); b = arrow_up(RED).mirror(); b = shift(b, -17, 0)
    p.lay(b); p.lay(a, over='#1a1208'); return p.edge().shadow()


SKULL = '''
...wwwwwww...
..wwwwwwwbb..
.wwwwwwwwbbb.
.wwwwwwwbbbb.
wwwwwwwwbbbbd
wwKKKwwKKKbbd
wKKKKwwKKKKbd
wKKRKbbKRKKbd
wwKKKbbKKKbbd
.wwwbKKbbbbd.
..bbbKKbbbd..
...bbbbbbd...
...wKwKbKd...
...wKwKbKd...
....bbbbd....
'''


def slayer():
    p = Pic(); hood = ramp('#15131a', '#37333f', '#6d6878')
    p.poly(curve((11, 0), (17, 2), (21, 9), (21, 16), (21, 21), (14, 22), (8, 22), (1, 21), (1, 16), (1, 9), (5, 2), closed=True), hood, deep=4)
    p.poly(curve((11, 3), (16, 6), (18, 12), (16, 19), (11, 21), (6, 19), (4, 12), (6, 6), closed=True), '#08070a')
    p.art(SKULL, dict(w='#f0e8cc', b='#c4b88e', d='#857a56', K='#0c0a08', R='#e01c0c'), 5, 5)
    return p.edge().shadow()


def paw(p, x, y, k, col):
    p.poly([(x + a * k, y + b * k) for a, b in curve((10, 9), (15, 13), (17, 18), (14, 20), (10, 18.5), (6, 20), (3, 18), (5, 13), closed=True)], col, deep=4)
    for a, b, c, d in ((0, 7, 4, 12.5), (5, 1, 9, 7.5), (11, 1, 15, 7.5), (16, 7, 20, 12.5)): p.oval(x + a * k, y + b * k, x + c * k, y + d * k, col, deep=3)
    return p


def hunter(): return paw(Pic(), 1, 0, 1.03, ramp('#3e2410', '#94602c', '#dcab6a')).edge().shadow()


def pickaxe(p):
    p.rod(21, -18, 12, ['#b98644', '#7a4e20', '#3a220c'])
    p.poly(curve((3, 3), (10, 0), (17, 3), (20, 7)) + curve((22, 13), (20, 19)) + curve((18, 14), (15, 8), (10, 5), (3, 3)), STEEL, deep=3, over='#1a1208')
    p.poly([(14, 5), (17, 2), (20, 5), (17, 8)], IRON, 'slope')
    return p


def mining(): return pickaxe(Pic()).edge().shadow()


def anvil(p, c=IRON):
    p.poly([(6, 8), (22, 8), (22, 12), (17, 13), (15, 16), (9, 16), (7, 13)], c, deep=3)
    p.poly([(0, 8), (6, 8), (8, 12), (5, 12)], c, deep=3)
    p.box(9, 15, 15, 18, c[:4], deep=3); p.poly([(8, 18), (16, 18), (19, 21), (5, 21)], c, deep=2)
    p.line([(0, 8), (22, 8)], '#d5d0c4'); p.line([(2, 9), (22, 9)], c[3])
    return p


def smithing():
    p = anvil(Pic(), ramp('#26272c', '#5b5e66', '#a3a7ae')); p.box(9, 5, 18, 7, FIRE, 'slope'); p.line([(9, 5), (18, 5)], '#ffe873')
    p.dots('#ffd83a', (6, 3), (12, 1), (20, 2), (4, 5)); p.dots('#e2650c', (8, 1), (16, 2), (21, 5))
    return p.edge().shadow()


def fish(p, c=ramp('#16324f', '#3f7fae', '#bfe2ee')):
    p.poly([(15, 9), (22, 4), (21, 11), (22, 17), (15, 13)], c[:4], deep=2)
    p.poly([(7, 6), (11, 2), (14, 7)], c[1:4], deep=2); p.poly([(8, 15), (11, 19), (13, 14)], c[:3], deep=2)
    p.poly(curve((0, 11), (4, 7), (10, 5), (15, 8), (18, 11), (15, 14), (10, 17), (4, 15), closed=True), c, deep=6, bias=.08, over=c[0])
    p.line(curve((6, 7), (7.4, 11), (6, 15)), c[0]); p.dots(INK, (3, 10)); p.dots('#ffffff', (2, 10), (3, 9))
    for x, y in ((10, 9), (12, 11), (10, 13), (14, 9), (14, 13)): p.dots(c[1], (x, y), (x + 1, y + 1))
    return p


def fishing(): return fish(Pic()).edge().shadow()


def pot(p, c=ramp('#2a2522', '#625852', '#b0a59a')):
    p.poly(curve((2, 10), (3, 17), (7, 21), (15, 21), (19, 17), (20, 10)), c, deep=6)
    p.oval(1, 6, 21, 12, c, deep=2); p.oval(3, 7, 19, 11, '#7a3a10', over=c[0]); p.dots('#c8741c', (6, 9), (7, 9), (11, 8), (12, 8), (15, 9)); p.dots('#e8c04a', (9, 10), (14, 8), (10, 8)); p.dots('#5c9a30', (8, 8), (13, 10))
    return p


def cooking():
    p = pot(Pic()); s = '#e8e4d8'
    for x in (6, 11, 16): p.line([(x, 5), (x - 1, 4), (x - 1, 3), (x, 2), (x, 1), (x - 1, 0)], s if x != 11 else '#ffffff')
    return p.edge().shadow()


def flame(p, x, y, k, stops=('#a82408', '#e8700e', '#ffc42a', '#fff3a0')):
    shape = curve((10, 0), (11, 5), (15, 7), (15.5, 4), (19, 10), (18, 17), (13, 20.5), (7, 20.5), (2, 17), (1, 11), (4, 6), (5, 9), (8, 6), closed=True)
    for i, c in enumerate(stops):
        q = 1 - i * .23; p.poly([(x + (10 + (a - 10) * q) * k, y + (20.5 + (b - 20.5) * q - i * .5) * k) for a, b in shape], c)
    return p


def firemaking():
    p = Pic(); p.limb((3, 20), (18, 17), 1.6, 1.6, WOOD); p.limb((3, 17), (18, 20), 1.6, 1.6, WOOD, over='#1a1208'); p.ball(18, 20, 1.2, ['#d8a860', '#e8c080']); p.ball(18, 17, 1.2, ['#d8a860', '#e8c080'])
    flame(p, 1, 0, .95); p.limb((2, 21), (9, 19.6), 1.5, 1.4, WOOD, over='#1a1208'); p.limb((19, 21), (12, 19.6), 1.5, 1.4, WOOD, over='#1a1208')
    return p.edge().shadow()


def tree(p, leaves=GREEN):
    p.poly([(9, 13), (13, 13), (13, 19), (16, 22), (6, 22), (9, 19)], WOOD, deep=3); p.line([(12, 14), (12, 20)], WOOD[0])
    for x0, y0, x1, y1 in ((0, 7, 10, 15), (12, 7, 22, 15), (5, 8, 17, 16), (3, 1, 12, 10), (10, 1, 19, 10), (6, 0, 16, 8)): p.oval(x0, y0, x1, y1, leaves, deep=5, over=leaves[0], speck=.3)
    return p


def woodcutting(): return tree(Pic()).edge().shadow()


def farming():
    p = Pic(); c = ramp('#26303a', '#66788a', '#c3d0da')
    p.line(curve((18, 10), (21, 9), (21, 16), (18, 18)), c[1], w=2)
    p.poly([(6, 14), (1, 8), (2, 6), (8, 11)], c, deep=2); p.poly([(0, 9), (3, 5), (4, 6), (1, 10)], c[3])
    p.poly([(7, 8), (18, 8), (19, 21), (6, 21)], c, deep=5); p.oval(7, 6, 18, 10, c[1:], deep=2, over=c[0]); p.oval(9, 7, 16, 9, '#26303a')
    p.line([(6, 12), (18, 12)], c[1]); p.line([(6, 19), (19, 19)], c[1])
    p.limb((13, 7), (13, 3), .8, .8, GREEN); leaf(p, (13, 4), (7, 1), 2, vein='#86b852'); leaf(p, (13, 3), (19, 1), 1.6, vein='#86b852')
    p.dots('#86aaf0', (0, 12), (2, 13), (0, 15), (2, 17))
    return p.edge().shadow()


def house(p):
    wall = ramp('#6b5a3c', '#a8946a', '#dccb9c')
    p.box(3, 11, 19, 21, wall, 'slope', lift=.7); p.box(15, 2, 17, 7, ramp('#4a3a30', '#8c7462'), deep=2)
    p.poly([(11, 0), (22, 11), (0, 11)], RED, 'slope', lift=.8); p.line([(11, 0), (0, 11)], RED[4]); p.line([(1, 11), (21, 11)], RED[0])
    for y, a, b in ((4, 8, 14), (7, 5, 17)): p.line([(a, y), (b, y)], RED[1])
    p.box(9, 15, 13, 21, LEATHER, 'slope', over='#3a2a18')
    return p


def construction():
    p = house(Pic()); q = Pic()
    q.poly([(3, 13), (15, 13), (15, 17), (3, 15)], STEEL[3]); q.line([(3, 13), (15, 13)], '#ffffff'); q.line([(3, 15), (15, 17)], STEEL[2])
    q.dots(STEEL[3], *[(x, 16 + (x + 1) // 7) for x in range(4, 16, 2)])
    q.poly([(16, 12), (20, 11), (22, 14), (21, 19), (16, 18)], WOOD, deep=2); q.box(18, 14, 19, 16, INK)
    p.lay(shift(q, 0, 3), over='#140e08')
    return p.edge().shadow()


def total():
    p = Pic()
    for i, (h, c) in enumerate(((8, RED), (13, GREEN), (18, BLUE), (22, GOLD))):
        x = 1 + i * 5; p.box(x, 22 - h, x + 3, 21, c, deep=2); p.line([(x, 22 - h), (x + 3, 22 - h)], c[4])
    return p.edge().shadow()


NAMES = 'attack strength defence ranged prayer magic runecraft hitpoints agility herblore thieving crafting fletching slayer hunter mining smithing fishing cooking firemaking woodcutting farming construction total'.split()
def pictures(): return {'skill_' + n: (globals()[n](), 25, 25) for n in NAMES}
