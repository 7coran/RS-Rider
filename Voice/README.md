# Commands by voice

Understands a few dozen short commands, or the moves of a chess game, on this computer. It knows nothing of the game: `Ears` is given what can be said at this moment (`Phrases`) and tells what was said (`TryHear`).
What the commands do is `Game/Spoken.cs`, and [Docs/Voice.md](../Docs/Voice.md) tells how to add one.

**What happens to the sound.** It stays in memory for a few seconds and is gone: no file, no network, no account. The network is used once, before anything is heard, to fetch the nets. The microphone is opened by `Listen` only, which the game calls after the player's yes, and shut by `Stop`.

## How it works

| File | What it does |
|---|---|
| `SdlMicrophone.cs` | the computer's own microphone, 16000 samples a second |
| `Sound.cs` | sound into 80 bands, a hundred times a second |
| `Fetched.cs` | gets the nets once, after the player's yes |
| `Net.cs` | Kroko, a net for spoken English that works while somebody still speaks. One thread |
| `Words.cs`, `Search.cs` | how well the sound fits each thing that can be said now, against what the net would write if it were free. Something else that was said fits the free one better, and so it isn't taken |
| `Mind.cs` | the name "Hey Rider", then the command: how close it has to fit, by how much it has to beat the next best |
| `Work.cs` | all of it on a thread of its own |

- A command counts only after the name, or for a few seconds after `Attend` (a key, a clicker, a question of the game).
- `Phrase.Guess` hands over what was heard weakly but fits nothing else that is possible, with `Sure` below `Ears.Clear`. Only for what is shown first and done after a yes: the moves of a chess game.
- The net hears in pieces of 1.3 seconds. After speech it looks ahead at what it has so far, so an answer comes about 0.6 seconds after the last word.

## Measured

Made-up voices (68 speakers), mixed with recorded breathing, trainers, fans and music; the recordings and how they were mixed are in the project's files. Ten minutes a scene, about 47 calls, recordings it wasn't tuned on. A real rider has never tried it.

| | understood | something else understood |
|---|---|---|
| quiet room | 83 % | 2 % |
| trainer and fan | 72 % | 0 % |
| trainer, fan and music | 69 % | 4 % |
| trainer, fan, and hard breathing over the words | 52 % | 2 % |
| all of it, as loud as the voice | 13 % | 2 % |
| chess, trainer and fan | 80 %, four in ten of them after a "yes" | 0 % |
| chess without the name, the words round the moves, quiet room | 88 % | 2 % |
| the same, trainer | 83 % | 1 % |
| chess, hard breathing too | 52 % | 7 %, all of them asked about first |

- Chatter that isn't meant for the game (talk, meetings, television, readings, beside a trainer), waiting for the name: no false command in 2 hours and 20 minutes. With the ears open for chess all the time, the name not needed: in 40 minutes of television and meetings one move was half heard, which is asked about, and none was made. (An earlier "nothing in 20 minutes" didn't count: open ears went deaf after the first sentence, mended on 24 December.)
- Words that aren't commands, right after the name: 10 of 237 taken for one.
- About 5 % of one processor core while it waits, 12 % while somebody speaks or it attends, 15 to 25 % with the ears open at a chessboard; 0.6 seconds to answer.

## Tests

```
dotnet run -c Release --project Tests/Voice                                        45 seconds of made-up voices beside a made-up trainer, and the microphone opened and shut
dotnet run -c Release --project Tests/Voice -- hear FILE.wav... -to DIR [-asked] [-chess | -list FILE]   what the ears make of recordings (16000 a second, one channel)
```

## Models

They aren't in the repository and must not get there or into a release: `Fetched.cs` gets them after the player's yes from the page of [Kroko ASR](https://huggingface.co/Banafo/Kroko-ASR), one fixed edition (27 March 2025) with its sums, 71 MB, into the game's own folder (`RS Rider/Voice`).
Those files are "free for non-commercial use" there, with nothing said about passing them on. The newer community files on the same page are CC BY-SA and could be shipped, but beside a trainer they understood 26 commands in 100 where these understood 68, at far more work.
Tried and left: a small keyword net (11 % right beside a trainer), Zipformer 20M, Moonshine tiny, Whisper base (good in a quiet room, three times the work), NeMo's small one, and cleaning the sound first (made all of them worse).
