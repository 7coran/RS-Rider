using System.Numerics;
using System.Runtime.InteropServices;
using Rider.Body.Gait;

namespace Rider.Body.Tests;

/// <summary>Saved joints of real videos: 17 times x, y, score as floats for each picture, 30 a second.</summary>
static class Tracks
{
    public static List<Skeleton> Read(string file, int from = 0, int count = int.MaxValue)
    {
        var all = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(file)).ToArray(); var list = new List<Skeleton>();
        for (var i = from; i < all.Length / 51 && list.Count < count; i++)
        {
            var s = new Skeleton { Time = i / 30.0 };
            for (var j = 0; j < 17; j++) s.At[j] = new Vector3(all[i * 51 + j * 3], all[i * 51 + j * 3 + 1], all[i * 51 + j * 3 + 2]);
            list.Add(s);
        }
        return list;
    }
    public static int Run(string[] files)
    {
        var times = files.FirstOrDefault() == "-times"; if (times) files = files[1..];
        foreach (var f in files) { var steps = new Steps(); var whole = new Whole(); var at = new List<string>(); foreach (var s in Read(f)) { steps.See(whole.See(s)); while (steps.TryStep(out var x)) at.Add($"{x.Time:0.00}"); } Console.WriteLine($"{Path.GetFileNameWithoutExtension(f)} {(times ? string.Join(",", at) : steps.Count)}"); }
        return 0;
    }
}
