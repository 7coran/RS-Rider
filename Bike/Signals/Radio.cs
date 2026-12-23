using System.Collections.Concurrent;

namespace Rider.Bike.Signals;

/// <summary>Something a scan saw.</summary>
public sealed record Found(string Address, string Name, IReadOnlyList<Guid> Services, int Signal);

/// <summary>One message, and when it came.</summary>
public readonly record struct Heard(Guid From, byte[] Data, double At);

/// <summary>A way to reach devices: Bluetooth, the network, or a make-believe one for tests.</summary>
public interface IRadio : IDisposable
{
    /// <summary>What is wrong, in words for the rider, or null when it works.</summary>
    string? Trouble { get; }
    /// <summary>What the addresses of its devices begin with.</summary>
    string Prefix => "ble:";
    void Scan(bool on);
    /// <summary>A line for the diary, where one is kept.</summary>
    void Note(string line) { }
    bool TryFound(out Found found);
    /// <summary>Connects. Throws when it does not work; the message is only for the log.</summary>
    Task<ILink> Open(string address, CancellationToken stop);
}

/// <summary>An open connection. Once it is down it stays down, and a new one is opened.</summary>
public interface ILink : IDisposable
{
    bool Up { get; }
    bool Has(Guid what);
    Task<byte[]> Read(Guid what);
    Task Listen(Guid what);
    Task Tell(Guid what, byte[] data);
    ConcurrentQueue<Heard> Inbox { get; }
}
