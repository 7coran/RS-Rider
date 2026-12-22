using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Twists;

namespace Sapien.Online;

public sealed partial class Link
{
    const int Kept = Protocol.Kept;

    /// <summary>Somebody else: their last looks by tick while they are told of one by one, and their way from packs while they are not.</summary>
    sealed class Person
    {
        int[]? _looks, _ticks;
        public int Newest;
        /// <summary>Told of one by one; in the list of those to be drawn.</summary>
        public bool Near, Listed;
        /// <summary>What they look like, from whichever word came last. No health and no doings in here.</summary>
        public readonly int[] Looks = new int[Look.Words];
        public int LooksTick;
        public readonly FarPath Path = new();
        public FarBody Body;
        /// <summary>What a pack said they did last, and when; rounds they fired since.</summary>
        public int Act, ActTick, Rounds;

        public Span<int> At(int tick) => _looks.AsSpan((tick & Kept - 1) * Look.Words, Look.Words);
        public bool Has(int tick) => tick > 0 && _ticks != null && _ticks[tick & Kept - 1] == tick;
        public bool Older(int tick) => _ticks == null || _ticks[tick & Kept - 1] < tick;
        public void Keep(int tick, ReadOnlySpan<int> row)
        {
            _looks ??= new int[Kept * Look.Words];
            (_ticks ??= new int[Kept])[tick & Kept - 1] = tick;
            row.CopyTo(At(tick));
        }
        /// <summary>
        /// Those farther off are not told of every tick, and run on by themselves in between. When news then says otherwise, what is seen glides
        /// over the difference instead of leaping. Nobody told of at every tick, as whoever is near or aimed at, ever has one.
        /// </summary>
        Vector3 _slip; double _slipAt;
        public Vector3 Slip(double moment) => _slip == default ? default : _slip * MathF.Exp(-(float)Math.Clamp(moment - _slipAt, 0, 120) * 0.16f);
        public void Slips(Vector3 by, double moment) { by += Slip(moment); (_slip, _slipAt) = (by.LengthSquared() is > 1e-6f and < 36f ? by : default, moment); }
        public void Forget() { _slip = default; if (_ticks != null) Array.Clear(_ticks); Newest = 0; }
        public void Know(int tick, ReadOnlySpan<int> row)
        {
            if (tick <= LooksTick) return;
            // somebody else by the same number
            if (LooksTick != 0 && Looks[Look.Kind] >> 20 != row[Look.Kind] >> 20) { Path.Forget(); Body.On = false; ActTick = 0; }
            row[Look.MostHealth..].CopyTo(Looks.AsSpan(Look.MostHealth));
            LooksTick = tick;
        }
    }

    readonly Person?[] _people = new Person?[Protocol.MostBodies];
    readonly List<int> _here = [];

