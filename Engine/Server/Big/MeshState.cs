using System;
using System.Numerics;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sapien.Loot;
using Sapien.Net;


namespace NetLab
{
    /// <summary>Bytes between machines.</summary>
    sealed unsafe class Parcel
    {
        public byte[] B = new byte[4096]; public int W, R; public int Commit;
        public void Put<T>(in T v) where T : unmanaged { int n = sizeof(T); if (W + n > B.Length) Array.Resize(ref B, Math.Max(B.Length * 2, W + n)); Unsafe.WriteUnaligned(ref B[W], v); W += n; }
        public T Get<T>() where T : unmanaged { if (R + sizeof(T) > W) throw new Exception("parcel too short"); var v = Unsafe.ReadUnaligned<T>(ref B[R]); R += sizeof(T); return v; }
        public bool More => R < W;
        /// <summary>Leave room for a count that is known later.</summary>
        public int Hole() { Put(0); return W - 4; }
        public void Fill(int at, int v) => Unsafe.WriteUnaligned(ref B[at], v);
        public void Clear() { W = R = 0; }
    }

    /// <summary>
    /// Something of worth on its way from one character to another: a pile for a kill, or an item given away. It waits with the
    /// sender, is sent only once the sender's state with it is safe elsewhere, and is dropped only once the receiver's state
    /// with it is safe elsewhere. The receiver remembers the number, so sending twice changes nothing.
    /// </summary>
    struct Grant { public ulong Number, Token, Item; public int To, Level, Kind, Sent; public bool Gift; public Vector3 At; }

    /// <summary>What travels with a character besides the rules' own state. Tokens stand for items in the books of this test: one per pile, never two alike.</summary>
    sealed class Baggage { public readonly List<ulong> Tokens = new(); public readonly List<Grant> Out = new(); public readonly ulong[] Seen = new ulong[64]; public int SeenAt; public uint Count; public int Touched;
        public bool Knows(ulong n) => Array.IndexOf(Seen, n) >= 0; public void Remember(ulong n) => Seen[SeenAt++ & 63] = n; }

    /// <summary>Every bit of a character that the next machine needs to carry on exactly.</summary>
    static class Luggage
    {
        public static void Save(Parcel p, BigPlayer c, Baggage x, bool full, int tick)
        {
            p.Put(c.S); p.Put(c.Hp); p.Put(c.RespawnTick); p.Put(c.LastExternal); p.Put(c.Shots); int hole = p.Hole(), n = 0;
            for (int i = 0; i < GamePlayer.OwnedWords; i++) if (full || c.OwnedChanged[i] == tick) { p.Put((byte)i); p.Put(c.Owned[i]); n++; }
            p.Fill(hole, n); bool rest = full || n > 0 || x.Touched == tick; p.Put(rest); if (!rest) return;
            p.Put(c.Gear); p.Put(c.Wallet); for (int i = 0; i < 4; i++) p.Put(c.GearLook[i]);
            for (int i = 0; i < GamePlayer.PileCount; i++) { var q = c.Piles[i]; p.Put(q != null); if (q == null) continue; p.Put(q.Id); p.Put(q.At); p.Put(q.Until); p.Put(q.Count); for (int k = 0; k < q.Count; k++) p.Put(q.Items[k].Bits); }
            p.Put(x.Tokens.Count); foreach (var t in x.Tokens) p.Put(t); for (int i = 0; i < 64; i++) p.Put(x.Seen[i]); p.Put(x.SeenAt); Save(p, x);
        }
        static void Save(Parcel p, Baggage x) { p.Put(x.Count); p.Put(x.Out.Count); foreach (var g in x.Out) p.Put(g); }
        static void Load(Parcel p, Baggage x) { x.Count = p.Get<uint>(); int n = p.Get<int>(); x.Out.Clear(); for (int i = 0; i < n; i++) x.Out.Add(p.Get<Grant>()); }

        public static void Load(Parcel p, BigPlayer c, Baggage x, int tick)
        {
            c.S = p.Get<Own>(); c.Hp = p.Get<int>(); c.RespawnTick = p.Get<int>(); c.LastExternal = p.Get<int>(); c.Shots = p.Get<int>();
            for (int n = p.Get<int>(); n > 0; n--) { int i = p.Get<byte>(); c.SetOwned(i, p.Get<ulong>(), tick); }
            if (!p.Get<bool>()) return; c.Gear = p.Get<GearSlots>(); c.Wallet = p.Get<Wallet>(); for (int i = 0; i < 4; i++) c.GearLook[i] = p.Get<int>();
            for (int i = 0; i < GamePlayer.PileCount; i++) { if (!p.Get<bool>()) { c.Piles[i] = null; continue; } var q = c.Piles[i] = new Pile { Id = p.Get<ulong>(), At = p.Get<Vector3>(), Until = p.Get<int>(), Count = p.Get<int>() }; for (int k = 0; k < q.Count; k++) q.Items[k] = new Item(p.Get<ulong>()); }
            x.Tokens.Clear(); for (int n = p.Get<int>(); n > 0; n--) x.Tokens.Add(p.Get<ulong>()); for (int i = 0; i < 64; i++) x.Seen[i] = p.Get<ulong>(); x.SeenAt = p.Get<int>(); Load(p, x);
        }

        public static void Save(Parcel p, Mob m, Baggage x, bool full, int tick)
        {
            p.Put(m.Pos); p.Put(m.Yaw); p.Put(m.Brain); p.Put(m.Hp); p.Put(m.Reached); p.Put(m.Target); p.Put(m.Attacker); p.Put(m.Candidate); p.Put((byte)m.HelperCount); for (int i = 0; i < m.HelperCount; i++) p.Put((ushort)m.Helpers[i]);
            p.Put(m.From); p.Put(m.To); p.Put(m.Aim); p.Put(m.MoveStart); p.Put(m.MoveEnd); p.Put(m.BoltAt); p.Put(m.BoltTo); p.Put((byte)m.StruckCount); for (int i = 0; i < m.StruckCount; i++) p.Put((ushort)m.Struck[i]); p.Put(m.StrikeTick); p.Put(m.Deaths);
            bool rest = full || x.Touched == tick; p.Put(rest); if (rest) Save(p, x);
        }
        public static void Load(Parcel p, Mob m, Baggage x)
        {
            m.Pos = p.Get<Vector3>(); m.Yaw = p.Get<float>(); m.Brain = p.Get<Sapien.Mobs.MobBrainState>(); m.Hp = p.Get<int>(); m.Reached = p.Get<bool>(); m.Target = p.Get<int>(); m.Attacker = p.Get<int>(); m.Candidate = p.Get<int>(); m.HelperCount = p.Get<byte>(); for (int i = 0; i < m.HelperCount; i++) m.Helpers[i] = p.Get<ushort>();
            m.From = p.Get<Vector3>(); m.To = p.Get<Vector3>(); m.Aim = p.Get<Vector3>(); m.MoveStart = p.Get<int>(); m.MoveEnd = p.Get<int>(); m.BoltAt = p.Get<int>(); m.BoltTo = p.Get<Vector3>(); m.StruckCount = p.Get<byte>(); for (int i = 0; i < m.StruckCount; i++) m.Struck[i] = p.Get<ushort>(); m.StrikeTick = p.Get<int>(); m.Deaths = p.Get<int>(); m.CornerCount = 0;
            if (p.Get<bool>()) Load(p, x);
        }
    }
}
