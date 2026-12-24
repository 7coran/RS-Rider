using System.Numerics;
using Rider.Rules;
using Sapien.Engine;
using SDL;

namespace Rider.Game
{
/// <summary>What the view shows instead of the ride: a second of a take, from there.</summary>
/// <param name="Wide">Degrees from top to bottom.</param><param name="Dt">Seconds the take went on since the last picture, 0 while it stands.</param><param name="Cut">Nothing glides or smears from the picture before.</param>
readonly record struct Showing(Take Take, double At, Fact Fact, Aim3 Aim, float Dt, bool Cut);

/// <summary>The replay that is on.</summary>
sealed class Replay { public required Take Take; public double At; public bool Paused, Kept; public float Pace = 1; /// <summary>Null: the director chooses.</summary>
    public Lens? Lens; public Lens Now; public string Title => Take.Title != "" ? Take.Title : "The last half minute"; }

/// <summary>Taking pictures and watching again, for somebody whose hands are on the bars. It looks at what happens in the game and changes nothing there.</summary>
/// <param name="snap">Asks for the next picture without the interface; false while the last one is on its way.</param><param name="tells">A short line for the player.</param>
sealed class Photos(Play play, Old.Wants wants, Album album, Taker taker, Cameras cameras, Func<Action<byte[], int, int>, bool> snap, Action<string> tells)
{
    /// <summary>Minutes between two photos that take themselves.</summary>
    public const double Apart = 5 * 60; const double Lately = 30;
    public Album Album => album; double _clock, _last = -Apart; volatile Tuple<Photo?, double>? _newest; int _said;

    // ---- photos
    /// <summary>The newest photo of this ride and the seconds since it came, for the corner of the screen.</summary>
    public (Photo Photo, double Ago)? Newest => _newest is { Item1: { } p } n ? (p, _clock - n.Item2) : null;
    public bool Shoot(string words) { var when = DateTime.Now; double at = _clock; return snap((pixels, w, h) => { try { _newest = new(album.Save(pixels, w, h, words, when), at); } catch (Exception e) { Sapien.Core.Log.Warn("A photo couldn't be written: " + e.Message); _newest = new(null, at); } }); }
    /// <summary>The key.</summary>
    public void Shoot() { if (!Shoot(Now is { } r ? r.Title : play.Game.Fight is { } f ? f.Foe.Name : play.Routes is { Now: RouteRide.Stage.On, Track: { } t } ? t.Route.Name : "On the road")) tells("One photo at a time."); }

