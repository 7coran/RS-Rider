"""Draws every small picture of the interface and packs them on one sheet:

    python tools/icons/ui.py                     writes Content/look/osrs/icons.png and icons.txt
    python tools/icons/ui.py --look DIR [PART]   also contact sheets, five times as large, of the ids that hold PART

The pictures are drawn by the ui_*.py beside this file, each with a pictures() of {id: (Pic, widest, highest)}.
"""
import argparse, importlib, sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

PARTS = ['ui_skills', 'ui_small', 'ui_tabs', 'ui_magic', 'ui_emotes', 'ui_parts']
OUT = Path(__file__).resolve().parents[2] / 'Content/look/osrs'


def draw():
    out, wrong = {}, []
    for part in PARTS:
        for name, (pic, w, h) in importlib.import_module(part).pictures().items():
            im = pic.few().image()
            if im.width > w or im.height > h: wrong.append(f'{name} is {im.width}x{im.height}, at most {w}x{h}')
            if name in out: wrong.append(f'{name} twice')
            out[name] = im
    return out, wrong


def pack(pics, wide=512, gap=1):
    """Rows by height, a clear pixel between pictures."""
    x = y = gap; row = 0; at = {}
    for n in sorted(pics, key=lambda n: (-pics[n].height, -pics[n].width, n)):
        im = pics[n]
        if x + im.width + gap > wide: x, y, row = gap, y + row + gap, 0
        at[n] = (x, y); x += im.width + gap; row = max(row, im.height)
    sheet = Image.new('RGBA', (wide, y + row + gap))
    for n, p in at.items(): sheet.paste(pics[n], p)
    return sheet, at


def look(pics, path, k=5, wide=1500):
    """A contact sheet on the interface's own brown, each picture k times as large and once at the size of the game."""
    im = Image.new('RGB', (wide, 6000), '#3e3529'); d = ImageDraw.Draw(im); x = y = 8; row = 0
    for n, p in pics.items():
        w = max(p.width * (k + 2) + 6, len(n) * 6 + 8)
        if x + w > wide: x, y, row = 8, y + row + 22, 0
        for s, px in ((k, x), (2, x + p.width * k + 6)): b = p.resize((p.width * s, p.height * s), Image.NEAREST); im.paste(b, (px, y), b)
        d.text((x, y + p.height * k + 3), n, fill='#ff981f'); x += w + 8; row = max(row, p.height * k)
    im.crop((0, 0, wide, y + row + 26)).save(path)


if __name__ == '__main__':
    a = argparse.ArgumentParser(); a.add_argument('--look'); a.add_argument('part', nargs='*'); a = a.parse_args()
    pics, wrong = draw()
    if a.look:
        some = {n: p for n, p in pics.items() if not a.part or any(q in n for q in a.part) and (n[-4:] != '_off' or 'off' in a.part)}
        look(some, Path(a.look) / 'look.png')
    if wrong: raise SystemExit('\n'.join(wrong))
    OUT.mkdir(parents=True, exist_ok=True); sheet, at = pack(pics); sheet.save(OUT / 'icons.png', optimize=True)
    (OUT / 'icons.txt').write_text(''.join(f'{n} {at[n][0]} {at[n][1]} {p.width} {p.height}\n' for n, p in sorted(pics.items())))
    print(len(pics), 'pictures', sheet.size, 'most colours', max(len(np.unique(np.asarray(p).reshape(-1, 4), axis=0)) - 1 for p in pics.values()))
