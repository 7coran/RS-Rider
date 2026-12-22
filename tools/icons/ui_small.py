"""The same signs at a glance's size: 13 pixels and an outline. The small skills, the map's signs and the quest panel's side tabs share them."""
from ui_pen import *

K = dict(K='#14100c', s='#e6eaec', S='#a4aab0', d='#5c6268', g='#ffe873', G='#d0a024', o='#7a5208', b='#c08c4a', B='#855626', n='#46290f',
         r='#e8685a', R='#b8261c', e='#5e0c08', l='#9acc62', L='#4a8c2c', v='#1e4412', u='#9ab6ee', U='#4262b4', y='#1a2858', w='#ffffff', W='#e4dcbc', a='#9c9170',
         p='#a89ec4', P='#5e5878', q='#322e40', k='#f0c79c', c='#c08a5c', h='#6d3f22', t='#c2bba9', T='#847d70', m='#48433b', f='#e8700e', F='#ffc42a', i='#96918a', I='#5a5650', j='#2b2926')


def art(text, x=0, y=0): return Pic().art(text, K, x, y)
def pic(text): return art(text).edge()


def sword():
    p = Pic(); p.rod(12, -1, 12, ['#ffffff', '#b8bec4', '#6a7076']); p.dots('#ffffff', (13, 0)); p.dots('#b8bec4', (13, 1))
    p.rod(12, -11, -4, ['#b98644', '#6b4320']); p.line([(3, 6), (8, 11)], '#e8c048'); p.line([(3, 7), (7, 11)], '#8a600c'); p.dots('#e8c048', (1, 12), (0, 12), (1, 13)); p.dots('#8a600c', (0, 13))
    return p.edge()


