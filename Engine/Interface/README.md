# Interface

Everything drawn flat over the world: bars, windows, names over heads. No drawing code here; `Draw/Flats.cs` puts it on the card.

- `Look/` how it looks: style sheets (`Skin.css` holds every colour and font, so another look is one file), pictures, fonts. Layout and look never stand in code.
- `Look/Steel/`: a skin, worn over the ordinary look with `Sapien game ... -hud steel`. `NAME.css` there is read instead of the ordinary sheet, `NAME.more.css` after it. "Cut steel" is a candidate for the fight view, not chosen: no plates, slanted bars (`lean: 20deg`, our own property), carved signs (`Signs.png`, made by `Blender/ui/signs.py`) on panes of steel (`Panes.png`, parts by name: `Panes#t72_o_lit`). Where it is built differently, `Art.Steel` says so; its bar is `SteelBar`, the ordinary one `ActionBar`. Pictures of both: `Sapien interface OUT -only live_fight,live_steel`. Sources of signs and typefaces: `CREDITS.md`.
- `Look/Line/`: the plainest skin that still tells everything, `-hud line`. One typeface (Inter), white words and thin lines, no frames, no painted pictures; red is danger, amber a blow that can be stopped. Health, mana, rounds and keys stand in one low place (`LineBar`); five seconds after the last hit, shot or spell all of it fades but a dot (`PlayScreens.Calm`). A find is named under the thing itself. Thin signs come from `Blender/ui/line_signs.py` (`Glyphs.png`); a skill without one shows its initials. `Art.Line` marks what is built differently. Pictures: `Sapien interface OUT -only live_line,live_find`. `-hud bare` shows less still, `-hud none` nothing.
- `Element`, `Label` (`Element.cs`), `Ui.cs` (box, text, window, plate, button, key, coins): what a screen is made of. `Stage.Screen(order, sheets)` makes one; the first sheet names are the files in `Look/`.
- `Touch.cs`: press, drag, drop, slide and turn the wheel over elements. `Hands` is what the mouse and keys did.
- `Sheets`, `Look`, `Flex`, `Motion`, `Words`, `Fonts`, `Painter`: reading the sheets, layout (flexbox), transitions, letters (HarfBuzz and stb, drawn at their exact size), and the list of flat pictures that comes out (`Flat.cs`).
- `Screens/`: the game's screens. A screen takes plain values, knows nothing of the game, and only touches an element when its value changed. `Game/PlayScreens.cs` feeds the ones that are always there, `Game/Windows.cs` opens the others, one at a time: `Loot/` (I or B, fed by `OwnLoot`), `Book/` (K, `Game/OwnBook.cs`), `Map/` (M, `Game/OwnMap.cs`), `Menu/` (Esc; what is set there is kept by `Game/OwnChoices.cs`).  `People/` (making and choosing a character) come before the game and are fed by whoever signs a player in. While one is open the pointer is free and nothing is cast. `Game/Keys.cs` holds the keys of the bar; a key the game takes for something else belongs in its list `Taken`.
- `Screens/Map/`: a level's chart is `Look/Maps/LEVEL.json`, written from its plan by `Blender/mapkit/chart.py`, never by hand. `MapMesh` turns it into shapes, `Draw/MapPainter.cs` draws them under the interface, only when something moved. Styles a chart may name stand in `MapTheme`.

See a window in the running game without one: `Sapien game OUT -headless -data DATA -moments 1 -open gear|raid|locker|book|map|menu|settings`.
Making and choosing a character: `Sapien interface OUT -only people`.

A new screen: make its elements once, give them classes, write a sheet, then only `Ui.Say`, `Ui.On` and `Set` while the game runs. Never add or remove elements every frame.

`sh check.sh` runs `Tests/Interface`: 28 recorded screens must land where a web browser puts them (`-tell NAME` lists what is off), and a frame may take no memory. Pictures of those screens: `Sapien interface OUT [-only NAME] [-back PICTURE] [-bench]`.

The sheets are read as a browser would, for the parts the screens use. Not there: `backdrop-filter`, grid, inline boxes, animations with key frames.