    // what is about to be photographed or kept, and when: a moment after it happened there is more to see
    (string Words, double At)? _shoots; (string Kind, string Title, double Seconds, double At)? _keeps; double _fell, _began; Foe? _foe; object? _finish, _quest, _grown; bool _met;
    /// <summary>Once a frame while somebody rides.</summary>
    public void Step(float dt)
    {
        _clock += dt; var p = play; var fight = p.Game.Fight;
        if (_newest is { Item1: null }) { _newest = null; tells("The photo couldn't be written. Is the disk full?"); }
        if (!_met) (_met, _fell, _finish, _quest, _grown) = (true, p.FellAt, p.Routes.Last, p.Finished, p.Grown);
        if (fight != null) { if (_foe == null) _began = _clock; _foe = fight.Foe; }
        else if (_foe is { } foe)
        {
            _foe = null; bool won = p.FellAt != _fell; _fell = p.FellAt; if (foe.Boss) { if (won) _shoots = ($"{foe.Name} beaten", _clock + 1.2); _keeps = ("fight", won ? $"{foe.Name} beaten" : $"{foe.Name} won", _clock - _began + 5, _clock + 2.8); }
        }
        if (!ReferenceEquals(p.Routes.Last, _finish)) { _finish = p.Routes.Last; if (p.Routes.Last is { Table.Count: > 0 } r) { string words = $"{r.Track.Route.Name}, {Place(r.Place)}"; _shoots = (words, _clock + 0.5); _keeps = ("race", words, Taker.Keeps, _clock + 2.5); } }
        if (!ReferenceEquals(p.Finished, _quest)) { _quest = p.Finished; if (p.Finished is { } q) _shoots ??= ("Quest done, " + q.Name, _clock + 0.6); }
        if (!ReferenceEquals(p.Grown, _grown)) { _grown = p.Grown; if (p.Grown is { } g) _shoots ??= ($"{g.Skill} level {g.Level}", _clock + 0.6); }
        if (_shoots is { } s && _clock > s.At) { _shoots = null; if (wants.PhotosAlone && Now == null && _clock - _last > Apart && Shoot(s.Words)) _last = _clock; }
        if (_keeps is { } k && _clock > k.At) { _keeps = null; if (taker.Last(k.Seconds) is { } t) { (t.Kind, t.Title) = (k.Kind, k.Title); album.Keep(t); } }
        // the ride calls: whoever is fought, hunted or asked something wants to see the road
        if (Now != null && Calls) { Stop(); tells("The replay stopped: the ride needs you."); }
        if (_opened is { } o) { _opened = null; if (o.Item1 is { } t && taker.Knows(t)) Watch(t, true); else tells(o.Item1 == null ? "That replay is damaged. It's gone from the list." : "That replay was ridden in another world."); }
    }
    static string Place(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    // ---- replays
    public Replay? Now { get; private set; } bool _cut; double _lens; volatile Tuple<Take?>? _opened;
    /// <summary>Opens the replay's own bar, and shuts it.</summary>
    public Action Opens = () => { }, Shuts = () => { };
    bool Calls => play.Game.Doing is Doing.Fighting or Doing.Hunted or Doing.Hunting || play.Choices.Length > 0 || play.Said != null || play.Routes is { Now: RouteRide.Stage.On, Race: not null };
    /// <summary>Nothing is on that a rider has to look at.</summary>
    public bool May => !Calls;
    /// <summary>The last half minute, straight from memory.</summary>
    public bool Watch() { if (Now != null) { Stop(); return true; } if (!May) { tells("No replays in a fight, a race or a talk."); return false; } if (taker.Last(Lately) is not { } t) { tells("Ride a little first. There's nothing to watch yet."); return false; } Watch(t, false); return true; }
    public void Watch(Reel r) { if (!May) tells("No replays in a fight, a race or a talk."); else album.Open(r, t => _opened = new(t)); }
    void Watch(Take t, bool kept) { Now = new() { Take = t, Kept = kept }; _cut = true; _lens = -1; Opens(); }
    /// <summary>Back to the ride, as it is by now.</summary>
    public void Stop() { if (Now == null) return; Now = null; Shuts(); }
    public void Pause() { if (Now is not { } r) return; if (r.At >= r.Take.Length) { (r.At, r.Paused, _cut) = (0, false, true); return; } r.Paused = !r.Paused; }
    public void Slower() { if (Now is { } r) r.Pace = r.Pace > 0.75f ? 0.5f : r.Pace > 0.4f ? 0.25f : 1; }
    public void Again() { if (Now is { } r) (r.At, r.Paused, _cut) = (0, false, true); }
    public void Next() { if (Now is not { } r) return; r.Lens = r.Lens is not { } l ? Lens.Behind : (int)l + 1 < Cameras.All.Length ? l + 1 : null; _cut = true; }
    public void Keep() { if (Now is not { Kept: false } r) return; r.Kept = true; if (r.Take.Title == "") (r.Take.Kind, r.Take.Title) = ("moment", $"{r.Take.When:HH:mm} on the road"); album.Keep(r.Take); tells("Kept. It's in the album."); }
    /// <summary>Once a frame, before the stage: what to show instead of the ride, or null.</summary>
    public Showing? Frame(float dt)
    {
        if (Now is not { } r) return null; float on = r.Paused ? 0 : dt * r.Pace; r.At = Math.Min(r.At + on, r.Take.Length); if (r.At >= r.Take.Length) r.Paused = true;
        double turn = Math.Floor(r.At / Cameras.Cuts); var lens = r.Lens ?? (turn != _lens ? cameras.Cut(r.Take, r.At) : r.Now); bool cut = _cut || lens != r.Now || lens == Lens.Roadside && turn != _lens; (_lens, r.Now, _cut) = (turn, lens, false);
        return new(r.Take, r.At, r.Take.At(r.At), cameras.From(lens, r.Take, r.At, out _), on, cut);
    }
    /// <summary>What was said, or pressed: "photo", "album", "replay", "next camera". True when it did something.</summary>
    public bool Say(string what)
    {
        switch (what) { case "photo": Shoot(); return true; case "replay": return Watch(); case "album": Album1(); return true; case "next camera": if (Now == null) return false; Next(); return true; default: return false; }
    }
    public Action Album1 = () => { };
}

/// <summary>Photos and replays in the running game: the keys, and the hooks into the picture.</summary>
sealed class PhotosExtra : Extra
{
    Photos? _photos;
    public override IEnumerable<Shortcut> Keys =>
    [
        new(SDL_Scancode.SDL_SCANCODE_P, "P", "take a photo", () => _photos?.Shoot()),
        new(SDL_Scancode.SDL_SCANCODE_I, "I", "instant replay", () => _photos?.Watch()),
        new(SDL_Scancode.SDL_SCANCODE_U, "U", "photo album", () => _photos?.Album1()),
    ];
    protected override void Opened() => _photos = S.View.Photographs(new(Album.Folder(S.Home), S.Home), S.Wants);
    public override void Frame(float dt)
    {
        // a part that failed is asked nothing more: the picture has to be the ride's again
        try { if (S.Rides) { if (_photos!.Now != null && !S.Screen.SheetOpen(Old.OldScreen.ReplaySheet)) _photos.Stop(); _photos.Step(dt); } else _photos!.Stop(); } catch { S.View.Leave(); throw; }
    }
    public override void Rode() { _photos?.Stop(); S.View.Taker?.Forget(); }
    public override void Close() => _photos?.Album.Dispose();
}

sealed partial class View
{
    /// <summary>Notes the ride down, once somebody asked for it; and says what is shown in its place.</summary>
    public Taker? Taker { get; private set; } Photos? _photos; Snap? _snap; bool _replays;
    public Photos Photographs(Album album, Old.Wants wants)
    {
        Taker = new(_scene, _town?.Folk, _moves, (_boxFrom, 1100)) { World = _play.Roads.Name }; _snap = new(_gpu, _renderer.Over!); var photos = new Photos(_play, wants, album, Taker, new(_land.Free, _land.Height), _snap.Take, s => _play.Put(s));
        photos.Opens = () => { if (!_screen.SheetOpen(Old.OldScreen.ReplaySheet)) _screen.OpenSheet(Old.OldScreen.ReplaySheet); }; photos.Shuts = () => { if (_screen.SheetOpen(Old.OldScreen.ReplaySheet)) _screen.OpenSheet(Old.OldScreen.ReplaySheet); }; photos.Album1 = () => _screen.OpenSheet(Old.OldScreen.AlbumSheet);
        _screen.Photos = photos; _play.Pictures = photos.Say; return _photos = photos;
    }
    /// <summary>Photos and replays failed: the ride alone from now on.</summary>
    public void Leave() { _photos = null; _screen.Photos = null; if (_screen.SheetOpen(Old.OldScreen.ReplaySheet)) _screen.OpenSheet(Old.OldScreen.ReplaySheet); }

