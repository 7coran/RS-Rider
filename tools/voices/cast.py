"""Who sounds how (cast/*.json) and how each line is said (acting/*.tsv), put together with what is in the quests now.

    python cast.py             what is missing, and which notes belong to lines that are gone
"""
import json, re
from lines import ROOT, everything, name

HERE = ROOT / 'tools/voices'
RIDER = ('You/m', 'You/f')
# passers-by share a few words for who they are, but not one voice
CROWD = {'Man': ('Man', 'Man/2', 'Man/3'), 'Woman': ('Woman', 'Woman/2', 'Woman/3'), 'Guard': ('Guard', 'Guard/2')}
GAPS = range(2, 32)


def cast():
    """{who: {voice, manner, sample, of}}: `of` is whose recorded sample is used."""
    d = {}
    for p in sorted((HERE / 'cast').glob('*.json')):
        d |= json.loads(p.read_text(encoding='utf-8'))
    for who, v in d.items():
        v['of'] = v.get('same', who)
    return {who: d[v['of']] | v for who, v in d.items()}


def acting():
    """{(who, says): (how, spoken)}, the first note for a line that is said twice."""
    d = {}
    for p in sorted((HERE / 'acting').glob('*.tsv')):
        for row in p.read_text(encoding='utf-8').splitlines():
            who, says, how, spoken = row.split('\t')
            d.setdefault((who, says), (how, spoken))
    return d


def silent(says):
    return not re.search(r'[A-Za-z]', says)


def clips():
    """Every clip the game may ask for: {file, voice, how, spoken, words, quest}."""
    people, notes = cast(), acting()
    out, turn = {}, {}
    for quest, said in everything().items():
        for who, says, _ in said:
            if silent(says) or (who, says) in turn:
                continue
            turn[who, says] = 1
            how, spoken = notes.get((who, says), (people.get(who, {}).get('manner', ''), re.sub(r'\{\w+\}', 'so many', says)))
            voices = RIDER if who == 'You' else (who,)
            if quest == 'passers' and who in CROWD:
                n = turn[who] = turn.get(who, -1) + 1
                voices = (CROWD[who][n % len(CROWD[who])],)
            for v in voices:
                hole = re.search(r'\{(gap|away)\}', spoken)
                for n in GAPS if hole else (0,):
                    s = spoken.replace(hole[0], str(n)) if hole else spoken
                    file = name(v if who == 'You' else who, says.replace(hole[0], str(n)) if hole else says)
                    out[file] = dict(file=file, voice=v, how=how, spoken=s, words=re.sub(r'\[[^\]]*\]|</?\w+>', '', s).strip(), quest=quest)
    return list(out.values())


if __name__ == '__main__':
    people, notes = cast(), acting()
    now = {(w, s) for f in everything().values() for w, s, _ in f}
    for w in sorted({w for w, _ in now} - people.keys() - {'You'}):
        print('nobody cast for', w)
    for w, s in sorted(now - notes.keys()):
        print('no note:', w, '|', s)
    for w, s in sorted(notes.keys() - now):
        print('no longer said:', w, '|', s)
    for (w, s), (how, spoken) in notes.items():
        bare = re.sub(r'\s+', ' ', re.sub(r'\[[^\]]*\]|</?\w+>', '', spoken)).strip().lower()
        if '{' not in s and bare != re.sub(r'\s+', ' ', s).lower():
            print('other words:', w, '|', s, '|', spoken)
    c = clips()
    print(len(c), 'clips,', sum(len(x['words']) for x in c), 'letters')
