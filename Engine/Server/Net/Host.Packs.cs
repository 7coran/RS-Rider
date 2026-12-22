using System.Numerics;
using Sapien.Combat;

namespace Sapien.Online;

/// <summary>
/// Everybody who is not in somebody's circle is told in packs: neighbours, packed once and copied to whoever is in range, a few times a
/// second, with their speed, so that the screen can run them on in between.
/// </summary>
public sealed partial class Host
{
    /// <summary>A pack of the same place comes round every so many ticks at most.</summary>
    const int Rounds = 6;
    /// <summary>Metres: how far people on the ground are shown, and how far flyers are.</summary>
    const float GroundRange = 300f, AirRange = 1000f;
    /// <summary>What somebody did is worth telling the far ones for this many ticks.</summary>
    const int ActKept = 60;

    sealed class Pack
    {
        public Vector3 Middle;
        public float Radius;
        /// <summary>From its place alone, so that the same neighbourhood keeps its name.</summary>
        public uint Name;
        /// <summary>The last bits of its name, or the next free number where two would have the same: else one of them would never be told.</summary>
        public int Slot;
        public int First, Count, Length, ActsLength, GistLength;
        public bool Air;
        public readonly byte[] People = new byte[1000], Acts = new byte[160], Gist = new byte[16];
        public int Size(bool near) => Length + 2 + (near ? ActsLength : GistLength);
        public void Copy(ref BitWriter w, bool near)
        {
            w.B(near); w.B(Air);
            w.Bytes(People, Length);
            if (near) w.Bytes(Acts, ActsLength); else w.Bytes(Gist, GistLength);
        }
    }

    // by spot
    readonly float[] _px, _py, _pz;
    readonly Vector3[] _velocity, _seenAt;
    readonly int[] _hidAt, _born, _leftAt, _actTick, _act, _looksNews, _looksBytes;
    // packs, and the order of people they are cut from
    readonly List<Pack> _packs = [], _spare = [];
    readonly int[] _order;
    readonly uint[] _place;
    readonly List<Pack>[] _turn = Enumerable.Range(0, Rounds).Select(_ => new List<Pack>()).ToArray();
    readonly List<int> _hiddenNow = [];

    static uint Spread(uint v)
    {
        v = (v | v << 8) & 0x00FF00FF; v = (v | v << 4) & 0x0F0F0F0F; v = (v | v << 2) & 0x33333333;
        return (v | v << 1) & 0x55555555;
    }

    /// <summary>Every sixth tick new neighbourhoods; every tick the packs whose turn it is.</summary>
    void MakePacks()
    {
        if (Tick % Rounds == 0)
        {
            _spare.AddRange(_packs);
            _packs.Clear();
            int total = 0;
            for (int air = 0; air < 2; air++)
            {
                int from = total;
                for (int spot = 1; spot <= _top; spot++)
                {
                    bool gone = _who[spot] == null || _hidden[spot] || _deep[spot];
                    // whoever hides or leaves is in the packs a moment longer, as gone, where they were last seen
                    if (gone && (_hidAt[spot] == 0 || Tick - _hidAt[spot] > 90)) continue;
                    if (((Seen)At(Tick, spot)[Look.Flags] & Seen.Flying) != 0 != (air == 1)) continue;
                    _place[total] = Spread((uint)Math.Clamp((_seenAt[spot].X + 4096f) / 2f, 0f, 4095f)) | Spread((uint)Math.Clamp((_seenAt[spot].Z + 4096f) / 2f, 0f, 4095f)) << 1;
                    _order[total++] = spot;
                }
                Array.Sort(_place, _order, from, total - from);
                Cut(from, total, 24, air == 1);
            }
            foreach (var t in _turn) t.Clear();
            Array.Clear(_slots);
            foreach (var p in _packs)
            {
                p.Slot = (int)(p.Name & 1023);
                for (int i = 0; i < 1024 && _slots[p.Slot]; i++) p.Slot = p.Slot + 1 & 1023;
                _slots[p.Slot] = true;
                _turn[p.Name % Rounds].Add(p);
            }
        }
        _crew.For(_turn[Tick % Rounds].Count, _fill ??= i => Fill(_turn[Tick % Rounds][i]));
    }
    Action<int>? _fill;
    readonly bool[] _slots = new bool[1024];

