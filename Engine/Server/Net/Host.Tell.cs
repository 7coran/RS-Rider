using System.Net;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Player;
using Sapien.Twists;

namespace Sapien.Online;

public sealed partial class Host
{
    /// <summary>Metres: everything at full rate within Near; people come into sight at Enter and leave it at Leave.</summary>
    /// <summary>Metres by which the way of one tick may differ from that of the tick before without being news: 2.4 m/s all at once.</summary>
    const float Sudden = 0.04f;
    const float Near = 25f, Enter = 110f, Leaves = 125f, ShotsFrom = 120f, HurtsFrom = 40f, ThingsFrom = 140f;
    const int Past = 64, HappeningBits = 2400, BodiesFrom = 5200, LooksRoom = 160, ThingsAtOnce = 4, GoodsBefore = 2400;

    // What everybody looks like, by tick and spot. Entries of spots nobody has stay behind and are never read.
    readonly int[][] _looks = new int[Past][];
    /// <summary>The last tick at which somebody moved on otherwise than those who are not told of every tick would expect.</summary>
    readonly int[] _sudden;
    readonly int[] _changed, _changedBefore, _generation, _rounds;
    readonly bool[] _hidden;
    readonly Vector3[] _feet;
    readonly Body?[] _who;
    readonly Worn[] _worn;
    /// <summary>The version of their belongings that <see cref="_worn"/> shows.</summary>
    readonly int[] _outfit;
    int _top;
    readonly List<(Thing thing, int news)> _things = [];
    readonly List<int> _thingsNew = [];
    int _thingNews;

    Span<int> At(int tick, int spot) => _looks[tick & Past - 1].AsSpan(spot * Look.Words, Look.Words);

    void Publish()
    {
        // who left: their row stands still a little longer, for whoever has not heard yet
        for (int spot = 1; spot <= _top; spot++)
        {
            if (_who[spot] is { } was && Fight.Find(_idAt[spot]) != was) { _who[spot] = null; _leftAt[spot] = Tick; if (!_hidden[spot] && !_deep[spot]) _hidAt[spot] = Tick; _px[spot] = Nowhere; }
            if (_who[spot] != null || _idAt[spot] == 0) continue;
            if (Tick - _leftAt[spot] < 100) At(Tick - 1, spot).CopyTo(At(Tick, spot));
            else if (Tick - _leftAt[spot] > Empty) Clear(spot);
        }
        foreach (var b in Fight.Bodies)
        {
            int spot = Spot(b);
            if (spot == 0 || _who[spot] == b) continue;
            _who[spot] = b;
            _generation[spot]++;
            (_rounds[spot], _hidAt[spot], _actTick[spot]) = (0, 0, 0);
            _changed[spot] = _changedBefore[spot] = _born[spot] = _looksNews[spot] = Tick;
        }
        _crew.For(Fight.Bodies.Count, _look ??= i => Publish(Fight.Bodies[i]));
        _hiddenNow.Clear();
        _deepNow.Clear();
        for (int spot = 1; spot <= _top; spot++)
        {
            if (_who[spot] == null) continue;
            if (_hidden[spot]) _hiddenNow.Add(spot);
            if (_deep[spot]) _deepNow.Add(spot);
        }
        if (Tick % Rounds == 0)
        {
            foreach (var p in _parties.Values) p.Clear();
            foreach (var g in _guests)
            {
                ref var party = ref CollectionsMarshal.GetValueRefOrAddDefault(_parties, g.Body.Party, out _);
                (party ??= []).Add(SpotOf(g.Body.Id));
            }
            foreach (var n in _neighbours) n.Join(_parties);
            if (_parties.Count > 2 * _guests.Count + 16) _parties.Clear();
        }
        MakePacks();
        Gather();
    }
    Action<int>? _look;
    const float Nowhere = 1e9f;
    readonly Dictionary<int, List<int>> _parties = [];

    /// <summary>Any number of threads, different bodies.</summary>
    void Publish(Body b)
    {
        int spot = SpotOf(b.Id);
        if (spot == 0) return;
        if (_copyOf[spot] is { } copy) (_worn[spot], _generation[spot], _rounds[spot]) = (copy.Dressed.Worn, copy.Dressed.Generation, copy.Dressed.Rounds);
        var now = At(Tick, spot);
        var before = At(Tick - 1, spot);
        if (b.Goods is { } goods && b.Seat != null && b.Abroad == null)
        {
            int version = goods.Version * 7919 + (goods.Raid?.Version ?? 0);
            if (_born[spot] == Tick || _outfit[spot] != version) (_outfit[spot], _worn[spot].Dress) = (version, Outfit.Of(goods).Pack());
        }
        Look.Of(b, in _worn[spot], _generation[spot], _rounds[spot], Tick, now);
        bool born = _born[spot] == Tick;
        if (!born && !now.SequenceEqual(before)) (_changedBefore[spot], _changed[spot]) = (_changed[spot], Tick);
        if (!born && !now[Look.MostHealth..].SequenceEqual(before[Look.MostHealth..])) _looksNews[spot] = Tick;
        if (!born)
        {
            var was = Look.Place(before);
            if (Vector3.DistanceSquared(Look.Place(now) - was, was - Look.Place(At(Tick - 2, spot))) > Sudden * Sudden) _sudden[spot] = Tick;
        }
        if (_looksNews[spot] == Tick || born)
        {
            var size = new BitWriter(Mine().Row);
            Look.WriteLooks(ref size, now);
            _looksBytes[spot] = size.Bits / 8 + 3;
        }
        _feet[spot] = b.Feet;
        _hidden[spot] = b.Seat != null && b.Seat.State.Skills.IsStealthed(Tick);
        _deep[spot] = b.Feet.Y < SecretBelow;
        if (!_hidden[spot] && !_deep[spot]) (_seenAt[spot], _hidAt[spot]) = (b.Feet, Tick);
        // out of sight = out of range
        (_px[spot], _py[spot], _pz[spot]) = (_hidden[spot] ? Nowhere : b.Feet.X, b.Feet.Y, b.Feet.Z);

        _velocity[spot] = Tick - _born[spot] < 5 ? default : (Look.Place(now) - Look.Place(At(Tick - 4, spot))) * 15f;
        if (_velocity[spot].LengthSquared() > 90f * 90f) _velocity[spot] = default; // put somewhere, not running
        if (born) return;
        if (now[Look.Main] != 0 && now[Look.MainStart] != before[Look.MainStart]) (_actTick[spot], _act[spot]) = (Tick, now[Look.Main] & 1023);
        else if (now[Look.Off] != 0 && now[Look.OffStart] != before[Look.OffStart]) (_actTick[spot], _act[spot]) = (Tick, now[Look.Off] & 1023);
        else if (now[Look.Move] != 0 && now[Look.MoveStart] != before[Look.MoveStart]) (_actTick[spot], _act[spot]) = (Tick, now[Look.Move] & 1023);
        else if (now[Look.Rounds] != before[Look.Rounds] && Tick - _actTick[spot] > 6) (_actTick[spot], _act[spot]) = (Tick, Look.ActIsRound);
    }

