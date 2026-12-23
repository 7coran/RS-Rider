# On the rented machine

An NVIDIA card with 48 GB, 200 GB of disk, Ubuntu, Python 3.12 through `uv`. Everything lives in `/w`; what goes in and out lies in `/w/io`. No accounts, no tokens: all models are public.

1. `setup.sh` downloads the models and makes three Python environments: Breeze TTS 2 (makes up voices), Drama 3 (acts), the judges (Whisper for the words, MOSS-Audio for the acting, ECAPA for whether it is still the same person).
2. New people only: `breeze.py REFS.json 0 1` makes four candidates for a voice from its description in `cast/`; the best goes into `../refs`.
3. `serve.sh`, then `drama.py jobs.json 48`.
4. Stop the server, `ears.py asks.json marks.json`.
5. Bring `out/` and `marks.json` back and run `make.py pick`.
