"""Packs the kit's pictures as BC7 with mipmaps, as Unity's CompressedHQ does: <name>.bc7 = 'BC7 ', width, height, levels, then each level.
python3 -I bake_maps.py OUTDIR DIR..."""
import sys, struct, pathlib, etcpak
from concurrent.futures import ProcessPoolExecutor
from PIL import Image
def one(job):
    src, dst = job
    im = Image.open(src).convert('RGBA'); w, h = im.size; out = []; lw, lh = w, h
    while True:
        a = im if (lw, lh) == (w, h) else im.resize((lw, lh), Image.BOX)
        pw, ph = (lw + 3) // 4 * 4, (lh + 3) // 4 * 4
        if (pw, ph) != (lw, lh): a = a.resize((pw, ph), Image.NEAREST)
        out.append(etcpak.compress_bc7(a.tobytes(), pw, ph))
        if lw == lh == 1: break
        im = a if (pw, ph) == (lw, lh) else im.resize((lw, lh), Image.BOX); lw, lh = max(lw // 2, 1), max(lh // 2, 1)
    dst.parent.mkdir(parents=True, exist_ok=True)
    dst.write_bytes(struct.pack('<4sIII', b'BC7 ', w, h, len(out)) + b''.join(out)); return dst.name
if __name__ == '__main__':
    out = pathlib.Path(sys.argv[1]); jobs = []
    for d in map(pathlib.Path, sys.argv[2:]):
        for f in sorted(d.rglob('*')):
            if f.suffix in ('.jpg', '.png'):
                t = out / f.relative_to(d.parent if d.name.startswith('char') else d).with_suffix('.bc7')
                if not t.exists(): jobs.append((f, t))
    with ProcessPoolExecutor(4) as p:
        for n in p.map(one, jobs): pass
    print(len(jobs), 'maps')
