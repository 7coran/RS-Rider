namespace Sapien.Online;

/// <summary>The sender's side of a value of which only the newest version has to arrive: sent, as a difference, until it is confirmed.</summary>
sealed class Told<T> where T : unmanaged
{
    readonly T[] _kept = new T[Kept];
    public const int Kept = 32;
    int _version, _since, _confirmed;

    public void Set(in T now, int tick)
    {
        if (_version != 0 && Plain<T>.Same(in now, in _kept[_version % Kept])) return;
        _kept[++_version % Kept] = now;
        _since = tick;
    }

    public bool Due => _confirmed != _version;
    /// <summary>Remember it with the packet; <see cref="Confirm"/> it when the packet is.</summary>
    public int Version => _version;
    public void Confirm(int version) => _confirmed = Math.Max(_confirmed, version);

    public void Write(ref BitWriter w, int tick)
    {
        int back = _confirmed != 0 && _version - _confirmed < Kept ? _version - _confirmed : 0;
        w.U((uint)_version & 255, 8);
        w.U((uint)back, 5);
        w.U((uint)Math.Min(tick - _since, 255), 8);
        Plain<T>.Write(ref w, in _kept[_version % Kept], back == 0 ? default : _kept[_confirmed % Kept]);
    }
}

/// <summary>The receiver's side.</summary>
sealed class Heard<T> where T : unmanaged
{
    readonly T[] _kept = new T[Told<T>.Kept];
    readonly int[] _version = new int[Told<T>.Kept];
    int _newest;
    public T Now;

    /// <summary>Somebody else tells of it from now on, from the start. What is known stays until they do.</summary>
    public void Restart() { _newest = 0; Array.Clear(_version); }

    /// <summary>True when this is news. It holds from tick <paramref name="since"/> on.</summary>
    public bool Read(ref BitReader r, int tick, out int since)
    {
        int version = _newest + (sbyte)(r.U(8) - (uint)_newest), back = (int)r.U(5);
        since = tick - (int)r.U(8);
        var before = default(T);
        if (back != 0)
        {
            int b = version - back;
            if (b <= 0 || _version[b % Told<T>.Kept] != b) { r.Bad = true; return false; }
            before = _kept[b % Told<T>.Kept];
        }
        var now = Plain<T>.Read(ref r, in before);
        if (r.Bad || version <= 0) { r.Bad = true; return false; }
        int k = version % Told<T>.Kept;
        if (_version[k] < version) (_kept[k], _version[k]) = (now, version);
        if (version <= _newest) return false;
        (_newest, Now) = (version, now);
        return true;
    }
}
