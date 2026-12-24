# Commands by voice

The folder `Voice` understands short spoken commands on this computer; what they do in the game is `Game/Spoken.cs`.

```
/tmp/run/t/Rider voice [OUT -grey -ui 0,1,2]       every command as if it had been heard, taking back and saying no; with OUT, pictures at the three sizes
```

- Sound from the microphone is never stored and never sent. It is off at every start unless the rider chose otherwise, opens only after a yes, closes on the first page, and a red dot shows it.
- The speech recognition (Kroko.ai) is not part of the game: `Voice/Fetched.cs` gets it from its makers after the yes, once. Never put it into the repository or a release.
- Tried on recordings only, not yet by somebody who rides.
- `Game/SpokenExtra.cs` has the keys (H, and Period for a presentation clicker), the tones and the microphone; `Game/Pause.cs` standing still; `Game/Called.cs` a side called out long before the fork; `Game/Old/OldScreen.Voice.cs` the options, both windows and the sign.
- Another command: a line in `Spoken.All`, when it can be said in `Phrases`, what it does in `Do`. Another way to play takes the steering words over with `Others` and `OthersDo`.
- Chess, the moves (`Game/Spoken.Chess.cs`): while the board is there, only moves that are legal can be said, in many ways ("knight to eff three", "take the pawn", "castle", "gee one to eff three"). The move is marked on the board and named; it is made three seconds later or after "yes", and "no" stops it. What was only half heard waits for a yes. When the words fit two to four moves the sign numbers them.
- Chess, everything else (`Game/Spoken.ChessTable.cs`): "play chess" or "chess puzzles" from the road; then "puzzles", "puzzles, forks", "hint", "show me", "skip", "next", "play Gunthor", "play Gunthor three minutes", "three minutes", "again", "take back", "I resign", "whose move", "say it again", "how much time", "back to the game", "show the menu", "close". "What can I say" lays the list on the board. A game that has begun is given up only after a yes. Only what makes sense at that moment is offered.
- Hands-free (Options, Game, Chess): a clearly heard move is made at once, questions and hints are said aloud, and while it is the rider's move no name is needed. Else the name isn't needed for ten seconds after the other one has moved. Whoever chose "By button" always presses.
- While `play.Chess.Talks`, and a quarter of a second longer, `Ears.Deaf` turns what comes in into silence, so that the game doesn't hear its own moves. A question's time stands still meanwhile.
- `Rider voice` and `Tests/Voice` belong to `tools/check.sh`.
