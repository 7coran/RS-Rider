"""
Draws the chess men: python tools/icons/chess.py [--proof DIR]
Writes Content/look/osrs/chess.png and chess.txt, a line a picture: NAME LEFT TOP WIDTH HEIGHT. With --proof also boards to judge them by, as they are and as seen from two metres.
Every man is one low poly model drawn anew for each size: chess_w_king_46 stands in a square of 46 pixels, on the square's own ground line, white like the White Knights' steel, black like the Black Knights'.
The smaller the size, the fewer the parts and the stouter what is left. All men of one size share one scale, so a pawn is small and a king is tall.
"""
import math, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).parent)); sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
import render
from render import Mesh

SIZES, MEN = (22, 46, 62, 94), ("king", "queen", "rook", "bishop", "knight", "pawn")
OUT = Path(__file__).resolve().parents[2] / "Content/look/osrs"
# metal, its darker parts, trim, the trim of crowns, what is cut into it, an eye
SIDES = dict(w=(0xd6dade, 0xa4aab2, 0xe0b040, 0xf0c448, 0x141210, 0x141210), b=(0x4a464e, 0x343038, 0xa81c1c, 0xe03428, 0xe03428, 0xf85838))
LIGHT, DARK, HOLLOW = 0xc8b088, 0x8e6c46, 0x0a0808 # the board's squares: leather any darker swallows the black men

def foot(m, c, r=8.4, neck=3.4, top=11, s=46):
    """What every man stands on: a plinth, a ring of trim and a stem that narrows to the neck."""
    m.lathe([(r - .5, 2.7), (r, 2.2), (r, 0)], c[0], 14).lathe([(r - 1.5, 4.3), (r - .8, 3.8), (r - .8, 2.7)], c[2], 14)
    return m.lathe([(neck, top)] + [(neck + (r - 1.9 - neck) * t ** 2.2, top - (top - 4.3) * t) for t in (.35, .7, 1)], c[0], 12)
def collar(m, c, y, r, h=1.5): return m.lathe([(r - .8, y + h), (r, y + h * .5), (r - .8, y)], c[2], 12)

def pawn(c, s):
    m = foot(Mesh(), c, 7.2, 2.6 if s > 40 else 2, 9.6); collar(m, c, 8.8, 4.9 if s > 40 else 4.4, 1.8); return m.ball((0, 14.2, 0), 4.7, c[0], 12, 8)

def rook(c, s):
    m = foot(Mesh(), c, 8.6, 5.2, 15); collar(m, c, 14.6, 6.8, 1.6)
    m.lathe([(7.8, 21), (7.6, 17.6), (6, 16)], c[0], 14).lathe([(7.4, 21.1), (.1, 21.1)], HOLLOW, 14, caps=False)
    for x, z in ((-6.1, 1), (0, 6), (6.1, 1)): m.box((x, 23, z), (3.6, 4.6, 3.6), c[0])
    if s > 40: m.box((0, 10.4, 5.4), (1.7, 4.2, 1.6), HOLLOW).lathe([(5.9, 6.7), (5.9, 6)], c[1], 12, caps=False)
    return m

def bishop(c, s):
    m = foot(Mesh(), c, 8, 2.8, 10.4); collar(m, c, 10, 5.6, 1.9)
    m.lathe([(.6, 26.8), (2.5, 24.6), (5.2, 20.6), (6.5, 16.6), (5.6, 13.6), (3.6, 12)], c[0], 12); m.ball((0, 27.8, 0), 1.9 if s > 40 else 2, c[3], 8, 6)
    # the slit runs out of the mitre's side, wide enough for an eye far away
    w = .8 if s > 40 else 1; m.face([(.2 - w, 17.8, 7), (.2 + w, 16.6, 7), (5.4 + w, 21.6, 7), (4.6 - w, 23.6, 7)], c[4]); return m

