using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Sapien.Combat;

namespace Sapien.Loot
{
    public enum TradeStage : byte
    {
        None,
        /// <summary>Waiting for the other's answer.</summary>
        Asked,
        /// <summary>The other one wants to trade.</summary>
        Invited,
        Open,
    }

    /// <summary>What both put into a trade: this player's eight, then theirs.</summary>
    [InlineArray(Size)] public struct TradeSlots : IItemSlots { public const int Size = TradeSide.Slots * 2; Item _first; public readonly int Length => Size; public readonly Item Get(int i) => this[i]; public void Set(int i, Item it) => this[i] = it; }

    /// <summary>A trade as one of the two sees it: what its owner is sent.</summary>
    public struct TradeNews
    {
        public TradeStage Stage;
        /// <summary>The last request that was carried out, and how it went.</summary>
        public byte Ack; public LootResult Result;
        /// <summary>Goes up with every trade that went through.</summary>
        public byte Done;
        /// <summary>The other one's number in the fight.</summary>
        public int Partner;
        public int Version, Cores, TheirCores, ReadyAt;
        public bool Agreed, TheyAgreed;
        public TradeSlots Offers;
    }

    public sealed partial class Belongings
    {
        /// <summary>Trading with somebody near by. Null where nobody can.</summary>
        public Trader Trade;

        /// <summary>Something went from one player to another in this tick.</summary>
        internal void Traded() { Version++; Passed++; Raid?.Changed(); }
    }

    /// <summary>Everybody on a server who can trade.</summary>
    public sealed class TradeHall
    {
        readonly List<Trader> _all = new();
        internal Trader Find(int id) { foreach (var t in _all) if (t.Body.Id == id) return t; return null; }

        public void Join(Body player) { player.Goods.Trade = new Trader(player, this); _all.Add(player.Goods.Trade); }
        /// <summary>Whoever goes leaves an open trade; nothing has changed hands then.</summary>
        public void Leave(Body player) { if (player.Goods?.Trade is { } t && _all.Remove(t)) t.End(); }

        /// <summary>Once a tick, when everybody's own requests are done and before anything is saved.</summary>
        public void Step(int tick)
        {
            if (_busy.Length < _all.Count) _busy = new bool[_all.Count * 2];
            Each(_all.Count, _asking ??= i => _busy[i] = _all[i].Busy);
            // answering one may give another something to do, so they are asked again
            bool any = false;
            for (int i = 0; i < _all.Count && !any; i++) any = _busy[i];
            for (int i = 0; any && i < _all.Count; i++) if (_busy[i] || _all[i].Busy) _all[i].Step(tick);
        }
        bool[] _busy = Array.Empty<bool>();
        Action<int> _asking;
        /// <summary>See <see cref="Combat.Fight.Each"/>.</summary>
        public Action<int, Action<int>> Each = (n, one) => { for (int i = 0; i < n; i++) one(i); };
    }

    /// <summary>
    /// A player's part in a trade with another one near by. The rules are in <see cref="TradeDeal"/>; both hold the same deal, and each is
    /// sent it from their own side. Things from the bag can be offered anywhere outside a dungeon, those in the Locker while standing at it;
    /// whatever is received goes to the same place on the other side. Server only.
    /// </summary>
    public sealed class Trader
    {
        /// <summary>How close two must stay (metres).</summary>
        public const float Reach = 6f;

        public readonly Body Body;
        public TradeNews Mine;
        /// <summary>Goes up whenever <see cref="Mine"/> changes.</summary>
        public int Version { get; private set; } = 1;
        readonly TradeHall _hall;
        /// <summary>The partner holds the same deal; without one, somebody waits for an answer.</summary>
        Trader _partner;
        TradeDeal _deal;
        bool _asked, _first;
        int _tick;

        internal Trader(Body body, TradeHall hall) => (Body, _hall) = (body, hall);

        Belongings Goods => Body.Goods;
        TradeSide Side => _first ? _deal.A : _deal.B;
        /// <summary>On their feet, outside, not on the way anywhere.</summary>
        bool Able => !Body.Dead && !Goods.Frozen && !Goods.Unsettled && Goods.Raid is not ({ Mine.Inside: true } or { Riding: true });
        bool AtLocker => Goods.Raid?.Zone is { } zone && Belongings.Distance(Body.Feet, zone.Layout.Locker) <= 2.6f + RaidLayout.LockerSlack;
        bool Near(Trader other) => Belongings.Distance(Body.Feet, other.Body.Feet) <= Reach;

        /// <summary>For nearly everybody there is nothing to do.</summary>
        internal bool Busy => _partner != null || TradeEdit.IsTrade(Body.Seat.Input.EditIndex);

        internal void Step(int tick)
        {
            _tick = tick;
            ref var input = ref Body.Seat.Input;
            if (!Goods.Frozen && !Goods.Unsettled && TradeEdit.IsTrade(input.EditIndex) && LootEdit.Sequence(input.EditValue) is var sequence && sequence != Mine.Ack)     // a repeat of the last request does nothing
            {
                Mine.Result = Run(TradeEdit.Op(input.EditIndex), LootEdit.A(input.EditValue), LootEdit.B(input.EditValue));
                Mine.Ack = sequence;
                Version++;
            }
            if (_partner == null) return;
            if (!Able || !Near(_partner)) { End(); return; }
            if (_deal == null || tick % 10 != 0) return;
            int version = _deal.Version;
            var goods = Take();
            _deal.Check(Side, in goods, tick);
            // things from the Locker leave the offer when their owner walks away from it
            bool at = AtLocker;
            for (int i = 0; !at && i < TradeSide.Slots; i++) if (!Side.Items[i].IsEmpty && Side.Places[i] >= TradeDeal.LockerAt) _deal.TakeBack(Side, i, tick);
            if (_deal.Version != version) ShowBoth();
        }

