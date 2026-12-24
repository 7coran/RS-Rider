using System.Net;
using System.Net.Http.Headers;

namespace Rider.Fetch;

/// <summary>Where versions come from: a folder, as beside the setup program on a stick, or the releases of a repository.</summary>
public abstract class Source : IDisposable
{
    /// <summary>The releases of RS Rider. Parcels lie under the version that brought them; the newest list is that of the newest release.</summary>
    public const string Home = "https://github.com/7coran/RS-Rider/releases/";
    public static Source Of(string where) => where.StartsWith("http://", StringComparison.Ordinal) || where.StartsWith("https://", StringComparison.Ordinal) ? new Server(where.TrimEnd('/') + "/") : new Folder(where);

    public abstract Task<byte[]> Newest(CancellationToken stop);
    /// <summary>A piece of a parcel, handed over as it comes.</summary>
    public abstract Task Take(Parcel parcel, long at, Memory<byte> to, Action<int> got, CancellationToken stop);
    public virtual void Dispose() { }

    sealed class Folder(string dir) : Source
    {
        public override Task<byte[]> Newest(CancellationToken stop) => File.ReadAllBytesAsync(Path.Combine(dir, Listing.Name), stop);
        public override async Task Take(Parcel parcel, long at, Memory<byte> to, Action<int> got, CancellationToken stop)
        {
            // everything in one folder, or by version as on the server
            string flat = Path.Combine(dir, Path.GetFileName(parcel.Where)), deep = Path.Combine(dir, parcel.Where); await using var from = new FileStream(File.Exists(flat) ? flat : deep, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, true);
            from.Position = at; await from.ReadExactlyAsync(to, stop); got(to.Length);
        }
    }

    sealed class Server : Source
    {
        readonly HttpClient _http; readonly string _home;
        public Server(string home)
        {
            _home = home; _http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15), MaxConnectionsPerServer = 8 }) { Timeout = Timeout.InfiniteTimeSpan };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("RS-Rider-Setup/1");
        }
        public override async Task<byte[]> Newest(CancellationToken stop)
        {
            using var soon = CancellationTokenSource.CreateLinkedTokenSource(stop); soon.CancelAfter(TimeSpan.FromSeconds(40)); return await _http.GetByteArrayAsync(_home + "latest/download/" + Listing.Name, soon.Token);
        }
        public override async Task Take(Parcel parcel, long at, Memory<byte> to, Action<int> got, CancellationToken stop)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, _home + "download/" + parcel.Where); ask.Headers.Range = new RangeHeaderValue(at, at + to.Length - 1);
            // a line that went dead without a word: nothing for half a minute
            using var quiet = CancellationTokenSource.CreateLinkedTokenSource(stop); quiet.CancelAfter(30000);
            using var answer = await _http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, quiet.Token);
            if (answer.StatusCode != HttpStatusCode.PartialContent) { answer.EnsureSuccessStatusCode(); throw new HttpRequestException("The server doesn't send pieces"); }
            await using var from = await answer.Content.ReadAsStreamAsync(quiet.Token);
            for (int n = 0; n < to.Length;) { quiet.CancelAfter(30000); int more = await from.ReadAsync(to[n..], quiet.Token); if (more == 0) throw new EndOfStreamException("The line broke off"); n += more; got(more); }
        }
        public override void Dispose() => _http.Dispose();
    }
}
