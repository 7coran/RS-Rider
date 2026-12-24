using System.Net;
using System.Security.Cryptography;

namespace Rider.Voice;

/// <summary>
/// The nets that understand speech. They don't come with the game: their makers, Kroko.ai, let anybody use them for what earns no money, and say nothing about passing them on. So each computer gets them
/// from the makers' own page, once, after the player's yes. Always the same edition, and nothing counts whose sum isn't right. Nothing is told there but which file is wanted.
/// </summary>
public sealed class Fetched(string folder)
{
    public const string Makers = "Kroko.ai", Megabytes = "71 MB";
    const string Page = "https://huggingface.co/Banafo/Kroko-ASR/resolve/933859c3057c57e65688994a74039f7b9719459c/";
    static readonly (string Name, string There, long Size, string Sum)[] s_files =
    [
        ("sounds.txt", "en_tokens.txt", 6310, "396dbeb5f4858875690716084f54e90d339679d0ba3e6b5b584f3d7589254d2d"), ("joins.onnx", "en_joiner.onnx", 336817, "d406f616736350e2a7df3e39398b78eb2fc1a2ca6973a19d3853fa3227e25b52"),
        ("knows.onnx", "en_decoder.onnx", 617488, "455ba38466fce8d5a57e7db68a323b684079ca4d9e1dd93a740d9b2429aae3b1"), ("hears.onnx", "en_encoder.onnx", 70092599, "d4881c57449d581e0770fd53fa66c2fdc6cd167d92ece7c715e603defc96d9d4"),
    ];
    public string Folder => folder; long _got; volatile bool _ready; CancellationTokenSource? _stop; volatile string? _trouble;

    /// <summary>All of it is here. What was fetched once isn't looked at again but for its size.</summary>
    public bool Ready => _ready || (_ready = s_files.All(f => new FileInfo(Path.Combine(folder, f.Name)) is { Exists: true } i && i.Length == f.Size));
    /// <summary>It is on its way.</summary>
    public bool Comes { get; private set; }
    /// <summary>How much of it is here, 0 to 1.</summary>
    public float Got => (float)Interlocked.Read(ref _got) / s_files.Sum(f => f.Size);
    /// <summary>Why it didn't come, in words for the player, or null.</summary>
    public string? Trouble => _trouble;

    /// <summary>Begins to fetch what isn't here, unless it does so already. On a thread of its own that everything else goes before.</summary>
    /// <param name="page">Another place, for tests.</param>
    public void Get(string page = Page)
    {
        if (Comes || Ready) return; (Comes, _trouble, _got) = (true, null, 0); var stop = _stop = new(); new Thread(() => { try { All(page, stop.Token); } finally { Comes = false; } }) { IsBackground = true, Name = "voice files", Priority = ThreadPriority.Lowest }.Start();
    }
    /// <summary>No longer wanted. What is here already stays.</summary>
    public void Stop() => _stop?.Cancel();

    void All(string page, CancellationToken stop)
    {
        string part = Path.Combine(folder, "part");
        try
        {
            Directory.CreateDirectory(folder); using var http = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = Timeout.InfiniteTimeSpan }; http.DefaultRequestHeaders.UserAgent.ParseAdd("RS-Rider/1");
            foreach (var f in s_files)
            {
                string to = Path.Combine(folder, f.Name); if (new FileInfo(to) is { Exists: true } had && had.Length == f.Size) { Interlocked.Add(ref _got, f.Size); continue; }
                using (var answer = http.Send(new(HttpMethod.Get, page + f.There), HttpCompletionOption.ResponseHeadersRead, stop))
                {
                    answer.EnsureSuccessStatusCode(); using var from = answer.Content.ReadAsStream(stop); using var into = File.Create(part); using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); var piece = new byte[1 << 16]; long all = 0;
                    // a line that says nothing for half a minute is dead
                    using var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    while (true)
                    {
                        quiet.CancelAfter(30000); int n = from.ReadAsync(piece, quiet.Token).AsTask().GetAwaiter().GetResult(); if (n == 0) break; if ((all += n) > f.Size) break;
                        into.Write(piece, 0, n); sum.AppendData(piece, 0, n); Interlocked.Add(ref _got, n);
                    }
                    if (all != f.Size || !Convert.ToHexStringLower(sum.GetHashAndReset()).Equals(f.Sum, StringComparison.Ordinal)) throw new InvalidDataException(f.There);
                }
                File.Move(part, to, true);
            }
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException or InvalidDataException)
        {
            if (!stop.IsCancellationRequested) _trouble = e switch
            {
                InvalidDataException => "The speech recognition arrived damaged or was changed, so it wasn't used. Turn voice off and on to try again.",
                HttpRequestException { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.Gone } => "The speech recognition is no longer on its makers' page. Voice commands don't work; all else does.",
                HttpRequestException or OperationCanceledException => "The speech recognition couldn't be fetched. Is there internet? Turn voice off and on to try again.",
                UnauthorizedAccessException => "The speech recognition couldn't be saved on this computer.",
                _ => "The speech recognition couldn't be fetched or saved. Turn voice off and on to try again.",
            };
        }
        try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
