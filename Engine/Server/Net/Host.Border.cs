using System.Diagnostics;
using System.Net;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Player;
using Sapien.Skills;

namespace Sapien.Online;

/// <summary>
/// One world on several machines. Each server decides about whoever stands on its own land and keeps copies of those of its neighbour who are near
/// enough to be seen or shot at. All servers do the same tick at the same moment, and at its end each hands the other what is new, so nobody is
/// shown later for being on the other side. A hit goes where the one who was hit belongs; everything else that is done to a copy (a shove, a heal, a slow) is found
/// by comparing it with what came, and goes there too.
/// <para>Whoever crosses is handed over between two ticks. Their game has had a second line to the other server since long before, so nothing is
/// said twice, nothing is asked, and the next word simply comes from there.</para>
/// </summary>
public sealed partial class Host
{
    /// <summary>Metres from the border: copies at every tick; players' games get to know the server behind it; handed over; and doors shut again.</summary>
    const float Close = 130f, DoorFrom = 100f, Over = 3f, DoorShut = 150f;
    /// <summary>Ticks between two crossings of the same player; ticks without a word after which the neighbour takes nobody; and after which its people are gone.</summary>
    const int Settled = 15, Silent = 5, Vanished = 300;
    /// <summary>Copies run on by themselves for so many ticks when the neighbour is late.</summary>
    const int RunOn = 12;
    /// <summary>Seconds at the end of a tick that this server waits for the neighbour's word about the same tick.</summary>
    public double WaitsFor = 0.004;

    /// <summary>What the game gives along when a player goes to the neighbour, and does with it there.</summary>
    public Func<Body, byte[]>? Packs;
    public Action<Body, byte[]>? Unpacks;
    /// <summary>A copy of somebody came into the world, or goes out of it.</summary>
    public Action<Body>? CopyCame, CopyLeft;
    /// <summary>What the game wants the neighbour to know of a player who stands here, to weigh hits: null when nothing is new since that version. And hears of theirs.</summary>
    public delegate byte[]? Shows(Body b, ref int version);
    public Shows? Showing;
    public Action<Body, byte[]>? Shown;
    /// <summary>What this server tells a neighbour of itself when they meet; <see cref="Went"/> is given the neighbour's.</summary>
    public byte[] Introduction = [];
    /// <summary>The neighbour has said that it has them: the handover that began with <see cref="Packs"/> is done.</summary>
    public Action<Body, byte[]>? Went;
    /// <summary>After <see cref="CameBack"/>: the line is there again, and the neighbour never got them.</summary>
    public Action<Body>? Sure;

    readonly List<Neighbour> _neighbours = [];
    readonly Copy?[] _copyOf;
    /// <summary>Those whose door is open here before they have come.</summary>
    readonly Dictionary<int, Guest> _expected = [];
    /// <summary>Bodies with a number of the neighbour's that are ours now.</summary>
    readonly HashSet<int> _adopted = [];
    /// <summary>
    /// To whom each body with somebody else's number went on from here, and to whom each number of ours went. The server that gave a number out
    /// may not see where its body is any more: the word that it is free again goes back the way the body came.
    /// </summary>
    readonly Dictionary<int, Neighbour> _passed = [], _lentTo = [];
    /// <summary>Another one whenever this server starts anew.</summary>
    readonly long _life = BitConverter.ToInt64(RandomNumberGenerator.GetBytes(8));

    /// <summary>A body goes over to this neighbour.</summary>
    void Parted(int id, Neighbour to)
    {
        if (Ours(id)) { Fight.Lent.Add(id); _lentTo[id] = to; }
        else { _adopted.Remove(id); _passed[id] = to; }
    }
    /// <summary>A body is ours from now on.</summary>
    void Got(int id)
    {
        if (Ours(id)) { Fight.Lent.Remove(id); _lentTo.Remove(id); }
        else { _adopted.Add(id); _passed.Remove(id); }
    }
    /// <summary>A neighbour says that nobody has this number any more.</summary>
    void Freed(int id, Neighbour from)
    {
        if (Ours(id)) { Fight.Lent.Remove(id); _lentTo.Remove(id); }
        else if (_passed.Remove(id)) foreach (var n in _neighbours) if (n != from) n.Free(id);
    }
    /// <summary>
    /// What a neighbour has of others' numbers, itself or farther on, told whenever the line begins. Those of ours that went there and are not among them are free, whatever word was
    /// lost on the way. But a neighbour that has started anew does not know whom it had sent on: with more than two servers those numbers stay out.
    /// </summary>
    void Holds(HashSet<int> held, Neighbour of, bool anew)
    {
        foreach (int id in held) if (!Ours(id) && !_adopted.Contains(id)) _passed[id] = of;
        if (anew && _shared > 2) return;
        foreach (var (id, to) in _passed) if (to == of && !held.Contains(id)) Freed(id, of);
        foreach (var (id, to) in _lentTo) if (to == of && !held.Contains(id)) { _lentTo.Remove(id); Fight.Lent.Remove(id); }
    }
    int _shared = 1;
    /// <summary>What happened this tick from here on came from a neighbour, or because of one.</summary>
    int _ownHappened;
    bool _mirroring;
    /// <summary>The clock of <see cref="Run"/>, for keeping step with the neighbours.</summary>
    long _origin;

    /// <param name="beyond">On the neighbour's land: how many metres from ours; elsewhere, below 0: how many from theirs (<see cref="Plot"/>).</param>
    /// <param name="door">Where the neighbour's players knock.</param>
    public void Beside(IBetween line, Func<Vector3, float> beyond, IPEndPoint door) => _neighbours.Add(new Neighbour(this, line, beyond, door));

    /// <summary>
    /// This server's part of the numbers, as one of so many side by side: every body, thing and shot is numbered by one server only. Before anybody comes in.
    /// </summary>
    public void Share(int which, int of)
    {
        if (Fight.Bodies.Count > 0) throw new InvalidOperationException("somebody is here already");
        int part = Protocol.MostBodies / of;
        (Fight.FirstId, Fight.FirstThing, Fight.FirstShot) = (Math.Max(1, which * part), which * (Protocol.MostThings / of), which * (int.MaxValue / of));
        (_which, _firstOwn, _endOwn, _shared) = (which, which * part, (which + 1) * part, of);
    }
    int _which;
    /// <summary>The neighbour through whom each server of the row was last heard.</summary>
    readonly Dictionary<int, Neighbour> _ways = [];
    /// <summary>Not a server's place in the row: word for all of them, or for those next door only.</summary>
    public const int Everyone = 255, NextDoor = 254;

