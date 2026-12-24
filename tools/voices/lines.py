"""Every line somebody says, from Content/quests and Content/lines/passers.txt. Used by the other scripts here.

    python lines.py            how much there is, and who says it
"""
import collections, pathlib, re

ROOT = pathlib.Path(__file__).resolve().parents[2]
COND = re.compile(r'^\[([^\]]*)\]\s*')
SAID = re.compile(r'^([^:]{1,30}): (.+)$')


def name(who, says):
    """The clip's file name: the same sum as Rider.Rules.Speech.Name. Ends in a letter, since the sound engine takes a last digit for a take."""
    h = 14695981039346656037
    for b in f'{who}|{says}'.encode():
        h = (h ^ b) * 1099511628211 % 2**64
    return f'{h:016x}v'


def quest(path):
    """(who, says, the step or choice it belongs to) in the order of the file."""
    step = ''
    for raw in path.read_text(encoding='utf-8').split('\n'):
        s = raw.strip()
        if not s or s[0] == '#':
            continue
        if raw[0] != ' ':
            step = s
        elif s[0] == '?':
            # what the rider picks is said aloud too
            yield 'You', s[1:].split('->')[0].strip(), step
        elif s[0] != '+':
            m = SAID.match(COND.sub('', s))
            if m:
                yield m[1], m[2].strip(), step


def passers():
    place = ''
    for raw in (ROOT / 'Content/lines/passers.txt').read_text(encoding='utf-8').split('\n'):
        s = raw.strip()
        if s.startswith('#'):
            place = s
        elif s and (m := SAID.match(COND.sub('', s))):
            yield m[1], m[2].strip(), place


def everything():
    """{file: [(who, says, where)]}"""
    d = {p.stem: list(quest(p)) for p in sorted((ROOT / 'Content/quests').glob('*.quest'))}
    d['passers'] = list(passers())
    return d


if __name__ == '__main__':
    all_ = [l for f in everything().values() for l in f]
    n = collections.Counter(w for w, _, _ in all_)
    print(len(all_), 'lines,', len(set((w, s) for w, s, _ in all_)), 'different,', sum(len(s) for _, s, _ in all_), 'letters')
    print(', '.join(f'{w} {k}' for w, k in n.most_common()))
