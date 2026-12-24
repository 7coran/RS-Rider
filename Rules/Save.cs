using System.IO.Hashing;
using System.Text.Json;

namespace Rider.Rules;

/// <summary>Nothing is wrong with the save: this game is too old for it, and must not write over it.</summary>
public sealed class NewerSave() : Exception("This rider was last played with a newer version of RS Rider. Please update the game. Nothing was changed.");

/// <summary>One rider in one file. Written beside the old one and then put in its place, and the last three stay, so a crash or a pulled plug costs seconds at most.</summary>
public static class Save
{
    const int Version = 1, Kept = 3;
    sealed record Kit(Slot Slot, int Tier, Style Style, bool Prize);
    sealed record File1(int Version, string Name, Dictionary<string, double> Points, SortedDictionary<string, int> Bag, SortedDictionary<string, int> Bank, List<Kit> Owned, Style Style, int Seals,
        SortedDictionary<string, int> Killed, SortedDictionary<string, int> Quests, SortedDictionary<string, int> Counts, SortedSet<string> Marks, string? Contract, int ContractLeft, double Metres, double Climbed, double Seconds, string At,
        Stance Stance, double Warm, double BoostLeft, float Boost, Scroll? Scroll, SortedDictionary<string, int>? Bought, int BoughtIn, SortedDictionary<string, string>? Shown,
        SortedDictionary<string, Plot>? Patches = null, SortedDictionary<string, int>? Home = null, SortedDictionary<string, int>? Laid = null, SortedSet<string>? Got = null, SortedDictionary<string, int>? Diary = null, int[]? Lamps = null, string? Called = null,
        float PrayerLeft = -1, SortedSet<string>? Praying = null, double HomeAt = 0, string? Id = null);

    public static string Text(Hero h)
    {
        string body = JsonSerializer.Serialize(new File1(Version, h.Name, Enum.GetValues<Skill>().ToDictionary(s => s.ToString(), s => h.Points[(int)s]), h.Bag, h.Bank, h.Owned.ConvertAll(g => new Kit(g.Slot, g.Tier, g.Style, g.Prize)), h.Style, h.Seals,
            h.Killed, h.Quests, h.Counts, h.Marks, h.Contract, h.ContractLeft, h.Metres, h.Climbed, h.Seconds, h.At,
            h.Stance, h.Warm, h.BoostLeft, h.Boost, h.Scroll, h.Bought, h.BoughtIn, h.Shown, h.Patches, h.Home, h.Laid, h.Got, h.Diary, h.Lamps, h.Called, h.PrayerLeft, h.Praying, h.HomeAt, h.Id));
        return Sum(body) + "\n" + body;
    }
    static string Sum(string body) => Convert.ToHexString(Crc32.Hash(System.Text.Encoding.UTF8.GetBytes(body)));

