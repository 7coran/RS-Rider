"""From the words to the finished clips in Content/sound/speech. Only what has no clip yet is made; the models run on a machine with a big graphics card (machine/README.md).

    python make.py plan OUT [--quest NAME] [--takes 3] [--round 0] [--only FILE]   writes jobs.json, asks.json and refs/
    python make.py pick OUT...                                          takes the best take of every line and finishes it
    python make.py tidy                                                 removes the clips of lines that nobody says any more

OUT holds jobs.json, asks.json, marks*.json (from machine/ears.py) and out/c/*.wav (from machine/drama.py).
"""
import argparse, collections, json, pathlib, re, subprocess
import cast
from lines import ROOT

SPEECH = ROOT / 'Content/sound/speech'
COACH = ROOT / 'Content/lines/coach.txt'
CAPS = re.compile(r"\b[A-Z][A-Z']*[A-Z]\b(?: (?:[A-Z][A-Z']*[A-Z]|I)\b)*")
SPELT = ('DJ', 'TV', 'OK')


def slug(who):
    return re.sub(r'\W+', '_', who).strip('_')


def clips():
    """The quests' clips and the riding coach's."""
    out = cast.clips()
    for l in COACH.read_text(encoding='utf-8').splitlines() if COACH.exists() else ():
        if l and l[0] != '#':
            file, how, words = l.split('\t')
            out.append(dict(file=file, voice='Coach', how=how + ', brief, close to the microphone', spoken=words, words=words, quest='coach'))
    return out


def reference(voice, people):
    of = people[voice]['of']
    return f'refs/{slug(of)}.wav', people[of]['sample']


def script(how, spoken):
    """A line the way Drama 3 wants it: the note in square brackets, stressed words marked and not in capitals, sentences beginning big."""
    def small(w):
        return w if w == 'I' or w in SPELT else 'I' + w[1:].lower() if w.startswith("I'") else w.lower()
    s = CAPS.sub(lambda m: m[0] if m[0] in SPELT else '<emphasis>' + ' '.join(map(small, m[0].split())) + '</emphasis>', spoken)
    out, begin, tag = [], True, False
    for c in s:
        if c in '[<':
            tag = True
        if not tag and c.isalpha():
            c, begin = c.upper() if begin else c, False
        elif not tag and c in '.!?':
            begin = True
        if c in ']>':
            tag = False
        out.append(c)
    return f"[{how.rstrip('.')}] {''.join(out)}"


def question(c):
    return (f'An actor was given this line: "{c["words"]}" and this direction: "{c["how"]}" Listen to the recording. How well is the line acted, with the feeling and timing the direction asks for? '
            '1 is flat or wrong, 9 is a performance you would put in a film. Answer with a single digit.')


def plan(a):
    people, jobs, asks = cast.cast(), [], []
    only = set(pathlib.Path(a.only).read_text().split()) if a.only else None
    want = [c for c in clips() if (c['file'] in only if only is not None else not (SPEECH / (c['file'] + '.ogg')).exists()) and (not a.quest or c['quest'] == a.quest)]
    for c in want:
        ref, said = reference(c['voice'], people)
        for k in range(a.takes):
            i = f"c/{c['file']}_{a.round}{k}"
            jobs.append(dict(id=i, text=script(c['how'], c['spoken']), ref=ref, ref_text=said))
            asks.append(dict(id=i, words=c['words'], ref=ref, ask=[question(c)]))
    out = pathlib.Path(a.out[0]); out.mkdir(parents=True, exist_ok=True)
    (out / 'jobs.json').write_text(json.dumps(jobs)); (out / 'asks.json').write_text(json.dumps(asks))
    # what the machine needs: everybody's own recorded sample, as waves
    (out / 'refs').mkdir(exist_ok=True)
    for ref in sorted({j['ref'] for j in jobs}):
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', str(cast.HERE / 'refs' / (pathlib.Path(ref).stem + '.ogg')), str(out / ref)], check=True)
    print(len(want), 'clips,', len(jobs), 'takes')


