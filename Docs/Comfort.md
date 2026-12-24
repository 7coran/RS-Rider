# Comfort

Options, Comfort: colours for eyes that mix some up, high contrast, a large push bar, and the coach, a voice (and words) for whoever rides too hard to read. All of it is off until somebody wants it. "Camera sway" stands there too: how much the view leans and pulls, full until somebody turns it down.

- Paint with plain colours as ever: `Game/Old/Eyes.cs` translates them. A new colour that means something (good, bad, too much) goes into the sets of `Game/SightTrial.cs`; `Rider sight` then measures whether everybody can tell it apart. Never let a colour be the only sign: the push bar says everything in words and arrows too.
- `Game/Coach.cs` reads the same `Play.Need` as the push bar and decides when to speak; the lines are in `Content/lines/coach.txt`, the clips under the same names in `Content/sound/speech`. `Rider coach [-tell]` rides with it and counts how much it talks.
- Look at it: `Rider film-push OUT`, and with `-sight 1`, `-sight 2`, `-contrast`, `-large` any film.
