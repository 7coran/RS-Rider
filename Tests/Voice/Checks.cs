using Rider.Voice;

static class Checks
{
    static Phrase P(string id, params string[] says) => new(id, says);
    public static readonly Phrase[] Game =
    [
        P("left", "left", "turn left", "go left"), P("right", "right", "turn right", "go right"), P("straight", "straight on", "straight ahead"), P("round", "turn round", "turn around"), P("stop", "stop", "pause"), P("on", "go on", "carry on"),
        P("next", "what next", "next task"), P("bank", "bank", "go to the bank"), P("ride", "just ride"), P("adventure", "adventure"), P("finish", "finish the ride"), P("map", "map", "open the map"), P("statistics", "statistics"), P("routes", "routes"),
        P("close", "close", "go back"), P("say", "what can i say"), P("eat", "eat"), P("special", "special attack"), P("louder", "music louder"), P("quieter", "music quieter"), P("yes", "yes"), P("no", "no"), P("undo", "undo", "take that back"), P("1", "one"), P("2", "two"), P("3", "three"),
    ];
    /// <summary>Thirty moves of the recordings.</summary>
    public static readonly Phrase[] Chess = [.. "gee one to eff three|queen takes dee seven|pawn to ay three|see seven to see five|rook ay one to dee one|queen to dee two|king to gee one|king to eff two|bishop to see four|bishop takes eff seven|rook to aitch one|pawn to gee six|pawn takes bee five|knight to dee seven|knight takes ee five|castle queen side|castle king side|bishop to gee two|queen to aitch five|pawn to dee four|knight to eff three|bee one to see three|bishop to bee five|aitch two to aitch four|rook takes ay eight|pawn takes dee five|rook to ee one|knight to see three|ee two to ee four|pawn to ee four".Split('|').Select(s => new Phrase(s, s) { Guess = true })];

    public static float[] Read(string file)
    {
        byte[] all = File.ReadAllBytes(file); int at = 12; while (at + 8 < all.Length && !(all[at] == 'd' && all[at + 1] == 'a')) at += 8 + BitConverter.ToInt32(all, at + 4); at += 8;
        var sound = new float[(all.Length - at) / 2]; for (int i = 0; i < sound.Length; i++) sound[i] = BitConverter.ToInt16(all, at + i * 2) / 32768f; return sound;
    }
    /// <summary>A microphone that plays a recording, ten times as fast as somebody speaks.</summary>
    sealed class Played(float[] sound) : IMicrophone
    {
        int _at; public bool Shut; public string Name => "recording"; public string? Trouble => null;
        public int Read(Span<float> into) { if (Shut) throw new ObjectDisposedException(Name); int n = Math.Min(Math.Min(into.Length, 1600), sound.Length - _at); sound.AsSpan(_at, n).CopyTo(into); _at += n; return n; }
        public void Dispose() => Shut = true;
    }
    public static int Microphone(Fetched files)
    {
        using var ears = new Ears(files.Folder) { Phrases = Game }; ears.Listen(() => new SdlMicrophone()); SpinWait.SpinUntil(() => ears.Trouble != null, 15000); Console.WriteLine($"ok     the microphone: {ears.Trouble ?? "open, " + ears.Level.ToString("0.00") + " loud"}");
        ears.Stop(); return ears.Trouble?.StartsWith("Voice commands stopped") == true && !ears.Trouble.Contains("icrophone") ? 1 : 0;
    }
    /// <summary>`Voice` without anything: 45 seconds with made-up voices and a made-up trainer (said.wav, said.txt: from, to, and what has to come of it). Commands after the name count; without it, or after another name, they don't.</summary>
    /// <returns>1 when something is wrong.</returns>
    public static int Run(Fetched files)
    {
        bool good = true; void Good(string what, bool ok) { good &= ok; Console.WriteLine((ok ? "ok     " : "WRONG  ") + what); }
        // fetching: no internet, a page that is gone, and one that gives something else
        string empty = Directory.CreateTempSubdirectory("voice").FullName; Fetched Try(string page) { var f = new Fetched(empty); f.Get(page); SpinWait.SpinUntil(() => !f.Comes, 60000); return f; } var none = Try("http://127.0.0.1:9/"); Good($"no way there: {none.Trouble}", !none.Ready && none.Trouble!.Contains("internet"));
        using (var web = new System.Net.HttpListener())
        {
            int port = Random.Shared.Next(20000, 60000); web.Prefixes.Add($"http://127.0.0.1:{port}/"); web.Start(); _ = Task.Run(() => { try { while (true) { var c = web.GetContext(); if (c.Request.Url!.AbsolutePath.StartsWith("/gone")) c.Response.StatusCode = 404; else c.Response.OutputStream.Write(new byte[6310]); c.Response.Close(); } } catch (Exception e) when (e is System.Net.HttpListenerException or ObjectDisposedException) { } });
            var gone = Try($"http://127.0.0.1:{port}/gone/"); Good($"the page is gone: {gone.Trouble}", !gone.Ready && gone.Trouble!.Contains("no longer")); var other = Try($"http://127.0.0.1:{port}/other/"); Good($"something else comes: {other.Trouble}", !other.Ready && other.Trouble!.Contains("damaged")); web.Stop();
        }
        Good("nothing of it stays", Directory.GetFiles(empty).Length == 0); Directory.Delete(empty, true);
        if (!files.Ready) { Console.WriteLine("The ears themselves were NOT CHECKED. " + files.Trouble); return good ? 0 : 1; } string models = files.Folder; Good("the real ones are here", files.Trouble == null);
        string here = AppContext.BaseDirectory; var sound = Read(Path.Combine(here, "said.wav")); var lines = File.ReadAllLines(Path.Combine(here, "said.txt")).Select(l => l.Split('\t')).ToArray();
        List<(double At, Heard What)> heard = []; using (var mind = new Mind(models)) { mind.Phrases(Game); for (int i = 0; i < sound.Length; i += 1600) mind.Take(sound.AsSpan(i, Math.Min(1600, sound.Length - i)), h => { if (h.Id != "") heard.Add((mind.Time, h)); }); }
        foreach (var l in lines)
        {
            double from = double.Parse(l[0]), to = double.Parse(l[1]); var there = heard.FindAll(h => h.At > from && h.At < to + 2.2); foreach (var h in there) heard.Remove(h); string got = string.Join(", ", there.Select(h => $"{h.What.Said}, {h.At - to:0.0} s after"));
            if (l[2] == "-") Good($"{from:0} s, nothing that counts: {(got == "" ? "nothing heard" : got)}", there.Count == 0); else Good($"{from:0} s, \"{l[2]}\": {got}", there.Count == 1 && there[0].What.Id == Array.Find(Game, p => p.Says.Contains(l[2]))!.Id);
        }
        Good("and nothing in between", heard.Count == 0);

        // the whole ears, with a microphone that is made up too
        Played? open = null; using var ears = new Ears(models) { Phrases = Game }; Good("closed until somebody opens them", !ears.Listening);
        ears.Listen(() => open = new Played(sound[..(16000 * 14)])); bool any = SpinWait.SpinUntil(() => ears.TryHear(out var h) && h.Id == "round", 60000); Good("they hear", any && ears.Trouble == null);
        ears.Stop(); Good("and the microphone is shut with them", SpinWait.SpinUntil(() => open is { Shut: true } && !ears.Listening, 30000));
        ears.Listen(() => throw new InvalidOperationException("no microphone")); Good("without a microphone they say so and stay calm", SpinWait.SpinUntil(() => ears.Trouble != null, 60000)); ears.Stop();
        return good ? 0 : 1;
    }
}
