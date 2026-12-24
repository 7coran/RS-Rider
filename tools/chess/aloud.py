"""The words of the chessboard, one clip each, in Content/sound/chess: made on a CPU in a few minutes, joined to sentences by Game/ChessAloud.cs.

    python aloud.py make MODELS [WORD...]      writes the clips. MODELS holds model.onnx, tokenizer.json and bf_emma.bin
    python aloud.py measure                    loudness, length and silence of every clip; fails when one stands out
    python aloud.py hear DIR                   what a speech recogniser hears in the files of `Rider chess-aloud DIR` (pip install faster-whisper)

The voice is bf_emma of Kokoro-82M (hexgrad/Kokoro-82M, Apache 2.0): onnx/model.onnx of onnx-community/Kokoro-82M-v1.0-ONNX, its tokenizer.json and voices/bf_emma.bin, on Hugging Face. pip install onnxruntime numpy soundfile pyloudnorm; ffmpeg.
The words are written in the model's own sounds, so that nothing has to guess how "a4" is said.
"""
import pathlib, re, subprocess, sys
import numpy as np

HERE = pathlib.Path(__file__).resolve().parent
OUT = HERE.parent.parent / 'Content/sound/chess'
sys.path.insert(0, str(HERE.parent / 'voices'))

FILES = dict(a='ˈA', b='bˈiː', c='sˈiː', d='dˈiː', e='ˈiː', f='ˈɛf', g='ʤˈiː', h='ˈAʧ')
RANKS = {'1': 'wˈʌn', '2': 'tˈuː', '3': 'θɹˈiː', '4': 'fˈɔː', '5': 'fˈIv', '6': 'sˈɪks', '7': 'sˈɛvən', '8': 'ˈAt'}
WORDS = dict(
    pawn='pˈɔːn', knight='nˈIt', bishop='bˈɪʃəp', rook='ɹˈʊk', queen='kwˈiːn', king='kˈɪŋ', takes='tˈAks',
    castles_short='kˈɑːsəlz ʃˈɔːt', castles_long='kˈɑːsəlz lˈɒŋ', check='ʧˈɛk', checkmate='ʧˈɛkmˌAt', stalemate='stˈAlmˌAt', draw='ɪts ɐ dɹˈɔː',
    you_win='juː wˈɪn', you_lose='juː lˈuːz', time_up='tˈImz ˈʌp', ten_seconds='tˈɛn sˈɛkəndz', your_move='jɔː mˈuːv', you_white='juː plˈA wˈIt', you_black='juː plˈA blˈæk',
    white_moves='wˈIt tə mˈuːv', black_moves='blˈæk tə mˈuːv', correct='kəɹˈɛkt', try_again='tɹˈI əɡˈɛn', solved='sˈɒlvd', next_puzzle='nˈɛkst pˈʌzəl',
    did_you_say='dˈɪd juː sˈA', which_one='wˌɪʧ wˈʌn', give_up='ɡˈɪv ˈʌp ðɪs ɡˈAm',
    minutes_1='wˈʌn mˈɪnɪt', minutes_2='tˈuː mˈɪnɪts', minutes_3='θɹˈiː mˈɪnɪts', minutes_5='fˈIv mˈɪnɪts',
    mate1='mˈAt ɪn wˈʌn', mate2='mˈAt ɪn tˈuː', mate3='mˈAt ɪn θɹˈiː', hanging='sˈʌmθɪŋ ɪz fɹˈiː', fork='ɐ fˈɔːk', pin='ɐ pˈɪn', skewer='ɐ skjˈuːə', discovered='ɐ dɪskˈʌvəd ətˈæk',
    sacrifice='ɐ sˈækɹɪfˌIs', promotion='ɐ pɹəmˈQʃən', endgame='ði ˈɛndɡˌAm')
WORDS |= {'from_' + w: 'fɹɒm ' + s for w, s in (FILES | RANKS).items()} | {f + r: f'{a.replace("ˈ", "ˌ")} {b}' for f, a in FILES.items() for r, b in RANKS.items()}
WORDS['a8'] = 'ˈA ˈAt'        # with a weak a it is heard as "lay eight"
# said in the middle of a sentence, so they don't fall as an end does
GOES_ON = {'pawn', 'knight', 'bishop', 'rook', 'queen', 'king', 'takes'}
RATE, LOUD, PEAK = 24000, -19.0, 0.8


def model(folder, vocab):
    import onnxruntime
    o = onnxruntime.SessionOptions(); o.intra_op_num_threads = 2
    s = onnxruntime.InferenceSession(str(folder / 'model.onnx'), o, providers=['CPUExecutionProvider'])
    voice = np.fromfile(folder / 'bf_emma.bin', np.float32).reshape(-1, 1, 256)

    def say(sounds):
        ids = [0, *(vocab[c] for c in sounds), 0]
        return s.run(None, dict(input_ids=np.array([ids], np.int64), style=voice[len(ids) - 2], speed=np.array([1.12], np.float32)))[0][0]
    return say


