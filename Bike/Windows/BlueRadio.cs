using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using Rider.Bike.Signals;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;

namespace Rider.Bike.Windows;

/// <summary>Bluetooth as Windows gives it. Nothing has to be paired in the Windows settings; devices that were are fine too.</summary>
public sealed class BlueRadio : IRadio
{
    readonly BluetoothLEAdvertisementWatcher watcher = new() { ScanningMode = BluetoothLEScanningMode.Active };
    readonly ConcurrentQueue<Found> found = new();
    readonly ConcurrentDictionary<ulong, bool> wanted = new();
    readonly CancellationTokenSource gone = new();
    volatile string? trouble; volatile bool scanning;
    readonly Callers callers = new(() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);

    public string? Trouble => trouble;

    public BlueRadio()
    {
        watcher.Received += (_, a) =>
        {
            try
            {
                foreach (var m in a.Advertisement.ManufacturerData)
                    if (callers.Hear(a.BluetoothAddress, [(byte)m.CompanyId, (byte)(m.CompanyId >> 8), .. m.Data.ToArray()], a.Advertisement.LocalName ?? "", a.RawSignalStrengthInDBm) is { } caller) { if (scanning && found.Count < 500) found.Enqueue(caller); return; }
                if (!scanning) return; // looking goes on for the sake of a bike that only calls out
                var services = a.Advertisement.ServiceUuids; var ours = false;
                var services = a.Advertisement.ServiceUuids; var ours = Tongues.AllTongues.Named(a.Advertisement.LocalName);
                foreach (var s in services) if (Array.IndexOf(Ids.Wanted, s) >= 0) ours = true;
                // a treadmill or rower says what it is in its service data (kind 0x16), after the short name of the fitness machine
                if (ours && !services.Contains(Ids.CyclingPower)) foreach (var d in a.Advertisement.GetSectionsByType(0x16)) if (d.Data.ToArray() is [0x26, 0x18, .. var call] && !Machine.MayBeBike(call)) return;
                var services = a.Advertisement.ServiceUuids; var ours = Tongues.AllTongues.Knows(a.Advertisement.LocalName ?? "");
                foreach (var s in services) if (Array.IndexOf(Ids.Wanted, s) >= 0 && Array.IndexOf(Tongues.AllTongues.Common, s) < 0) ours = true;
                // the name comes in an answer of its own, without services: only of interest for what already showed one of ours
                if (ours) wanted[a.BluetoothAddress] = true; else if (!wanted.ContainsKey(a.BluetoothAddress)) return;
                if (found.Count < 500) found.Enqueue(new("ble:" + a.BluetoothAddress.ToString("X12"), a.Advertisement.LocalName ?? "", [.. services], a.RawSignalStrengthInDBm));
            }
            catch (Exception) { } // an advertisement that cannot be read is somebody else's
        };
        // switching Bluetooth off, or a stick that is pulled out, ends a scan without a word
        watcher.Stopped += (_, a) => { if ((scanning || callers.Heeded) && a.Error != BluetoothError.Success) trouble ??= "Bluetooth stopped looking for devices."; };
        _ = Watch(gone.Token);
    }

    async Task Watch(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var a = await BluetoothAdapter.GetDefaultAsync();
                if (a == null) trouble = "This computer has no Bluetooth. A small Bluetooth stick (4.0 or newer) is enough.";
                else if (!a.IsLowEnergySupported || !a.IsCentralRoleSupported) trouble = "This computer's Bluetooth is too old for trainers. A small Bluetooth stick (4.0 or newer) is enough.";
                else
                {
                    var r = await a.GetRadioAsync();
                    trouble = r != null && r.State != RadioState.On ? "Bluetooth is switched off. Switch it on in the Windows settings." : null;
                }
                var looks = scanning || callers.Heeded;
                if (trouble == null && looks && watcher.Status is not (BluetoothLEAdvertisementWatcherStatus.Started or BluetoothLEAdvertisementWatcherStatus.Stopping)) watcher.Start();
                else if (!looks && watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started) watcher.Stop();
            }
            catch (Exception) { trouble = "Windows does not let this program use Bluetooth."; }
            try { await Task.Delay(3000, stop).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
        }
    }

    public void Scan(bool on)
    {
        scanning = on;
        try { if (on) watcher.Start(); else if (!callers.Heeded) watcher.Stop(); } catch (Exception) { } // Watch says what is wrong, and starts it when it can
    }
    public bool TryFound(out Found f) => found.TryDequeue(out f!);

    public async Task<ILink> Open(string address, CancellationToken stop)
    {
        if (address.StartsWith(Callers.Mark)) return await callers.Open(address, stop).ConfigureAwait(false); // Watch starts the looking within three seconds
        if (!address.StartsWith("ble:") || !ulong.TryParse(address.AsSpan(4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var number)) throw new IOException("not a Bluetooth address");
        var device = await BluetoothLEDevice.FromBluetoothAddressAsync(number).AsTask(stop).ConfigureAwait(false) ?? throw new IOException("not seen yet");
        var link = new BlueLink(device);
        try { await link.Learn(stop).ConfigureAwait(false); return link; } catch { link.Dispose(); throw; }
    }
    public void Dispose() { gone.Cancel(); scanning = false; try { watcher.Stop(); } catch (Exception) { } }
}

