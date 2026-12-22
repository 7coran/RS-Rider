namespace Sapien.Online;

/// <summary>
/// The sender's side of a value too big for one packet, such as all a player owns. One change travels at a time: what differs from the
/// last one that arrived, cut into parts, each told again until it is confirmed. What changed meanwhile goes with the next one.
/// </summary>
sealed class ParcelOut<T> where T : unmanaged
{
    public const int PartBytes = 256, MostParts = 32;
    readonly byte[] _bytes = new byte[Plain<T>.Words * 33 / 8 + Plain<T>.Words / 8 + 16];
    T _there, _going;
    int _version, _source, _length, _next;
    /// <summary>Parts not confirmed yet, a bit each.</summary>
    uint _open;

    static ParcelOut() { if (Plain<T>.Words * 34 / 8 + 16 > PartBytes * MostParts) throw new NotSupportedException($"{typeof(T)} is too big to send"); }

    /// <param name="source">Another number than last time when the value may have changed.</param>
    public void Set(in T now, int source)
    {
        if (_open != 0 || source == _source) return;
        _source = source;
        if (_version != 0) { if (Plain<T>.Same(in now, in _going)) return; _there = _going; }
        _going = now;
        _version++;
        var w = new BitWriter(_bytes);
        Plain<T>.Write(ref w, in now, in _there);
        _length = w.Finish();
        int parts = (_length + PartBytes - 1) / PartBytes;
        _open = uint.MaxValue >> 32 - parts;
        _next = 0;
    }

    public bool Due => _open != 0;

    /// <summary>One part. Returns what to give to <see cref="Confirm"/> when the packet is confirmed, never 0.</summary>
    public int Write(ref BitWriter w)
    {
        while ((_open >> _next & 1) == 0) _next = (_next + 1) % MostParts;
        int part = _next, from = part * PartBytes, n = Math.Min(PartBytes, _length - from);
        _next = (_next + 1) % MostParts;
        w.U((uint)_version & 255, 8);
        w.U((uint)part, 5);
        w.B(from + n == _length);
        w.U((uint)n, 9);
        for (int i = 0; i < n; i++) w.U(_bytes[from + i], 8);
        return _version << 5 | part;
    }

    public void Confirm(int told) { if (told != 0 && told >> 5 == _version) _open &= ~(1u << (told & 31)); }
}

/// <summary>The receiver's side.</summary>
sealed class ParcelIn<T> where T : unmanaged
{
    readonly byte[] _bytes = new byte[ParcelOut<T>.PartBytes * ParcelOut<T>.MostParts];
    uint _have, _all;
    int _done, _length;
    public T Now;
    /// <summary>What the next one is a difference to.</summary>
    T _base;

    /// <summary>Somebody else tells of it from now on, from the start. What is known stays until all of it has come.</summary>
    public void Restart() { (_have, _all, _done) = (0, 0, 0); _base = default; }

    /// <summary>True when the last part of something new came with this one.</summary>
    public bool Read(ref BitReader r)
    {
        uint version = r.U(8);
        int part = (int)r.U(5);
        bool last = r.B();
        int n = (int)r.U(9), at = part * ParcelOut<T>.PartBytes;
        if (n > ParcelOut<T>.PartBytes || !last && n != ParcelOut<T>.PartBytes) r.Bad = true;
        if (r.Bad) return false;
        // told again although it came: only the confirmation was late
        bool wanted = version == (uint)(_done + 1 & 255);
        for (int i = 0; i < n; i++) { byte b = (byte)r.U(8); if (wanted) _bytes[at + i] = b; }
        if (r.Bad || !wanted) return false;
        _have |= 1u << part;
        if (last) (_all, _length) = (uint.MaxValue >> 31 - part, at + n);
        if (_all == 0 || _have != _all) return false;
        var whole = new BitReader(_bytes, 0, _length);
        Now = _base = Plain<T>.Read(ref whole, in _base);
        _done++;
        (_have, _all) = (0, 0);
        if (whole.Bad) r.Bad = true;
        return !whole.Bad;
    }
}