def worth(c, m, best_wrong):
    """How good a take is. Words first, then whether it is still the same person, then the acting."""
    letters, n = len(c['words']), m['seconds']
    v = m['marks'][0] / 9 if m['marks'] else 0.85
    v += 0.8 * min(m.get('same', 0.5), 0.75) - 2.5 * (m['wrong'] - best_wrong)
    # a run-on or a swallowed line
    v -= max(0, n - letters / 8 - 3) * 0.3 + max(0, letters / 24 - n) * 1.0
    if c['quest'] == 'coach':
        v -= max(0, n - 1.3) * 1.5
    return v


def pick(a):
    from finish import finish
    from concurrent.futures import ThreadPoolExecutor
    takes = collections.defaultdict(list)
    for o in map(pathlib.Path, a.out):
        for i, m in [m for p in sorted(o.glob('marks*.json*')) for m in json.loads(p.read_text()).items()]:
            f, k = i.removeprefix('c/').rsplit('_', 1)
            takes[f].append((m, o / 'out/c' / f'{f}_{k}.wav'))
    SPEECH.mkdir(parents=True, exist_ok=True)
    weak, work = [], []
    for c in clips():
        t = takes.get(c['file'])
        if not t:
            continue
        low = min(m['wrong'] for m, _ in t)
        m, wav = max(t, key=lambda x: worth(c, x[0], low))
        work.append((wav, SPEECH / (c['file'] + '.ogg')))
        # short lines are too little to know a person by
        if m['wrong'] > 0.25 or m.get('same', 1) < (0.3 if m['seconds'] > 1.8 else 0.2):
            weak.append((worth(c, m, 0), c, m))
    lack = [w for w, _ in work if not w.exists()]
    if lack:
        # only the chosen takes have to come back from the machine
        (pathlib.Path(a.out[0]) / 'bring.txt').write_text('\n'.join('/'.join(w.parts[-3:]) for w in lack))
        print(len(lack), 'chosen takes are not here yet, listed in bring.txt')
        return
    # a clip whose take is still the best is left as it is
    out = pathlib.Path(a.out[0])
    done = out / 'done.json'
    before = json.loads(done.read_text()) if done.exists() else {}
    new = [(w, o) for w, o in work if before.get(o.stem) != str(w) or not o.exists()]
    with ThreadPoolExecutor(4) as p:
        list(p.map(lambda w: finish(*w), new))
    done.write_text(json.dumps(before | {o.stem: str(w) for w, o in new}))
    print(len(work), 'clips,', len(new), 'made now,', len(weak), 'weak')
    (out / 'weak.txt').write_text('\n'.join(c['file'] for _, c, _ in weak))
    for v, c, m in sorted(weak, key=lambda w: w[0]):
        print(f"{v:5.2f} wrong {m['wrong']:.2f} same {m.get('same')} {m['seconds']} s  {c['voice']}: {c['words']}  | {m['heard']}")


def tidy(_):
    keep = {c['file'] + '.ogg' for c in clips()}
    gone = [p for p in SPEECH.glob('*.ogg') if p.name not in keep]
    for p in gone:
        p.unlink()
    print(len(gone), 'removed,', len(list(SPEECH.glob('*.ogg'))), 'left,', sum(1 for f in keep if not (SPEECH / f).exists()), 'missing')


if __name__ == '__main__':
    p = argparse.ArgumentParser()
    p.add_argument('what', choices=('plan', 'pick', 'tidy')); p.add_argument('out', nargs='*'); p.add_argument('--quest'); p.add_argument('--takes', type=int, default=3); p.add_argument('--round', type=int, default=0); p.add_argument('--only')
    a = p.parse_args()
    {'plan': plan, 'pick': pick, 'tidy': tidy}[a.what](a)
