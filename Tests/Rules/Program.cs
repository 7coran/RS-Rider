using System.Globalization;
using Rider.Rules;
using Rider.Tests;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string root = AppContext.BaseDirectory; while (!Directory.Exists(Path.Combine(root, "Content"))) root = Path.GetDirectoryName(root)!;
var quests = QuestText.Folder(Path.Combine(root, "Content/quests"));
if (args.Contains("pace"))
{
    var riders = new[] { new Person("relaxed, half watching a film", 0.62f, 0.75f, 1), new Person("ordinary", 0.72f, 0.9f, 2), new Person("trains hard", 0.82f, 0.97f, 3) };
    Parallel.ForEach(riders, w =>
    {
        var p = new Pace(w, quests, 45, 5); p.Play(400);
        lock (riders)
        {
            Console.WriteLine($"\n{w.Name}: {p.Hours:0} hours, {p.Rides} rides of 45 minutes, {p.Hero.Metres / 1000:0} km, {p.Hero.Climbed:0} m up, hard {p.Hard / Math.Max(p.All, 1):P0} of the time, {p.Tried} tries at bosses, {p.Lost} fights lost");
            foreach (var (h, what) in p.Diary) Console.WriteLine($"  {h,6:0.0} h  {what}");
            Console.WriteLine("  " + string.Join(", ", p.Spent.OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value:0.0} h")));
            Console.WriteLine("  " + string.Join(", ", Enum.GetValues<Skill>().Select(s => $"{s} {p.Hero[s]}")));
        }
    });
    return 0;
}
return Checks.Run(quests);