    /// <summary>Halves the area until a piece holds at most <see cref="PackMost"/> and spans at most 128 m.</summary>
    void Cut(int low, int high, int bits, bool air)
    {
        if (low >= high) return;
        if (high - low <= PackMost && bits <= 12 || bits == 0)
        {
            for (int a = low; a < high; a += PackMost)
            {
                Pack p;
                if (_spare.Count > 0) { p = _spare[^1]; _spare.RemoveAt(_spare.Count - 1); } else p = new Pack();
                uint h = ((_place[low] >> bits) << 5 | (uint)bits) * 2654435761u;
                h ^= h >> 15;
                (p.First, p.Count, p.Air, p.Length) = (a, Math.Min(PackMost, high - a), air, 0);
                p.Name = (h * 2246822519u >> 8) + (uint)(a - low) / PackMost + (air ? 3u : 0u);
                _packs.Add(p);
            }
            return;
        }
        uint bit = 1u << bits - 1;
        int m = low, z = high;
        while (m < z) { int c = (m + z) / 2; if ((_place[c] & bit) != 0) z = c; else m = c + 1; }
        Cut(low, m, bits - 1, air);
        Cut(m, high, bits - 1, air);
    }
    const int PackMost = 56;

    static int BitsFor(int v) => 32 - BitOperations.LeadingZeroCount((uint)v);

    void Fill(Pack p)
    {
        int n = p.Count;
        // in the order of their numbers, which are told as steps from one to the next
        Span<int> spots = stackalloc int[PackMost], ids = stackalloc int[PackMost];
        spots = spots[..n];
        ids = ids[..n];
        _order.AsSpan(p.First, n).CopyTo(spots);
        for (int i = 0; i < n; i++) ids[i] = _idAt[spots[i]];
        ids.Sort(spots);
        Vector3 low = new(1e9f), high = new(-1e9f);
        float fast = 0f;
        int gap = 0;
        for (int i = 0; i < n; i++)
        {
            int spot = spots[i];
            low = Vector3.Min(low, _seenAt[spot]);
            high = Vector3.Max(high, _seenAt[spot]);
            var v = Vector3.Abs(_velocity[spot]);
            fast = Math.Max(fast, Math.Max(v.X, Math.Max(v.Y, v.Z)));
            if (i > 0) gap = Math.Max(gap, ids[i] - ids[i - 1]);
        }
        (p.Middle, p.Radius) = ((low + high) * 0.5f, (high - low).Length() * 0.5f);
        // places in steps of 10 cm from the lowest corner, speeds in 31 steps up to the fastest
        int ox = (int)MathF.Floor(low.X * 10f), oy = (int)MathF.Floor(low.Y * 10f), oz = (int)MathF.Floor(low.Z * 10f);
        int bx = BitsFor((int)(high.X * 10f) - ox + 1), by = BitsFor((int)(high.Y * 10f) - oy + 1), bz = BitsFor((int)(high.Z * 10f) - oz + 1), bg = BitsFor(gap);
        int scale = Math.Clamp((int)MathF.Ceiling(fast / 15f * 4f), 1, 31);
        float per = scale / 4f;
        var w = new BitWriter(p.People);
        w.U((uint)n, 6); w.U((uint)(ox + 65536), 17); w.U((uint)(oy + 4096), 14); w.U((uint)(oz + 65536), 17);
        w.U((uint)bx, 4); w.U((uint)by, 4); w.U((uint)bz, 4); w.U((uint)bg, 4); w.U((uint)scale, 5); w.U((uint)ids[0], Protocol.IdBits);
        for (int i = 0; i < n; i++)
        {
            int spot = spots[i];
            bool gone = _who[spot] == null || _hidden[spot] || _deep[spot];
            var at = _seenAt[spot];
            var v = gone ? default : _velocity[spot];
            var s = At(Tick, spot);
            if (i > 0) w.U((uint)(ids[i] - ids[i - 1]), bg);
            w.U((uint)Math.Max(0, (int)MathF.Round(at.X * 10f) - ox), bx); w.U((uint)Math.Max(0, (int)MathF.Round(at.Y * 10f) - oy), by); w.U((uint)Math.Max(0, (int)MathF.Round(at.Z * 10f) - oz), bz);
            bool moves = v.LengthSquared() > 0.04f;
            w.B(moves);
            if (moves) { w.U((uint)((int)MathF.Round(v.X / per) + 16), 5); w.U((uint)((int)MathF.Round(v.Y / per) + 16), 5); w.U((uint)((int)MathF.Round(v.Z / per) + 16), 5); }
            w.U((uint)s[Look.Facing] >> 5 & 31, 5);
            var flags = (Seen)s[Look.Flags];
            w.B(gone); w.B((flags & Seen.Dead) != 0); w.B((flags & Seen.Grounded) != 0);
        }
        p.Length = w.Finish();

        // What they did. Nearby one by one: who, what, when. Far away only the three commonest things and how many did them.
        var acts = new BitWriter(p.Acts);
        Span<ushort> what = stackalloc ushort[PackMost], many = stackalloc ushort[PackMost];
        int kinds = 0;
        foreach (int spot in spots)
        {
            int ago = Tick - _actTick[spot];
            bool did = _who[spot] != null && !_hidden[spot] && !_deep[spot] && _actTick[spot] != 0 && ago < ActKept;
            acts.B(did);
            if (!did) continue;
            acts.U((uint)_act[spot], 10); acts.U((uint)ago / 4, 4);
            if (ago >= 30) continue;
            int k = 0;
            while (k < kinds && what[k] != _act[spot]) k++;
            if (k == kinds) (what[k], many[kinds++]) = ((ushort)_act[spot], 0);
            many[k]++;
        }
        p.ActsLength = acts.Finish();
        var gist = new BitWriter(p.Gist);
        int tell = Math.Min(3, kinds);
        gist.U((uint)tell, 2);
        for (int i = 0; i < tell; i++)
        {
            int most = i;
            for (int k = i; k < kinds; k++) if (many[k] > many[most]) most = k;
            (what[i], what[most], many[i], many[most]) = (what[most], what[i], many[most], many[i]);
            gist.U(what[i], 10); gist.U(many[i], 6);
        }
        p.GistLength = gist.Finish();
    }

