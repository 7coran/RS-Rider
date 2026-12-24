using Rider.Voice;

namespace Rider.Game;

/// <summary>The quick menu by voice: a game can be named at once, without opening anything; whatever else is on the menu by its number.</summary>
public sealed partial class Spoken
{
    static readonly string[] s_games = ["game worth", "game wheel", "game truth", "game sort"];
    static Command[] Jumps => [new("jump", "games and more, by number", "jump in", "quick menu"), new("back to it", "to the ride you left", "back to the ride", "back to my ride"), new("game worth", "a short game", "worth more"), new("game wheel", "a short game", "stop the wheel"), new("game truth", "a short game", "true or false"), new("game sort", "a short game", "sorting game"),
        new("puzzle", "a chess puzzle", "chess puzzle")];
    static readonly Phrase[] s_more = [new("7", "seven", "number seven"), new("8", "eight", "number eight"), new("9", "nine", "number nine")];
    /// <summary>What of it makes sense now.</summary>
    IEnumerable<Phrase> JumpsNow() { var j = _play.Jump; return !j.Automatic ? [] : [.. Jumps.Where(c => c.Id != "back to it" || j.Returns || j.Shown).Select(c => c.Phrase), .. j.Shown ? s_numbers.Concat(s_more).Take(j.Rows.Length) : []]; }
    bool Jumped(string id)
    {
        var j = _play.Jump; j.Hears(Control.Voice);
        if (int.TryParse(id, out int n)) { if (!j.Shown || n > j.Rows.Length) return false; Says(j.Rows[n - 1].Name); j.Take(n - 1); return true; }
        if (id == "jump") { if (!j.Open()) return false; Says("Say a number", false, 4); Ears.Attend(8); return true; }
        if (id == "back to it") { if (!(j.Shown || j.Returns)) return false; Says("Back to the ride"); if (j.Shown) { j.Close(); if (!j.Returns) return true; } return j.Button(); }
        if (id == "puzzle") { if (!j.Free) return false; Says("Chess puzzle"); j.Close(); _play.Chess.StartPuzzles(); return true; }
        if (Array.IndexOf(s_games, id) is >= 0 and var game) { if (!j.Open()) return false; Says(SideGames.About[game].Name); j.Take(Array.FindIndex(j.Rows, r => r.Name == SideGames.About[game].Name)); return true; }
        return false;
    }
}
