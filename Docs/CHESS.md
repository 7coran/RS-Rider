# Chess beside the ride

X opens the board on the right; the ride goes on and pedalling never counts for a move. Two buttons and OK, the mouse, or a voice do everything.

- **Rules and players**: `Rules/Chess/`, all our own. Eight people of Varrock (`Players.cs`), their lines in `Content/lines/chess.txt`. `Tests/Rules -- chess`, `chess ladder`, `chess manners`, `chess hurry`.
- **The board**: `Game/ChessTable.cs` with `ChessPuzzles.cs` and `ChessClock.cs`; it knows nothing of screens. Painted by `Game/Old/OldScreen.Chess*.cs`. Saved as `SAVE.chess`.
- **Puzzles**: `Content/chess/puzzles.txt`, 2,120 in the eleven kinds of `ChessDeeds.Kinds`, from the Lichess puzzle database (CC0, thank you, Lichess; taken from `Lichess/chess-puzzles` on Hugging Face). Never edit the file by hand: `python3 tools/chess/puzzles.py DATA WORK [Rules.Tests.dll]` picks them and has our own rules and search judge every one. `Puzzles.Pick` gives one a little easier than the rider: seven of ten should go well.
- **Aris's lessons**: ten quests with the steps `solve KIND n` and `beat PLAYER n` (`Content/quests/README.md`), done at the board while riding anywhere. `Rider chess-quests` rides them all.
- **Rewards**: `Rules/Chess/ChessDeeds.cs`. Each comes once, so nobody levels quicker at a board than on a bike; three puzzles a day pay a few coins. `Content/diary/chess.diary`, and the shelf (`OldScreen.ChessShelf.cs`).
- **Fast games**: 1, 2, 3 or 5 minutes. The clock waits while a fight, a question or a pause has the board, and while a move is being said. `Rider chess-clock`.
- **Hands-free** (Options, Game, Chess): a spoken move is made at once, the other one's are said aloud, the next puzzle or game begins by itself. The words are clips in `Content/sound/chess`, made by `tools/chess/aloud.py` with Kokoro-82M (Apache 2.0). `play.Chess.Talks` is true while one is heard: ears wait. All that can be said: `Docs/Voice.md`.
- **From elsewhere**: `play.Chess.StartPuzzles(kind)`, `Begin(player)` with `Minutes`, `Shut()`, `Turns(page)`, and `Wanted`, true from opening until it is shut.
- **Pictures and trial**: `Rider film-chess OUT`, `film-chess-clock`, `film-chess-quests`, `film-shelf`. They fail when a state is wrong.
