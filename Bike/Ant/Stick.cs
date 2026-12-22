using System.Runtime.InteropServices;

namespace Rider.Bike.Ant;

/// <summary>The bytes going in and out of an ANT+ stick.</summary>
public interface IStick : IDisposable
{
    /// <returns>How many bytes came, 0 when none did in time. Throws when the stick is gone.</returns>
    int Read(byte[] into, int milliseconds);
    void Write(byte[] data);
}

/// <summary>
/// The usual USB sticks, through the driver their maker gives them, which Windows fetches by itself when a stick is plugged in.
/// That driver brings libusb0.dll along, so nothing has to be shipped; without it there simply is no stick.
/// </summary>
sealed class UsbStick : IStick
{
    const string Lib = "libusb0"; const int Maker = 0x0FCF, TimedOut = -116, PathLength = 512;
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern void usb_init();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int usb_find_busses();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int usb_find_devices();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern nint usb_get_busses();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern nint usb_open(nint device);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int usb_close(nint handle);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int usb_set_configuration(nint handle, int configuration);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int usb_claim_interface(nint handle, int face);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int usb_release_interface(nint handle, int face);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int usb_bulk_read(nint handle, int end, byte[] data, int size, int milliseconds);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int usb_bulk_write(nint handle, int end, byte[] data, int size, int milliseconds);

    static bool missing;
    nint handle;
    UsbStick(nint handle) => this.handle = handle;

    /// <summary>The first free stick, or null.</summary>
    public static IStick? Find()
    {
        if (missing || !OperatingSystem.IsWindows() || !Environment.Is64BitProcess) return null;
        try
        {
            usb_init(); usb_find_busses(); usb_find_devices();
            // both lists start with next and previous, then a file name; packed without gaps
            for (var bus = usb_get_busses(); bus != 0; bus = Marshal.ReadIntPtr(bus))
                for (var d = Marshal.ReadIntPtr(bus, 16 + PathLength); d != 0; d = Marshal.ReadIntPtr(d))
                {
                    const int about = 16 + PathLength + 8; // the descriptor comes after the way back to the bus
                    if ((ushort)Marshal.ReadInt16(d, about + 8) != Maker || (ushort)Marshal.ReadInt16(d, about + 10) is not (0x1008 or 0x1009)) continue;
                    var h = usb_open(d); if (h == 0) continue;
                    if (usb_set_configuration(h, 1) >= 0 && usb_claim_interface(h, 0) >= 0) return new UsbStick(h);
                    usb_close(h); // another program has it
                }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { missing = true; }
        return null;
    }

    public int Read(byte[] into, int milliseconds)
    {
        var n = usb_bulk_read(handle, 0x81, into, into.Length, milliseconds);
        return n >= 0 ? n : n == TimedOut ? 0 : throw new IOException("The ANT+ stick is gone.");
    }
    public void Write(byte[] data) { if (usb_bulk_write(handle, 1, data, data.Length, 1000) < 0) throw new IOException("The ANT+ stick is gone."); }
    public void Dispose() { if (handle == 0) return; usb_release_interface(handle, 0); usb_close(handle); handle = 0; }
}
