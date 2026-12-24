# The voices

Every quest line, choice and passer-by's call is spoken by a voice model and shipped as a finished sound file. The words stay on screen.

- `lines.py` reads what is said from `Content/quests` and `Content/lines/passers.txt`. A clip's name is a sum of who says it and the words, so a changed line has no clip until it is made again, and is silent until then.
- `cast/*.json`: who sounds how. Voices are made up from a written description. Never clone, copy or train on a real person's recording, and never use Jagex's audio.
- `acting/<quest>.tsv`: how each line is said.
- `refs/*.ogg`: everybody's voice, made up once from `cast/` by Breeze TTS 2. All their lines are acted from this one sample by Drama 3 (Fish Audio), so a line added next year sounds like the same person. Never make a sample again unless the person is to sound different.
- `make.py` plans what is missing, picks the best take of each line and finishes it; `machine/` is what runs on a rented graphics card (about 4 takes a second on 48 GB). `listen.py QUEST OUT.mp3` puts a quest into one file.

## After changing the words of a quest

1. `python cast.py` lists lines without a note and notes without a line. Mend `acting/<quest>.tsv`.
2. `python make.py plan OUT`, run `machine/README.md` with it, `python make.py pick OUT` (twice: the first time it lists in `bring.txt` which takes to fetch).
3. `python make.py tidy` removes what nobody says any more. Commit `Content/sound/speech`. Clips of unchanged lines are never made or encoded again.

A line without a clip is no fault: it stays as long as it takes to read. `Tests/Rules` says how many there are.

## A voice (`cast/*.json`)

```
{"Horvik": {
  "voice": "sex, age, accent, pitch, texture, pace. What a microphone would hear, in 25 to 45 words",
  "manner": "how they talk when nothing special is going on, at most 12 words",
  "sample": "20 to 30 words this person might say, in their everyday mood; the voice is made from it",
  "why": "one line: what in RuneScape this rests on"
}}
```

## Acting (`acting/<quest>.tsv`)

Four columns with tabs between, one row for each line, in the order of the quest:

`who`, `says` (exactly as in the quest file), `how`, `spoken`

- `how`: a director's note for this one line, 6 to 18 words: feeling, energy, speed, what is held back, which word lands. Something an actor can do, not what the line means.
- `spoken`: the words as the voice should get them. Often the same as `says`. May add marks where they happen: `[sighs] [laughs] [chuckles] [scoffs] [gasps] [sniffs] [clears throat] [pause] [groans] [shouts]` and `<whisper>...</whisper>`. Sparingly: at most one mark in four lines. Keep CAPITALS for the stressed word. Never add, drop or change a word, with one exception: holes.
- Holes: a number like `{km}` can't be recorded. Write words that work without it ("You kept us going for THIS many minutes"), same joke, in the same length. For `{gap}` and `{away}` keep the hole: those are recorded for every number.

The comedy is dry and British. People believe every word they say. Underplay: the line is funny, the voice isn't trying to be. Give the few big lines room: real anger, real fear, real sadness where the story turns.
