using System.Diagnostics;
using Sapien.Abilities;
using Sapien.Accounts;

namespace Sapien.Game;

/// <summary>
/// <c>Sapien desk [-join ADDRESS | -signin URL -as NAME] -keep DIR WISH...</c>: what the character screens do, without a picture. Wishes one after another:
/// <c>make:NAME:redorc_m:7,0,0,0,0,0,0:hair_topknot</c>, <c>rename:OLD:NEW</c>, <c>delete:NAME</c>, <c>back:NAME</c>, <c>free:NAME</c>; the list at the end. For tests and for looking after one's own world.
/// </summary>
static class DeskRun
{
    public static int Run(string[] args)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var clock = Stopwatch.StartNew();
        using var lobby = new Lobby(new Who(args, false), Option("-join"), Option("-level") ?? "Vespergate");
        if (!Until(() => lobby.Ready)) return 2;
        foreach (string wish in args.Where(a => !a.StartsWith('-') && a.Contains(':') && !a.Contains('/') && !char.IsDigit(a[0])))
        {
            var w = wish.Split(':');
            byte Number(bool deleted) => lobby.All.FirstOrDefault(c => c.Who.Name == w[1] && c.Deleted == deleted).Number;
            if (w[0] == "free")
            {
                lobby.Check(w[1]);
                if (!Until(() => lobby.Name != null)) return 2;
                Console.WriteLine($"{wish} {lobby.Name!.Value.verdict}");
                continue;
            }
            switch (w[0])
            {
                case "make":
                    var f = Who.FigureOf(w.ElementAtOrDefault(2), w.ElementAtOrDefault(3));
                    foreach (string piece in w.Skip(4)) Player.Pieces.Pick(ref f, piece);
                    lobby.Make(new() { Name = w[1], Class = SkillClass.Archer, Figure = f });
                    break;
                case "rename": lobby.Rename(Number(false), w[2]); break;
                case "delete": lobby.Delete(Number(false), w[1]); break;
                case "back": lobby.BringBack(Number(true)); break;
                default: Console.WriteLine("no such wish: " + wish); return 1;
            }
            var verdict = Verdict.Nonsense;
            if (!Until(() => lobby.Told(out _, out verdict, out _)) || !Until(() => !lobby.Busy)) return 2;
            Console.WriteLine($"{wish} {verdict}");
        }
        foreach (var c in lobby.All)
            Console.WriteLine($"{(c.Deleted ? "deleted" : "has")} {c.Who.Name} {c.Who.Figure.BodyName} level {c.Level} place {c.Place} hair {c.Who.Figure.Picks[0]} height {c.Who.Figure.Height} {(c.Playing ? "playing" : c.Played == 0 ? "new" : "last at " + c.Where)}");
        return 0;

        bool Until(Func<bool> done)
        {
            double end = clock.Elapsed.TotalSeconds + 30;
            while (!done())
            {
                lobby.Poll(clock.Elapsed.TotalSeconds);
                if (lobby.Trouble != null || clock.Elapsed.TotalSeconds > end) { Console.WriteLine("trouble: " + (lobby.Trouble ?? "no answer")); return false; }
                Thread.Sleep(1);
            }
            return true;
        }
    }
}