    /// <summary>The ids of everybody I am told about, in no order. Ask <see cref="Get"/> for each: some of them cannot be shown yet.</summary>
    public ReadOnlySpan<int> InSight => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_here);

    void List(Person p, int id) { if (!p.Listed) { p.Listed = true; _here.Add(id); } }
    void Unlist(Person p, int id) { (p.Listed, p.Near, p.Body.On) = (false, false, false); p.Path.Forget(); _here.Remove(id); }

    void ReadBodies(ref BitReader r, int tick)
    {
        int gone = (int)r.U(5);
        for (int i = 0; i < gone; i++)
        {
            int id = (int)r.U(Protocol.IdBits);
            bool altogether = r.B();
            if (r.Bad) return;
            if (_people[id] is not { Listed: true } p || tick < p.Newest) continue;
            if (altogether) Unlist(p, id); else if (p.Near) Recede(p, id);
        }
        Span<int> now = stackalloc int[Look.Words], nothing = stackalloc int[Look.Words];
        nothing.Clear();
        for (int i = (int)r.U(4); i > 0 && !r.Bad; i--)
        {
            int id = (int)r.U(Protocol.IdBits);
            Look.ReadLooks(ref r, now);
            if (!r.Bad) (_people[id] ??= new Person()).Know(tick, now);
        }
        while (r.B() && !r.Bad)
        {
            int id = (int)r.U(Protocol.IdBits), back = (int)r.U(5);
            bool stood = r.B();
            var p = _people[id] ??= new Person();
            if (back != 0 && !p.Has(tick - back)) { r.Bad = true; return; }
            ReadOnlySpan<int> before = back == 0 ? nothing : p.At(tick - back);
            Look.Read(ref r, now, before);
            if (r.Bad) return;
            // somebody else by the same number, or back after a while: what was is no way to where they are
            if (back == 0 && tick > p.Newest && (!p.Near || p.Newest != 0 && p.At(p.Newest)[Look.Kind] >> 20 != now[Look.Kind] >> 20)) p.Forget();
            bool late = p.Near && !p.Body.On && tick - p.Newest > 2 && id != _target;
            var shown = Vector3.Zero;
            late = late && Exact(p, View, out shown, out _, out _);
            // they stood until the tick before this one: as long ago as it may be that we heard of them
            if (stood && back > 1 && p.Older(tick - 1)) p.Keep(tick - 1, before);
            // or a moment before that, when the first word of them setting off was lost
            else if (back == 0 && p.Near && p.Newest != 0 && tick - (stood ? 1 : 3) is var until && until > p.Newest) p.Keep(until, p.At(p.Newest).ToArray());
            if (p.Older(tick)) p.Keep(tick, now);
            if (tick <= p.Newest) continue;
            p.Know(tick, now);
            if (!p.Near) Approach(p, id, tick, Look.Place(now));
            p.Newest = tick;
            if (late && Exact(p, View, out var really, out _, out _)) p.Slips(shown - really, View);
            List(p, id);
        }
        ReadPacks(ref r, tick);
    }

    // ---- from a pack into the circle and out again

    /// <summary>Told of one by one from now on. Whoever was drawn from packs runs on to where they really are.</summary>
    void Approach(Person p, int id, int tick, Vector3 at)
    {
        p.Near = true;
        // whom I aim at must stand where the server will look for them
        if (id == _target) p.Body.On = false;
        if (!p.Body.On) return;
        if (tick > p.Path.Tick) p.Path.CatchUp(tick, at, View);
    }

    /// <summary>Out of the circle: carry on from where they were drawn until a pack brings news.</summary>
    void Recede(Person p, int id)
    {
        p.Near = false;
        int last = p.Newest;
        if (!Exact(p, View, out var drawn, out _, out _) || last == 0) { Unlist(p, id); return; }
        var row = p.At(last);
        var (at, way) = (Look.Place(row), Vector3.Zero);
        for (int t = last - 1; t > last - 12 && t > 0; t--) if (p.Has(t)) { way = (at - Look.Place(p.At(t))) * (60f / (last - t)); break; }
        if (way.LengthSquared() > 90f * 90f) way = default;
        if (!p.Body.On) p.Body.Begin(drawn, way, true);
        if (p.Path.Tick >= last) return;
        p.Path.Begin(last, at, way, View);
        (p.Path.Dead, p.Path.Grounded, p.Path.Turn, p.Path.Flies) = (((Seen)row[Look.Flags] & Seen.Dead) != 0, ((Seen)row[Look.Flags] & Seen.Grounded) != 0, (byte)(row[Look.Facing] >> 5 & 31), ((Seen)row[Look.Flags] & Seen.Flying) != 0);
        (p.ActTick, p.Rounds) = (0, row[Look.Rounds]);
    }

    readonly int[] _inPack = new int[64];

    void ReadPacks(ref BitReader r, int tick)
    {
        for (int packs = (int)r.U(5); packs > 0 && !r.Bad; packs--)
        {
            bool near = r.B(), air = r.B();
            r.Align();
            int n = ReadPeople(ref r, tick, air);
            r.Align();
            if (r.Bad || n == 0) return;
            if (near)
            {
                for (int i = 0; i < n; i++)
                    if (r.B())
                    {
                        int act = (int)r.U(10), at = tick - (int)r.U(4) * 4;
                        if (_people[_inPack[i]] is { Near: false } p && at > p.ActTick + 4) Did(p, act, at);
                    }
            }
            else
                for (int k = (int)r.U(2); k > 0; k--)
                {
                    // so many of them did this: it does not matter who, from there
                    int act = (int)r.U(10), many = (int)r.U(6);
                    for (int i = 0; i < many; i++) if (_people[_inPack[(i * 7 + tick) % n]] is { Near: false } p && tick - p.ActTick > 30) Did(p, act, tick);
                }
            r.Align();
        }
    }

    static void Did(Person p, int act, int tick)
    {
        if (act == Look.ActIsRound) p.Rounds++; else p.Act = act;
        p.ActTick = tick;
    }

    int ReadPeople(ref BitReader r, int tick, bool air)
    {
        int n = (int)r.U(6), ox = (int)r.U(17) - 65536, oy = (int)r.U(14) - 4096, oz = (int)r.U(17) - 65536, bx = (int)r.U(4), by = (int)r.U(4), bz = (int)r.U(4), bg = (int)r.U(4);
        float per = r.U(5) / 4f;
        int id = (int)r.U(Protocol.IdBits);
        for (int i = 0; i < n; i++)
        {
            if (i > 0) id += (int)r.U(bg);
            var at = new Vector3(ox + (int)r.U(bx), oy + (int)r.U(by), oz + (int)r.U(bz)) * 0.1f;
            var way = Vector3.Zero;
            if (r.B()) way = new Vector3((int)r.U(5) - 16, (int)r.U(5) - 16, (int)r.U(5) - 16) * per;
            byte turn = (byte)r.U(5);
            bool gone = r.B(), dead = r.B(), grounded = r.B();
            if (r.Bad || id >= _people.Length) { r.Bad = true; return 0; }
            _inPack[i] = id;
            if (id == Me) continue;
            var p = _people[id] ??= new Person();
            if (tick <= p.Path.Tick || tick <= p.Newest && !p.Near) continue;
            if (gone) { if (p.Listed && !p.Near) Unlist(p, id); continue; }
            if (p.Near && !p.Body.On) continue;
            p.Path.Flies = air;
            p.Path.Hear(tick, at, way, View, p.Near);
            (p.Path.Dead, p.Path.Grounded, p.Path.Turn) = (dead, grounded, turn);
            List(p, id);
        }
        return n;
    }

    /// <summary>Metres from me within which a far body minds walls and floors.</summary>
    const float MindsWalls = 50f;

    /// <summary>One tick of everybody who is not drawn exactly: a step after the place the news says.</summary>
    void StepFar()
    {
        for (int i = _here.Count - 1; i >= 0; i--)
        {
            int id = _here[i];
            var p = _people[id]!;
            ref var b = ref p.Body;
            if (p.Near && !b.On) continue;
            double when = View - p.Path.Late(View);
            bool exact = p.Near && when >= p.Path.Tick, known = exact ? Exact(p, when, out var aim, out _, out _) : p.Path.At(View, out aim);
            // so late that their exact way of then is forgotten: after where they are now
            if (!known && p.Near) known = Exact(p, View, out aim, out _, out _);
            if (!known)
            {
                if (p.Near) b.On = false; else Unlist(p, id);
                continue;
            }
            if (!b.On) b.Begin(aim, p.Path.Way, false);
            var flags = p.Near ? (Seen)p.At(p.Newest)[Look.Flags] : p.Path.Flies ? Seen.Flying : 0;
            bool grounded = p.Near ? (flags & Seen.Grounded) != 0 : p.Path.Grounded;
            bool there = b.Step(aim, (flags & Seen.Flying) != 0, grounded, Vector3.DistanceSquared(aim, _mine.Position) < MindsWalls * MindsWalls ? _solids : null);
            if (exact && there && when >= View - 0.01) b.On = false;
        }
    }

    // ---- to be drawn

    /// <summary>Somebody at the moment that is being shown. False when they are not in sight, or not yet at that moment.</summary>
    public bool Get(int id, out Other o) => Get(id, View, out o);

    /// <summary>Who is in my way at the moment an input was given: just whom the server finds there (<see cref="Fight.Beside"/>).</summary>
    public void Beside(in PlayerInput input, Vector3 at, ref Bystanders near)
    {
        near.Clear();
        var (tick, part) = Bystanders.Moment(in input);
        int party = Kit.Party;
        foreach (int id in _here)
        {
            if (id == Me || _people[id] is not { Near: true } p || p.LooksTick == 0 || !Exact(p, tick - 1, out var from, out _, out var turned)) continue;
            if (MathF.Abs(from.X - at.X) > 2f * Bystanders.Around || MathF.Abs(from.Z - at.Z) > 2f * Bystanders.Around || !Exact(p, tick, out var to, out _, out _)) continue;
            var o = default(Other);
            Wear(p.Looks, ref o);
            o.Flags = (Seen)(p.At(turned.Row)[Look.Flags] & 0xFFFF);
            if (o.Is(Seen.Dead) || o.Is(Seen.Down) || o.Side is not (Side.Players or Side.Monsters) || o.Side == Side.Players && (party == 0 || o.Party == party)) continue;
            var (wide, tall) = FoeWire.Build(in o);
            near.Add(id, from, to, part, wide, tall, at);
        }
    }

    public bool Get(int id, double moment, out Other o)
    {
        o = default;
        if ((uint)id >= _people.Length || _people[id] is not { Listed: true } p || p.LooksTick == 0) return false;
        const float degrees = 360f / 1024f;
        o.Id = id;
        o.Visible = 1f;
        if (p.Near)
        {
            if (!Exact(p, moment, out o.Feet, out o.Velocity, out var turned)) return false;
            o.Feet += p.Slip(moment);
            var s = p.At(turned.Row);
            (o.Yaw, o.Pitch, o.Facing) = (turned.Yaw * degrees, turned.Pitch, turned.Facing * degrees);
            (o.Flags, o.Mode, o.Pose, o.Jumps) = ((Seen)(s[Look.Flags] & 0xFFFF), (MotorMode)(s[Look.Flags] >> 16 & 15), (TwistPose)(s[Look.Flags] >> Look.PoseAt & 7), (byte)(s[Look.Flags] >> Look.JumpsAt & 7));
            o.Health = s[Look.Health];
            Wear(s, ref o);
            (o.Main, o.MainStart, o.Rounds) = ((ushort)s[Look.Main], Look.Since(s[Look.MainStart], turned.Row), (byte)s[Look.Rounds]);
            if (o.Player) (o.Off, o.Move, o.OffStart, o.MoveStart) = ((ushort)s[Look.Off], (ushort)s[Look.Move], Look.Since(s[Look.OffStart], turned.Row), Look.Since(s[Look.MoveStart], turned.Row));
            else (o.More[0], o.More[1], o.More[2], o.More[3]) = (s[Look.Off], s[Look.OffStart], s[Look.Move], s[Look.MoveStart]);
        }
        else
        {
            if (!p.Body.On) return false;
            Wear(p.Looks, ref o);
            o.Coarse = true;
            o.Yaw = o.Facing = p.Path.Turn * (360f / 32f);
            o.Flags = (p.Path.Dead ? Seen.Dead : 0) | (p.Path.Grounded ? Seen.Grounded : 0) | (p.Path.Flies ? Seen.Flying : 0);
            (o.Health, o.Rounds) = (p.Path.Dead ? 0 : o.MaxHealth, (byte)p.Rounds);
            if (p.Act != 0 && p.ActTick != 0 && Tick - p.ActTick < 120) (o.Main, o.MainStart) = ((ushort)p.Act, p.ActTick);
        }
        if (p.Body.On) (o.Feet, o.Velocity, o.Visible) = (Vector3.Lerp(p.Body.Was, p.Body.At, _part), p.Body.Way, p.Body.Visible);
        return true;
    }

    static void Wear(ReadOnlySpan<int> s, ref Other o)
    {
        (o.Side, o.Kind, o.Party, o.MaxHealth) = ((Side)(s[Look.Kind] >> 16 & 15), (ushort)s[Look.Kind], s[Look.Party], s[Look.MostHealth]);
        o.Player = (s[Look.Kind] & Look.NoSeat) == 0;
        (o.Weapon, o.OffWeapon) = ((WeaponKind)(s[Look.Weapons] & 255), (WeaponKind)(s[Look.Weapons] >> 8));
        for (int i = 0; i < 4; i++) o.Dress[i] = s[Look.Dress + i];
        for (int i = 0; i < 4; i++) o.Shape[i] = s[Look.Shape + i];
    }

    struct Turned { public int Row; public float Yaw, Pitch, Facing; }

    /// <summary>Between two moments the server told of.</summary>
    bool Exact(Person p, double moment, out Vector3 at, out Vector3 velocity, out Turned turned)
    {
        (at, velocity, turned) = (default, default, default);
        int floor = (int)Math.Floor(moment), a = 0, b = 0;
        for (int t = Math.Min(floor, p.Newest), end = Math.Max(1, p.Newest - Kept + 1); t >= end; t--) if (p.Has(t)) { a = t; break; }
        for (int t = Math.Max(floor + 1, p.Newest - Kept + 1); t <= p.Newest; t++) if (p.Has(t)) { b = t; break; }
        // before the first word that is still kept they stood there
        if (a == 0) { if (b == 0 || !p.Near) return false; (a, b, moment) = (b, 0, b); }
        var s = p.At(a);
        at = Look.Place(s);
        turned = new Turned { Row = a, Yaw = s[Look.Yaw], Pitch = s[Look.Pitch], Facing = s[Look.Facing] };
        if (b != 0)
        {
            var n = p.At(b);
            float f = (float)((moment - a) / (b - a));
            var to = Look.Place(n);
            velocity = (to - at) * (Protocol.TicksPerSecond / (float)(b - a));
            at = Vector3.Lerp(at, to, f);
            static float Turn(float from, int to, float f) => from + (((int)(to - from) + 512 & 1023) - 512) * f;
            (turned.Yaw, turned.Facing, turned.Pitch) = (Turn(turned.Yaw, n[Look.Yaw], f), Turn(turned.Facing, n[Look.Facing], f), turned.Pitch + (n[Look.Pitch] - turned.Pitch) * f);
            return true;
        }
        // Nothing newer yet. Whoever turns or stops is told of at once, so no news means on as before; after twice the usual pause they stand still.
        int before = 0;
        for (int t = a - 1; t > a - 12 && t > 0; t--) if (p.Has(t)) { before = t; break; }
        if (before != 0 && _latest - a <= 2 * (a - before) + 2)
        {
            var step = (at - Look.Place(p.At(before))) / (a - before);
            velocity = step * Protocol.TicksPerSecond;
            if (step.Length() < 1f) at += step * (float)Math.Min(moment - a, 2 * (a - before) + 2);
        }
        return true;
    }

    // ---------------------------------------------------------------- what happened

    readonly List<Happening> _waiting = [];
    readonly int[] _heard = new int[1024];
    int _newestHappening;

    void ReadHappenings(ref BitReader r, int tick)
    {
        while (r.B() && !r.Bad)
        {
            int low = (int)r.U(10), number = _newestHappening + ((low - _newestHappening + 512 & 1023) - 512);
            var h = Happening.Read(ref r, tick);
            if (r.Bad || number <= 0 || _heard[number & 1023] == number) continue;
            _heard[number & 1023] = number;
            _newestHappening = Math.Max(_newestHappening, number);
            _waiting.Add(h);
        }
    }

    /// <summary>
    /// The next thing that happened, until false. What I did and what is done to me comes at once; the rest when the others are shown at
    /// that moment, so that a shot leaves with the arm that throws it.
    /// </summary>
    public bool Next(out Happening h)
    {
        for (int i = 0; i < _waiting.Count; i++)
        {
            h = _waiting[i];
            if (h.By != Me && h.Who != Me && h.Tick > View) continue;
            _waiting.RemoveAt(i);
            return true;
        }
        h = default;
        return false;
    }

    // ---------------------------------------------------------------- things that stand

    Thing[] _things = new Thing[64];
    /// <summary>By slot. Ask each whether it <see cref="Thing.Stands"/> at <see cref="Tick"/>.</summary>
    public ReadOnlySpan<Thing> Things => _things;
    readonly Dictionary<int, int> _thingAt = [];
    readonly Queue<int> _newThings = new();
    /// <summary>The next slot whose thing began, changed or was ended early.</summary>
    public bool NextThing(out int slot) => _newThings.TryDequeue(out slot);

    void ReadThings(ref BitReader r)
    {
        while (r.B() && !r.Bad)
        {
            int slot = (int)r.U(12), news = (int)r.U(32);
            var t = Plain<Thing>.Read(ref r, default);
            if (r.Bad || _thingAt.TryGetValue(slot, out int had) && had >= news) continue;
            _thingAt[slot] = news;
            if (slot >= _things.Length) Array.Resize(ref _things, Math.Max(slot + 1, _things.Length * 2));
            if (_things[slot].Kind == PlacedKind.Zipline != (t.Kind == PlacedKind.Zipline)) { if (t.Kind == PlacedKind.Zipline) { _hung.Add(slot); _hung.Sort(); } else _hung.Remove(slot); }
            _things[slot] = t;
            if (_newThings.Count < 1024) _newThings.Enqueue(slot);
        }
    }

    /// <summary>Slots with ropes, lowest first like the server's.</summary>
    readonly List<int> _hung = [];
    /// <summary>The ropes others hung, for my own movement. Fixed ones of the level come first.</summary>
    public (Vector3 a, Vector3 b)[] FixedRopes = [];
    sealed class HeardRopes(Link link) : IZiplineSet
    {
        public int Count => link.FixedRopes.Length + link._hung.Count;
        public bool TryGet(int i, out Vector3 a, out Vector3 b)
        {
            if (i < link.FixedRopes.Length) { (a, b) = link.FixedRopes[i]; return true; }
            ref var t = ref link._things[link._hung[i - link.FixedRopes.Length]];
            (a, b) = (t.A, t.B);
            return t.Stands(link.Tick);
        }
    }

    // ---------------------------------------------------------------- the world my skills see before the server speaks

    /// <summary>The first body on a line as shown now, for the crosshair; <paramref name="far"/> becomes the distance. 0 = nobody.</summary>
    public int UnderLine(Vector3 from, Vector3 way, ref float far, out HitRegion region)
    {
        int first = 0;
        region = HitRegion.None;
        foreach (int id in _here)
        {
            if (!Get(id, out var o) || o.Is(Seen.Dead)) continue;
            var to = o.Feet + Vector3.UnitY - from;
            float along = Vector3.Dot(to, way);
            if (along < -6f || along > far + 6f || to.LengthSquared() - along * along > 36f) continue;
            var f = Volumes(in o);
            float t = f.Sweep(from, way, 0f, far, out var part);
            if (t >= 0f && t < far) (far, first, region) = (t, id, part);
        }
        return first;
    }

    HitboxFrame Volumes(in Other o) => Body.Volumes(ShapeOf(o.Side, o.Kind), o.Feet, Maths.Look(o.Yaw, o.Pitch), o.Is(Seen.Sliding), 0);

    /// <summary>Decides nothing: finds bodies where they are drawn, and passes the rest on to whoever draws it.</summary>
    sealed class SeenWorld(Link link) : ISkillWorld
    {
        public ISkillWorld Pictures = NoSkillWorld.Instance;
        public bool Decides => false;
        public float FirstBody(int who, Vector3 from, Vector3 way, float far) { link.UnderLine(from, way, ref far, out _); return far; }
        public bool TryLock(int who, ushort target, Vector3 eye, Vector3 aim, float maxAngle, out LockAim aimed)
        {
            aimed = default;
            if (!link.Get(target, out var o) || o.Is(Seen.Dead | Seen.Stealthed)) return false;
            var f = link.Volumes(in o);
            aimed = new LockAim { Active = true, Target = target, Position = (f.Torso.A + f.Torso.B) * 0.5f, Velocity = o.Velocity with { Y = 0f } };
            var to = aimed.Position - eye;
            if (to.Length() > LockRules.KeepDistance) return false;
            Vector3 flat = Maths.Unit(to with { Y = 0f }), ahead = Maths.Unit(aim with { Y = 0f });
            return maxAngle >= 180f || Vector3.Dot(flat, ahead) >= MathF.Cos(maxAngle * Maths.ToRadians);
        }
        public void Shoot(in ShotLaunch launch) => Pictures.Shoot(in launch);
        public void Hit(in AreaHit hit) => Pictures.Hit(in hit);
        public void Place(in PlaceRequest request) => Pictures.Place(in request);
        public void Rain(in RainRequest request) => Pictures.Rain(in request);
        public void Channel(in ChannelStrike strike) => Pictures.Channel(in strike);
        public void Status(int who, CombatStatus status, int ticks) => Pictures.Status(who, status, ticks);
        public void Summon(int who, string kind, int count, float seconds, Vector3 at) => Pictures.Summon(who, kind, count, seconds, at);
        public void Command(int who, Vector3 to) => Pictures.Command(who, to);
        public void Sense(int who, ushort skill, in SkillUse use) => Pictures.Sense(who, skill, in use);
        public void Cue(string cue, Vector3 at, Vector3 way) => Pictures.Cue(cue, at, way);
    }
}
