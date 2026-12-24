# Everything into /w: models, and two environments (vb: Breeze and the judges, vd: Drama). About ten minutes.
export UV_HTTP_TIMEOUT=600
set -x
export HF_HUB_ENABLE_HF_TRANSFER=0
mkdir -p /w/m && cd /w
which uv || pip install -q uv; (apt-get update -qq; apt-get install -y -qq ffmpeg libsndfile1 sox) > /w/apt.log 2>&1 &
dl(){ uvx --from huggingface_hub hf download $1 --local-dir /w/m/$2 > /w/dl_$2.log 2>&1; echo $? > /w/dl_$2.done; }
dl fishaudio/drama-3 drama &
dl BreezeBlue/Breeze-TTS-2 breeze &
dl OpenMOSS-Team/MOSS-Audio-8B-Instruct moss &
dl openai/whisper-large-v3-turbo whisper &
( git clone -q --depth 1 https://github.com/breezeblue-ai/breeze-tts.git; uv venv -q -p 3.12 /w/vb; . /w/vb/bin/activate; uv pip install -r breeze-tts/requirements.txt soundfile accelerate tiktoken einops scipy tqdm packaging librosa speechbrain; echo done $? ) > /w/vb.log 2>&1 &
echo 'protobuf>=6.33.5' > ov.txt
( uv venv -q -p 3.12 /w/vd; . /w/vd/bin/activate; uv pip install --prerelease=allow --override ov.txt "sglang-omni[fishaudio]==0.3.0" ninja; echo done $? ) > /w/vd.log 2>&1 &
git clone -q --depth 1 https://github.com/OpenMOSS/MOSS-Audio.git &
wait
