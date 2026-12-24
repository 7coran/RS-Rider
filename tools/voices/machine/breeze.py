"""python breeze.py JOBS.json [BATCH] : {id, text, instruction?, ref?, ref_text?, cfg} -> /w/io/out/ID.wav, many at once"""
import sys, json, os, time, traceback
sys.path.insert(0, '/w/breeze-tts')
from pathlib import Path
import torch, soundfile as sf
from transformers import LogitsProcessorList
from breeze_infer import api
from breeze_infer.api import _checkpoint_head_weights, _swapped_weights, GeneratedTokenRepetitionPenaltyLogitsProcessor, REPETITION_PENALTY
from breeze_infer.batch import BatchDepthDecoder, eager_batch_modules
from breeze_infer.runtime import load_runtime, resolve_device, set_all_seeds, update_generation_config_for_breeze
from breeze_infer.templates import get_template, prepare_inputs, select_template_name

jobs = [j for j in json.load(open(sys.argv[1])) if not os.path.exists(f"/w/io/out/{j['id']}.wav")]
size = int(sys.argv[2]) if len(sys.argv) > 2 else 64
tok, model, codec = load_runtime(Path('/w/m/breeze'), device=resolve_device(), attn_implementation='eager')
update_generation_config_for_breeze(model)
heads, depth = _checkpoint_head_weights(model), BatchDepthDecoder(model, max_batch_size=128)

def ask(j):
    r = {'id': j['id'], 'text': j['text'], 'speaker': 'S0'}
    if j.get('instruction'): r['instruction'] = j['instruction']
    if j.get('ref'): r['ref_audio_path'], r['ref_text'] = '/w/io/' + j['ref'], j['ref_text']
    return r

# lines of one length together: a batch lasts as long as its longest
jobs.sort(key=lambda j: len(j['text']))
for k in range(0, len(jobs), size):
    b = jobs[k:k + size]; t = time.time()
    try:
        rs = [ask(j) for j in b]; cfg = b[0].get('cfg', 4.0); set_all_seeds(1000 + k)
        inp = prepare_inputs(tok, codec, model, rs, get_template(select_template_name(rs[0])), guidance_scale=cfg, guidance_scale_ref=None, guidance_scale_ins=None)
        with eager_batch_modules(model):
            depth.prepare(len(b)); set_all_seeds(1000 + k)
            with torch.inference_mode(), _swapped_weights(heads), depth.bound(model):
                audio = model.generate(**inp, output_audio=True, audio_tokenizer=codec, logits_processor=LogitsProcessorList([GeneratedTokenRepetitionPenaltyLogitsProcessor(REPETITION_PENALTY)]), max_new_tokens=300)
        for j, a in zip(b, audio):
            out = Path('/w/io/out') / (j['id'] + '.wav'); out.parent.mkdir(parents=True, exist_ok=True)
            sf.write(str(out), a.detach().float().cpu().numpy().reshape(-1), 24000, 'PCM_16')
        print(k + len(b), len(jobs), f'{time.time() - t:.0f} s', flush=True)
    except Exception: traceback.print_exc()
print('finished', flush=True)
