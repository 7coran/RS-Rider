using System.Diagnostics;

namespace Rider.Game.Old;

/// <summary>The album with the photos and the replays, the bar under a replay, and the small picture that says a photo was taken.</summary>
sealed partial class OldScreen
{
    public const string AlbumSheet = "album", ReplaySheet = "replay";
    /// <summary>Photos and replays, or null where there are none, or no more.</summary>
    public Photos? Photos;
    Photo? _shot; int _shots; string? _gone; double _goneAt;

    [Section("Picture", 40, "Photos")]
    void PhotoOptions(int x)
    {
        Tick(x, "Photos take themselves", $"A boss beaten, a race finished, a quest done, a level gained. At most one every {Photos.Apart / 60:0} minutes.", _wants.PhotosAlone, () => _wants.PhotosAlone = !_wants.PhotosAlone);
        Go(x, "Photo album", "Your photos, and the replays that were kept.", "", Tint.White, "Open", () => { bool from = Pane == Pane.Options; OpenSheet(AlbumSheet); _fromAll = from; }, Photos != null);
        string[] told = ["P takes a photo, without any of this on it.", "I shows the last half minute again.", "Races and boss fights keep their own replay.", $"The newest {Album.Reels} replays stay.", "The camera that watches you jog is never in them."];
        D.Sunk(x, _ay + 6, AllW - 208, told.Length * 28 + 14); for (int i = 0; i < told.Length; i++) D.Text(D.Plain, told[i], x + 12, _ay + 12 + i * 28, i < 2 ? Tint.White : 0xD8D0B0, true, 2); _ay += told.Length * 28 + 20;
        if (Photos != null) Go(x, "The folder", Photos.Album.Pictures, "", Tint.White, "Show", () => Folder1(Photos.Album.Pictures));
    }
    static void Folder1(string folder) { try { Directory.CreateDirectory(folder); Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); } catch (Exception e) { Sapien.Core.Log.Warn("The folder couldn't be shown: " + e.Message); } }

    /// <summary>Asks once more: the first press only turns the button red.</summary>
    void Twice(string file, Action does) { if (_gone == file && _clock - _goneAt < 6) { _gone = null; does(); } else (_gone, _goneAt) = (file, _clock); }
    bool Unsure(string file) => _gone == file && _clock - _goneAt < 6;
    static string Then(DateTime t) => t.Date == DateTime.Today ? t.ToString("'today' H:mm") : t.ToString("d MMM H:mm", System.Globalization.CultureInfo.InvariantCulture);
    static string Fits(Face f, string s, int wide) { if (f.Wide(s) <= wide) return s; while (s.Length > 1 && f.Wide(s + "...") > wide) s = s[..^1]; return s.TrimEnd() + "..."; }
    void Button(int x, int y, int w, string text, Action does, bool may = true, bool lit = false, string? what = null)
    {
        bool on = may && D.Place(x, y, w, 36, new Option(what ?? text, "", does)); if (lit) Knob(x, y, w, 36, true); else D.Raised(x, y, w, 36, on); D.Middle(D.Plain, text, x, y + 5, w, !may ? Tint.Grey : on || lit ? Tint.White : Tint.Orange, true, 2);
    }

    [Sheet(AlbumSheet)]
    void AlbumPage(int x, int y)
    {
        if (Photos is not { } all) { Sheet2(x, y, "Photos and replays"); D.Middle(D.Plain, "The album is shut. It opens with the next start.", x, y + 220, AllW, Tint.White, true, 2); Cross(x, y); return; }
        var album = all.Album; var photos = album.Photos; int foot = y + AllH - 46; if (_shot is { } old && photos.All(p => p.File != old.File)) _shot = null;
        if (_shot is { } shot)
        {
            const int w = 704, h = 390; int at = 0; while (photos[at].File != shot.File) at++; Sheet2(x, y, Fits(D.Bold, $"{shot.Words}, {Then(shot.When)}", 390)); int px = x + (AllW - w) / 2, py = y + 52; D.Sunk(px - 2, py - 2, w + 4, h + 4);
            if (album.Large(shot, w, h) is { } large) C.Show(large, px, py); else D.Middle(D.Plain, "Reading...", px, py + h / 2 - 12, w, Tint.Grey, true, 2);
            Button(x + 14, foot, 150, "Back", () => { _shot = null; D.Forget(); }); Button(x + 254, foot, 180, "Newer", () => _shot = photos[at - 1], at > 0); Button(x + 444, foot, 180, "Older", () => _shot = photos[at + 1], at + 1 < photos.Count);
            Button(x + AllW - 164, foot, 150, Unsure(shot.File) ? "Sure?" : "Delete", () => Twice(shot.File, () => { _shot = at + 1 < photos.Count ? photos[at + 1] : at > 0 ? photos[at - 1] : null; album.Delete(shot); }), true, Unsure(shot.File)); Cross(x, y); return;
        }
        const int tw = Album.ThumbW, th = Album.ThumbH, row = 3, page = 9; int left = x + 14, top = y + 52, wide = row * (tw + 8) - 8; Sheet2(x, y, "Photos and replays"); _shots = Math.Clamp(_shots, 0, Math.Max(0, (photos.Count - 1) / page));
        for (int i = 0; i < page && _shots * page + i < photos.Count; i++)
        {
            var p = photos[_shots * page + i]; int px = left + i % row * (tw + 8), py = top + i / row * (th + 25); bool on = D.Place(px, py, tw, th + 21, new Option("Look at", p.Words, () => { _shot = p; D.Forget(); }));
            C.Fill(px, py, tw, th, 0x1A1712); if (album.Thumb(p) is { } small) C.Show(small, px, py); C.Edge(px, py, tw, th, on ? Tint.Yellow : 0x0E0E0C); D.Text(D.Plain, Fits(D.Plain, p.Words, tw - 4), px + 2, py + th + 3, on ? Tint.White : Tint.Orange);
        }
        if (photos.Count == 0) { D.Sunk(left, top, wide, 3 * (th + 25) - 6); D.Middle(D.Plain, "No photos yet.", left, top + 140, wide, Tint.White, true, 2); D.Middle(D.Plain, "P takes one. Good moments take their own.", left, top + 172, wide, 0xD8D0B0, true, 2); }
        else { int pages = (photos.Count - 1) / page + 1; Button(left, foot, 130, "Newer", () => _shots--, _shots > 0); Button(left + wide - 130, foot, 130, "Older", () => _shots++, _shots + 1 < pages); D.Middle(D.Plain, photos.Count == 1 ? "One photo" : $"{photos.Count} photos", left, foot + 5, wide, 0xD8D0B0, true, 2); }

        int rx = left + wide + 12, rw = x + AllW - 14 - rx; bool rides = First is not { Open: true }; var reels = album.Kept; D.Sunk(rx, top, rw, foot + 36 - top); D.Text(D.Bold, "Replays", rx + 10, top + 4, Tint.Orange, true, 2); int line = 38, room = (foot + 30 - top - 34) / line; _reel = Math.Clamp(_reel, 0, Math.Max(0, reels.Count - 1) / Math.Max(1, room - 1));
        int step = reels.Count > room ? room - 1 : room;
        for (int i = 0; i < step && _reel * step + i < reels.Count; i++)
        {
            var r = reels[_reel * step + i]; int ry = top + 34 + i * line; bool here = rides && all.May, on = D.Place(rx + 4, ry, rw - 62, line - 2, new Option(here ? "Watch" : "Only while you ride", r.Title, () => { if (here) all.Watch(r); })); if (on) C.Fill(rx + 4, ry, rw - 62, line - 2, Tint.White, 24);
            D.Text(D.Bold, Fits(D.Bold, r.Title, rw - 72), rx + 10, ry + 2, here ? Tint.White : 0xB8B0A0); D.Text(D.Plain, $"{Then(r.When)}, {r.Seconds:0} s", rx + 10, ry + 18, 0xD8D0B0);
            bool sure = Unsure(r.File), off = D.Place(rx + rw - 56, ry + 5, 50, line - 12, new Option(sure ? "Delete for good" : "Delete", r.Title, () => Twice(r.File, () => album.Delete(r)))); Knob(rx + rw - 56, ry + 5, 50, line - 12, sure); D.Middle(D.Plain, sure ? "Sure?" : "Delete", rx + rw - 56, ry + 10, 50, off || sure ? Tint.White : Tint.Orange);
        }
        if (step < room) { int ry = top + 34 + step * line; if (D.Place(rx + 4, ry, rw - 8, line - 6, new Option("More", "replays", () => _reel = (_reel + 1) * step < reels.Count ? _reel + 1 : 0))) C.Fill(rx + 4, ry, rw - 8, line - 6, Tint.White, 24); D.Middle(D.Plain, "More replays", rx, ry + 9, rw, Tint.Yellow); }
        if (reels.Count == 0) { D.Middle(D.Plain, "None kept yet.", rx, top + 140, rw, Tint.White, true, 2); D.Wrapped(D.Plain, "Races and boss fights keep one. While you ride, I shows the last half minute.", rx + 16, top + 176, rw - 32, 0xD8D0B0, true, true); }
        if (album.Trouble is { } bad) D.Text(D.Plain, Fits(D.Plain, bad, AllW - 40), x + 20, y + 40, 0xFF6040); Cross(x, y);
    }
    int _reel;
    /// <summary>For pictures: one photo open in the album, or none; painted anew with the next frame.</summary>
    public Photo? Looked => _shot;
    public void Look1(Photo? p) { _shot = p; _painted = -1; }

    /// <summary>What lies under a replay, and nothing else of the interface does: what it is, how far it has come, and six buttons that bars and keys go through.</summary>
    [Sheet(ReplaySheet)]
    void ReplayBar(int _, int __)
    {
        if (Photos?.Now is not { } r) return; int[] wide = [124, 124, 124, 176, 112, 118]; int w = wide.Sum() + 5 * 6 + 24, x = (W - w) / 2, h = 98, y = Tall - h - 14; D.Cover(x, y, w, h); D.Framed(x, y, w, h);
        double long_ = r.Take.Length; string time = $"{r.At:0} of {long_:0} s", on = $"You ride on: {P.Speed * 3.6f:0} km/h"; int right = x + w - 14; D.Right(D.Plain, on, right, y + 9, 0xD8D0B0, true, 1); D.Right(D.Plain, time, right, y + 24, Tint.White, true, 1);
        D.Text(D.Bold, Fits(D.Bold, "Replay: " + r.Title, (w - 170) / 2), x + 14, y + 9, Tint.Orange, true, 2); D.Bar(x + 14, y + 40, w - 28, 8, long_ > 0 ? (float)(r.At / long_) : 0, 0xE0A020, 0x23201B);
        bool over = r.At >= long_; int bx = x + 12, by = y + 53, i = 0; void One(string text, Action does, bool may = true, string? what = null) { Button(bx, by, wide[i], text, does, may, false, what); bx += wide[i++] + 6; }
        One(over ? "Again" : r.Paused ? "Play" : "Pause", Photos.Pause); One(r.Pace switch { > 0.75f => "Slower", > 0.4f => "Half", _ => "Quarter" }, Photos.Slower, true, "Slower"); One("Restart", Photos.Again); One(r.Lens is { } l ? $"Eye: {Low(l.ToString())}" : "Eye: changes", Photos.Next, true, "Next camera"); One(r.Kept ? "Kept" : "Keep", Photos.Keep, !r.Kept); One("Leave", Photos.Stop);
    }

    /// <summary>For four seconds after a photo was taken: the photo, small.</summary>
    void PhotoSign()
    {
        if (Photos?.Newest is not var (photo, ago) || ago > 4 || Photos.Album.Thumb(photo) is not { } small) return; int w = small.W + 12, h = small.H + 30, x = W - w - 8, y = Below(x + w / 2, 196, h); Box(x, y, w, h); C.Show(small, x + 6, y + 6); D.Middle(D.Plain, "Photo taken", x, y + small.H + 9, w, Tint.White);
    }
}
