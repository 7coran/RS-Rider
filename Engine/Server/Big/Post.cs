using System;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace NetLab
{
    [StructLayout(LayoutKind.Sequential)] unsafe struct Piece { public byte* At; public nuint Len; }
    [StructLayout(LayoutKind.Sequential)] unsafe struct Letter { public void* To; public uint ToLen; public Piece* Pieces; public nuint Count; public void* Extra; public nuint ExtraLen; public int Flags; readonly int _gap; public uint Len; readonly int _gap2; }

    /// <summary>
    /// Many packets to the kernel in one call (Linux sendmmsg). One call per packet costs a trip into the kernel each time.
    /// </summary>
    sealed unsafe class Post
    {
        /// <summary>64-bit Linux only; elsewhere the server sends one by one.</summary>
        public static bool Works = OperatingSystem.IsLinux() && sizeof(nint) == 8;
        [DllImport("libc", SetLastError = true)] static extern int sendmmsg(int socket, Letter* letters, uint count, int flags);
        const int Most = 64; readonly int _socket; readonly Letter* _l; readonly Piece* _p; readonly byte* _to; int _n;
        public Post(Socket s, IPEndPoint to)
        {
            _socket = (int)s.Handle; _l = (Letter*)NativeMemory.AllocZeroed(Most, (nuint)sizeof(Letter)); _p = (Piece*)NativeMemory.AllocZeroed(Most, (nuint)sizeof(Piece)); var a = to.Serialize(); _to = (byte*)NativeMemory.Alloc((nuint)a.Size); for (int i = 0; i < a.Size; i++) _to[i] = a[i];
            for (int i = 0; i < Most; i++) { _l[i].To = _to; _l[i].ToLen = (uint)a.Size; _l[i].Pieces = _p + i; _l[i].Count = 1; }
        }
        /// <param name="b">Must be pinned until the next flush.</param>
        public void Add(byte[] b, int n) { if (_n == Most) Flush(); _p[_n].At = (byte*)Marshal.UnsafeAddrOfPinnedArrayElement(b, 0); _p[_n++].Len = (nuint)n; }
        public void Flush() { int at = 0; while (at < _n) { int k = sendmmsg(_socket, _l + at, (uint)(_n - at), 0); at += k > 0 ? k : 1; } _n = 0; } // a packet the kernel refuses is a lost packet
    }

    /// <summary>The same for what comes in (recvmmsg).</summary>
    sealed unsafe class Inbox
    {
        [DllImport("libc", SetLastError = true)] static extern int recvmmsg(int socket, Letter* letters, uint count, int flags, void* patience);
        public const int Most = 32; const int Room = 1024, DontWait = 0x40; readonly int _socket; readonly byte[][] _b = new byte[Most][]; readonly Letter* _l;
        public Inbox(Socket s)
        {
            _socket = (int)s.Handle; _l = (Letter*)NativeMemory.AllocZeroed(Most, (nuint)sizeof(Letter)); var p = (Piece*)NativeMemory.AllocZeroed(Most, (nuint)sizeof(Piece));
            for (int i = 0; i < Most; i++) { _b[i] = GC.AllocateArray<byte>(Room, true); p[i].At = (byte*)Marshal.UnsafeAddrOfPinnedArrayElement(_b[i], 0); p[i].Len = Room; _l[i].Pieces = p + i; _l[i].Count = 1; }
        }
        public int Take() => recvmmsg(_socket, _l, Most, DontWait, null);
        public byte[] Letter(int i, out int len) { len = (int)_l[i].Len; return _b[i]; }
    }
}