    /// <summary>What happened this tick, side by side for <see cref="Scan.Heard"/>, and to everybody what concerns themselves.</summary>
    void Gather()
    {
        int n = _happened.Count;
        _where.Room(n);
        foreach (var g in _guests) g.Mine.Clear();
        for (int i = 0; i < n; i++)
        {
            ref readonly var h = ref CollectionsMarshal.AsSpan(_happened)[i];
            var by = SpotOf(h.By) is var whose and not 0 ? _feet[whose] : h.At;
            (_where.X[i], _where.Y[i], _where.Z[i]) = (h.At.X, h.At.Y, h.At.Z);
            (_where.Bx[i], _where.By[i], _where.Bz[i]) = (by.X, by.Y, by.Z);
            _where.Quiet[i] = h.What is What.Hurt or What.Healed or What.Twisted ? ShotsFrom / HurtsFrom * (ShotsFrom / HurtsFrom) : 1f;
            if (GuestAt(h.By) is { } one) { one.Mine.Add(i); if (h.Who != 0 && h.Who != h.By) one.Fights(SpotOf(h.Who), Tick); }
            if (h.Who != h.By && GuestAt(h.Who) is { } other) { other.Mine.Add(i); if (h.By != 0) other.Fights(SpotOf(h.By), Tick); }
        }
    }
    readonly HeardAt _where = new();
    Guest? GuestAt(int id) => _guestOf[SpotOf(id)];

    /// <summary>What a thread needs for one packet.</summary>
    sealed class Scratch(int most)
    {
        public readonly float[] Key = new float[most + 8], Some = new float[most + 8];
        public readonly int[] Who = new int[most + 8];
        public int[] Which = new int[256];
        public readonly ulong[] Turn = new ulong[Circle.Slots], Sorted = new ulong[Circle.Slots];
        public readonly Pack[] Take = new Pack[31];
        public readonly bool[] Near = new bool[31];
        public readonly float[] Late = new float[31];
        public readonly byte[] Row = new byte[256];
    }
    [ThreadStatic] static Scratch? t_scratch;

    /// <summary>One packet for one player. Any number of threads, different players.</summary>
    Scratch Mine() => t_scratch is { } had && had.Key.Length >= _most + 8 ? had : t_scratch = new Scratch(_most);

    void Tell(Guest g)
    {
        var my = Mine();
        var w = new BitWriter(g.Out);
        var sent = g.Next(Tick);
        var body = g.Body;
        int me = body.Id;
        w.U(Protocol.News, 8); w.U(0, 32); w.U((uint)Tick, 32); w.U((uint)me, Protocol.IdBits);
        // how early their input comes, in eighths of a tick, so that they can set their clock (511 = none came); and whether one was missed
        w.U(g.Margin == Guest.NoMargin ? 511 : (uint)Math.Clamp((int)MathF.Floor(g.Margin * 8f), -511, 510) & 1023, 10); g.Margin = Guest.NoMargin;
        w.B(g.Missed); g.Missed = false;

        // Their own body: normally one bit, "you had it right".
        bool wrong = g.Guessed(Tick, out uint guess) && guess != Plain<PlayerState>.Hash(in body.Seat.State) || g.Greeted < 0;
        w.B(wrong);
        if (wrong) { Plain<PlayerState>.Write(ref w, in body.Seat.State, in Guest.Fresh); Interlocked.Increment(ref _corrections); }

        g.Private.Set(new Private { Health = body.Health, MaxHealth = body.MaxHealth, LastHurt = body.LastHurt, Rhythm = body.Rhythm, Landed = body.Landed, Lost = body.Twist.Lost, LostEnd = body.Twist.LostEnd, DownEnd = body.Twist.DownEnd, Kind = _worn[SpotOf(me)].Kind, Mine = g.Numbers }, Tick);
        w.B(g.Kit.Due);
        if (g.Kit.Due) { g.Kit.Write(ref w, Tick); sent.Kit = g.Kit.Version; }
        w.B(g.Private.Due);
        if (g.Private.Due) { g.Private.Write(ref w, Tick); sent.Private = g.Private.Version; }
        TellParcel(ref w, g, sent);
        w.B(g.FromThem.Say > 0);
        if (g.FromThem.Say > 0) { g.FromThem.Say--; g.FromThem.Said(ref w); }
        TellAlarms(ref w, g, sent);

        TellThings(ref w, g, sent);
        TakeHappenings(g);
        g.WriteHappenings(ref w, sent, Tick, Math.Clamp(BodiesFrom - w.Bits, HappeningBits / 3, HappeningBits));
        TellBodies(ref w, g, sent, my);
        sent.Extras = sent.Gone.Count + sent.Looks.Count + sent.Happenings.Count + sent.Things.Count > 0;

        int length = w.Finish();
        length = g.Line.Close(g.Out, length);
        _wire.Send(g.Out.AsSpan(0, length), g.Address);
    }