    /// <summary>The last word heard from each server, to one and to all. A word that comes round a second time, by another way, is an old one.</summary>
    readonly Dictionary<(int from, int to), long> _heardLast = [];
    /// <summary>Higher after every start.</summary>
    long _words = DateTime.UtcNow.Ticks;

    /// <summary>What the game has to say to another server of the world, or to all, passed on from one to the next. In order; lost if a line on the way breaks.</summary>
    public void Spread(int to, byte[] what) => Pass(_which, to, ++_words, what, null);
    /// <summary>From which server, and what.</summary>
    public Action<int, byte[]>? Learned;

    void Pass(int from, int to, long number, byte[] what, Neighbour? through)
    {
        if (to < NextDoor && _ways.TryGetValue(to, out var way) && way != through) way.Spread(from, to, number, what);
        else foreach (var n in _neighbours) if (n != through) n.Spread(from, to, number, what);
    }
    void Spreads(int from, int to, long number, byte[] what, Neighbour through)
    {
        if (from == _which || _heardLast.TryGetValue((from, to), out long last) && number <= last) return;
        _heardLast[(from, to)] = number;
        // who is heard first is the shortest way
        if (to >= NextDoor) _ways[from] = through;
        if (to != _which && to != NextDoor) Pass(from, to, number, what, through);
        if (to == _which || to >= NextDoor) Learned?.Invoke(from, what);
    }

    int _firstOwn, _endOwn = int.MaxValue;
    bool Ours(int id) => id >= _firstOwn && id < _endOwn;

    /// <summary>Seconds that the clock of the neighbour farthest off is behind ours; below 0: ahead.</summary>
    public double Apart { get { double most = 0; foreach (var n in _neighbours) if (n.Up && Math.Abs(n.Behind) > Math.Abs(most)) most = n.Behind; return most; } }
    public int Crossed { get; private set; }
    /// <summary>Copies of the neighbours' people that stand here now.</summary>
    public int Copies { get { int n = 0; foreach (var b in _neighbours) n += b.Copies.Count; return n; } }
    /// <summary>In how many ticks a neighbour's word came too late to be told with the same tick, and how many were run late for somebody who had crossed.</summary>
    public int LateWords { get; private set; }
    public int LateTicks { get; private set; }

    /// <summary>What everybody sees of a body beside what <see cref="BodyFacts"/> has.</summary>
    struct Dressed { public Worn Worn; public int Generation, Rounds; }

    /// <summary>Somebody of the neighbour's, as last heard; or somebody of ours, as last told.</summary>
    sealed class Copy
    {
        public Body Body = null!;
        public PlayerState State;
        public PlayerKit Kit;
        public BodyFacts Facts;
        /// <summary>Exactly as they told it: what their next word is a difference to.</summary>
        public PlayerState ToldState;
        public BodyFacts ToldFacts;
        public Dressed Dressed;
        public int AsOf;
        public bool Player;
        /// <summary>Where they were at the last word, and how fast.</summary>
        public Vector3 Told, Way;
        public Vector3 Place => Player ? State.Position : Facts.Place;
        /// <summary>What was told of <see cref="Host.Showing"/>.</summary>
        public int Version;
        /// <summary>Told of within this tick's round.</summary>
        public int Round;
        /// <summary>Not 0: their server has let go of them, and at this tick they are gone, unless another neighbour says that it has them.</summary>
        public int Leaves;
    }

    /// <summary>What a creature's mind would do is done at home.</summary>
    sealed class FarMind(Neighbour of, int id) : IMind
    {
        public void Slow(float fraction, float seconds) => of.Note(Word.Slow, id, fraction, seconds);
        public void Pin(float seconds) => of.Note(Word.Pin, id, seconds);
        public void Shove(Vector3 v) => of.Note(Word.Shove, id, v.X, v.Y, v.Z);
        public void Break(int points) => of.Note(Word.Break, id, points);
        public void Blind(float seconds) => of.Note(Word.Blind, id, seconds);
    }

    enum Word : byte { End, Slow, Pin, Shove, Break, Blind, Hurt, Landed, Paid, Changed, Thing, Touched, Happened, Alarm, Door, Shut, Heard, Freed, Held, Name, Here, Shows, Spread }

    static readonly int s_velocity = Find((ref PlayerState s) => Plain<PlayerState>.WordOf(ref s, ref s.Motor.Velocity)), s_mana = Find((ref PlayerState s) => Plain<PlayerState>.WordOf(ref s, ref s.Skills.Mana));
    static readonly int s_health = Find((ref BodyFacts f) => Plain<BodyFacts>.WordOf(ref f, ref f.Health)), s_hurts = Find((ref BodyFacts f) => Plain<BodyFacts>.WordOf(ref f, ref f.Hurts)), s_landed = Find((ref BodyFacts f) => Plain<BodyFacts>.WordOf(ref f, ref f.Landed));
    delegate int Where<T>(ref T of);
    static int Find<T>(Where<T> where) where T : unmanaged { T one = default; return where(ref one); }

    sealed class Neighbour(Host host, IBetween line, Func<Vector3, float> beyond, IPEndPoint door) : IAbroad
    {
        public readonly IBetween Line = line;
        public readonly Func<Vector3, float> Beyond = beyond;
        public readonly IPEndPoint Door = door;
        /// <summary>Theirs, here; and ours, as they know them.</summary>
        public readonly Dictionary<int, Copy> Copies = [], Shown = [];
        readonly Bale _letter = new(), _notes = new();
        readonly Queue<(byte[] what, long at)> _come = new();
        readonly List<int> _gone = [];
        /// <summary>Whose door the neighbour has open, and whom it has heard knock there.</summary>
        public readonly Dictionary<int, byte[]> Doors = [];
        public readonly HashSet<int> Ready = [];
        int _times, _heard, _cameAt, _silentSince;
        bool _fresh, _begun, _lost;
        byte[] _name = [];
        // keeping step
        long _theirSent, _theirAt;
        double _way = double.MaxValue, _wayNow = double.MaxValue;
        int _wayCount;
        /// <summary>By how much their clock is behind ours, in seconds, as of the last letter.</summary>
        public double Behind;

        public bool Up => _begun && host.Tick - _heard <= Silent;
        /// <summary>Letters come, even if what they tell is too old to count: two that started far out of step are up only once one of them has waited.</summary>
        public bool Writes => _begun && host.Tick - _cameAt <= Silent;

        // ---- what is noted while the tick runs

