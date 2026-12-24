"""python ears.py ASKS.json OUT.json : [{id, words, ask:[..questions answered 1 to 9..]}]; writes {id: {heard, wrong, seconds, marks:[..]}} from wavs in /w/io/out"""
import sys, json, re, os
os.environ['HF_HUB_ENABLE_HF_TRANSFER'] = '0'  # some images switch it on without having it, and the speaker check then fails
import numpy as np, torch, soundfile as sf, librosa
sys.path.insert(0, '/w/MOSS-Audio')
part, parts = (int(sys.argv[3]), int(sys.argv[4])) if len(sys.argv) > 4 else (0, 1)
import zlib
asks = [a for a in json.load(open(sys.argv[1])) if zlib.crc32(a['id'].rsplit('_', 1)[0].encode()) % parts == part]; outp = sys.argv[2] + (f'.{part}' if parts > 1 else ''); res = json.load(open(outp)) if os.path.exists(outp) else {}
if os.environ.get('FROM'):
    # the takes lie on the machine that made them
    import urllib.request, time, concurrent.futures as cf
    def fetch(i):
        p = f'/w/io/out/{i}.wav'
        if os.path.exists(p): return
        os.makedirs(os.path.dirname(p), exist_ok=True)
        for k in range(4):
            try:
                d = urllib.request.urlopen(urllib.request.Request(f"{os.environ['FROM']}/out/{i}.wav", headers={'X-T': os.environ['KEY'], 'User-Agent': 'curl/8'}), timeout=60).read(); open(f'{p}.{part}', 'wb').write(d); os.rename(f'{p}.{part}', p); return
            except Exception as e:
                if getattr(e, 'code', 0) == 404: return
                time.sleep(1 + k)
    with cf.ThreadPoolExecutor(24) as pool: list(pool.map(fetch, {a['id'] for a in asks} | {a['ref'].removeprefix('out/').removesuffix('.wav') for a in asks if a.get('ref')}))
    print('fetched', flush=True)
asks = [a for a in asks if a['id'] not in res and os.path.exists(f"/w/io/out/{a['id']}.wav")]
def wav(i, sr):
    x, r = sf.read(f'/w/io/out/{i}.wav', dtype='float32', always_2d=True); return librosa.resample(x.mean(1), orig_sr=r, target_sr=sr)
norm = lambda s: re.sub(r"[^a-z0-9 ]", '', s.lower().replace('-', ' ')).split()
def wer(a, b):
    a, b = norm(a), norm(b); d = np.arange(len(b) + 1)
    for i, x in enumerate(a, 1):
        p = d.copy(); d[0] = i
        for j, y in enumerate(b, 1): d[j] = min(p[j] + 1, d[j-1] + 1, p[j-1] + (x != y))
    return float(d[-1]) / max(1, len(a))
from transformers import WhisperForConditionalGeneration, WhisperProcessor
wp = WhisperProcessor.from_pretrained('/w/m/whisper'); wm = WhisperForConditionalGeneration.from_pretrained('/w/m/whisper', dtype=torch.float16).cuda().eval()
for k in range(0, len(asks), 32):
    b = asks[k:k+32]; xs = [wav(a['id'], 16000) for a in b]
    f = wp(xs, sampling_rate=16000, return_tensors='pt').input_features.cuda().half()
    with torch.no_grad(): t = wp.batch_decode(wm.generate(f, language='en', task='transcribe', max_new_tokens=100), skip_special_tokens=True)
    for a, x, s in zip(b, xs, t): res[a['id']] = dict(heard=s.strip(), wrong=round(wer(a['words'], s), 3), seconds=round(len(x) / 16000, 2), marks=[])
json.dump(res, open(outp, 'w')); print('words done', flush=True); del wm; torch.cuda.empty_cache()
if any(a.get('ref') for a in asks):
    # the same person as in the reference: 1 is the same recording, under about 0.3 somebody else
    from speechbrain.inference.speaker import EncoderClassifier
    e = EncoderClassifier.from_hparams('speechbrain/spkrec-ecapa-voxceleb', savedir='/w/m/ecapa', run_opts={'device': 'cuda'}); known = {}
    def face(i):
        with torch.no_grad(): return torch.nn.functional.normalize(e.encode_batch(torch.tensor(wav(i, 16000))[None].cuda())[0, 0], dim=0)
    for a in asks:
        if not a.get('ref'): continue
        r = a['ref'].removeprefix('out/').removesuffix('.wav')
        if r not in known: known[r] = face(r)
        res[a['id']]['same'] = round(float(face(a['id']) @ known[r]), 3)
    del e; torch.cuda.empty_cache(); print('people done', flush=True)
    json.dump(res, open(outp, 'w'))
if os.environ.get('CONTESTED'):
    low = {}
    for a in asks: k = a['id'].rsplit('_', 1)[0]; low[k] = min(low.get(k, 9), res[a['id']]['wrong'])
    good = [a for a in asks if res[a['id']]['wrong'] <= low[a['id'].rsplit('_', 1)[0]] + 0.001 and res[a['id']].get('same', 1) > 0.3]
    many = {}
    for a in good: k = a['id'].rsplit('_', 1)[0]; many[k] = many.get(k, 0) + 1
    asks = [a for a in good if many[a['id'].rsplit('_', 1)[0]] > 1]; print('contested', len(asks), flush=True)
if any(a.get('ask') for a in asks):
    from src.modeling_moss_audio import MossAudioModel
    from src.processing_moss_audio import MossAudioProcessor
    m = MossAudioModel.from_pretrained('/w/m/moss', trust_remote_code=True, dtype='auto', device_map='cuda:0').eval(); p = MossAudioProcessor.from_pretrained('/w/m/moss', trust_remote_code=True, enable_time_marker=True)
    dig = [p.tokenizer.encode(str(d))[-1] for d in range(1, 10)]
    for n, a in enumerate(asks):
        x = wav(a['id'], p.config.mel_sr)
        for q in a.get('ask', []):
            i = p(text=q, audios=[x], return_tensors='pt').to(m.device); i['audio_data'] = i['audio_data'].to(m.dtype); i['audio_input_mask'] = i['input_ids'] == p.audio_token_id
            with torch.no_grad():
                if q.endswith('digit.'):
                    g = m.generate(**i, max_new_tokens=1, do_sample=False, output_scores=True, return_dict_in_generate=True).scores[0][0].float()[dig]
                    res[a['id']]['marks'].append(round(float((torch.softmax(g, 0).cpu() * torch.arange(1, 10)).sum()), 2))
                else: res[a['id']]['marks'].append(p.decode(m.generate(**i, max_new_tokens=60, do_sample=False)[0, i['input_ids'].shape[1]:], skip_special_tokens=True))
        if n % 100 == 99: json.dump(res, open(outp, 'w')); print(n + 1, flush=True)
json.dump(res, open(outp, 'w')); print('finished', flush=True)
