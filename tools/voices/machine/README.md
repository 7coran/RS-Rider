# On the rented machine

An NVIDIA card with 48 GB, 200 GB of disk, Ubuntu, Python 3.12 through `uv`. Everything lives in `/w`; what goes in and out lies in `/w/io`. No accounts, no tokens: all models are public.

1. `setup.sh` downloads the models and makes two Python environments: Breeze TTS 2 (makes up voices), Drama 3 (acts), the judges (Whisper for the words, MOSS-Audio for the acting, ECAPA for whether it is still the same person).
2. New people only: `breeze.py REFS.json 64` makes four candidates for a voice from its description in `cast/`; the best goes into `../refs`.
3. `serve.sh`, then `drama.py jobs.json 24`.
4. Stop the server, `ln -s /w/io/refs /w/io/out/refs`, `ears.py asks.json marks.json`.
5. Bring `out/` and `marks.json` back and run `make.py pick`.

Traps: some rented cards don't start (`cudaGetDeviceCount ... 802`): try `python3 -c "import ctypes;print(ctypes.CDLL('libcuda.so.1').cuInit(0))"` first, 0 is good. A second card for `ears.py` (`FROM`, `KEY`: takes are fetched from the first) lets judging run beside the acting.

After `ears.py` see that every take in `marks.json` has `same`: if it stopped half way (its log says why), delete `marks.json` before running it again, because takes with an entry are left out.
