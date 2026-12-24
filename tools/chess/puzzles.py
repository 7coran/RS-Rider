"""Picks the puzzles of the board from Lichess's own: python tools/chess/puzzles.py DATA WORK [checker]

DATA is a folder with the three .parquet files of https://huggingface.co/datasets/Lichess/chess-puzzles (CC0, public domain); WORK keeps what is in between.
Checker is the built Tests/Rules (a .dll). Needs pyarrow and chess. The first run reads the data, has the game's own rules and search judge about twice as many as are needed, and writes
Content/chess/puzzles.txt; a verdict that is in WORK already is not asked for again.

What is taken: much played and well liked ones that show one idea only, one per game, at most four moves for the rider, each move sayable with a piece and a square,
no pawn taken in passing at once (nobody saw it jump) and no other piece than a queen from a pawn. As many of each kind, spread over the ratings, twice as thick below 1200 and more so below 800,
where fewer plays and votes will do.
"""
import collections, subprocess, sys
from pathlib import Path
import chess
import pyarrow.parquet as pq

SPARE = 1.6                                 # how many are judged for one that is needed
EACH = collections.defaultdict(lambda: 180, mate1=300, mate2=200)       # of a kind; mates in one are what a beginner lives on
KINDS = {"mate1": {"mateIn1"}, "hanging": {"hangingPiece"}, "fork": {"fork"}, "pin": {"pin"}, "skewer": {"skewer"}, "discovered": {"discoveredAttack", "discoveredCheck", "doubleCheck"},
         "sacrifice": {"sacrifice"}, "mate2": {"mateIn2"}, "promotion": {"promotion"}, "endgame": {"endgame"}, "mate3": {"mateIn3"}}
OUT = Path(__file__).resolve().parents[2] / "Content/chess/puzzles.txt"

def kind_of(themes):
    has = [k for k, t in KINDS.items() if t & themes and k != "endgame"]
    if any(t.startswith("mateIn") for t in themes): has = [k for k in has if k.startswith("mate")]
    elif not has and "endgame" in themes: has = ["endgame"]
    return has[0] if len(has) == 1 else None

def ready(row, kind):
    """The line for our file, after the move that comes before the puzzle; None when it isn't one to say aloud."""
    b = chess.Board(row["FEN"]); words = row["Moves"].split(); b.push_uci(words[0]); fen = b.fen(en_passant="legal"); arrives = False
    for i, w in enumerate(words[1:]):
        m = chess.Move.from_uci(w)
        if i % 2 == 0:
            man = b.piece_type_at(m.from_square)
            if i == 0 and (b.is_en_passant(m) or kind == "hanging" and not b.is_capture(m)): return None
            if m.promotion not in (None, chess.QUEEN): return None
            arrives |= m.promotion is not None
            if man not in (chess.PAWN, chess.KING) and any(o.to_square == m.to_square and o.from_square != m.from_square and b.piece_type_at(o.from_square) == man for o in b.legal_moves): return None
        b.push(m)
    if kind == "promotion" and not arrives: return None
    return f"{row['PuzzleId']} {kind} {row['Rating']} | {fen} | {' '.join(words[1:])}"

def shares(have, want):
    """How many from each hundred of ratings: round and round, those below 1200 twice, those below 800 four times (there are few of them, and beginners need them), until there are enough or nothing is left."""
    take = collections.Counter(); left = dict(have)
    while sum(take.values()) < want and any(left.values()):
        for b in sorted(left):
            for _ in range(4 if b < 8 else 2 if b < 12 else 1):
                if left[b] and sum(take.values()) < want: left[b] -= 1; take[b] += 1
    return take

def candidates(data):
    found = collections.defaultdict(list); names = ["PuzzleId", "GameId", "FEN", "Moves", "Rating", "RatingDeviation", "Popularity", "NbPlays", "Themes"]
    for file in sorted(data.glob("*.parquet")):
        for batch in pq.ParquetFile(file).iter_batches(200000, columns=names):
            c = batch.to_pydict()
            for i, (rating, off, liked, played, moves) in enumerate(zip(c["Rating"], c["RatingDeviation"], c["Popularity"], c["NbPlays"], c["Moves"])):
                easy = rating < 750; odd = off > (95 if easy else 85) or liked < (80 if easy else 88) or played < (300 if easy else 800)
                if odd or not 400 <= rating < 2350 or moves.count(" ") > 7: continue
                if kind := kind_of(set(c["Themes"][i])): found[kind, rating // 100].append({n: c[n][i] for n in names})
    games = set(); lines = {}
    for kind in KINDS:
        have = {b: len(found[kind, b]) for b in range(4, 24)}
        for b, n in shares(have, int(EACH[kind] * SPARE)).items():
            # the best liked first, among them the most played; a little more than its share where there are plenty
            for row in sorted(found[kind, b], key=lambda r: (-r["Popularity"], -r["NbPlays"], r["PuzzleId"])):
                if n == 0: break
                game = row["GameId"].split("/")[0].split("#")[0]
                if game in games or not (line := ready(row, kind)): continue
                games.add(game); lines[row["PuzzleId"]] = line; n -= 1
    return lines

def main(data, work, checker):
    work.mkdir(parents=True, exist_ok=True); asked, said = work / "asked.txt", work / "said.txt"
    if not asked.exists(): asked.write_text("\n".join(candidates(data).values()) + "\n")
    lines = {l.split()[0]: l for l in asked.read_text().splitlines()}
    told = dict(l.split(" ", 1) for l in said.read_text().splitlines() if " " in l) if said.exists() else {}
    if rest := [l for i, l in lines.items() if i not in told]:
        (work / "rest.txt").write_text("\n".join(rest) + "\n")
        with said.open("a") as f: subprocess.run(["dotnet", str(checker), "chess", "puzzles", str(work / "rest.txt")], stdout=f, check=True)
        told = dict(l.split(" ", 1) for l in said.read_text().splitlines() if " " in l)
    good = collections.defaultdict(list)
    for i, l in lines.items():
        if told.get(i) == "ok": _, kind, rating = l.split("|")[0].split(); good[kind, int(rating) // 100].append(l)
    out = []
    for kind in KINDS:
        take = shares({b: len(good[kind, b]) for b in range(4, 24)}, EACH[kind]); out += [l for b, n in take.items() for l in good[kind, b][:n]]
        print(f"{kind:<11}{sum(take.values()):4}  " + " ".join(f"{take[b]:3}" for b in range(4, 24)))
    out.sort(key=lambda l: (int(l.split()[2]), l)); OUT.parent.mkdir(exist_ok=True)
    OUT.write_text("# Chess puzzles from the Lichess puzzle database (https://database.lichess.org, https://huggingface.co/datasets/Lichess/chess-puzzles), CC0 1.0, public domain. Thank you, Lichess.\n"
                   "# Picked and checked by tools/chess/puzzles.py: never edit by hand. id kind rating | position, the rider moves | moves, the rider's first. An id is https://lichess.org/training/ID.\n" + "\n".join(out) + "\n")
    print(len(out), "puzzles of", len(lines), "judged,", sum(1 for v in told.values() if v != "ok"), "refused")

if __name__ == "__main__": main(Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3]) if len(sys.argv) > 3 else None)