        public void Note(Word what, int id, float a = 0, float b = 0, float c = 0) { _notes.Put(what); _notes.Put(id); _notes.Put(new Vector3(a, b, c)); }
        void IAbroad.Hurt(Body by, Body who, float damage, in HitInfo info) => Hurt(by?.Id ?? 0, who.Id, damage, in info);
        void Hurt(int by, int who, float damage, in HitInfo info) { _notes.Put(Word.Hurt); _notes.Put(by); _notes.Put(who); _notes.Put(damage); _notes.Put(in info); }
        void IAbroad.Landed(Body who, bool precise, ushort skill) => Note(Word.Landed, who.Id, precise ? 1 : 0, skill);
        void IAbroad.Paid(Body who, Loot.LootSource worth, int level, Vector3 at) => Paid(who.Id, worth, level, at);
        /// <summary>The neighbour who has somebody that this one takes for ours, if it is a third.</summary>
        Neighbour? Farther(int id) => host.Fight.Find(id) is { Abroad: Neighbour n } && n != this ? n : null;
        void Paid(int who, Loot.LootSource worth, int level, Vector3 at) { _notes.Put(Word.Paid); _notes.Put(who); _notes.Put(worth); _notes.Put(level); _notes.Put(at); }

        public void Tell(int slot, in Placed p)
        {
            if (p.Abroad == this) { _notes.Put(Word.Touched); _notes.Put(slot); _notes.Put(p.Start); _notes.Put(p.B.Y); _notes.Put(p.End); return; }
            if (p.Abroad != null || Math.Max(Beyond(p.A), Beyond(p.B)) < -ThingsFrom) return;
            _notes.Put(Word.Thing); _notes.Put(slot);
            _notes.Put(new Thing { Kind = p.Kind, Weapon = p.Weapon, Skill = p.Skill, By = Id(p.By), Start = p.Start, End = p.End, A = p.A, B = p.B });
        }

        public void Tell(in Happening h)
        {
            if (Copies.ContainsKey(h.By) || Copies.ContainsKey(h.Who) || Shown.ContainsKey(h.By) || Beyond(h.At) > -Close) { _notes.Put(Word.Happened); _notes.Put(in h); }
        }
        public void Tell(in Alarm a) { if (Beyond(a.At) > -Close - a.Reach) { _notes.Put(Word.Alarm); _notes.Put(in a); } }

        public void Spread(int from, int to, long number, byte[] what) { _notes.Put(Word.Spread); _notes.Put((byte)from); _notes.Put((byte)to); _notes.Put(number); _notes.Put((ReadOnlySpan<byte>)what); }

        public void Free(int id) => Note(Word.Freed, id);

        // ---- the letter

        /// <summary>The line is new, or gone: what they knew of us counts no more.</summary>
        void Look()
        {
            if (Line.Times == _times) return;
            _times = Line.Times;
            _begun = _lost = false;
            _heard = 0;
            _come.Clear();
            while (_onTheWay.TryDequeue(out var one)) TakeBack(one.guest);
            (_way, _wayNow, _wayCount, _theirSent) = (double.MaxValue, double.MaxValue, 0, 0);
            Anew();
        }

        /// <summary>They know nothing of ours, or no longer: all is told from the start with the next letter.</summary>
        public void Anew()
        {
            foreach (var g in host._guests) if (g.Door == this) (g.Door, g.DoorTold, g.DoorVersion) = (null, false, g.DoorVersion + 1);
            Shown.Clear(); Doors.Clear(); Ready.Clear();
            _notes.Clear();
            _fresh = true;
            if (Line.Times == 0) return;
            int slot = -1;
            foreach (var p in host.Fight.Things) { slot++; if (p.Abroad == null && p.Stands(host.Tick)) Tell(slot, p); }
        }