    /// <summary>After everything of a frame was placed. A fault here costs the photos and never the ride.</summary>
    void Notes(float dt)
    {
        if (_photos == null || _poses || _begin is { Open: true }) return; var p = _play; var r = p.Riding;
        try { Taker!.Note(dt, new(0, r.At, Vector3.Normalize(r.Ahead), p.Speed, At ?? Daytime.Now(p), p.Game.Fight is { } f && p.FoeAt < 13 ? _foeAt : null, p.Game.Fight is { } g ? Folk.Tall(g.Foe.Id) : 0)); } catch (Exception e) { Sapien.Core.Log.Fail("Photos stopped: " + e); Leave(); }
    }
    /// <summary>A replay in place of the ride, which goes on underneath. False: the ride is to be shown.</summary>
    bool Replays(float dt, IShow? to, out Timing? drawn)
    {
        drawn = null; Showing? shows = null; try { shows = _photos?.Frame(dt); if (shows is { } t) Taker!.Put(t.Take, t.At); } catch (Exception e) { shows = null; Sapien.Core.Log.Fail("A replay stopped: " + e); Leave(); }
        if (shows is not { } s) { if (_replays) { _replays = false; Taker!.Clear(); Cut(); } return false; }
        _replays = true; var p = _play; var r = p.Riding; var ahead = s.Fact.Ahead; if (_things != null) _things.Eye = s.Aim.Eye; _placed?.Frame(); _town?.Folk.Stage(s.Aim.Eye, s.Dt);
        // the ears stay with the ride
        (_at, _look) = (r.At - r.Ahead * 5 + Vector3.UnitY * 3, r.At);
        var camera = _eye = Renderer.Camera(s.Aim.Eye, s.Aim.Look - s.Aim.Eye, s.Aim.Wide, 0.15f, (float)p.Time, Vector3.UnitY); if (s.Cut) { _cut = true; _renderer.Cut(); }
        _hours.Sky = p.Sky; _hours.Frame(s.Fact.Hour, s.Fact.Rider, ahead, dt, _cut); _cut = false; _way.Effects = _town != null && _falling.Fall(_renderer.Sparks, p.Sky, s.Aim.Eye, s.Aim.Look - s.Aim.Eye, p.Time, _hours.Gleam, _top ??= _town.Top);
        _renderer.MustSee = _town != null ? (s.Fact.Rider + Vector3.UnitY * 1.2f, 1f) : default; _screen.Foe = null; _screen.Frame(camera, dt, Hand); Hand = new() { At = Hand.At, Down = Hand.Down }; _stage.Frame(dt, (int)Renderer.Width, (int)Renderer.Height);
        drawn = Dry ? null : _renderer.Draw(camera, _way, to); return true;
    }
}
}

namespace Rider.Game.Old
{
    public sealed partial class Wants
    {
        /// <summary>Photos take themselves at the good moments.</summary>
        public bool PhotosAlone { get; set; } = true;
    }
}