    /// <summary>Of the packs whose turn it is, those this player gets now, the most overdue first. Those in view come more often.</summary>
    int ChoosePacks(Guest g, in Scan.Eye eye, Scratch my)
    {
        int taken = 0;
        float want = 0f;
        var (take, near, late) = (my.Take, my.Near, my.Late);
        // told every second tick: what was packed at the one between as well
        for (int turn = InTurns ? 1 : 0; turn >= 0; turn--)
        foreach (var p in _turn[(Tick + Rounds - turn) % Rounds])
        {
            if (p.Length == 0) continue; // cut anew this tick and not packed yet
            var to = p.Middle - eye.At;
            float range = (p.Air ? AirRange : GroundRange) + p.Radius, d2 = to.LengthSquared();
            if (d2 > range * range) continue;
            float d = MathF.Sqrt(d2);
            // everybody in there is told one by one already
            if (g.Circle.Whole && d + p.Radius < Enter - 5f) continue;
            bool by = d < Enter + p.Radius;
            float flat = MathF.Sqrt(to.X * to.X + to.Z * to.Z);
            bool inView = flat < p.Radius + 8f || Vector3.Dot(to, eye.Flat) > flat * 0.6f - p.Radius;
            int every = d < 40f ? 1 : d < 110f ? 2 : d < 400f ? 4 : 6;
            if (!inView) every = Math.Min(every * 3, 9);
            want += (float)p.Size(by) / every;
            float over = (Tick - g.PackAt[p.Slot]) / (Rounds * every * g.Slower);
            if (over < 0.92f) continue;
            if (taken == take.Length) { if (late[taken - 1] >= over) continue; taken--; }
            int put = taken++;
            for (; put > 0 && late[put - 1] < over; put--) (late[put], take[put], near[put]) = (late[put - 1], take[put - 1], near[put - 1]);
            (late[put], take[put], near[put]) = (over, p, by);
        }
        // want = bytes a tick at the wished rate; slower for all alike when that is too much
        float room = Protocol.Longest * (g.Circle.Whole ? 0.7f : PackShare);
        g.Want += (want - g.Want) * 0.08f;
        g.Wide = MayWiden && g.Want > room * (g.Wide ? 0.9f : 1.05f);
        if (g.Wide) room = Protocol.Longest - 20f;
        g.Slower = Math.Max(g.Wide ? 1f : 0.34f, g.Slower + (want / room - g.Slower) * 0.08f);
        return taken;
    }
    /// <summary>Of a packet, the most that packs may take while the circle wants more.</summary>
    const float PackShare = 0.45f;

    /// <summary>In a crowd so big that the packs do not fit, a second packet a tick with nothing but packs. Gives how many packs are left.</summary>
    int TellWide(Guest g, Scratch my, int taken)
    {
        var w = new BitWriter(g.More);
        w.U(Protocol.Crowd, 8); w.U(0, 32); w.U((uint)Tick, 32);
        int fit = 0, size = 12;
        for (int i = 0; i < taken; i++)
        {
            int one = my.Take[i].Size(my.Near[i]);
            if (size + one > Protocol.Longest) continue;
            size += one;
            (my.Take[fit], my.Take[i], my.Near[fit], my.Near[i]) = (my.Take[i], my.Take[fit], my.Near[i], my.Near[fit]);
            fit++;
        }
        w.U((uint)fit, 5);
        for (int i = 0; i < fit; i++) { my.Take[i].Copy(ref w, my.Near[i]); g.PackAt[my.Take[i].Slot] = Tick; }
        int length = w.Finish();
        length = g.Line.Close(g.More, length);
        _wire.Send(g.More.AsSpan(0, length), g.Address);
        Array.Copy(my.Take, fit, my.Take, 0, taken - fit);
        Array.Copy(my.Near, fit, my.Near, 0, taken - fit);
        return taken - fit;
    }
    /// <summary>May huge crowds cost a player 128 KB/s instead of 64? Half the people would be shown later otherwise.</summary>
    public bool MayWiden = true;
}