def trim(x, sounds, before=0.015):
    """Without the silence round it, and without what this voice adds to a short word: a click after a vowel, a long breath after the k of "check", a murmur after "move"."""
    n, last = RATE // 200, sounds.rstrip('.,')[-1]
    level = np.sqrt(np.convolve(x * x, np.ones(n) / n, 'same')); top = level.max(); db = 20 * np.log10(level / top + 1e-6); on = np.flatnonzero(db > -33); a, b = on[0], on[-1]
    if last in 'ktp':
        # the closed lips or tongue, then the burst: 70 ms of it are enough
        low = b - int(RATE * 0.35); low = max(low, a) + int(np.argmin(db[max(low, a):b])); burst = low + int(np.argmax(db[low:b + 1] > db[low] + 10)); b = min(b, burst + int(RATE * 0.07))
    else:
        # the end is where the last loud stretch dies away for the first time
        loud = np.flatnonzero(db > -14)[-1]; quiet = np.flatnonzero(db[loud:] < (-24 if last == 'v' else -30)); b = min(b, loud + int(quiet[0])) if len(quiet) else b
    x = x[max(0, a - int(RATE * before)):min(len(x), b + int(RATE * 0.04))].copy(); i, o = RATE // 250, min(len(x), int(RATE * 0.04)); x[:i] *= np.linspace(0, 1, i); x[-o:] *= np.linspace(1, 0, o) ** 1.5
    return x


def make(folder, only):
    import json
    from finish import level
    vocab = json.loads((folder / 'tokenizer.json').read_text(encoding='utf-8'))['model']['vocab']
    say = model(folder, vocab); OUT.mkdir(parents=True, exist_ok=True)
    for word, sounds in WORDS.items():
        if only and word not in only:
            continue
        # each by itself: this voice hardly pauses between sentences, and a word cut out of one brings its neighbours along
        # and after "one" or a letter the full stop itself turns into a hiss
        spoken = sounds + (',' if word in GOES_ON else '' if sounds.endswith('ʌn') or word[:5] == 'from_' else '.'); x = level(trim(say(spoken), sounds), RATE)
        p = subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'f32le', '-ar', str(RATE), '-ac', '1', '-i', '-', '-map_metadata', '-1', '-fflags', '+bitexact', '-flags:a', '+bitexact', '-ar', '44100', '-c:a', 'libvorbis', '-q:a', '1',
                            str(OUT / f'chess-{word}.ogg')], input=x.astype('<f4').tobytes(), capture_output=True)
        if p.returncode:
            raise RuntimeError(p.stderr.decode())
    print(len(only or WORDS), 'made')


def measure():
    import pyloudnorm, soundfile as sf
    rows, wrong = [], 0
    for word in WORDS:
        x, rate = sf.read(OUT / f'chess-{word}.ogg'); y = np.tile(x, int(np.ceil(rate * 0.8 / len(x))) + 1) if len(x) < rate * 0.8 else x
        n = rate // 200; e = np.sqrt(np.convolve(x * x, np.ones(n) / n, 'same')); on = np.flatnonzero(e > e.max() * 10 ** (-35 / 20)); hole = np.diff(on).max() / rate if len(on) > 1 else 0
        r = (word, pyloudnorm.Meter(rate).integrated_loudness(y), np.abs(x).max(), len(x) / rate, on[0] / rate, (len(x) - on[-1]) / rate, hole); rows.append(r)
        bad = [t for t, b in dict(loud=abs(r[1] - LOUD) > 1.5, peak=r[2] > 0.95, long=not 0.12 < r[3] < 1.7, before=r[4] > 0.06, after=r[5] > 0.12, hole=hole > 0.2).items() if b]
        if bad:
            wrong += 1; print('WRONG', *bad, ' '.join(v if isinstance(v, str) else f'{v:.3f}' for v in r))
    n = np.array([r[1:] for r in rows])
    for i, name in enumerate(('LUFS', 'peak', 'seconds', 'silence before', 'silence after', 'longest hole')):
        print(f'{name:15} {n[:, i].min():8.3f} to {n[:, i].max():8.3f}, mean {n[:, i].mean():8.3f}')
    print(len(rows), 'clips,', sum(f.stat().st_size for f in OUT.glob('*.ogg')) // 1024, 'KB,', wrong, 'wrong'); return wrong


def hear(folder):
    from faster_whisper import WhisperModel
    ear = WhisperModel('small.en', device='cpu', compute_type='int8', cpu_threads=2)
    for f in sorted(pathlib.Path(folder).glob('*.wav')):
        x = np.frombuffer(subprocess.run(['ffmpeg', '-v', 'error', '-i', str(f), '-f', 'f32le', '-ac', '1', '-ar', '16000', '-'], capture_output=True, check=True).stdout, np.float32)
        said, _ = ear.transcribe(x, beam_size=5, initial_prompt='Chess moves, such as g4 or queen g5.')
        print(f'{f.stem:42} | {" ".join(s.text.strip() for s in said)}')


if __name__ == '__main__':
    what = sys.argv[1] if len(sys.argv) > 1 else ''
    if what == 'make': make(pathlib.Path(sys.argv[2]), sys.argv[3:])
    elif what == 'measure': sys.exit(1 if measure() else 0)
    elif what == 'hear': hear(sys.argv[2])
    else: print(__doc__)