        TradeGoods<BagSlots, LockerSlots> Take() => new()
        {
            Bag = Goods.Goods.Bag, Wallet = Goods.Goods.Wallet, Space = Inventory.Space(in Goods.Goods.Gear),
            Locker = Goods.Raid?.Mine.Locker ?? default, Rank = Goods.Raid?.Mine.Rank ?? 0, HouseRows = Goods.Raid?.Mine.HouseRows ?? 0,
        };

        void Put(in TradeGoods<BagSlots, LockerSlots> g)
        {
            (Goods.Goods.Bag, Goods.Goods.Wallet) = (g.Bag, g.Wallet);
            if (Goods.Raid != null) Goods.Raid.Mine.Locker = g.Locker;
            Mine.Done++;
            Goods.Traded();
        }

        /// <summary>What this player asks for.</summary>
        internal LootResult Run(TradeOp op, int a, int b)
        {
            if (op == TradeOp.Cancel) { End(); return LootResult.Ok; }
            if (!Able) return LootResult.NotNow;
            if (op == TradeOp.Invite) return Invite(a);
            if (_deal == null) return LootResult.NotNow;
            LootResult r;
            switch (op)
            {
                case TradeOp.Offer:
                    if (a >= TradeDeal.LockerAt && !AtLocker) return LootResult.NeedsLocker;
                    var goods = Take();
                    r = _deal.Offer(Side, in goods, a, b, _tick);
                    break;
                case TradeOp.TakeBack: r = _deal.TakeBack(Side, a, _tick); break;
                case TradeOp.Cores: r = _deal.SetCores(Side, in Goods.Goods.Wallet, b, _tick); break;
                case TradeOp.Accept:
                    r = _deal.Agree(Side, a, _tick, out bool done);
                    if (done) return Settle();
                    break;
                default: return LootResult.Ok;
            }
            ShowBoth();
            return r;
        }

        LootResult Invite(int id)
        {
            if (_deal != null) return LootResult.NotNow;
            var other = _hall.Find(id);
            if (other == null || other == this) return LootResult.NothingThere;
            if (!Near(other)) return LootResult.TooFar;
            if (!other.Able) return LootResult.NotNow;
            if (_partner == other)
            {
                if (_asked) return LootResult.Ok;       // still waiting
                _deal = other._deal = new TradeDeal(_tick);
                (_first, other._first) = (true, false);
                ShowBoth();
                return LootResult.Ok;
            }
            if (other._partner != null) return LootResult.NotNow;       // busy with somebody else
            End();
            (_partner, other._partner, _asked, other._asked) = (other, this, true, false);
            ShowBoth();
            return LootResult.Ok;
        }

        LootResult Settle()
        {
            // both must be able to receive in this very tick, whoever of them has had their step already
            if (!_partner.Able || !Near(_partner)) { End(); return LootResult.NotNow; }
            Trader a = _first ? this : _partner, b = _first ? _partner : this;
            var goodsA = a.Take();
            var goodsB = b.Take();
            var r = _deal.Settle(ref goodsA, ref goodsB, _tick);
            if (r != LootResult.Ok)
            {
                ShowBoth();
                if (_first) return r;
                // the deal answers for its first side; seen from the second it is the other way round
                return r is LootResult.BagFull or LootResult.LockerFull ? LootResult.TheyHaveNoRoom : r == LootResult.TheyHaveNoRoom ? LootResult.BagFull : r;
            }
            a.Put(in goodsA);
            b.Put(in goodsB);
            End();
            return LootResult.Ok;
        }

        internal void End()
        {
            if (_partner is not { } other) return;
            Leave();
            if (other._partner == this) other.Leave();
        }

        void Leave() { (_partner, _deal, _asked) = (null, null, false); Show(); }
        void ShowBoth() { Show(); _partner?.Show(); }

        /// <summary>The trade as this side sees it.</summary>
        void Show()
        {
            var n = new TradeNews { Ack = Mine.Ack, Result = Mine.Result, Done = Mine.Done, Partner = _partner?.Body.Id ?? 0 };
            n.Stage = _partner == null ? TradeStage.None : _deal != null ? TradeStage.Open : _asked ? TradeStage.Asked : TradeStage.Invited;
            if (_deal != null)
            {
                TradeSide mine = Side, theirs = _first ? _deal.B : _deal.A;
                (n.Version, n.ReadyAt, n.Agreed, n.TheyAgreed, n.Cores, n.TheirCores) = (_deal.Version, _deal.ReadyAt, mine.Agreed, theirs.Agreed, mine.Cores, theirs.Cores);
                for (int i = 0; i < TradeSide.Slots; i++) { n.Offers.Set(i, mine.Items[i]); n.Offers.Set(TradeSide.Slots + i, theirs.Items[i]); }
            }
            Mine = n;
            Version++;
        }
    }
}