/// <summary>One open device. Everything Windows hands out for it has to be given back, or Windows keeps the connection and nobody else can have the trainer.</summary>
sealed class BlueLink : ILink
{
    readonly BluetoothLEDevice device; GattSession? session;
    readonly List<GattDeviceService> services = []; readonly Dictionary<Guid, GattCharacteristic> has = [];
    volatile bool up = true;
    public ConcurrentQueue<Heard> Inbox { get; } = new();
    public bool Up => up;
    public bool Has(Guid what) => has.ContainsKey(what);

    public BlueLink(BluetoothLEDevice device) { this.device = device; device.ConnectionStatusChanged += Changed; }
    void Changed(BluetoothLEDevice d, object _) { if (d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) up = false; }

    public async Task Learn(CancellationToken stop)
    {
        session = await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId).AsTask(stop).ConfigureAwait(false);
        if (session is { CanMaintainConnection: true }) session.MaintainConnection = true;
        // asked anew each time: what Windows remembers is wrong after a trainer got new firmware
        var s = await device.GetGattServicesAsync(BluetoothCacheMode.Uncached).AsTask(stop).ConfigureAwait(false);
        if (s.Status != GattCommunicationStatus.Success) throw new IOException("services: " + s.Status);
        services.AddRange(s.Services);
        foreach (var one in s.Services)
        {
            if (Array.IndexOf(Ids.Wanted, one.Uuid) < 0 && one.Uuid != Ids.Battery && one.Uuid != Ids.About) continue;
            var c = await one.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask(stop).ConfigureAwait(false);
            if (c.Status != GattCommunicationStatus.Success) continue; // held by another program: the rest may still do
            foreach (var x in c.Characteristics) has.TryAdd(x.Uuid, x);
        }
        if (has.Count == 0) throw new IOException("nothing of ours in it, or another program holds it");
        up = device.ConnectionStatus == BluetoothConnectionStatus.Connected;
        if (!up) throw new IOException("gone again");
    }

    public async Task<byte[]> Read(Guid what)
    {
        var r = await has[what].ReadValueAsync(BluetoothCacheMode.Uncached).AsTask().ConfigureAwait(false);
        return r.Status == GattCommunicationStatus.Success ? r.Value.ToArray() : throw new IOException("read: " + r.Status);
    }

    public async Task Listen(Guid what)
    {
        var c = has[what]; var can = c.CharacteristicProperties;
        var how = can.HasFlag(GattCharacteristicProperties.Notify) ? GattClientCharacteristicConfigurationDescriptorValue.Notify : GattClientCharacteristicConfigurationDescriptorValue.Indicate;
        c.ValueChanged += (_, a) => Inbox.Enqueue(new(what, a.CharacteristicValue.ToArray(), Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency));
        var s = await c.WriteClientCharacteristicConfigurationDescriptorAsync(how).AsTask().ConfigureAwait(false);
        if (s != GattCommunicationStatus.Success) throw new IOException("listen: " + s);
    }

    public async Task Tell(Guid what, byte[] data)
    {
        var c = has[what];
        var how = c.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write) ? GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse;
        var s = await c.WriteValueAsync(data.AsBuffer(), how).AsTask().ConfigureAwait(false);
        if (s != GattCommunicationStatus.Success) { if (s == GattCommunicationStatus.Unreachable) up = false; throw new IOException("write: " + s); }
    }

    public void Dispose()
    {
        up = false; device.ConnectionStatusChanged -= Changed; has.Clear();
        foreach (var s in services) try { s.Dispose(); } catch (Exception) { }
        services.Clear();
        try { if (session != null) { session.MaintainConnection = false; session.Dispose(); } } catch (Exception) { }
        try { device.Dispose(); } catch (Exception) { }
    }
}