        /// <param name="due">When this tick was due, on the clock of <see cref="Stopwatch"/>; 0 in made-up time.</param>
        public void Send(long due)
        {
            Look();
            if (_times == 0) { _notes.Clear(); return; }
            int tick = host.Tick;
            FindChanges();
            bool fresh = _fresh;
            _letter.Clear();
            _letter.Put((byte)((_fresh ? 1 : 0) | (_lost ? 2 : 0)));
            _letter.Put(tick);
            _letter.Put(_heard);
            _letter.Put(due);
            _letter.Put(_theirSent);
            int clock = _letter.Length;
            _letter.Put(0L); _letter.Put(0L);
            _fresh = false;

            foreach (var b in host.Fight.Bodies)
            {
                if (b.Abroad != null || host.Spot(b) == 0) continue;
                float into = Beyond(b.Feet);
                Shown.TryGetValue(b.Id, out var had);
                bool close = into > -Close;
                if (!close)
                {
                    // flyers are seen from far away; and nobody flickers who walks along the edge
                    float reach = Online.Look.Flies(b, in host._worn[host.SpotOf(b.Id)]) ? AirRange : GroundRange;
                    if (into < -reach - (had != null ? 20f : 0f)) continue;
                    if (had != null && (tick + b.Id) % Rounds != 0) { had.Round = tick; continue; }
                }
                Show(b, had);
            }
            _letter.Put((ushort)0);
            _gone.Clear();
            foreach (var (id, c) in Shown) if (c.Round != tick) _gone.Add(id);
            foreach (int id in _gone) { Shown.Remove(id); _letter.Put((ushort)id); }
            _letter.Put((ushort)0);
            if (fresh)
            {
                // those with numbers of theirs that we have: all others of them are free again, whatever was lost on the way
                _letter.Put(Word.Held); _letter.Put(host._life);
                _held.Clear();
                _held.UnionWith(host._adopted);
                // not those that went to them: of these they know best
                foreach (var (id, to) in host._passed) if (to != this) _held.Add(id);
                _letter.Put(_held.Count);
                foreach (int id in _held) _letter.Put(id);
                _letter.Put(Word.Name); _letter.Put(host.Introduction);
                // whom of theirs we have by now, and who are therefore not theirs, whatever went wrong on the way
                // those who came and have left the game here since are not theirs either
                _letter.Put(Word.Here); _letter.Put(host._guests.Count + _cameOver.Count);
                foreach (var g in host._guests) _letter.Put(g.TakenFrom == null ? g.Body.Id : 0);
                foreach (int id in _cameOver.Keys) _letter.Put(host.GuestAt(id) == null ? id : 0);
            }
            _letter.Append(_notes);
            _letter.Put(Word.End);
            _notes.Clear();
            // last: whoever goes over is there already, as they are now
            if (Up) for (int i = host._guests.Count - 1; i >= 0; i--) HandOver(host._guests[i]);
            _letter.Put((ushort)0);

            var all = _letter.All;
            long now = Stopwatch.GetTimestamp();
            MemoryMarshal.Write(MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(all), all.Length)[clock..], in now);
            long hold = now - _theirAt;
            MemoryMarshal.Write(MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(all), all.Length)[(clock + 8)..], in hold);
            Line.Send(all);
        }

        void Show(Body b, Copy? had)
        {
            bool fresh = had == null, player = b.Seat != null;
            bool another = !fresh && had!.Body != b;
            if (another) had = null;
            fresh |= another;
            had ??= Shown[b.Id] = new Copy { Body = b };
            had.Round = host.Tick;
            host.Fight.Write(b, out var facts);
            var dressed = new Dressed { Worn = host._worn[host.SpotOf(b.Id)], Generation = host._generation[host.SpotOf(b.Id)], Rounds = host._rounds[host.SpotOf(b.Id)] };
            bool kit = player && (fresh || !Plain<PlayerKit>.Same(in b.Seat!.Kit, in had.Kit)), dress = fresh || !Plain<Dressed>.Same(in dressed, in had.Dressed);
            _letter.Put((ushort)b.Id);
            _letter.Put((byte)((fresh ? 1 : 0) | (player ? 2 : 0) | (kit ? 4 : 0) | (dress ? 8 : 0) | (another ? 16 : 0) | (host.GuestAt(b.Id) is { TakenFrom: not null } ? 32 : 0)));
            if (player) { _letter.Differ(in b.Seat!.State, in had.State); had.State = b.Seat.State; }
            _letter.Differ(in facts, in had.Facts); had.Facts = facts;
            if (player && host.Showing?.Invoke(b, ref had.Version) is { } shows) { _notes.Put(Word.Shows); _notes.Put(b.Id); _notes.Put(shows); }
            if (kit) { _letter.Differ(in b.Seat!.Kit, in had.Kit); had.Kit = b.Seat.Kit; }
            if (dress) { _letter.Differ(in dressed, in had.Dressed); had.Dressed = dressed; }
        }

        /// <summary>Friends on the other side are told of like friends on this one, as far as the copies go.</summary>
        public void Join(Dictionary<int, List<int>> parties) { foreach (var (id, c) in Copies) if (c.Player && parties.TryGetValue(c.Body.Party, out var p)) p.Add(host.SpotOf(id)); }

        // ---- what our fight did to their people

        readonly ushort[] _which = new ushort[Math.Max(Plain<PlayerState>.Words, Plain<BodyFacts>.Words)];

        void FindChanges()
        {
            foreach (var (id, c) in Copies)
            {
                var b = c.Body;
                host.Fight.Write(b, out var facts);
                int inState = b.Seat != null ? Plain<PlayerState>.Differ(in b.Seat.State, in c.State, _which) : 0;
                bool factsToo = !Plain<BodyFacts>.Same(in facts, in c.Facts);
                if (inState == 0 && !factsToo) continue;
                _notes.Put(Word.Changed); _notes.Put(id);
                if (inState > 0)
                {
                    for (int i = 0; i < inState; i++)
                    {
                        int w = _which[i];
                        uint now = Plain<PlayerState>.Word(ref b.Seat!.State, w), was = Plain<PlayerState>.Word(ref c.State, w);
                        if (w >= s_velocity && w < s_velocity + 3) now = BitConverter.SingleToUInt32Bits(BitConverter.UInt32BitsToSingle(now) - BitConverter.UInt32BitsToSingle(was));
                        else if (w == s_mana) now -= was;
                        _notes.Put((ushort)w); _notes.Put(now);
                    }
                    c.State = b.Seat!.State;
                }
                _notes.Put(ushort.MaxValue);
                if (factsToo)
                {
                    int n = Plain<BodyFacts>.Differ(in facts, in c.Facts, _which);
                    for (int i = 0; i < n; i++)
                    {
                        int w = _which[i];
                        uint now = Plain<BodyFacts>.Word(ref facts, w), was = Plain<BodyFacts>.Word(ref c.Facts, w);
                        if (w == s_health || w == s_hurts) now -= was;
                        else if (w == s_landed) now = (now & ~0xFFu) - (was & ~0xFFu) | now & 0xFF;
                        _notes.Put((ushort)w); _notes.Put(now);
                    }
                    c.Facts = facts;
                }
                _notes.Put(ushort.MaxValue);
            }
        }

        void Change(Bale l)
        {
            var b = Ours(l.Get<int>());
            for (int w; (w = l.Get<ushort>()) != ushort.MaxValue;)
            {
                uint v = l.Get<uint>();
                if (b?.Seat == null || w >= Plain<PlayerState>.Words) continue;
                ref uint at = ref Plain<PlayerState>.Word(ref b.Seat.State, w);
                if (w >= s_velocity && w < s_velocity + 3) at = BitConverter.SingleToUInt32Bits(BitConverter.UInt32BitsToSingle(at) + BitConverter.UInt32BitsToSingle(v));
                else if (w == s_mana) at = (uint)Math.Clamp((int)(at + v), 0, b.Seat.Kit.Loadout.ManaMax);
                else at = v;
            }
            var facts = default(BodyFacts);
            if (b != null) host.Fight.Write(b, out facts);
            int health = facts.Health;
            bool any = false;
            for (int w; (w = l.Get<ushort>()) != ushort.MaxValue;)
            {
                uint v = l.Get<uint>();
                if (b == null || w >= Plain<BodyFacts>.Words) continue;
                any = true;
                ref uint at = ref Plain<BodyFacts>.Word(ref facts, w);
                if (w == s_health || w == s_hurts) at += v;
                else if (w == s_landed) at = (at & ~0xFFu) + (v & ~0xFFu) | v & 0xFF;
                else at = v;
            }
            if (!any) return;
            // healed there and struck down here in the same moment: they stay down. Raised there, they are up
            if (health <= 0 && facts.Health > 0 && b!.Seat != null) b.Seat.Kit.Dead = false;
            facts.Health = Math.Clamp(facts.Health, health > 0 ? 1 : 0, Math.Max(1, facts.MaxHealth));
            host.Fight.Read(b!, in facts);
        }

        Body? Ours(int id) => host.Fight.Find(id) is { Abroad: null } b ? b : null;

        // ---- what they say

        /// <summary>Takes in all they have said up to this tick, and runs those on of whom there is no word yet.</summary>
        public void Hear(long until)
        {
            Look();
            int tick = host.Tick;
            while (true)
            {
                while (Line.Take(out long at) is { } l) _come.Enqueue((l, at));
                while (_come.TryPeek(out var next) && BitConverter.ToInt32(next.what, 1) is var of && (of <= tick || (next.what[0] & 1) != 0)) 
                {
                    _come.Dequeue();
                    try { Read(new Bale(next.what), next.at); }
                    // a letter that makes no sense must not stop the world: ask for all of it again
                    catch (InvalidDataException e) { host.Fault?.Invoke(e.Message); Lose(); }
                }
                if (!_begun || _heard >= tick || tick - _heard > Silent) break;
                double left = (until - Stopwatch.GetTimestamp()) / (double)Stopwatch.Frequency;
                if (left <= 0) break;
                Line.Wait(left);
            }
            if (_begun && _heard < tick) host.LateWords++;
            if (_begun && tick - _heard > Vanished) Lose();
            _gone.Clear();
            foreach (var (id, c) in Copies)
            {
                if (c.Leaves != 0 && tick >= c.Leaves) { _gone.Add(id); continue; }
                if (c.AsOf < tick) RunOnTo(c, tick);
                host.Fight.Stood(c.Body);
            }
            foreach (int id in _gone) Drop(id);
        }

        void RunOnTo(Copy c, int tick)
        {
            float ahead = Math.Min(tick - c.AsOf, RunOn) / 60f;
            if (c.Way == default) return;
            var b = c.Body;
            // the change is ours and not the fight's: it is not told back
            if (b.Seat != null) { b.Seat.State.Position = c.Told + c.Way * ahead; c.State.Position = b.Seat.State.Position; }
            else { b.Place = c.Told + c.Way * ahead; c.Facts.Place = b.Place; }
        }

        void Read(Bale l, long at)
        {
            byte how = l.Get<byte>();
            bool fresh = (how & 1) != 0;
            int tick = l.Get<int>();
            int read = l.Get<int>();
            // these have arrived: nobody will send them back
            if (!fresh) while (_onTheWay.Count > 0 && _onTheWay.Peek().tick <= read) { var there = _onTheWay.Dequeue().guest; there.Line.Dispose(); host.Went?.Invoke(there.Body, _name); }
            foreach (var (id, since) in _cameOver) if (read > since) _cameOver.Remove(id);
            long due = l.Get<long>(), echo = l.Get<long>(), sent = l.Get<long>(), hold = l.Get<long>();
            if ((how & 2) != 0 && !_fresh) Anew();
            if (fresh)
            {
                Lose();
                host.Meet(tick);
                // somebody plays here, and they are far from our tick: they come to ours, and begin again
                if (Math.Abs(tick - host.Tick) > Vanished) return;
                (_begun, _lost) = (true, false);
            }
            if (!_begun) { _lost = true; return; }
            (_heard, _cameAt) = (tick, host.Tick);
            (_theirSent, _theirAt) = (sent, at);
            if (at != 0 && due != 0 && echo != 0)
            {
                // half of the quickest way there and back lately; the two machines' clocks need not agree
                _wayNow = Math.Min(_wayNow, (at - echo - hold) / 2.0);
                if (++_wayCount % 120 == 0 || _way == double.MaxValue) (_way, _wayNow) = (_wayNow, _wayCount % 120 == 0 ? double.MaxValue : _wayNow);
                _way = Math.Min(_way, _wayNow);
                Behind = (at - _way - (sent - due) - host.DueAt(tick)) / Stopwatch.Frequency;
            }

            for (int id; (id = l.Get<ushort>()) != 0;) Copied(l, id, tick);
            for (int id; (id = l.Get<ushort>()) != 0;) LetGo(id);
            while (l.Get<Word>() is var word && word != Word.End) Heed(word, l);
            for (int id; (id = l.Get<ushort>()) != 0;) Take(id, l, tick);
        }

        void Copied(Bale l, int id, int tick)
        {
            byte flags = l.Get<byte>();
            bool player = (flags & 2) != 0;
            if ((flags & 16) != 0) Drop(id);
            if (host.Fight.Find(id) is { Abroad: null } ours)
            {
                // taken back when a line broke, and they are over there after all, or went on from there to a third server, which is sure of it (without 32)
                if (host.GuestAt(id) is { TakenFrom: { } from } g && (from == this ? (flags & 1) != 0 : (flags & 32) == 0)) GiveUp(g);
                // the neighbour took back somebody who had arrived here: it will give them up. What it says of them until then is read and left alone
                else { ReadCopy(l, flags, tick, _twins.TryGetValue(id, out var twin) && (flags & 1) == 0 ? twin : _twins[id] = new Copy()); return; }
            }
            Copy? left = null;
            // whoever comes with the number of one who has just left may be the same one, or somebody new
            if ((flags & 1) != 0 && Copies.TryGetValue(id, out var c) && c.Leaves != 0) { left = c; Copies.Remove(id); }
            if (!Copies.TryGetValue(id, out c))
            {
                // another neighbour has said since that they are there
                if ((flags & 1) == 0 && _twins.TryGetValue(id, out var old)) { ReadCopy(l, flags, tick, old); return; }
                if ((flags & 1) == 0) throw new InvalidDataException($"a neighbour told of {id}, whom we do not know");
                Copies[id] = c = new Copy();
            }
            // told from the start: they came from us a moment ago, and the neighbour does not know what we know
            else if ((flags & 1) != 0) (c.ToldState, c.ToldFacts, c.Kit, c.Dressed) = (default, default, default, default);
            c.Leaves = 0;
            int asOf = c.AsOf;
            ReadCopy(l, flags, tick, c);
            if (left != null)
            {
                if (Same(left, c)) Adopt(id, c, left.Body);
                else { Copies[id] = left; Drop(id); Copies[id] = c; }
            }
            if (c.Body == null!)
                foreach (var n in host._neighbours)
                {
                    if (n == this || !n.Copies.TryGetValue(id, out var theirs)) continue;
                    // the same one, who went from them to these; or somebody new with the number of one who left
                    if (!Same(theirs, c)) { n.Drop(id); continue; }
                    n.Copies.Remove(id);
                    n._twins[id] = theirs;
                    Adopt(id, c, theirs.Body);
                }
            if (c.Body == null!)
            {
                c.Body = host.Fight.AddCopy(id, c.Facts.Side, player, this);
                if (host.Spot(c.Body) is var spot and not 0) host._copyOf[spot] = c;
                if (!player) c.Body.Mind = new FarMind(this, id);
                Put(c);
                host.CopyCame?.Invoke(c.Body);
            }
            else Put(c);
            var place = c.Place;
            c.Way = player ? c.State.Motor.Velocity : asOf != 0 && tick > asOf && Vector3.DistanceSquared(place, c.Told) < 4f * (tick - asOf) ? (place - c.Told) * (60f / (tick - asOf)) : default;
            (c.AsOf, c.Told) = (tick, place);
        }
        /// <summary>What they say of those who are ours, or another neighbour's: only one can be right, and until that is settled it is read and left alone.</summary>
        readonly Dictionary<int, Copy> _twins = [];

        static bool Same(Copy a, Copy b) => a.Player == b.Player && a.Dressed.Generation == b.Dressed.Generation;

        /// <summary>A body that was another neighbour's copy is this one's from now on, and nobody who sees it is told of anything.</summary>
        void Adopt(int id, Copy c, Body b)
        {
            (c.Body, b.Abroad) = (b, this);
            if (b.Seat == null) b.Mind = new FarMind(this, id);
            if (host.SpotOf(id) is var spot and not 0) host._copyOf[spot] = c;
        }

        /// <summary>
        /// They have nobody of this number near us any more. Where three servers and more meet, they may have gone from one neighbour to another, whose word comes in a moment.
        /// </summary>
        void LetGo(int id)
        {
            _twins.Remove(id);
            if (!Copies.TryGetValue(id, out var c)) return;
            if (host._neighbours.Count < 2) { Drop(id); return; }
            foreach (var n in host._neighbours)
                if (n != this && n._twins.TryGetValue(id, out var twin) && host.Tick - twin.AsOf <= Silent && Same(twin, c))
                {
                    Copies.Remove(id);
                    n._twins.Remove(id);
                    n.Copies[id] = twin;
                    n.Adopt(id, twin, c.Body);
                    n.Put(twin);
                    return;
                }
            c.Leaves = host.Tick + Silent;
        }

        static void ReadCopy(Bale l, byte flags, int tick, Copy c)
        {
            c.Player = (flags & 2) != 0;
            c.AsOf = tick;
            if (c.Player) c.State = c.ToldState = l.Differ(in c.ToldState);
            c.Facts = c.ToldFacts = l.Differ(in c.ToldFacts);
            if ((flags & 4) != 0) c.Kit = l.Differ(in c.Kit);
            if ((flags & 8) != 0) c.Dressed = l.Differ(in c.Dressed);
        }

        void Put(Copy c)
        {
            if (c.Player) (c.Body.Seat.State, c.Body.Seat.Kit) = (c.State, c.Kit);
            host.Fight.Read(c.Body, in c.Facts);
            // so that only what is done here from now on is found to be different
            host.Fight.Write(c.Body, out c.Facts);
        }

        void Lose()
        {
            _gone.Clear(); _gone.AddRange(Copies.Keys);
            foreach (int id in _gone) Drop(id);
            foreach (int id in _expects) host.NotExpected(id, this);
            _expects.Clear();
            (_begun, _lost) = (false, true);
        }
        /// <summary>Who came over from them, and at which tick, until they have heard that we have them.</summary>
        readonly Dictionary<int, int> _cameOver = [];
        /// <summary>Whom of theirs we have a door open for.</summary>
        readonly HashSet<int> _expects = [];

        void Drop(int id)
        {
            if (!Copies.Remove(id, out var c)) return;
            host._copyOf[host.SpotOf(id)] = null;
            host.CopyLeft?.Invoke(c.Body);
            host.Fight.Remove(c.Body);
        }

        void Heed(Word word, Bale l)
        {
            switch (word)
            {
                case Word.Hurt:
                {
                    int by = l.Get<int>(), who = l.Get<int>();
                    float damage = l.Get<float>();
                    var info = l.Get<HitInfo>();
                    // gone or handed on in this very moment: a hit on nobody
                    if (Ours(who) is { } b) host.Fight.Settle(host.Fight.Find(by), b, damage, in info);
                    // they have just gone on to a third server
                    else if (Farther(who) is { } on) on.Hurt(by, who, damage, in info);
                    break;
                }
                case Word.Changed: Change(l); break;
                case Word.Held:
                {
                    _held.Clear();
                    long life = l.Get<long>();
                    for (int n = l.Get<int>(); n > 0; n--) _held.Add(l.Get<int>());
                    host.Holds(_held, this, _theirLife != 0 && life != _theirLife);
                    _theirLife = life;
                    break;
                }
                case Word.Name: _name = l.GetBytes(); break;
                case Word.Here:
                {
                    _held.Clear();
                    for (int n = l.Get<int>(); n > 0; n--) _held.Add(l.Get<int>());
                    for (int i = host._guests.Count - 1; i >= 0; i--)
                    {
                        if (host._guests[i] is not { TakenFrom: { } from } g || from != this) continue;
                        if (_held.Contains(g.Body.Id)) { GiveUp(g); continue; }
                        g.TakenFrom = null;
                        host.Sure?.Invoke(g.Body);
                    }
                    break;
                }
                case Word.Shows:
                {
                    int id = l.Get<int>();
                    var what = l.GetBytes();
                    if (Copies.TryGetValue(id, out var c)) host.Shown?.Invoke(c.Body, what);
                    break;
                }
                case Word.Spread: { int from = l.Get<byte>(), to = l.Get<byte>(); long number = l.Get<long>(); host.Spreads(from, to, number, l.GetBytes(), this); break; }
                case Word.Paid:
                {
                    int id = l.Get<int>();
                    var worth = l.Get<Loot.LootSource>();
                    int level = l.Get<int>();
                    var at = l.Get<Vector3>();
                    if (Ours(id) is { } b) host.PaidAbroad?.Invoke(b, worth, level, at);
                    else Farther(id)?.Paid(id, worth, level, at);
                    break;
                }
                case Word.Thing:
                {
                    int slot = l.Get<int>();
                    var t = l.Get<Thing>();
                    var by = host.Fight.Find(t.By);
                    if (by == null && t.By != 0) break;      // whose it is has left
                    host._mirroring = true;
                    host.Fight.Mirror(slot, new Placed { Kind = t.Kind, Weapon = t.Weapon, Skill = t.Skill, By = by, Start = t.Start, End = t.End, A = t.A, B = t.B }, this);
                    host._mirroring = false;
                    break;
                }
                case Word.Touched: { int slot = l.Get<int>(), start = l.Get<int>(); float lit = l.Get<float>(); host.Fight.Touched(slot, start, lit, l.Get<int>()); break; }
                case Word.Happened: host._fromAbroad.Add(l.Get<Happening>()); break;
                case Word.Alarm: { var a = l.Get<Alarm>(); host._mirroring = true; host.Frighten(a.At, a.Reach); host._mirroring = false; break; }
                case Word.Door:
                {
                    int id = l.Get<int>();
                    var key = l.GetBytes();
                    if (Copies.TryGetValue(id, out var c) && c.Player) { host.Expect(c.Body, key, this); _expects.Add(id); }
                    break;
                }
                default:
                {
                    int id = l.Get<int>();
                    var v = l.Get<Vector3>();
                    var b = Ours(id);
                    switch (word)
                    {
                        case Word.Slow: b?.Mind?.Slow(v.X, v.Y); break;
                        case Word.Pin: b?.Mind?.Pin(v.X); break;
                        case Word.Shove: b?.Mind?.Shove(v); break;
                        case Word.Break: b?.Mind?.Break((int)v.X); break;
                        case Word.Blind: b?.Mind?.Blind(v.X); break;
                        case Word.Landed: b?.Goods?.Landed(v.X != 0, (ushort)v.Y); break;
                        case Word.Heard: if (Doors.ContainsKey(id)) Ready.Add(id); break;
                        case Word.Shut: host.NotExpected(id, this); _expects.Remove(id); break;
                        case Word.Freed: host.Freed(id, this); break;
                        default: throw new InvalidDataException($"a neighbour said {word}");
                    }
                    break;
                }
            }
        }

        readonly HashSet<int> _held = [];
        long _theirLife;

        // ---- going over

        /// <summary>They have somebody after all whom we took back.</summary>
        void GiveUp(Guest g)
        {
            int id = g.Body.Id;
            host.Forget(g);
            host.GaveUp?.Invoke(g.Body);
            host.Went?.Invoke(g.Body, _name);
            host.Fight.Remove(g.Body);
            host.Parted(id, this);
        }

        void HandOver(Guest g)
        {
            var b = g.Body;
            if (b.Abroad != null || g.Greeted < 0 || g.TakenFrom != null) return;
            float into = Beyond(b.Feet);
            if (Doors.ContainsKey(b.Id) ? into < -DoorShut : into < -DoorFrom) { Shut(g); return; }
            if (!Doors.ContainsKey(b.Id))
            {
                // between two borders: one door at a time, that of the nearer one
                if (g.Door is { } other) { if (other.Beyond(b.Feet) + 15f > into && !(into > 0f && other.Beyond(b.Feet) <= 0f)) return; other.Shut(g); }
                var key = RandomNumberGenerator.GetBytes(32);
                Doors[b.Id] = key;
                g.Door = this;
                g.DoorVersion++;
                (g.DoorTold, g.DoorKey) = (false, key);
                _notes.Put(Word.Door); _notes.Put(b.Id); _notes.Put(key);
                return;
            }
            if (into < Over || host.Tick - g.CameAt < Settled || !Ready.Contains(b.Id) || !Shown.ContainsKey(b.Id) || host.MayGo?.Invoke(b) == false) return;

            _letter.Put((ushort)b.Id);
            _letter.Put(b.Seat.Input);
            _letter.Put(g.Numbers);
            g.WriteUnheard(_letter);
            for (int q = 0; q < Circle.Slots; q++) if (g.Circle.Used[q]) _letter.Put((ushort)host._idAt[g.Circle.Who[q]]);
            _letter.Put((ushort)0);
            g.ToThem.Write(_letter); g.FromThem.Write(_letter);
            _letter.Put(host.Packs?.Invoke(b) ?? []);
            host.Fight.Thralls.Leave(b, _thralls);
            foreach (var (t, how) in _thralls)
            {
                // one that strayed so far that the neighbour never saw it is lost
                if (!Shown.ContainsKey(t.Id)) { host.Fight.Remove(t); continue; }
                _letter.Put((ushort)t.Id);
                _letter.Put(in how);
                GoesOver(t);
                t.Mind = new FarMind(this, t.Id);
            }
            _letter.Put((ushort)0);

            host.Forget(g, keep: true);
            _onTheWay.Enqueue((host.Tick, g));
            Doors.Remove(b.Id); Ready.Remove(b.Id);
            b.Seat.Events = default;     // what they did in this tick was done here
            GoesOver(b);
            host.Crossed++;
        }
        readonly List<(Body body, Thralls.Travels how)> _thralls = [];
        /// <summary>Went over, and no word yet that the letter was read.</summary>
        readonly Queue<(int tick, Guest guest)> _onTheWay = new();

        /// <summary>The line broke before the neighbour said that it has them: they play on here. Should it have them after all, that shows when the line is back, and then they are given up.</summary>
        void TakeBack(Guest g)
        {
            int id = g.Body.Id;
            if (!Copies.TryGetValue(id, out var c)) { g.Line.Dispose(); return; }
            ComesOver(id, c);
            (g.TakenFrom, g.Door, g.CameAt) = (this, null, host.Tick);
            host._guests.Add(g);
            host._guestOf[host.SpotOf(id)] = g;
            host._byAddress[g.Address] = g;
            host.CameBack?.Invoke(g.Body);
        }

        /// <summary>One of ours is theirs now, and stays here as a copy.</summary>
        void GoesOver(Body b)
        {
            Shown.Remove(b.Id);
            host.Parted(b.Id, this);
            b.Abroad = this;
            bool player = b.Seat != null;
            var c = Copies[b.Id] = new Copy { Body = b, Player = player, State = player ? b.Seat!.State : default, Kit = player ? b.Seat!.Kit : default, AsOf = host.Tick, Told = b.Feet, Way = player ? b.Seat!.State.Motor.Velocity : default, Dressed = new Dressed { Worn = host._worn[host.SpotOf(b.Id)], Generation = host._generation[host.SpotOf(b.Id)], Rounds = host._rounds[host.SpotOf(b.Id)] } };
            host.Fight.Write(b, out c.Facts);
            host._copyOf[host.SpotOf(b.Id)] = c;
        }

        /// <summary>One of theirs, who stood here as a copy, is ours now.</summary>
        void ComesOver(int id, Copy c)
        {
            Copies.Remove(id);
            host._copyOf[host.SpotOf(id)] = null;
            c.Body.Abroad = null;
            (host._worn[host.SpotOf(id)], host._generation[host.SpotOf(id)], host._rounds[host.SpotOf(id)]) = (c.Dressed.Worn, c.Dressed.Generation, c.Dressed.Rounds);
            host.Got(id);
        }

        void Shut(Guest g)
        {
            if (!Doors.Remove(g.Body.Id)) return;
            Ready.Remove(g.Body.Id);
            Note(Word.Shut, g.Body.Id);
            if (g.Door == this) { (g.Door, g.DoorTold) = (null, false); g.DoorVersion++; }
        }
        /// <summary>They left the game while their door was open.</summary>
        public void Forget(int id) { if (Doors.Remove(id)) { Ready.Remove(id); Note(Word.Shut, id); } }

        void Take(int id, Bale l, int tick)
        {
            var input = l.Get<PlayerInput>();
            var numbers = l.Get<Worn.Four>();
            var c = Copies[id];
            var b = c.Body;
            _expects.Remove(id);
            host._expected.Remove(id, out var g);
            g ??= new Guest(b, new SocketAddress(System.Net.Sockets.AddressFamily.InterNetwork), new Cipher(RandomNumberGenerator.GetBytes(32), [], true), 0, host._most);
            g.ReadUnheard(l);
            g.Numbers = numbers;
            for (int who; (who = l.Get<ushort>()) != 0;) if (host.SpotOf(who) is var spot and not 0) g.Circle.Know(spot, host.Tick);
            g.ToThem.Read(l); g.FromThem.Read(l);
            g.Expected = false;
            g.Alarms = host._firstAlarm + host._alarms.Count - 1;
            var packed = l.GetBytes();
            ComesOver(id, c);
            for (int t; (t = l.Get<ushort>()) != 0;)
            {
                var how = l.Get<Thralls.Travels>();
                var one = Copies[t];
                ComesOver(t, one);
                host.Fight.Thralls.Arrive(b, one.Body, in how);
            }
            (b.Seat.State, b.Seat.Kit, b.Seat.Input) = (c.State, c.Kit, input);
            host._numbers[id] = numbers;
            (g.CameAt, g.Eager, g.HeardAt) = (host.Tick, true, host._now);
            host._guests.Add(g);
            host._guestOf[host.SpotOf(id)] = g;
            _cameOver[id] = host.Tick;
            if (g.Known) host._byAddress[g.Address] = g;
            host.Unpacks?.Invoke(b, packed);
            // their word came late: what they did since is run now
            for (int t = tick + 1; t <= host.Tick; t++)
            {
                host.LateTicks++;
                g.Prepare(t, host.Fight.Twists);
                MotorSimulation.Ziplines = host.Ropes;
                b.Seat.Step(t, host.Solids);
                host.Fight.Late(b);
            }
            host.Fight.Stood(b);
        }
    }

    /// <summary>Somebody of ours had a part in killing something on the other side.</summary>
    public Action<Body, Loot.LootSource, int, Vector3>? PaidAbroad;
    /// <summary>May this player be handed over now? Nobody is while a trade is open, for instance.</summary>
    public Func<Body, bool>? MayGo;

    /// <summary>The line broke while somebody went over: they are here again (after <see cref="Packs"/>), or they are on the other side after all and leave here without a word.</summary>
    public Action<Body>? CameBack, GaveUp;
    /// <summary>Something between two servers went wrong and was put right.</summary>
    public Action<string>? Fault;

    readonly List<Happening> _fromAbroad = [];
    double _now;

    /// <summary>The first word from a neighbour that has been running for a while: a server where nobody plays yet takes its tick.</summary>
    void Meet(int tick)
    {
        if (_guests.Count > 0 || Math.Abs(tick - Tick) <= 1) return;
        if (tick < Tick) return;
        Tick = tick;
        foreach (var n in _neighbours) n.Anew();
    }

    long DueAt(int tick) => _origin == 0 ? 0 : _origin + (long)((_next - (Tick + 1 - tick) / 60.0) * Stopwatch.Frequency);

    /// <summary>At the end of a tick: tells the neighbours, hears them, and settles what their people did to ours.</summary>
    void MeetNeighbours(double now)
    {
        if (_neighbours.Count == 0) return;
        _now = now;
        foreach (int id in _adopted) if (Fight.Find(id) == null) { foreach (var n in _neighbours) n.Free(id); _adopted.Remove(id); }
        foreach (var n in _neighbours) for (int i = 0; i < _happened.Count; i++) n.Tell(in CollectionsMarshal.AsSpan(_happened)[i]);
        _ownHappened = _happened.Count;
        foreach (var n in _neighbours) n.Send(_origin == 0 ? 0 : DueAt(Tick));
        foreach (var g in _expected.Values) g.Open(Tick + 1, _next);
        long until = Stopwatch.GetTimestamp() + (long)(WaitsFor * Stopwatch.Frequency);
        foreach (var n in _neighbours) n.Hear(until);
        // what that led to is told to the neighbours with the next tick, and to our own players now
        for (int i = _ownHappened; i < _happened.Count; i++) foreach (var n in _neighbours) n.Tell(in CollectionsMarshal.AsSpan(_happened)[i]);
        _happened.AddRange(_fromAbroad);
        _fromAbroad.Clear();
        if (_origin == 0) return;
        // in step with the neighbours: whoever is earlier waits
        double behind = 0;
        foreach (var n in _neighbours) if (n.Writes) behind = Math.Max(behind, n.Behind);
        if (behind > 0.0003) _next += Math.Clamp(behind * 0.25, 0, 0.004);
    }

    // ---- the open door

    void Expect(Body b, byte[] key, Neighbour by)
    {
        if (_expected.Remove(b.Id, out var before)) before.Line.Dispose();
        _expected[b.Id] = new Guest(b, new SocketAddress(System.Net.Sockets.AddressFamily.InterNetwork), new Cipher(key, [], true), 0, _most) { Expected = true, AskedBy = by };
    }
    /// <param name="by">Only the neighbour who has them now decides: who had them before may still have a word on the way.</param>
    void NotExpected(int id, Neighbour by) { if (_expected.TryGetValue(id, out var g) && g.AskedBy == by) { _expected.Remove(id); g.Line.Dispose(); } }

    /// <summary>Somebody at the door that a neighbour asked us to open: they are not here yet, but what they press is, and where they can be reached.</summary>
    void HearAtDoor(int id, int length, double now)
    {
        if (!_expected.TryGetValue(id, out var g)) return;
        var from = Address();
        if (!g.Post(_in.AsSpan(0, length), Tick + 1, _next, now)) return;
        g.Address = from;
        if (g.Known) return;
        g.Known = true;
        g.AskedBy?.Note(Word.Heard, id);
    }

    /// <summary>The next server's address and key for a player near the border, told until it is confirmed.</summary>
    static void WriteDoor(ref BitWriter w, Guest g)
    {
        w.U((uint)g.DoorVersion & 255, 8);
        w.B(g.Door != null);
        if (g.Door is not { } n) return;
        Span<byte> address = stackalloc byte[16];
        n.Door.Address.TryWriteBytes(address, out int size);
        w.U((uint)size, 5);
        foreach (byte b in address[..size]) w.U(b, 8);
        w.U((uint)n.Door.Port, 16);
        foreach (byte b in g.DoorKey) w.U(b, 8);
    }
}
