using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sapien.Combat;

namespace Sapien.Loot
{
    // Over a border to the server beside this one, between two ticks. A character's save has what is kept for good; this is what a player would miss at once
    // beside it: their piles, chests that are still empty, what a trait counts, and which of their requests was answered last.
    public sealed partial class Belongings
    {
        static void Put<T>(BinaryWriter w, in T v) where T : unmanaged => w.Write(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in v)));
        static T Take<T>(BinaryReader r) where T : unmanaged
        {
            T v = default;
            r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(new Span<T>(ref v)));
            return v;
        }

        public void Pack(BinaryWriter w)
        {
            Put(w, in Goods);
            for (int i = 0; i < _piles.Length; i++)
            {
                w.Write(_piles[i] != null);
                if (_piles[i] is not { } p) continue;
                w.Write(p.Id); Put(w, in p.At); w.Write(p.Expires); Put(w, in p.Items);
            }
            foreach (int at in _refill) w.Write(at);
            Put(w, in _rng);
            w.Write(_lastPile); w.Write(_tick); w.Write(_killUntil); w.Write(_hurtUntil); w.Write(_undyingAt); w.Write(_fought); w.Write(_lastSkill);
            w.Write(Trade?.Mine.Ack ?? 0); w.Write(Bank?.Mine.Ack ?? 0);
            w.Write(Market?.Mine.Ack ?? 0); w.Write(Market?.Mine.Start ?? 0); w.Write(Market?.Mine.Buyout ?? 0); w.Write(Market?.Mine.Hours ?? 24);
            w.Write(Body.Doings?.News.Ack ?? 0);
            w.Write(Raid != null);
            Raid?.Pack(w);
        }

        /// <summary>After <see cref="Restore"/>, with trade, bank, market and raid in place.</summary>
        public void Unpack(BinaryReader r)
        {
            Goods = Take<Goods>(r);
            for (int i = 0; i < _piles.Length; i++)
                _piles[i] = r.ReadBoolean() ? new Pile { Id = r.ReadByte(), At = Take<System.Numerics.Vector3>(r), Expires = r.ReadInt32(), Items = Take<PileSlots>(r) } : null;
            for (int i = 0; i < _refill.Length; i++) _refill[i] = r.ReadInt32();
            _rng = Take<LootRng>(r);
            (_lastPile, _tick, _killUntil, _hurtUntil, _undyingAt, _fought, _lastSkill) = (r.ReadByte(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadUInt16());
            byte trade = r.ReadByte(), bank = r.ReadByte(), market = r.ReadByte();
            var (start, buyout, hours) = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
            byte doings = r.ReadByte();
            if (Trade != null) Trade.Mine.Ack = trade;
            if (Bank != null) Bank.Mine.Ack = bank;
            if (Market != null) (Market.Mine.Ack, Market.Mine.Start, Market.Mine.Buyout, Market.Mine.Hours) = (market, start, buyout, hours);
            if (Body.Doings != null) Body.Doings.News.Ack = doings;
            if (r.ReadBoolean() && Raid != null) Raid.Unpack(r);
            Version++;
        }

        // ---------------------------------------------------------------- those on the other side

        /// <summary>What the neighbour's server has to know to weigh hits by and on this player: what they wear and their level.</summary>
        public byte[] Weight()
        {
            var to = new byte[Unsafe.SizeOf<GearSlots>() + 4];
            MemoryMarshal.Write(to, in Worn);
            MemoryMarshal.Write(to.AsSpan(to.Length - 4), in Goods.Xp);
            return to;
        }

        Belongings(Body body) => Body = body;

        /// <summary>For the copy of a neighbour's player: it weighs hits, and owns nothing.</summary>
        public static Belongings OfCopy(Body body, ReadOnlySpan<byte> weight)
        {
            var g = new Belongings(body);
            g.Goods.Gear = MemoryMarshal.Read<GearSlots>(weight);
            g.Goods.Xp = MemoryMarshal.Read<int>(weight.Slice(weight.Length - 4));
            return g;
        }
    }

    public sealed partial class Raider
    {
        /// <summary>Outside a dungeon and on foot: what the save has is all there is, but for the last answer and a few choices.</summary>
        internal void Pack(BinaryWriter w)
        {
            byte[] mine = MemoryMarshal.AsBytes(new ReadOnlySpan<RaidGoods>(in Mine)).ToArray();
            w.Write(mine);
            w.Write(MemoryMarshal.AsBytes(new ReadOnlySpan<LootRng>(in _rng)));
        }

        internal void Unpack(BinaryReader r)
        {
            r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(new Span<RaidGoods>(ref Mine)));
            r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(new Span<LootRng>(ref _rng)));
            Changed();
        }

        /// <summary>They go on at the server beside this one: nobody here has them on their list any more.</summary>
        public void Moves() => Zone?.Known.Remove(this);
    }
}