    public static Hero Read(string text)
    {
        int line = text.IndexOf('\n');
        if (line < 0 || Sum(text[(line + 1)..]) != text[..line]) throw new InvalidDataException("The save is damaged");
        var f = JsonSerializer.Deserialize<File1>(text[(line + 1)..]) ?? throw new InvalidDataException("The save is empty");
        if (f.Version > Version) throw new NewerSave();
        // the sum says nobody damaged it, not that this game wrote it
        try { return Read(f); } catch (Exception e) when (e is NullReferenceException or IndexOutOfRangeException or ArgumentException) { throw new InvalidDataException("The save is damaged", e); }
    }
    static Hero Read(File1 f)
    {
        var h = new Hero { Name = f.Name ?? "Rider", Style = f.Style, Seals = f.Seals, Contract = f.Contract, ContractLeft = f.ContractLeft, Metres = f.Metres, Climbed = f.Climbed, Seconds = f.Seconds, At = f.At,
            Stance = f.Stance, Warm = f.Warm, BoostLeft = f.BoostLeft, Boost = f.Boost, Scroll = f.Scroll, BoughtIn = f.BoughtIn, Called = f.Called, HomeAt = f.HomeAt, Id = f.Id ?? "" };
        if (!Enum.IsDefined(f.Style) || !Enum.IsDefined(f.Stance) || f.Owned.Exists(k => k.Tier < 0 || !Enum.IsDefined(k.Slot) || !Enum.IsDefined(k.Style)) || f.Patches?.Values.Any(p => p.Tier < 0) == true) throw new InvalidDataException("The save is damaged");
        h.Bag.Clear();
        // a skill or thing this game no longer knows is left out rather than losing the rider
        foreach (var (s, p) in f.Points) if (Enum.TryParse(s, out Skill skill)) h.Points[(int)skill] = p;
        foreach (var (from, to) in new[] { (f.Bag, h.Bag), (f.Bank, h.Bank) }) foreach (var (i, n) in from) if (Items.All.ContainsKey(i)) to[i] = n;
        foreach (var (from, to) in new[] { (f.Killed, h.Killed), (f.Quests, h.Quests), (f.Counts, h.Counts), (f.Bought ?? [], h.Bought), (f.Diary ?? [], h.Diary) }) foreach (var (i, n) in from) to[i] = n;
        foreach (var (at, look) in f.Shown ?? []) if (Items.All.ContainsKey(look)) h.Shown[at] = look;
        foreach (string m in f.Marks) h.Marks.Add(m);
        foreach (var k in f.Owned) if (k.Tier < Tiers.All.Length) h.Give(new(k.Slot, k.Tier, k.Style, k.Prize));
        foreach (var (at, plot) in f.Patches ?? []) if (plot.Tier < Tiers.All.Length) h.Patches[at] = plot;
        foreach (var (r, g) in f.Home ?? []) if (Array.Find(Home.Rooms, x => x.Id == r) is { } room) h.Home[r] = Math.Min(g, room.Grades);
        foreach (var (r, n) in f.Laid ?? []) if (h.Next(r) != null) h.Laid[r] = n;
        foreach (string id in f.Got ?? []) if (Log.Knows(id)) h.Got.Add(id);
        for (int i = 0; i < h.Lamps.Length && i < f.Lamps?.Length; i++) h.Lamps[i] = f.Lamps[i];
        // riders from before there was a log have what they still own in it
        h.Sweep();
        // a rider from before there were prayers begins with all of them
        if (f.PrayerLeft < 0) Prayers.Fill(h); else h.PrayerLeft = MathF.Min(f.PrayerLeft, h[Skill.Prayer]);
        foreach (string id in f.Praying ?? []) if (Prayers.Knows(id)) h.Praying.Add(id);
        return h;
    }

    /// <summary>One file in one go: on the disk before it takes the old one's place, so that a power cut leaves one of the two.</summary>
    public static void Put(string path, string text) => Put(path, System.Text.Encoding.UTF8.GetBytes(text));
    public static void Put(string path, byte[] all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!); string fresh = path + ".new";
        using (var f = System.IO.File.Create(fresh)) { f.Write(all); f.Flush(true); }
        System.IO.File.Move(fresh, path, true);
    }

    public static void Write(string path, Hero h)
    {
        if (h.Id == "") h.Id = Guid.NewGuid().ToString("N")[..12];
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string fresh = path + ".new";
        using (var f = System.IO.File.Create(fresh)) { f.Write(System.Text.Encoding.UTF8.GetBytes(Text(h))); f.Flush(true); }
        for (int i = Kept; i > 0; i--) { string from = i == 1 ? path : $"{path}.{i - 1}"; if (System.IO.File.Exists(from)) System.IO.File.Copy(from, $"{path}.{i}", true); }
        System.IO.File.Move(fresh, path, true);
    }

    /// <summary>The newest one that is whole, or nothing when there never was any.</summary>
    public static Hero? Load(string path, Action<string>? log = null)
    {
        bool any = false;
        for (int i = 0; i <= Kept; i++)
        {
            string file = i == 0 ? path : $"{path}.{i}";
            if (!System.IO.File.Exists(file)) continue;
            any = true;
            try { return Read(System.IO.File.ReadAllText(file)); } catch (Exception e) when (e is InvalidDataException or JsonException) { log?.Invoke($"{file}: {e.Message}"); }
        }
        return any ? throw new InvalidDataException($"No whole save at {path}; nothing was overwritten") : null;
    }
}
