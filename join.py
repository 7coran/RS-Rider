#!/usr/bin/env python3
"""python3 join.py TO [--source]: puts the level together in the folder TO, checking every sum. --source also unpacks the models before baking.
Needs `pip install zstandard`, 6 GB of free disk (3 GB more with --source) and any system Python runs on."""
import glob, hashlib, os, shutil, sys, tarfile
import zstandard

here = os.path.dirname(os.path.abspath(__file__))
sums = {name: s for s, name in (line.split() for line in open(os.path.join(here, "sums.txt")))}


class Pieces:
    """The pieces of one file, read as one, with its sum."""

    def __init__(self, name):
        self.name, self.left, self.now, self.sum = name, sorted(glob.glob(os.path.join(glob.escape(here), name + ".[0-9][0-9]"))), None, hashlib.sha256()

    def read(self, size=1 << 20):
        while True:
            if self.now is None:
                if not self.left:
                    return b""
                self.now = open(self.left.pop(0), "rb")
            part = self.now.read(size if size > 0 else 1 << 20)
            if part:
                self.sum.update(part)
                return part
            self.now.close()
            self.now = None

    def check(self):
        while self.read():
            pass
        if self.sum.hexdigest() != sums[self.name]:
            sys.exit(f"{self.name}: the sum is wrong, a piece is damaged or missing")
        print(f"{self.name}: sum right")


def unpack(name, to):
    pieces = Pieces(name)
    stream = zstandard.ZstdDecompressor(max_window_size=2**31).stream_reader(pieces)
    with tarfile.open(fileobj=stream, mode="r|") as tar:
        tar.extractall(to, filter="data")
    pieces.check()


to = sys.argv[1]
os.makedirs(to, exist_ok=True)
unpack("packs.tar.zst", to)
unpack("packs-2.tar.zst", to)       # characters with more movements, over the first ones
over = os.path.join(here, "packs-3")          # single pieces of the level mended since, over both
for folder, _, files in os.walk(over):
    for file in files:
        from_, name = os.path.join(folder, file), os.path.relpath(os.path.join(folder, file), over).replace(os.sep, "/")
        with open(from_, "rb") as f:
            if hashlib.sha256(f.read()).hexdigest() != sums["packs-3/" + name]:
                sys.exit(f"packs-3/{name}: the sum is wrong, the file is damaged")
        shutil.copy(from_, os.path.join(to, "packs", name))
        print(f"packs-3/{name}: sum right")
light = Pieces("gielinor.light")
with open(os.path.join(to, "gielinor.light"), "wb") as f:
    while part := light.read():
        f.write(part)
light.check()
for name in ["gielinor.level.json", "clips.json", "map.png", "map.txt"]:
    shutil.copy(os.path.join(here, name), to)
shutil.copytree(os.path.join(here, "heads"), os.path.join(to, "heads"), dirs_exist_ok=True)
if "--source" in sys.argv:
    unpack("src.tar.zst", to)
print(f"The level is in {to}: start the game with -level {to}, or put its content into game/World")