    /// <summary>What they own, their raid, their trade, their bank, the auction hall and their mailbox, the run of the dungeon they are in or near, and races and events: one part of one of them a packet, and not in one that is long already.</summary>
    void TellParcel(ref BitWriter w, Guest g, Packet sent)
    {
        int which = 0;
        if (g.DoorVersion != 0 && !g.DoorTold) { w.U(8, 4); WriteDoor(ref w, g); sent.Parcel = (8, g.DoorVersion); return; }
        if (g.Body.Goods is { } owned)
        {
            g.Goods.Set(in owned.Goods, owned.Version);
            if (owned.Raid is { } raid)
            {
                (g.Raid ??= new()).Set(in raid.Mine, raid.Version);
                if (raid.Zone is { } zone && (raid.Mine.Inside || Vector3.DistanceSquared(g.Body.Feet, zone.Layout.Outside) < RaidFrom * RaidFrom)) (g.Run ??= new()).Set(in zone.Scene, zone.Version);
            }
        }
        // nobody is told of a trade before the first one that concerns them
        if (g.Body.Goods?.Trade is { Version: > 1 } trade) (g.Trade ??= new()).Set(in trade.Mine, trade.Version);
        if (g.Body.Goods?.Bank is { Version: > 0 } bank) (g.Bank ??= new()).Set(in bank.Mine, bank.Version);
        if (g.Body.Goods?.Market is { Version: > 0 } market) (g.Market ??= new()).Set(in market.Mine, market.Version);
        if (g.Body.Doings is { } does) (g.Doings ??= new()).Set(in does.News, does.Version);
        if (g.Body.Senses is { Version: > 0 } senses) (g.Senses ??= new()).Set(in senses.Mine, senses.Version);
        if (w.Bits < GoodsBefore)
            for (int i = 0; i < 8 && which == 0; i++)
            {
                int k = (Tick + i) % 8 + 1;
                if (k == 8) k = 10;
                if (k switch { 1 => g.Goods.Due, 2 => g.Raid is { Due: true }, 3 => g.Run is { Due: true }, 4 => g.Doings is { Due: true }, 5 => g.Trade is { Due: true }, 6 => g.Bank is { Due: true }, 7 => g.Market is { Due: true }, _ => g.Senses is { Due: true } }) which = k;
            }
        // a letter now and then even when much else waits; and few of them in a crowd that fills the packets
        if (g.ToThem.Any && (which == 0 ? w.Bits < GoodsBefore : (Tick & 3) == 0) && (!g.Wide || (Tick + g.Body.Id) % 6 == 0) && g.ToThem.Due(Tick, g.Patience) is >= 0 and var piece)
        {
            w.U(9, 4);
            g.ToThem.Write(ref w, piece, Tick);
            sent.Parcel = (9, piece);
            return;
        }
        w.U((uint)which, 4);
        if (which != 0) sent.Parcel = (which, which switch { 1 => g.Goods.Write(ref w), 2 => g.Raid!.Write(ref w), 3 => g.Run!.Write(ref w), 4 => g.Doings!.Write(ref w), 5 => g.Trade!.Write(ref w), 6 => g.Bank!.Write(ref w), 7 => g.Market!.Write(ref w), _ => g.Senses!.Write(ref w) });
    }
    /// <summary>Metres from the dungeon's gate within which players are told how the run inside goes.</summary>
    const float RaidFrom = 60f;

    int _corrections;
    /// <summary>How often somebody had to be put right, since the start.</summary>
    public int Corrections => _corrections;

    /// <summary>
    /// What concerns me always; the rest from as far as there is room for. In a great fight nobody can hear of every shot, so the ear
    /// reaches less far the more there is, and farther again when it gets quieter.
    /// </summary>
    void TakeHappenings(Guest g)
    {
        var my = Mine();
        const int AtOnce = 12;
        var all = CollectionsMarshal.AsSpan(_happened);
        int me = g.Body.Id;
        foreach (int i in g.Mine) g.Push(in all[i]);
        if (my.Which.Length < all.Length) my.Which = new int[all.Length * 2];
        int n = Scan.Heard(_where, all.Length, g.Body.Feet, g.Ear, my.Which), pushed = 0;
        for (int i = 0; i < n && pushed < 2 * AtOnce; i++)
        {
            ref readonly var h = ref all[my.Which[i]];
            if (h.By == me || h.Who == me) continue;
            g.Push(in h);
            pushed++;
        }
        if (n > AtOnce || g.Waiting > 40) g.Ear = MathF.Max(8f, g.Ear * 0.9f);
        else if (g.Waiting < 24) g.Ear = MathF.Min(ShotsFrom, g.Ear * 1.02f);
    }

    /// <summary>What is new at once; what came into range, or was not confirmed, within an eighth of a second.</summary>
    void TellThings(ref BitWriter w, Guest g, Packet sent)
    {
        while (g.Things.Count < _things.Count) g.Things.Add(default);
        if ((Tick + g.Body.Id) % 8 == 0) for (int i = 0; i < _things.Count && sent.Things.Count < ThingsAtOnce; i++) TellThing(ref w, g, sent, i);
        else foreach (int i in _thingsNew) if (sent.Things.Count < ThingsAtOnce) TellThing(ref w, g, sent, i);
        w.B(false);
    }

    void TellThing(ref BitWriter w, Guest g, Packet sent, int slot)
    {
        var me = g.Body.Feet;
        ref readonly var one = ref CollectionsMarshal.AsSpan(_things)[slot];
        int news = one.news;
        ref var told = ref CollectionsMarshal.AsSpan(g.Things)[slot];
        if (told.Confirmed == news || told.Sent == news && Tick - told.SentAt < g.Patience || Tick >= one.thing.End && told.Confirmed == 0) return;
        if (Vector3.DistanceSquared(one.thing.A, me) > ThingsFrom * ThingsFrom && Vector3.DistanceSquared(one.thing.B, me) > ThingsFrom * ThingsFrom) return;
        (told.Sent, told.SentAt) = (news, Tick);
        sent.Things.Add((slot, news));
        ref var packed = ref CollectionsMarshal.AsSpan(_thingBits)[slot];
        for (int i = 0, left = packed.Bits; left > 0; i++, left -= 64) w.Raw(packed[i], Math.Min(left, 64));
    }

    /// <summary>A thing as every packet has it: packed once, copied for each player.</summary>
    struct ThingBits { [System.Runtime.CompilerServices.InlineArray(8)] struct Eight { ulong _; } Eight _words; public int Bits; public ulong this[int i] { readonly get => _words[i]; set => _words[i] = value; } }
    readonly List<ThingBits> _thingBits = [];
    readonly byte[] _thingRoom = new byte[80];