def knight(c, s):
    """A horse's head in profile, looking left: neck, jaw, muzzle, two ears and a mane like a comb."""
    m = Mesh(); r = 8.6; m.lathe([(r - .5, 2.7), (r, 2.2), (r, 0)], c[0], 14).lathe([(r - 1.5, 4.3), (r - .8, 3.8), (r - .8, 2.7)], c[2], 14)
    head = [(-6, 4.2), (-5.4, 7), (-2.6, 10.6), (-1.8, 12.8), (-4.2, 12.2), (-6.4, 10.4), (-9, 10), (-10.6, 11.4), (-10.8, 14), (-9.6, 16.4), (-6.6, 19.8), (-4.8, 22.8), (-2.2, 24.6), (1.4, 24.6), (4.8, 21.6), (6.6, 17), (7, 11), (6.4, 4.2)]
    m.plate(head, 5, c[0], bevel=1.5)
    mane = [(-1, 25.4), (2.6, 26), (3.6, 23.8), (6.2, 23.4), (6.4, 20.8), (8.6, 19.6), (8, 16.8), (9.6, 14.8), (8.2, 12.4), (9, 9.8), (7, 8), (5.2, 9), (5.4, 15), (3.6, 20), (.6, 23.4)]
    m.plate(mane, 6.6, c[2], bevel=.7)
    for x, z in ((-2.6, 1.6), (.2, -1.4)): m.plate([(-1.5, 0), (1.9, 0), (.6, 5.4)], 1.8, c[0], (x, 23.4, z), bevel=.5)
    m.ball((-1.2, 16.2, 1.6), (3.7, 3.9, 2), c[0], 9, 6)
    m.box((-3.4, 19.6, 3), (1.5, 1.3, 1) if s > 40 else (2.4, 2, 1), c[5], glow=1)
    if s > 40: m.plate([(-9.3, 14.9), (-8, 15.3), (-8, 14.1), (-9.1, 13.9)], 6, HOLLOW).plate([(-9.6, 12.3), (-6, 13.1), (-6, 12.4), (-9.6, 11.6)], 6, HOLLOW)
    return m

def queen(c, s):
    m = foot(Mesh(), c, 8.8, 3.2, 13.4); collar(m, c, 12.8, 5.8, 1.9)
    m.lathe([(6.9, 21.4), (4.4, 16.6), (3.2, 14.4)], c[0], 12).lathe([(7.3, 23), (7, 21.2)], c[3], 12)
    for x, y in ((-9, 29), (-4.7, 30), (0, 30.6), (4.7, 30), (9, 29)) if s > 40 else ((-8.4, 28.6), (0, 30), (8.4, 28.6)):
        z = 4 - abs(x) * .4; m.tube([(x * .72, 22.4, z), (x, y - 1, z)], [2.1 if s > 40 else 2.4, .5], c[3], 6); m.ball((x, y, z), 1.35 if s > 40 else 1.5, c[0], 8, 5)
    return m

def king(c, s):
    m = foot(Mesh(), c, 9, 3.8, 13.4); collar(m, c, 12.8, 6.4, 2)
    m.lathe([(1.2, 24.4), (4.8, 23.6), (6.8, 21.8)], c[0], 12).lathe([(7.2, 22.2), (7.3, 20.2)], c[2], 12).lathe([(6.8, 20.2), (4.2, 14.4)], c[0], 12)
    if s < 40: return m.box((0, 28.2, 0), (2, 8.4, 2), c[3]).box((0, 28.8, 0), (8.4, 2, 2), c[3])
    w = 1.5; return m.plate([(-w, 23.4), (-w * .8, 26.8), (-5.4, 25.6), (-5.4, 31), (-w * .8, 29.8), (-w * 1.5, 33.4), (w * 1.5, 33.4), (w * .8, 29.8), (5.4, 31), (5.4, 25.6), (w * .8, 26.8), (w, 23.4)], 2.4, c[3], bevel=.4)

def draw(m, side, k, x, ground, tilt=11, wide=None, turned=0):
    """The model in a picture of its own size, its middle at x and its feet at `ground`, k pixels to a unit."""
    was = render.W, render.H; render.W, render.H = wide or side, side
    try:
        p = np.concatenate([f[0] for f in Mesh().add(m, rot=(tilt, turned, 0)).faces]); lo, hi = p.min(0), p.max(0); mid = (lo + hi) / 2 * k
        return m.icon((tilt, turned, 0), scale=k, at=(mid[0] + x - (render.W / 2 - .5), side / 2 - .5 + (hi[1] - lo[1]) / 2 * k - ground))
    finally: render.W, render.H = was

def man(side, name, s): return draw(Mesh().add(globals()[name](SIDES[side], s), scale=(1.12, 1, 1.12)), s, s * .0252, s / 2 - .5, s * .93)