FIST = '''
..kkhkkhkk...
.kkchkchkchkk
.kcchcchcchkc
.kcchcchcchcc
.kcchcchcchcc
kkkkkkkkhchcc
kccccccckhhch
kcccccccchccc
.hhhhhhhcccch
..cccccccccch
...ccccccchh.
...GgGGGGGo..
...GgGGGGoo..
'''
SHIELD = '''
.....SSs.....
sssSSSSSSSSSS
suuuuSSUUUUUd
suuuUSSUUUUUd
suuUUSSUUUUyd
sssSSGgSSSSSd
SSSSSGGSSSSSd
sUUUUSSUUUyyd
.SUUUSSUUUyd.
.SUUUSSUUyyd.
..SUUSSUyyd..
...SSSSydd...
.....Sdd.....
'''
BOW = '''
...bbB.......
....WbBB.....
....W.bB.....
....W..bB....
rR..W...B....
.rR.W...Bns..
bbbbbbbbbbssS
.Re.W...Bnd..
Re..W...B....
....W..BB....
....W.BB.....
....WBBn.....
...BBn.......
'''
STAR = '''
......w......
......w......
.....ww......
..Ww.ww..Wa..
..wwwwwWWa...
...wwwwWa....
wwwwwwwWWWWWa
..WwwwwWaaa..
...wwWWWa....
..wwWWWaaa...
..Wa.WW..aa..
.....Wa......
......a......
'''
HAT = '''
......uUUUy..
.....uUUyUUy.
....uUUUy.yy.
....uUUUUy...
...uUgUUUy...
...uUUUUUUy..
...uUUUUgUy..
..uUUUUUUUyy.
..GUUUUUUUyo.
uUgGGGGGGGoUy
UUUUgGGGGoUUy
.yUUUUUUUUyy.
...yyyyyyy...
'''
RUNE = '''
...ttttTT....
..tttTTTTTT..
.tttTTFTTTTm.
.tttTFTFTTTm.
tttTFTTTFTTmm
tttFTTTTTFTmm
tTTTFTTTFTTTm
tTTTTFTFTTTTm
TTTTTTFTTTTmm
.TTTTTFTTTmm.
.TTTTTFTTmmm.
..mTTTTTmmm..
....mmmmm....
'''
HEART = '''
..rrr...RRR..
.rwrrR.rRRRR.
rwrrRRRRRRRRe
rrrRRRRRRRRRe
rrRRRRRRRRRRe
rRRRRRRRRRRee
.RRRRRRRRRRe.
.RRRRRRRRRee.
..RRRRRRRee..
...RRRRRee...
....RRRee....
.....Ree.....
......e......
'''
LEAF = '''
.........llll
.......lllLWL
.....llllLWLv
....lllvLWLLv
...llllLWLvLv
..lllvLWLLLv.
..lllLWLvLLv.
..llLWLLLLv..
..llWLLvLvv..
..lWLLLLvv...
..WLvvvv.....
.bB..........
bB...........
'''
MASK_S = '''
.pPP...PPPq.P
pPPPPPPPPPPqq
KKKKPPKKKKPq.
wwwKPPKwwwPqP
wwwKPPKwwwPq.
KKKPPPKKKPPq.
PPPq.qPPPPq..
.qq...qqq....
'''
ARROWS = '''
rR........yU.
rRR......yUUu
.RRe....yUUu.
..eRb..bUUy..
....Bb.B.....
.....Bb......
.....bBb.....
....bB.Bb....
...bB...Bb...
.sbB.....BbS.
.ssB.....BSS.
ssss.....SSSd
s...........d
'''
SKULL_S = '''
...WwwWWW....
..wwwWWWWWa..
.wwwWWWWWWaa.
.wwWWWWWWWaa.
.wKKKWWKKKaa.
.wKKKWWKKKaa.
.WKKKWWKKKaa.
.WWWWKKWWWaa.
..aWWKKWWaa..
...WWWWWaa...
...WKWKaK....
...WKWKaK....
....WWaa.....
'''
HOOD = '''
....PPPPq....
..ppPPPPPqq..
.pPPKKKKKPqq.
.pPKwwwWWKqq.
pPKwwwWWWaKqq
pPKwKKWKKaKqq
pPKwKRWKRaKqq
pPKWWWKWWaKqq
pPPKWWWWaKqqq
pPPKWKWKaKqqq
pPPPKWWaKPqqq
PPPPPKKKPPqqq
PPPPqqqqqqqqq
'''
HORNS = '''
W...........W
Wa.........Wa
WWa.WwwWa.WWa
.WwwwWWWWaWa.
..wwWWWWWaa..
..wRRWWRRaa..
..wReWWReaa..
..WWWWWWWaa..
..aWWKKWWaa..
...aWWWWaa...
...WKWKaK....
...WKWKaK....
....WWaa.....
'''
PAW = '''
...bB...bB...
..bbBB.bbBB..
..bbBB.bbBn..
..bBBB.bBBn..
bB.BB...Bn.bB
bBB..bbb..bBB
bBn.bbbBB.BBn
.n.bbbBBBB.n.
..bbbBBBBBn..
..bBBBBBBBn..
..BBBBBBBnn..
...BBnnBnn...
'''
PICK = '''
...sssssS....
.sSSSSSSSSS..
sSd..dSSSSSS.
......bBdSSS.
......bBnSSSd
.....bBn.dSSd
....bBn...SSd
...bBn....SSd
..bBn.....SSd
.bBn......Sd.
bBn.......d..
bn...........
'''
ANVIL = '''
sssssssssssss
.iiisIIIIIIIi
..iIIIIIIIIIj
....iIIIIIj..
.....iIIIj...
.....iIIj....
.....iIIj....
....iIIIIj...
..iiIIIIIIjj.
..iIIIIIIIIj.
'''
FISH = '''
.....uU......
...uuUUU.....
..uwuuUUU..uU
uwwuuUUUUUuU.
w#wuUUUUUUUU.
wwwuUUUUUUy..
sswwUUUUyyUy.
..sswUUyy..yy
....yyy......
.....y.......
'''
POT = '''
....W...W....
...W...W.....
....W...W....
.............
..iiiiiiiii..
.iffFfLffFfj.
iiiiiiiiIIIIj
i.iiIIIIIIj.j
i.iIIIIIIIj.j
.iiIIIIIIIjj.
..IIIIIIIjj..
..IIIIIIjjj..
...jjjjjjj...
'''
FLAME = '''
.....f.......
.....ff......
..f..fff.....
..ff.fFff.f..
.fff.fFFf.ff.
.fFffFFFffff.
ffFFfFFFfFff.
fFFFFFwFFFFff
fFFFFwwFFFFff
fFFFwwwwFFFff
.fFFwwwwFFff.
.RfFFwwFFffR.
...RfffffR...
'''
TREE = '''
....llLL.....
..lllLLLLL...
.llllLLvLLLv.
.llLLLLLLLvv.
llLvLLlLLLLLv
lLLLLlllLLLvv
LLLLLlLLLvLvv
.LvLLLLvLLvv.
..vvLvLLvvv..
.....bBn.....
.....bBn.....
....bBBn.....
...bBBBnn....
'''
PLANT = '''
.ll.......ll.
lllL.....llLL
llLLL...llLLv
.LLLLL.lLLLv.
...LLLvLLvv..
.....LLv.....
......L......
......L......
......L......
...bBBBBBn...
..bBBBBBnnn..
.bBBnBBBBnnn.
bBBBBBnBBBnnn
'''
HOUSE = '''
......r..iI..
.....rRR.iI..
....rRRRRiI..
...rRRRRRRI..
..rRRRRRRRR..
.rRRRRRRRRRe.
rRRRRRRRRRRRe
.WWWWWWWWWaa.
.WUUWWnnnWaa.
.WUUWWnBnWaa.
.WWWWWnBnWaa.
.WWWWWnBnaaa.
'''
COIN = '''
....gggGG....
..ggGGGGGGG..
.ggGGooGGGGo.
.gGGoooooGGo.
ggGooGoGGGGoo
gGGooGoGGGGoo
gGGGoooooGGoo
gGGGGGoGooGoo
gGGGGGoGooGoo
.GGoooooGGoo.
.GGGGooGGGoo.
..GGGGGGooo..
....ooooo....
'''
SCALES = '''
......g......
......G......
.gggggGGGGGo.
.g.g..G..g.o.
g..g..G..g..o
g...g.G.g...o
g...g.G.g...o
gGGGo.G.gGGGo
.GGo..G..GGo.
......G......
......G......
....gGGGo....
...gGGGGGo...
'''
BAG = '''
....bBBn.....
...b.BB.n....
....WWWW.....
....bBBn.....
...WWWWWW....
..bbBBBBBn...
.bbbBBBBBBn..
bbbBBGGBBBBn.
bbBBGgGGBBBn.
bBBBGGGoBBBn.
bBBBBGoBBBnn.
.BBBBBBBBnn..
..nnnnnnnn...
'''
NEEDLE = '''
..........sS.
.........s.dS
........sS.dS
........sSdSd
.......sSSd..
......sSSd...
.....sSSd....
....sSSd.....
...RsSd......
..RsSdRR..RR.
.RsSd...RR..R
.sSd........R
sd..........R
'''
SAW = '''
............
sssssss.bBn.
SSSSSSSsbBBn
SSSSSSSSBnnB
dSSSSSSSB.nB
.d.dSSSSBnnB
...d.d.dBBBn
.........nn.
'''
ROUTE = '''
b............
BwwwKKKwww...
BwwwKKKwwwKKK
BwwwKKKwwwKKK
BKKKwwwKKKwKK
BKKKwwwKKKwww
BKKKwwwKKKwww
BwwwKKKwwwKww
BwwwKKKwwwKKK
B...KKKwwwKKK
B.........KKK
B............
n............
'''
RUNNER = '''
.......nnn...
.......nkk...
...ff...kk...
..k.fffk.....
.k..ffff.kk..
.k..fff.kk...
....fff......
...UUUU......
kkkUU.UU.....
k.....UU.....
.....kk......
....kk.......
....nnn......
'''
HAMMER = '''
.s......SS...
sSs....SSSS..
.sSs..sSSSdd.
..sSssSSSdd..
...sSsSSdd...
....sSsd.....
.....bB......
....bBnR.....
...bBnrRR....
..bBn.eRRR...
.bBn...eRRR..
bBn.....eRRe.
Bn.......eee.
'''
PERSON = '''
.....nnnn.....
....nnnnnn....
....nkkkkh....
....k#kk#h....
....kkkkch....
.....kcch.....
....uukkUU....
..uuuUkkUUUy..
.uuUUUUUUUUyy.
.uUUUUUUUUUyy.
.uUUUUUUUUUyy.
.UUUUUUUUUyyy.
'''