    void PackThing(int slot)
    {
        while (_thingBits.Count <= slot) _thingBits.Add(default);
        var w = new BitWriter(_thingRoom);
        w.B(true); w.U((uint)slot, 12); w.U((uint)_things[slot].news, 32);
        Plain<Thing>.Write(ref w, _things[slot].thing, default);
        var packed = new ThingBits { Bits = w.Bits };
        int end = w.Finish();
        _thingRoom.AsSpan(end).Clear();
        if (packed.Bits > 512) throw new InvalidOperationException("a thing has grown past eight words");
        for (int i = 0; i < 8; i++) packed[i] = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(_thingRoom.AsSpan(i * 8));
        _thingBits[slot] = packed;
    }

    /// <summary>
    /// Whom they are told about one by one: the 96 nearest within 110 m, with the crosshair, the party and whoever they fight first.
    /// </summary>
    void Choose(Guest g, in Scan.Eye eye, Scratch my)
    {
        var c = g.Circle;
        var key = my.Key;
        int me = SpotOf(g.Body.Id), count = _top + 1;
        _px[0] = Nowhere;
        // those in the circle already may go a little farther before they leave it
        int inRange = Scan.Keys(_px, _py, _pz, c.SlotOf, count, in eye, Enter, Leaves, key);
        void Set(int spot, float k)
        {
            if (!float.IsPositiveInfinity(key[spot])) inRange--;
            if (!float.IsPositiveInfinity(k)) inRange++;
            key[spot] = k;
        }
        Set(me, float.PositiveInfinity);
        if (SecretBelow > float.NegativeInfinity) inRange -= Veil(g, count, key);
        if (_parties.TryGetValue(g.Body.Party, out var party))
            foreach (int spot in party)
                if (spot != me && spot < count && _who[spot] != null) Set(spot, Scan.Key(_feet[spot], c.SlotOf[spot] != 255, in eye, Leaves) * 0.4f);
        foreach (var (spot, at) in g.Foes) if (at != 0 && Tick - at < 180 && spot < count && !float.IsPositiveInfinity(key[spot])) key[spot] = 0f;

        c.Whole = inRange <= Circle.Most;
        var who = my.Who;
        int n = Scan.Below(key, count, c.Whole ? float.MaxValue : c.Cut, who);
        if (!c.Whole && n < Circle.Most) n = Scan.Below(key, count, float.MaxValue, who);
        if (n > Circle.Most)
        {
            for (int i = 0; i < n; i++) my.Some[i] = key[who[i]];
            float most = Scan.Nth(my.Some.AsSpan(0, n), Circle.Most - 1);
            int level = Circle.Most, m = 0;
            for (int i = 0; i < n; i++) if (key[who[i]] < most) level--;
            for (int i = 0; i < n; i++) if (key[who[i]] < most || key[who[i]] == most && level-- > 0) who[m++] = who[i];
            (n, c.Cut) = (m, most * 1.2f);
        }
        UInt128 keep = 0;
        int fresh = 0, free = 0;
        for (int i = 0; i < n; i++)
        {
            int q = c.SlotOf[who[i]];
            if (q == 255) { who[fresh++] = who[i]; continue; }
            keep |= Circle.Bit(q);
            if (c.Due[q] < 0f) { g.Learnt(q); c.Start(q, Tick); } // back before the goodbye was confirmed: start from nothing
        }
        c.Count = n;
        for (int q = 0; q < Circle.Slots; q++) if (c.Used[q] && (keep >> q & 1) == 0) c.Leave(q);
        for (int i = 0; i < fresh; i++)
        {
            while (free < Circle.Slots && c.Used[free]) free++;
            if (free == Circle.Slots) break;
            (c.Used[free], c.Who[free], c.SlotOf[who[i]]) = (true, who[i], (byte)free);
            c.Start(free, Tick);
        }
        // whose looks they may lack; whoever is told of one by one comes with theirs
        Scan.Behind(g.LooksHas, _looksNews, count, g.Unseen);
        for (int q = 0; q < Circle.Slots; q++) if (c.Used[q]) g.Unseen[c.Who[q] >> 6] &= ~(1UL << (c.Who[q] & 63));
        g.Unseen[me >> 6] &= ~(1UL << (me & 63));
        g.AnyUnseen = g.Unseen.AsSpan().ContainsAnyExcept(0UL);
    }

