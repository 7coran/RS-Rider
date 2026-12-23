"""python breeze.py JOBS.json PART PARTS : {id, text, instruction?, ref?, ref_text?, seed, cfg} -> /w/io/out/ID.wav"""
import sys, json, os, traceback
sys.path.insert(0, '/w/breeze-tts')
from pathlib import Path
import soundfile as sf
from breeze_infer.runtime import load_runtime, resolve_device, set_all_seeds, update_generation_config_for_breeze
from breeze_infer.templates import get_template, prepare_inputs, select_template_name
from models.fast_streaming import FastBreezeStreamingRuntime, FastStreamingConfig
jobs = json.load(open(sys.argv[1])); part, parts = int(sys.argv[2]), int(sys.argv[3])
tok, model, codec = load_runtime(Path('/w/m/breeze'), device=resolve_device(), attn_implementation='eager')
update_generation_config_for_breeze(model)
rt = FastBreezeStreamingRuntime(model, codec, FastStreamingConfig(max_new_tokens=600, max_seq_len=2048, fast_all=None, fast_text_encoder=False, fast_backbone_prefill=False,
    fast_backbone_decode=False, fast_depth_decoder=False, fast_codec=False, repetition_penalty=1.1), tokenizer=tok)
for j in jobs[part::parts]:
    out = Path('/w/io/out') / (j['id'] + '.wav')
    if out.exists(): continue
    try:
        r = {'id': j['id'], 'text': j['text'], 'speaker': 'S0'}
        if j.get('instruction'): r['instruction'] = j['instruction']
        if j.get('ref'): r['ref_audio_path'], r['ref_text'] = '/w/io/' + j['ref'], j['ref_text']
        set_all_seeds(j['seed'])
        inp = prepare_inputs(tok, codec, model, [r], get_template(select_template_name(r)), guidance_scale=j.get('cfg', 4.0), guidance_scale_ref=None, guidance_scale_ins=None)
        out.parent.mkdir(parents=True, exist_ok=True); tmp = str(out) + '.tmp'
        with sf.SoundFile(tmp, 'w', rt.sample_rate, 1, 'PCM_16', format='WAV') as f:
            for c in rt.iter_audio_chunks(inp, request_id=j['id'], seed=j['seed']): f.write(c.audio)
        os.rename(tmp, out)
    except Exception: traceback.print_exc()
print('finished', part, flush=True)
