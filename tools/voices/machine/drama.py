"""python drama.py JOBS.json [THREADS] : {id, text, ref, ref_text} -> /w/io/out/ID.wav, through the server on port 8000"""
import sys, json, os, urllib.request, concurrent.futures as cf
from pathlib import Path
jobs = json.load(open(sys.argv[1])); n = int(sys.argv[2]) if len(sys.argv) > 2 else 12
def one(j):
    out = Path('/w/io/out') / (j['id'] + '.wav')
    if out.exists(): return
    body = {'input': j['text'], 'temperature': j.get('temperature', 1.0), 'top_p': 0.9, 'max_new_tokens': 600, 'references': [{'audio_path': '/w/io/' + j['ref'], 'text': j['ref_text']}]}
    for k in range(3):
        try:
            q = urllib.request.Request('http://127.0.0.1:8000/v1/audio/speech', json.dumps(body).encode(), {'Content-Type': 'application/json'})
            d = urllib.request.urlopen(q, timeout=120).read(); out.parent.mkdir(parents=True, exist_ok=True); open(str(out) + '.tmp', 'wb').write(d); os.rename(str(out) + '.tmp', out); return
        except Exception as e: err = e
    print(j['id'], err, getattr(err, 'read', lambda: b'')()[:300], flush=True)
with cf.ThreadPoolExecutor(n) as p: list(p.map(one, jobs))
print('finished', flush=True)