    void TellBodies(ref BitWriter w, Guest g, Packet sent, Scratch my)
    {
        var c = g.Circle;
        int me = SpotOf(g.Body.Id), partyIs = g.Body.Party;
        ref var motor = ref g.Body.Seat.State.Motor;
        var eye = new Scan.Eye(g.Body.Feet, Maths.Look(motor.ViewYaw, motor.ViewPitch), Maths.Look(motor.ViewYaw, 0f));
        if (g.Body.Seat.Input.Target is var aim and not 0) g.Fights(SpotOf(aim), Tick);
        if ((Tick + g.Body.Id) % Rounds == 0 || g.Eager) { g.Eager = false; Choose(g, in eye, my); }

        int taken = ChoosePacks(g, in eye, my);
        // what somebody looks like who is only known from packs: once, a few in each packet
        // a few packs at a time: mostly everybody in them is known
        int looksRoom, looksMost = looksRoom = Math.Min(LooksRoom, (Protocol.Longest - w.Bits / 8) / 4);
        for (int i = 0; g.AnyUnseen && i < Math.Min(taken, 3) && sent.Looks.Count < LooksAtOnce && looksRoom > 0; i++)
        {
            var p = my.Take[(Tick / Rounds + i) % taken];
            for (int k = 0; k < p.Count && sent.Looks.Count < LooksAtOnce && looksRoom > 0; k++)
            {
                int spot = _order[p.First + k];
                if ((g.Unseen[spot >> 6] >> (spot & 63) & 1) == 0) continue;
                ref int said = ref g.LooksSent[spot];
                if (spot == me || g.LooksHas[spot] >= _looksNews[spot] || said >= _looksNews[spot] && Tick - said < g.Patience || c.SlotOf[spot] != 255 || _who[spot] == null) continue;
                said = Tick;
                looksRoom -= _looksBytes[spot];
                sent.Looks.Add(spot);
            }
        }
        if (g.Wide) taken = TellWide(g, my, taken);
        // half of what is left is for those who are near, whatever else there was to say
        int open = Protocol.Longest - w.Bits / 8 - (looksMost - looksRoom), limit = c.Whole ? open - 100 : open / 2, reserve = 0, kept = 0;
        for (int i = 0; i < taken; i++)
        {
            int size = my.Take[i].Size(my.Near[i]);
            // a neighbourhood so full that it never fits beside the rest gets the packet nearly to itself once it is overdue
            bool alone = i == 0 && kept == 0 && !g.Wide && my.Late[0] > 1.3f && size <= open - RowMost * 2;
            if (!alone && reserve + size > Math.Min(limit, Protocol.Longest * (g.Wide || !c.Whole ? PackShare : 0.8f))) continue;
            reserve += size;
            (my.Take[kept], my.Near[kept++]) = (my.Take[i], my.Near[i]);
        }

        // who is due; those who leave, hide, belong to me or fight me one by one
        var apart = c.Leaving;
        void Apart(int spot) { if (c.SlotOf[spot] is var q and not 255) apart |= Circle.Bit(q); }
        if (_parties.TryGetValue(partyIs, out var party)) foreach (int spot in party) Apart(spot);
        foreach (var (spot, at) in g.Foes) if (at != 0 && Tick - at < 180) Apart(spot);
        var turn = my.Turn;
        // while they are few there is room to tell of everybody at every tick
        float near = c.Whole ? Math.Clamp(Leaves - (c.Count - 32) * 1.6f, Near, Leaves) : Near;
        int n = Scan.Rates(c, _px, _py, _pz, _changed, _sudden, Tick, in eye, near, ref apart, turn);
        for (var left = apart; left != 0; left &= left - 1)
        {
            int q = (int)UInt128.TrailingZeroCount(left), spot = c.Who[q];
            if (!c.Used[q]) continue;
            var b = _who[spot];
            if (c.Due[q] >= 0f && (b == null || _hidden[spot] && b.Party != partyIs)) c.Leave(q);
            if (c.Due[q] < 0f) { if (sent.Gone.Count < 31) sent.Gone.Add(spot); continue; }
            if (_changed[spot] <= c.Base[q]) { c.Due[q] = 0f; continue; }
            c.Due[q] += Scan.Rate(_feet[spot] - eye.At, in eye, near, true);
            if (c.Due[q] >= 0.999f) turn[n++] = Scan.Turn(c.Due[q], q);
        }
        w.U((uint)sent.Gone.Count, 5);
        // one bit: gone from sight, or only gone from the circle and told of in packs from now on
        foreach (int spot in sent.Gone) { w.U((uint)_idAt[spot], Protocol.IdBits); w.B(_who[spot] == null || _hidden[spot] || _deep[spot]); }

        w.U((uint)sent.Looks.Count, 4);
        foreach (int spot in sent.Looks) { w.U((uint)_idAt[spot], Protocol.IdBits); Look.WriteLooks(ref w, At(Tick, spot)); }

        Scan.InTurn(turn, n, my.Sorted);
        turn = my.Sorted;
        int stop = (Protocol.Longest - reserve - RowMost) * 8;
        for (int i = 0; i < n && w.Bits < stop; i++)
        {
            int q = (int)(uint)turn[i], spot = c.Who[q];
            // somebody else by the same number: start from nothing
            if (c.Since[q] < _born[spot]) (c.Base[q], c.Since[q]) = (0, Tick);
            if (i + 6 < n) Fetch((int)(uint)turn[i + 6], c);
            WriteRow(ref w, spot, c.Base[q], my.Row);
            sent.Bodies |= Circle.Bit(q);
            c.Due[q] = Math.Clamp(c.Due[q] - 1f, 0f, 0.9f);
        }
        w.B(false);
        w.U((uint)kept, 5);
        for (int i = 0; i < kept; i++) { my.Take[i].Copy(ref w, my.Near[i]); g.PackAt[my.Take[i].Slot] = Tick; }
    }
    /// <summary>LooksAtOnce: as the count is written. RowMost: bytes that the news about one body can take.</summary>
    const int LooksAtOnce = 15, RowMost = 80;

    // Many players confirm the same few ticks, so the same news about somebody goes to many of them. The first one to need it packs it, the
    // others copy the bits. Four numbers each: tick and length, then up to 192 bits.
    readonly ulong[] _rows;