def button():
    """A knight before a small board that stands on its edge."""
    m = Mesh(); q = 5.6
    for i in range(4):
        for j in range(4): m.box(((i - 1.5) * q, (j - 1.5) * q, 0), (q, q, 1.4), 0xe0c898 if (i + j) % 2 else 0x80502c)
    m.box((0, 0, -.6), (q * 4 + 2.4, q * 4 + 2.4, 1.4), 0x5a3418); b = Mesh().add(m, (5, 14, -12), (0, -10, 0))
    return b.add(knight(SIDES["w"], 22), (-2, 0, 4), scale=.95).icon((6, 0, 0), (32, 29))

def pictures():
    out = {f"chess_{a}_{n}_{s}": man(a, n, s) for s in reversed(SIZES) for a in SIDES for n in MEN}; out["chess_icon"] = button(); return out

def pack(pics, wide=1128):
    x = y = row = 0; at = {}
    for n, p in pics.items():
        h, w = p.shape[:2]
        if x + w > wide or h != row and x and row != 22: x, y, row = 0, y + row, 0
        at[n] = (x, y); x += w; row = max(row, h)
    sheet = np.zeros((y + row, wide, 4), np.uint8)
    for n, (x, y) in at.items(): h, w = pics[n].shape[:2]; sheet[y:y + h, x:x + w] = pics[n]
    return sheet, at

START = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR"
MIDDLE = "r1bq1rk1/pp3ppp/2n1pn2/3p4/1bPP4/2NBPN2/PP1Q1PPP/R1B2RK1"
def board(pics, fen, s, colours=(LIGHT, DARK)):
    im = Image.new("RGB", (8 * s, 8 * s)); names = dict(zip("kqrbnp", MEN))
    for r, line in enumerate(fen.split("/")):
        for f in range(8): im.paste(render.rgb(colours[(r + f) % 2]), (f * s, r * s, f * s + s, r * s + s))
        f = 0
        for ch in line:
            if ch.isdigit(): f += int(ch); continue
            p = Image.fromarray(pics[f"chess_{'w' if ch.isupper() else 'b'}_{names[ch.lower()]}_{s}"]); im.paste(p, (f * s, r * s), p); f += 1
    return im

def proof(pics, to):
    to.mkdir(parents=True, exist_ok=True)
    for s in SIZES[1:]:
        im = Image.new("RGB", (16 * s + 10, 8 * s), (0x3e, 0x35, 0x29)); im.paste(board(pics, START, s), (0, 0)); im.paste(board(pics, MIDDLE, s), (8 * s + 10, 0)); im.save(to / f"board_{s}.png")
        im.resize((im.width // 3, im.height // 3), Image.BOX).save(to / f"board_{s}_far.png")
        board(pics, MIDDLE, s, (LIGHT, 0x7a5a3a)).save(to / f"board_{s}_dark_leather.png")
    im = Image.new("RGB", (12 * 22 + 48, 66), (0x3e, 0x35, 0x29))
    for i, a in enumerate(SIDES):
        for j, n in enumerate(MEN): p = Image.fromarray(pics[f"chess_{a}_{n}_22"]); im.paste(p, (j * 22, i * 22 + 4), p); im.paste((0x49, 0x40, 0x34) if i else render.rgb(LIGHT), (j * 22 + 138, i * 22 + 4, j * 22 + 160, i * 22 + 26)); im.paste(p, (j * 22 + 138, i * 22 + 4), p)
    p = Image.fromarray(pics["chess_icon"]); im.paste(p, (274, 6), p); im.save(to / "small.png"); im.resize((im.width * 4, im.height * 4), 0).save(to / "small_x4.png")

if __name__ == "__main__":
    pics = pictures(); sheet, at = pack(pics); Image.fromarray(sheet).save(OUT / "chess.png", optimize=True)
    (OUT / "chess.txt").write_text("".join(f"{n} {x} {y} {pics[n].shape[1]} {pics[n].shape[0]}\n" for n, (x, y) in at.items()), encoding="utf-8", newline="\n"); print(len(pics), "pictures", sheet.shape[1::-1])
    if "--proof" in sys.argv: proof(pics, Path(sys.argv[sys.argv.index("--proof") + 1]))