def star4(p, x, y, long, short, light, dark, core='#ffffff'):
    p.star(x, y, long * .62, short, 4, mix(light, dark, .55), mix(light, dark, .9), turn=-45); p.star(x, y, long, short * .7, 4, light, dark); p.dots(core, (x, y)); return p


def quest(long=6, short=3.2): return star4(Pic(), 6, 6, long, short, '#a8c8ff', '#2c4ca8').edge()
def flagpole(col):
    p = Pic(); p.line([(0, 0), (0, 11)], K['b']); p.dots('#ffe873', (0, 0)); p.poly([(1, 1), (6, 3), (1, 6)], col, 'slope'); return p.edge()
def book(cover, page='#e4dcbc'):
    c = ramp(*cover, n=4); p = Pic(); p.poly([(2, 2), (4, 0), (13, 0), (13, 11), (11, 13), (2, 13)], page); p.line([(3, 12), (11, 12)], '#9c9170'); p.line([(12, 11), (12, 2)], '#9c9170')
    p.poly([(1, 1), (10, 1), (10, 11), (1, 11)], c, 'slope'); p.line([(1, 1), (1, 12)], c[0]); p.line([(1, 12), (2, 13), (11, 13)], c[1]); p.line([(3, 1), (3, 11)], c[0])
    p.box(5, 3, 8, 4, GOLD[3]); p.dots(GOLD[2], (6, 7), (7, 7), (6, 8), (7, 8)); return p.edge()