    /// <summary>
    /// These players are next: have the processor bring what is known of them. What two thousand players know of each other is far more than fits
    /// near a core, and without this half the time went by waiting for it.
    /// </summary>
    unsafe void Bring(int i, bool telling)
    {
        if (!System.Runtime.Intrinsics.X86.Sse.IsSupported) return;
        static void Load(void* at, int bytes) { for (int k = 0; k < bytes; k += 64) System.Runtime.Intrinsics.X86.Sse.Prefetch0((byte*)at + k); }
        // only a hint: it does no harm should the collector move them meanwhile
        static void All<T>(T[] of, int bytes) where T : unmanaged => Load(System.Runtime.CompilerServices.Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(of)), bytes);
        if (i + 2 < _guests.Count) { var later = _guests[i + 2]; Load(*(void**)System.Runtime.CompilerServices.Unsafe.AsPointer(ref later), 640); }
        if (i + 1 >= _guests.Count) return;
        var g = _guests[i + 1];
        var c = g.Circle;
        All(c.Base, Circle.Slots * 4);
        if (!telling)
        {
            All(c.Since, Circle.Slots * 4);
            var said = g.Awaited;
            Load(*(void**)System.Runtime.CompilerServices.Unsafe.AsPointer(ref said), 160);
            return;
        }
        All(c.Who, Circle.Slots * 4); All(c.Due, Circle.Slots * 4);
        All(g.Out, Protocol.Longest);
        All(g.PackAt, 4096);
    }

    /// <summary>Somebody's news will be wanted in a moment: have the processor bring it.</summary>
    unsafe void Fetch(int slot, Circle c)
    {
        if (!System.Runtime.Intrinsics.X86.Sse.IsSupported) return;
        int known = c.Base[slot], back = known == 0 || Tick - known >= Protocol.Kept - 1 ? 0 : Tick - known;
        System.Runtime.Intrinsics.X86.Sse.Prefetch0((ulong*)System.Runtime.CompilerServices.Unsafe.AsPointer(ref _rows[(back * _most + c.Who[slot]) * 4]));
    }

    void WriteRow(ref BitWriter w, int spot, int known, byte[] room)
    {
        int back = known == 0 || Tick - known >= Protocol.Kept - 1 ? 0 : Tick - known;
        var at = _rows.AsSpan((back * _most + spot) * 4, 4);
        ulong head = Volatile.Read(ref at[0]);
        if (head >> 16 == (ulong)Tick)
        {
            int n = (int)(head & 0xFFFF);
            w.Raw(at[1], Math.Min(n, 64));
            if (n > 64) w.Raw(at[2], Math.Min(n - 64, 64));
            if (n > 128) w.Raw(at[3], n - 128);
            return;
        }
        Span<int> nothing = stackalloc int[Look.Words];
        nothing.Clear();
        var x = new BitWriter(room);
        x.B(true); x.U((uint)_idAt[spot], Protocol.IdBits); x.U((uint)back, 5);
        x.B(known != 0 && _changedBefore[spot] <= known); // stood still until the tick before this one
        Look.Write(ref x, At(Tick, spot), back == 0 ? nothing : At(known, spot));
        int bits = x.Bits, end = x.Finish();
        room.AsSpan(end, 8).Clear();
        var words = MemoryMarshal.Cast<byte, ulong>(room.AsSpan(0, 256));
        for (int i = 0, left = bits; left > 0; i++, left -= 64) w.Raw(words[i], Math.Min(left, 64));
        if (bits > 192) return;
        (at[1], at[2], at[3]) = (words[0], words[1], words[2]);
        Volatile.Write(ref at[0], (ulong)Tick << 16 | (uint)bits); // the head last: whoever sees it sees the rest
    }

    /// <summary>What a packet carried, to know what a player has once they confirm it.</summary>
    sealed class Packet
    {
        public int Tick, Kit, Private, Alarms;
        /// <summary>A part of what they own (1), of their raid (2) of the dungeon's run (3), or of races and events (4).</summary>
        public (int which, int told) Parcel;
        /// <summary>Extras: any of the lists holds something. Mostly none does, and each is somewhere else in memory.</summary>
        public bool Confirmed, Extras;
        /// <summary>The slots of the circle whose news it had.</summary>
        public UInt128 Bodies;
        public readonly List<int> Gone = new(32), Looks = new(8), Happenings = new(16);
        public readonly List<(int slot, int news)> Things = new(ThingsAtOnce);
        public void Start(int tick) { (Tick, Kit, Private, Parcel, Alarms, Confirmed, Bodies) = (tick, 0, 0, default, 0, false, 0); if (!Extras) return; Extras = false; Gone.Clear(); Looks.Clear(); Happenings.Clear(); Things.Clear(); }
    }

    /// <summary>One player's connection: their input by tick, and what they have confirmed.</summary>
    sealed class Guest
    {
        public const float NoMargin = float.MaxValue;
        public static readonly PlayerState Fresh = Link.Fresh;
        public struct ThingTold { public int Confirmed, Sent, SentAt; }
        struct Pending { public Happening H; public int Number, SentAt; public bool Done; }

        public readonly Body Body;
        public SocketAddress Address;
        public readonly Cipher Line;
        public readonly uint Salt;
        public double HeardAt;
        public float Margin = NoMargin;
        public bool Missed;
        /// <summary>The neighbour whose door is open to them, and whether they know it. CameAt: when they came over a border.</summary>
        public Neighbour? Door;
        public byte[] DoorKey = [];
        public int DoorVersion, CameAt;
        public bool DoorTold;
        /// <summary>Behind an open door, not come over yet.</summary>
        public bool Expected;
        /// <summary>Went over, but nobody said that they arrived.</summary>
        public Neighbour? TakenFrom;
        /// <summary>Expected here: the neighbour who has them now and asked for the door.</summary>
        public Neighbour? AskedBy;
        public readonly Letters.Out ToThem = new();
        public readonly Letters.In FromThem = new() { Allowed = 0 };
        static void SkipLetter(ref BitReader r) => new Letters.In { Allowed = 0 }.Read(ref r);
        /// <summary>Behind an open door: they have been heard, from <see cref="Address"/>.</summary>
        public bool Known;
        /// <summary>-1 until their first input: they do not know where they stand yet.</summary>
        public int Greeted = -1;
        public Worn.Four Numbers;
        /// <summary>What of this tick concerns them, by place in the list.</summary>
        public readonly List<int> Mine = [];
        /// <summary>Metres from which they hear of other people's shots.</summary>
        public float Ear = ShotsFrom;
        public readonly byte[] Out = new byte[2048], More = new byte[1200];
        public readonly Packet[] Packets = new Packet[Past];
        public readonly Told<PlayerKit> Kit = new();
        public readonly Told<Private> Private = new();
        public readonly ParcelOut<Loot.Goods> Goods = new();
        /// <summary>Only where there is a dungeon.</summary>
        public ParcelOut<Loot.RaidGoods>? Raid;
        public ParcelOut<Loot.RaidScene>? Run;
        /// <summary>Races and events.</summary>
        public ParcelOut<Courses.Doings>? Doings;
        public ParcelOut<Loot.TradeNews>? Trade;
        public ParcelOut<Loot.BankNews>? Bank;
        public ParcelOut<Market.MarketNews>? Market;
        public ParcelOut<Senses.SenseSlots>? Senses;
        /// <summary>The number of the last alarm they have.</summary>
        public int Alarms;
        public readonly Circle Circle;
        /// <summary>The tick up to which they know somebody's looks, and when that was last said. For those in the circle it is <see cref="Circle.Base"/> until they leave it.</summary>
        public readonly int[] LooksHas, LooksSent;
        /// <summary>A bit for each spot whose looks they may lack, as of the last choice of the circle.</summary>
        public readonly ulong[] Unseen;
        public bool AnyUnseen;
        /// <summary>They are about to forget where this one of the circle stood: what they looked like stays known.</summary>
        public void Learnt(int slot) { ref int has = ref LooksHas[Circle.Who[slot]]; if (Circle.Used[slot] && Circle.Base[slot] > has) has = Circle.Base[slot]; }
        /// <summary>When a pack of this name last went to them.</summary>
        public readonly int[] PackAt = new int[1024];
        /// <summary>Bytes a tick their packs would take; whether they get a second packet; how much slower than wished packs come.</summary>
        public float Want, Slower = 1f;
        public bool Wide;
        /// <summary>Whom they fight or aim at, and when last: told of at every tick for three seconds.</summary>
        public readonly (int spot, int at)[] Foes = new (int, int)[8];
        int _foe;
        /// <summary>Choose the circle anew at once: a foe is not in it.</summary>
        public bool Eager;
        public void Fights(int spot, int tick)
        {
            if (spot == 0) return;
            for (int i = 0; i < Foes.Length; i++) if (Foes[i].spot == spot) { Foes[i].at = tick; return; }
            Foes[_foe++ & 7] = (spot, tick);
            if (Circle.SlotOf[spot] == 255) Eager = true;
        }
        /// <summary>Somebody else gets this spot.</summary>
        public void Clear(int spot) { LooksHas[spot] = LooksSent[spot] = 0; if (LastInSight != null) LastInSight[spot] = 0; foreach (ref var foe in Foes.AsSpan()) if (foe.spot == spot) foe = default; }
        public readonly List<ThingTold> Things = [];
        /// <summary>When they last could see or hear somebody on secret ground.</summary>
        public int[]? LastInSight;

        readonly PlayerInput[] _input = new PlayerInput[Past];
        readonly int[] _inputTick = new int[Past], _guess = new int[Past];
        int _newestInput, _confirmed, _round = 6;
        /// <summary>Ticks to wait for a confirmation before saying something again.</summary>
        public int Patience => Math.Clamp(_round + 2, 4, 45);

        // ---- what has come for them since the last tick, read by whichever thread runs them

        const int MailMost = 8, MailLength = 384;
        readonly byte[] _mail = new byte[MailMost * MailLength];
        readonly (int length, double at)[] _letters = new (int, double)[MailMost];
        int _letterCount;
        public bool Bye;

        public void Post(ReadOnlySpan<byte> packet, double at)
        {
            if (packet.Length > MailLength || _letterCount == MailMost) return; // as good as lost on the way
            packet.CopyTo(_mail.AsSpan(_letterCount * MailLength));
            _letters[_letterCount++] = (packet.Length, at);
        }

        /// <summary>Opened at once: for the few who are behind a door. False when it is not from them.</summary>
        public bool Post(Span<byte> packet, int next, double due, double at)
        {
            int length = packet.Length > MailLength ? 0 : Line.Open(packet);
            if (length == 0) return false;
            packet[..length].CopyTo(_mail);
            var r = new BitReader(_mail, 0, length);
            r.U(8); r.U(32);
            HeardAt = at;
            Hear(ref r, next, due - at);
            return true;
        }

        /// <param name="tick">The tick that runs now, which was due at <paramref name="due"/>.</param>
        public void Open(int tick, double due)
        {
            for (int i = 0; i < _letterCount; i++)
            {
                var (length, at) = _letters[i];
                if ((length = Line.Open(_mail.AsSpan(i * MailLength, length))) == 0) continue;
                var r = new BitReader(_mail, i * MailLength, i * MailLength + length);
                uint kind = r.U(8);
                r.U(32);
                HeardAt = at;
                if (kind == Protocol.Bye) Bye = true;
                else if (kind is Protocol.Input or Protocol.Moved) Hear(ref r, tick, due - at);
            }
            _letterCount = 0;
        }

        public Guest(Body body, SocketAddress address, Cipher line, uint salt, int most)
        {
            (Body, Address, Line, Salt) = (body, address, line, salt);
            (Circle, LooksHas, LooksSent, Unseen) = (new Circle(most), new int[most + 8], new int[most + 8], new ulong[most / 64 + 2]);
            for (int i = 0; i < Packets.Length; i++) Packets[i] = new Packet();
        }

        /// <param name="next">The tick that runs next, in <paramref name="until"/> seconds.</param>
        public void Hear(ref BitReader r, int next, double until)
        {
            int newest = (int)r.U(32), confirmed = (int)r.U(32);
            uint more = r.U(32), guess = r.U(16);
            if (r.Bad) return;
            if (r.B())
            {
                // whoever is only at the door is still heard by their own server
                if (Expected) SkipLetter(ref r); else FromThem.Read(ref r);
                if (r.Bad) return;
            }
            Confirm(confirmed, more, next - 1);
            if (newest <= 0) return;
            float margin = newest - next + (float)(until * Protocol.TicksPerSecond);
            if (newest > _newestInput) { _newestInput = newest; Margin = Math.Min(Margin, margin); }
            var before = default(PlayerInput);
            var eye = default(Mm);
            for (int k = 0; k < Link.Repeats; k++)
            {
                int t = newest - k, j = t & Past - 1;
                // what follows is older still, and mostly said before
                bool old = true;
                for (int i = t; i > newest - Link.Repeats && old; i--) old = i < next || _inputTick[i & Past - 1] == i;
                if (old) break;
                var one = InputWire.Read(ref r, in before, t, ref eye);
                before = one;
                if (r.Bad) break;
                if (t < next || t >= next + Past - 4 || _inputTick[j] == t) continue;
                (_input[j], _inputTick[j], _guess[j]) = (one, t, k == 0 && guess != 0 ? (int)guess : -1);
                if (Greeted < 0) Greeted = t;
            }
        }

        /// <summary>Packets not confirmed yet, a bit for each of the last 64 ticks.</summary>
        ulong _open;
        /// <summary>The packet they will most likely confirm next.</summary>
        public Packet Awaited => Packets[_confirmed + 1 & Past - 1];
        public Packet Next(int tick) { var p = Packets[tick & Past - 1]; p.Start(tick); _open |= 1UL << (tick & 63); return p; }
        static ulong BitReverse(ulong v)
        {
            v = v >> 1 & 0x5555555555555555 | (v & 0x5555555555555555) << 1;
            v = v >> 2 & 0x3333333333333333 | (v & 0x3333333333333333) << 2;
            v = v >> 4 & 0x0F0F0F0F0F0F0F0F | (v & 0x0F0F0F0F0F0F0F0F) << 4;
            return System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(v);
        }

        void Confirm(int newest, uint more, int now)
        {
            if (newest > now || newest <= 0) return;
            // said so, and not booked yet
            for (ulong said = (1 | (ulong)more << 1) & BitOperations.RotateRight(BitReverse(_open), 63 - (newest & 63)); said != 0; said &= said - 1)
            {
                int t = newest - BitOperations.TrailingZeroCount(said);
                var p = Packets[t & Past - 1];
                if (p.Tick != t || p.Confirmed) continue;
                p.Confirmed = true;
                _open &= ~(1UL << (t & 63));
                Circle.Confirm(p.Bodies, t);
                if (p.Extras)
                {
                    foreach (int spot in p.Gone) if (Circle.SlotOf[spot] is var q and not 255 && Circle.Due[q] < 0f) { Learnt(q); Circle.Free(q); }
                    foreach (int spot in p.Looks) if (t > LooksHas[spot]) LooksHas[spot] = t;
                    foreach (int n in p.Happenings) { ref var h = ref _queue[n % _queue.Length]; if (h.Number == n) h.Done = true; }
                    foreach (var (slot, news) in p.Things) { ref var h = ref CollectionsMarshal.AsSpan(Things)[slot]; h.Confirmed = Math.Max(h.Confirmed, news); }
                }
                Kit.Confirm(p.Kit);
                Private.Confirm(p.Private);
                if (p.Parcel.which == 1) Goods.Confirm(p.Parcel.told); else if (p.Parcel.which == 2) Raid!.Confirm(p.Parcel.told); else if (p.Parcel.which == 3) Run!.Confirm(p.Parcel.told); else if (p.Parcel.which == 4) Doings!.Confirm(p.Parcel.told); else if (p.Parcel.which == 5) Trade!.Confirm(p.Parcel.told); else if (p.Parcel.which == 6) Bank!.Confirm(p.Parcel.told); else if (p.Parcel.which == 7) Market!.Confirm(p.Parcel.told); else if (p.Parcel.which == 8) DoorTold |= p.Parcel.told == DoorVersion; else if (p.Parcel.which == 9) ToThem.Confirm(p.Parcel.told); else if (p.Parcel.which == 10) Senses!.Confirm(p.Parcel.told);
                Alarms = Math.Max(Alarms, p.Alarms);
            }
            if (newest <= _confirmed) return;
            _confirmed = newest;
            _round += (now - newest - _round) / 4;
        }

        /// <summary>This tick's input; when it has not come, the keys stay as they were and nothing is pressed.</summary>
        public void Prepare(int tick, Twist twists)
        {
            ref var input = ref Body.Seat.Input;
            int k = tick & Past - 1;
            if (_inputTick[k] == tick) input = _input[k];
            else
            {
                input.Jump = input.Dash = input.Fire = input.Interact = input.QuestOpEvent = default;
                (input.EditIndex, input.InterpolationTick) = (0, 0);
                Missed = _newestInput != 0;
            }
            (Body.Seat.Kit.Dead, Body.Seat.Kit.Twists, Body.Seat.Kit.Party) = (Body.Dead, twists, Body.Seat.Party);
            Kit.Set(in Body.Seat.Kit, tick);
        }

        /// <summary>What they think came out of this tick, as a hash.</summary>
        public bool Guessed(int tick, out uint guess)
        {
            int k = tick & Past - 1;
            guess = (uint)_guess[k];
            return _inputTick[k] == tick && _guess[k] >= 0;
        }

        // ---- what happened, until it is confirmed or too old to matter

        const int TooOld = 60;
        readonly Pending[] _queue = new Pending[128];
        int _first = 1, _nextNumber = 1;

        /// <summary>How many are waiting to be told or confirmed.</summary>
        public int Waiting => _nextNumber - _first;

        public void Push(in Happening h)
        {
            if (_nextNumber - _first >= _queue.Length) _first++;
            _queue[_nextNumber % _queue.Length] = new Pending { H = h, Number = _nextNumber, SentAt = -1000 };
            _nextNumber++;
        }

        /// <summary>What they have not confirmed goes with them to the next server, under the same numbers.</summary>
        public void WriteUnheard(Bale to)
        {
            to.Put(_nextNumber);
            for (int n = _first; n < _nextNumber; n++) if (_queue[n % _queue.Length] is { Done: false } p && p.Number == n) { to.Put(n); to.Put(in p.H); }
            to.Put(0);
        }
        public void ReadUnheard(Bale from)
        {
            _first = _nextNumber = from.Get<int>();
            for (int n; (n = from.Get<int>()) != 0;)
            {
                _first = Math.Min(_first, n);
                _queue[n % _queue.Length] = new Pending { H = from.Get<Happening>(), Number = n, SentAt = -1000 };
            }
            // numbers between that were confirmed
            for (int n = _first; n < _nextNumber; n++) if (_queue[n % _queue.Length].Number != n) _queue[n % _queue.Length] = new Pending { Number = n, Done = true };
        }

        public void WriteHappenings(ref BitWriter w, Packet sent, int tick, int bits)
        {
            while (_first < _nextNumber && _queue[_first % _queue.Length] is var p && (p.Done || tick - p.H.Tick > TooOld)) _first++;
            int end = Math.Min(w.Bits + bits, (Protocol.Longest - 100) * 8);
            for (int n = _first; n < _nextNumber && w.Bits + Happening.Most < end; n++)
            {
                ref var p = ref _queue[n % _queue.Length];
                if (p.Done || tick - p.SentAt < Patience || tick - p.H.Tick > TooOld) continue;
                p.SentAt = tick;
                sent.Happenings.Add(n);
                w.B(true); w.U((uint)n, 10);
                p.H.Write(ref w, tick);
            }
            w.B(false);
        }
    }
}
