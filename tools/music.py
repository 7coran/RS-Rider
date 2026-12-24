"""Fetches the music that Content/world/gielinor.music names into the folder Music, which the build copies beside the program.

    python3 tools/music.py Music

The pieces are Jagex's own; the owner of the game has their permission (2026-12-23), also for having them in this repository. They come from the Old School RuneScape Wiki, one at a time and slowly, and what is
there already is left alone. Then each is measured, and tracks.tsv says how much the game has to turn it up or down so that all are equally loud, and where it is from.
Needs ffmpeg.
"""
import pathlib, re, subprocess, sys, time, urllib.parse, urllib.request

HERE = pathlib.Path(__file__).resolve().parent.parent
FROM = "https://oldschool.runescape.wiki/images/"
LEVEL, SHORT = -20.0, -18.0                # LUFS that a gain of 1 stands for, long and short pieces


def names():
    for line in (HERE / "Content/world/gielinor.music").read_text().splitlines():
        what, _, rest = line.partition(" ")
        if what == "track":
            yield "", rest.split("|")[0].strip()
        elif what == "jingle":
            yield "Jingles", rest.split("|")[1].strip()


def fetch(url, to):
    ask = urllib.request.Request(url, headers={"User-Agent": "music-fetch/1.0 (a few files, once)"})
    with urllib.request.urlopen(ask, timeout=60) as got:
        data = got.read()
    if data[:4] != b"OggS":
        raise ValueError("not an Ogg file")
    to.write_bytes(data)
    time.sleep(1.5)


def loudness(file):
    said = subprocess.run(["ffmpeg", "-hide_banner", "-nostats", "-i", str(file), "-af", "ebur128=peak=true", "-f", "null", "-"], capture_output=True, text=True).stderr
    end = said[said.rindex("Summary:"):]
    return float(re.search(r"I:\s+(-?[\d.]+) LUFS", end)[1]), float(re.search(r"Peak:\s+(-?[\d.]+) dBFS", end)[1])


def main():
    out = pathlib.Path(sys.argv[1])
    (out / "Jingles").mkdir(parents=True, exist_ok=True)
    rows, missing = [], []
    for under, name in dict.fromkeys(names()):
        file, url = out / under / f"{name}.ogg", FROM + urllib.parse.quote(name.replace(" ", "_") + ".ogg", safe="()!'")
        try:
            if not file.exists():
                fetch(url, file)
        except (OSError, ValueError) as e:
            missing.append(f"{name}: {e}")
            continue
        loud, peak = loudness(file)
        gain = min(10 ** (((SHORT if under else LEVEL) - loud) / 20), 10 ** ((-1 - peak) / 20))        # never past full
        rows.append(f"{file.name}\t{gain:.3f}\t{url}\t{loud:.1f} LUFS, peak {peak:.1f}")
        print(rows[-1], flush=True)
    (out / "tracks.tsv").write_text("\n".join(rows) + "\n")
    print(f"{len(rows)} pieces, {len(missing)} missing", *missing, sep="\n")


main()