def routes():
    """One flag, half yellow and half green."""
    p = Pic(); p.box(0, 0, 1, 13, K['b']); p.line([(1, 1), (1, 13)], K['n']); p.dots('#ffe873', (0, 0), (1, 0))
    p.art("""
yyY.......Y.
yyyyY..yyYYG
yyyyYYYYYYGg
yyyyYYYYYGgg
yyyYYYYYGggd
yyyYYYYGgggd
yyYYYYGggggd
yYYYYGggggdd
YYGGGggggdd.
.Gg....ddd..
""", dict(y='#ffe87a', Y='#d8a828', G='#8cc858', g='#4a8c2c', d='#1e4412'), 2, 0)
    return p.edge()



SMALL = dict(attack=sword, strength=FIST, defence=SHIELD, ranged=BOW, prayer=STAR, magic=HAT, runecraft=RUNE, hitpoints=HEART, agility=RUNNER, herblore=LEAF, thieving=MASK_S, crafting=HAMMER,
             fletching=ARROWS, slayer=HOOD, hunter=PAW, mining=PICK, smithing=ANVIL, fishing=FISH, cooking=POT, firemaking=FLAME, woodcutting=TREE, farming=PLANT, construction=HOUSE)
MAP = dict(bank=COIN, mine=PICK, smith=ANVIL, furnace=FLAME, wood=TREE, fish=FISH, cook=POT, quest=quest, altar=STAR, farm=PLANT, shop=BAG, exchange=SCALES, house=HOUSE, boss=SKULL_S, foe=SKULL_S,
           rune=RUNE, craft=NEEDLE, bow=BOW, herb=LEAF, mask=MASK_S, hunt=PAW, saw=SAW, slayer=HORNS, route=ROUTE)


def make(v): return v() if callable(v) else pic(v)


def spot(light, mid, dark):
    return Pic().art('.lmm.\nllmmm\nmmmmm\nmmmmd\n.ddd.', dict(l=light, m=mid, d=dark))


def red_skull(): return pic(SKULL_S).recolour(lambda c: c.sum(1, keepdims=True) / 3 * np.array([1.02, .2, .16]))


def small_skull():
    return pic('''
..wwWWW..
.wwWWWWa.
wwWWWWWWa
wKKKWKKKa
wKKKWKKKa
WWWWKWWWa
.aWWWWaa.
..WKWKa..
..WKWKa..
''')


def hint():
    p = Pic(); y = ramp('#8a5c04', '#f0b81c', '#fff28a')
    p.poly([(3, 0), (8, 0), (8, 9), (11, 9), (6, 17), (5, 17), (0, 9), (3, 9)], y, deep=3); return p.edge()


def pictures():
    out = {'small_' + n: (make(v), 16, 16) for n, v in SMALL.items()}
    out |= {'map_' + n: (make(v), 15, 15) for n, v in MAP.items()}
    out['map_boss'] = red_skull(), 15, 15; out['map_foe'] = small_skull(), 15, 15; out['map_flag'] = flagpole(RED), 9, 14
    out['dot_npc'] = spot('#ffff9c', '#f0e020', '#8a7c08'), 5, 5; out['dot_player'] = spot('#ffffff', '#e8e8e8', '#808080'), 5, 5
    out['dot_item'] = spot('#ff8a78', '#e81c10', '#7a0804'), 5, 5; out['dot_friend'] = spot('#a0ff90', '#20d020', '#0a6a0a'), 5, 5
    out['hint_arrow'] = hint(), 14, 20
    out |= dict(sub_summary=(pic(PERSON), 16, 16), sub_quests=(quest(6.4, 3.6), 16, 16), sub_diaries=(book(('#12300c', '#3a7a24', '#78b04c')), 16, 16), sub_routes=(routes(), 16, 16), sub_log=(book(('#420a06', '#9c2418', '#d86050')), 16, 16))
    return out
