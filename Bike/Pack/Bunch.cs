namespace Rider.Bike.Pack;

/// <summary>What somebody made up is like on a bike.</summary>
public enum Habit : byte { Steady, Climber, Sprinter, Attacker, Wheel, Hothead }
/// <summary>How hard a group rides. In all but <see cref="Race"/> it rides together and waits.</summary>
public enum Level : byte { Easy, Steady, Hard, Race }
/// <summary>Where somebody is in it, for the screen.</summary>
public enum Seat : byte { Alone, Front, Sheltered, Tail }

/// <summary>Somebody in a bunch. Real people and made-up ones are the same here, only their watts come from elsewhere: a trainer, a server, or <see cref="Bunch"/>'s own minds.</summary>
public sealed class Member
{
    public required int Number; public required string Name; public required Build Build; /// <summary>One-hour power, watts.</summary>
    public required float Ftp; public float ReserveJoules = 18000; public Habit Habit; public bool MadeUp = true;

    public double Metres; public float Speed, Across, Watts, Turned; public double? Done;
    /// <summary>What is left of the strength above one-hour power, 0 to 1.</summary>
    public float Reserve = 1;
    /// <summary>Of the wind they would meet alone.</summary>
    public float Share = 1;
    /// <summary>Metres a second squared that the brakes take, and how much of the pedalling went into them since the start, joules.</summary>
    public float Brake; public double Braked;
    /// <summary>Where they are moving to across the road.</summary>
    public float Aim;
    /// <summary>Whose wheel they are on, or null.</summary>
    public Member? Behind { get; internal set; }
    public Seat Seat { get; internal set; }
    /// <summary>Metres a second that somebody or something ahead allows, and the bend ahead.</summary>
    internal float Cap = RideModel.Fastest, Corner = RideModel.Fastest;
    /// <summary>More (or less) than it takes to hold the wheel ahead, as a share, meant over a second or two.</summary>
    public float Push { get; internal set; }
    /// <summary>They have asked for a way through.</summary>
    public bool Wants { get; internal set; } internal float Kept, Drift, Hold, Wanted, Room1, Tired, Mood, Shy; internal double Turn, Until; internal bool Pulls; internal float Asked; internal double AskedUntil;
    /// <summary>The legs are empty and need a while.</summary>
    public bool Tired1 => Tired > 0;
    /// <summary>The game moved them itself in this step.</summary>
    internal bool Ridden;
    public float Effort => Watts / Ftp; public float Cap1 => MathF.Min(Cap, Corner); public float Kept1 => Kept;
}

/// <summary>
/// People on one road together. Nobody steers and nobody brakes: a rider only pushes. Whoever pushes as hard as it takes stays on their wheel, whoever pushes clearly more is brought
/// out and past, whoever pushes less slips back; the place across the road, the line through a bend, the brakes before it and the calmest spot in the wind are found for them.
/// Everybody is worked out in fixed steps of a tenth of a second from watts alone, so any number of computers that are told the same watts see the same ride: a server can run it as it is.
/// </summary>
public sealed class Bunch
{
    public const float Dt = .1f;
    /// <summary>Shoulders, from middle to middle; and the metres that wheels keep behind each other, front wheel to back wheel, at rest and more for every metre a second.</summary>
    public const float Wide = .62f, Gap = .35f, GapMore = .035f;
    /// <summary>Within this of what holds the wheel nothing changes; so many seconds outside of it and something does.</summary>
    public const float Band = .10f; const float Decides = 1.2f, Sideways = .85f;

    public Lane Lane { get; private set; } public readonly Level Level; readonly Member[] _all; readonly Wheel[] _at; readonly Random _dice; double _left; long _step;
    /// <summary>From the first on the road to the last.</summary>
    public IReadOnlyList<Member> All => _all; public double Clock { get; private set; }
    /// <summary>The bunch itself: from its first wheel to its last, whoever is off the front or the back left out.</summary>
    public (int From, int To) Main { get; private set; }
    /// <summary>The speed those at the front mean to ride just now.</summary>
    public float Pace { get; private set; } = 6;
    /// <summary>The one whose legs the pace was made for, and who is waited for. Null in a group of made-up riders only.</summary>
    public readonly Member? Guest; readonly Build _build; readonly float _ftp; float _waits, _sits, _ease, _mean; Member? _pulls, _fetch;

    /// <param name="guest">The rider, or null.</param>
    public Bunch(Lane lane, Level level, IEnumerable<Member> riders, Member? guest, ulong seed)
    {
        (Lane, Level, Guest) = (lane, level, guest); _all = [.. riders]; _at = new Wheel[_all.Length]; _went = new float[(int)(lane.Length / 2) + 2]; _evens = new float[_went.Length]; _dice = new((int)(seed ^ seed >> 32)); var o = guest ?? _all[0]; (_build, _ftp) = (o.Build, o.Ftp);
        foreach (var m in _all) { m.Mood = _dice.NextSingle() * 40; m.Shy = _dice.NextSingle(); m.Aim = m.Across; m.Turn = _dice.NextSingle() * 6; }
        Sort(); Look();
    }

    /// <summary>The road ahead has become another one. Up to somewhat in front of the first of them it is the same.</summary>
    public void Onto(Lane lane) { Lane = lane; int n = (int)(lane.Length / 2) + 2; Array.Resize(ref _went, n); Array.Resize(ref _evens, n); foreach (var m in _all) m.Done = null; }

    /// <summary>
    /// Made-up riders for these legs: the same watts for every kilogram as the guest has, from a little less to a quarter more, in bodies of their own. The strongest are the ones who like
    /// to be in front, so there is always somebody to sit behind.
    /// </summary>
    /// <param name="who">Name, habit, and strength among them, 0 to 1.</param>
    public static List<Member> Field(IEnumerable<(string Name, Habit Habit, float Strength)> who, float ftp, float kilograms, Level level, ulong seed)
    {
        var dice = new Random((int)(seed * 31 ^ seed >> 32)); int n = 0; float each = ftp / kilograms; (float Low, float High) span = level == Level.Race ? (.86f, 1.10f) : (.95f, 1.28f);
        return [.. who.Select(w =>
        {
            float weighs = Math.Clamp((w.Habit switch { Habit.Climber => 62, Habit.Sprinter => 82, _ => 73 }) + 14 * (dice.NextSingle() - .5f), 48, 100), strong = span.Low + (span.High - span.Low) * Math.Clamp(w.Strength + .12f * (dice.NextSingle() - .5f), 0, 1);
            // heavy people have more watts, but not for every kilogram
            float f = each * strong * weighs * MathF.Pow(weighs / kilograms, -.12f); return new Member { Number = n++, Name = w.Name, Habit = w.Habit, Build = Build.Of(weighs), Ftp = f, ReserveJoules = weighs * (w.Habit == Habit.Sprinter ? 330 : 270) };
        })];
    }
    /// <summary>Puts them on the road two by two behind a place, all at one speed. The guest goes in the middle.</summary>
    public void Line(double first, float speed)
    {
        var order = _all.Where(m => m != Guest).OrderByDescending(m => m.Ftp / m.Build.Mass).ToList(); if (Guest != null) order.Insert(order.Count / 2, Guest);
        for (int i = 0; i < order.Count; i++) { var m = order[i]; m.Metres = first - i / 2 * 2.3; var (l, r) = Lane.Room(m.Metres); m.Across = m.Aim = Math.Clamp(i % 2 == 0 ? .5f : -.5f, -l, r); m.Speed = speed; }
        Sort(); Look();
    }

    /// <summary>The same people as before with other legs, or another mood: everybody stays exactly where they are.</summary>
    public void Goes(Bunch old)
    {
        foreach (var m in _all) if (Array.Find(old._all, o => o.Number == m.Number) is { } o) (m.Metres, m.Speed, m.Across, m.Aim, m.Watts, m.Turned, m.Turn, m.Mood, m.Shy, m.Drift, m.Hold, m.Kept, m.Reserve) = (o.Metres, o.Speed, o.Across, o.Aim, o.Watts, o.Turned, o.Turn, o.Mood, o.Shy, o.Drift, o.Hold, o.Kept, o.Reserve);
        old._went.CopyTo(_went, 0); old._evens.CopyTo(_evens, 0); (_step, _left, Clock, Ahead, Pace, Even, _mean) = (old._step, old._left, old.Clock, old.Ahead, old.Pace, old.Even, old._mean); Sort(); Look();
    }
    /// <summary>All but the guest somewhere else at once, two by two: standing around somebody who has stopped, or coming up from behind to somebody who was left alone.</summary>
    /// <param name="first">Where their first wheel is. They ride on from there.</param>
    public void Bring(double first, float speed)
    {
        int i = 0; double back = 0; foreach (var m in _all.Where(m => m != Guest && m.Done == null).OrderByDescending(m => m.Ftp / m.Build.Mass).ToArray())
        {
            // where the guest is there is room for the guest
            double at = first - i / 2 * 2.3; if (Guest != null && back == 0 && at < Guest.Metres + 2.1 && at > Guest.Metres - 2.1) back = at - Guest.Metres + 2.2;
            m.Metres = Math.Max(0, at - back); var (l, r) = Lane.Room(m.Metres); m.Across = m.Aim = Math.Clamp(i % 2 == 0 ? .5f : -.5f, -l, r); (m.Speed, m.Watts, m.Wanted, m.Kept, m.Pulls) = (speed, 0, 0, 0, false); i++;
        }
        for (int k = Math.Max(0, (int)(first / 2)); k < _went.Length; k++) _went[k] = _evens[k] = 0; (Ahead, Pace, _pulls, _fetch, _waits, _sits) = (first, MathF.Max(speed, 1.2f), null, null, 0, 0); _ease = 0; Sort(); Look();
    }

    // ---- the clock

    /// <param name="ridden">Called for every step of a tenth before it is worked out, to put in the watts of real people.</param>
    public void Step(double dt, Action? ridden = null) { for (_left += dt; _left >= Dt - 1e-6; _left -= Dt) { ridden?.Invoke(); Once(); } }
    /// <summary>Seconds since the last step, for a picture that has more of them.</summary>
    public float Since => (float)_left;

    /// <summary>For whoever has their bike moved by the game, frame by frame: the same rules for a piece of a step.</summary>
    /// <returns>Metres ridden.</returns>
    public float Moves(Member m, ref float speed, float watts, float dt)
    {
        m.Corner = Lane.Most(m.Metres + speed * .05); float before = speed; speed = Rolls(m, speed, watts, dt, m.Metres);
        // whoever turns the pedals gets up any hill, if only at a walk: the same as for a rider alone
        if (watts > 15 && speed < Crawl) speed = MathF.Max(speed, MathF.Min(MathF.Min(m.Cap, Crawl), before + 2 * dt));
        float gone = (before + speed) / 2 * dt; m.Metres += gone; return gone;
    }
    /// <summary>Metres a second squared up to which kept watts help.</summary>
    const float Getaway = 2;
    /// <summary>Metres a second below which nobody falls who pedals.</summary>
    const float Crawl = 1.4f;
    /// <summary>Seconds of one-hour power that can be kept from the brakes.</summary>
    public const float Keeps = 12;
    float Rolls(Member m, float speed, float watts, float dt, double metres)
    {
        // On the road a rider stops pedalling where the software brakes, and pushes a little more afterwards. On a trainer nobody can know that in time, so what was pedalled into the
        // brakes is kept for some seconds and given back as soon as there is room for it. Nothing is added: over a quarter of a minute the work is exactly what the legs did.
        var u = Lane.Under(metres); float back = MathF.Min(m.Kept / dt, m.Kept / 2.5f);
        // at a walk the same watts are a kick: so what is given back never pulls harder than a rider getting going
        back = MathF.Min(back, MathF.Max(0, (Getaway * m.Build.Mass + Physics.Against(speed, m.Build, u, m.Share)) * MathF.Max(speed, 1.2f) - watts));
         float free = Physics.Step(speed, dt, watts + back, m.Build, u, m.Share), most = MathF.Min(m.Cap, m.Corner), slow = free;
        if (free > most) slow = MathF.Min(free, MathF.Max(most, Physics.Step(speed, dt, 0, m.Build, u, m.Share) - Lane.Brakes(metres) * dt)); // whoever brakes doesn't push
        float lost = (free - slow) * m.Build.Mass * (free + slow) / 2, mine = MathF.Min(lost, (watts + back) * dt); m.Kept = MathF.Min(m.Kept - back * dt + mine, Keeps * m.Ftp);
        m.Brake = (free - slow) / dt; m.Braked += lost - mine; return slow;
    }

    void Once()
    {
        _step++; Clock = _step * (double)Dt; Sort(); Look(); Leads();
        foreach (var m in _all) if (m.MadeUp && m.Done == null) Thinks(m);
        for (int i = 0; i < _all.Length; i++) Decide(i);
        foreach (var m in _all)
        {
            if (m.Done != null) continue;
            Sideways1(m);
            if (m.Ridden) { m.Ridden = false; continue; }
            float was = m.Speed; m.Speed = Rolls(m, was, m.Watts, Dt, m.Metres); m.Metres += (was + m.Speed) / 2 * Dt; Spend(m, Dt); m.Turned += m.Watts > 15 ? (8.4f + m.Shy) * Dt : 0;
            if (m.Metres >= Lane.Length) m.Done = Clock - (m.Metres - Lane.Length) / MathF.Max(m.Speed, 1);
        }
    }
    void Sort()
    {
        // nearly sorted already, so this is quick; ties by number, so that every computer agrees
        for (int i = 1; i < _all.Length; i++) { var m = _all[i]; int k = i - 1; while (k >= 0 && (_all[k].Metres < m.Metres || _all[k].Metres == m.Metres && _all[k].Number > m.Number)) { _all[k + 1] = _all[k]; k--; } _all[k + 1] = m; }
        for (int i = 0; i < _all.Length; i++) _at[i] = new(_all[i].Metres, _all[i].Across);
    }
    /// <summary>Metres aside for every metre back at which the shelter lies. It is taken over some seconds: between houses the air doesn't turn with the road.</summary>
    static float Drift(in Under u, float speed) => Math.Clamp(u.Side / MathF.Max(3, speed + u.Head), -.6f, .6f);
    /// <summary>Who has what wind, who is behind whom, and what the main bunch is.</summary>
    void Look()
    {
        int from = 0, best = 0, bestTo = 0, count = 0;
        for (int i = 0; i < _all.Length; i++)
        {
            var m = _all[i]; m.Drift += (Drift(Lane.Under(m.Metres), m.Speed) - m.Drift) * Dt / 3; if (m.Done == null) m.Share = Air.Share(_at, i, m.Drift); m.Corner = Lane.Most(m.Metres + m.Speed * .1);
            m.Behind = null; for (int k = i - 1; k >= 0; k--) { double far = _all[k].Metres - m.Metres; if (far > 14) break; if (far > .6 && _all[k].Done == null && MathF.Abs(_all[k].Across - m.Across) < Wide * .8f) { m.Behind = _all[k]; break; } }
            if (m.Done != null || i > 0 && (_all[i - 1].Done != null || _all[i - 1].Metres - m.Metres > 11)) from = i;
            if (i - from + 1 > count) (best, bestTo, count) = (from, i, i - from + 1);
        }
        Main = (best, bestTo);
        for (int i = 0; i < _all.Length; i++) { var m = _all[i]; m.Seat = i < best || i > bestTo || best == bestTo ? m.Share < .8f ? Seat.Sheltered : Seat.Alone : m.Share > .82f ? Seat.Front : i >= bestTo - 1 ? Seat.Tail : Seat.Sheltered; }
    }
    public bool Together(Member m) { int i = Array.IndexOf(_all, m); return i >= Main.From && i <= Main.To; }
    void Spend(Member m, float dt)
    {
        float over = m.Watts - m.Ftp; m.Reserve = Math.Clamp(m.Reserve + (over > 0 ? -over : (1 - m.Reserve) * -over) * dt / m.ReserveJoules, 0, 1);
        if (m.Reserve < .05f) m.Tired = 1; else if (m.Reserve > .35f) m.Tired = 0;
    }

    // ---- where the software puts people

    /// <summary>
    /// Watts that keep somebody where they are, meant over some seconds, since nobody can follow a number that jumps: what the bunch's even effort comes to with the wind they have
    /// themselves (never less for a very good place: the next rise takes that back), and a little more for whoever has lost the last wheel.
    /// </summary>
    public float Holds(Member m) => m.Hold;
    float Asks(Member m, int i)
    {
        var u = Lane.Under(m.Metres); float v = MathF.Max(m.Speed, 3), front = Math.Clamp((float)(Ahead - m.Metres) / 6, 0, 1); // whoever is in front slips back into shelter with what the others push
        float want = 1.1f * Pushed(m.Metres) + front * MathF.Max(0, Physics.Hold(v, m.Build, u, m.Share) - Physics.Hold(v, _build, u, Inside));
        float lost = (float)(Tail - m.Metres) - 2.8f; if (lost > 0 && Tail < double.MaxValue) want += MathF.Min(lost / 25, 1) * .35f * m.Ftp;
        if (Level != Level.Race) want = MathF.Min(want, (Efforts.Hill + .06f) * m.Ftp); // an easy ride stays easy, whatever was lost: the others do the rest of it
        return MathF.Max(0, want);
    }
    /// <summary>From here on they slip back, and from there on they are brought past.</summary>
    public (float Low, float High) Stays(Member m) { float h = Holds(m), more = MathF.Max(h * Band, 12); return (MathF.Max(0, h - more), h + more); }

    void Decide(int i)
    {
        var m = _all[i]; if (m.Done != null) return; var (left, right) = Lane.Room(m.Metres); m.Cap = RideModel.Fastest;
        m.Hold += (Asks(m, i) - m.Hold) * Dt / (m.Hold == 0 ? Dt : 3); float hold = m.Hold, push = (m.Watts - hold) / MathF.Max(hold, .35f * m.Ftp); m.Push += (push - m.Push) * Dt / 1.5f;
        bool front = m.Behind == null; if (m.MadeUp) m.Wants = m.Pulls || m.Wanted > 0; else { m.Wanted = m.Push > Band ? MathF.Min(Decides + 1.5f, m.Wanted + Dt) : MathF.Max(0, m.Wanted - 2 * Dt); m.Wants = m.Wanted > Decides || m.Wants && m.Wanted > .3f; }

        // ---- along the road: nobody rides into the wheel ahead
        for (int k = i - 1; k >= 0; k--)
        {
            var o = _all[k]; float far = (float)(o.Metres - m.Metres) - Air.Bike; if (far > 12) break; if (o.Done != null) continue; float beside = MathF.Abs(o.Across - m.Across); if (beside > Wide * .85f) continue; if (far < -Air.Bike * .55f && beside > Wide * .6f) continue; // side by side is settled across the road
            float keep = Gap + GapMore * m.Speed * (m.Shy * .3f + .85f); if (m.Wants && Free(i, m.Aim) > far + 1.5f) keep *= .6f;
            m.Cap = MathF.Min(m.Cap, MathF.Max(.3f, o.Speed + (far - keep) * (far < .1f ? 1.2f : .5f)));
        }

        // and nobody rides off the front by accident: that takes a real push
        if (!m.MadeUp && !m.Wants && Tail < double.MaxValue && m.Metres > Ahead - 6 && m.Metres < Ahead + 15) m.Cap = MathF.Min(m.Cap, MathF.Max(1, Pace + (float)(Ahead - 3 - m.Metres) * .3f));

        // ---- across it
        if ((_step + m.Number * 3) % 4 != 0 && !(m.Asked != 0)) { m.Aim = Math.Clamp(m.Aim, -left, right); return; }
        if (m.AskedUntil > Clock) { m.Aim = Math.Clamp(m.Asked, -left, right); return; } m.Asked = 0;
        if (m == _fetch) { m.Aim = Math.Clamp(m.Aim, -left, right); return; }
        float here = Free(i, m.Across), slope = MathF.Abs(Lane.Slope(m.Metres));
        if (m.Wants && !(front && here > 10))
        {
            float best = here * .6f, to = m.Across;
            for (float x = -left; x <= right + 1e-3f; x += .3f) { if (!Reaches(i, x)) continue; float s = Free(i, x) - .9f * MathF.Abs(x - m.Across); if (s > best + 1) (best, to) = (s, x); }
            m.Aim = to;
            // boxed in: whoever is ahead is asked to move over a little. That works for everybody alike, and nobody is pushed
            if (to == m.Across && here < 4 && m.Behind is { } o && o.AskedUntil < Clock && !(o == Guest && !o.MadeUp))
            {
                var (l, r) = Lane.Room(o.Metres); int at = Array.IndexOf(_all, o); float a = o.Across - Wide * 1.1f, b = o.Across + Wide * 1.1f; bool may = a >= -l && Reaches(at, a), can = b <= r && Reaches(at, b);
                if (may || can) { o.Asked = may && (!can || MathF.Abs(a) < MathF.Abs(b)) ? a : b; o.AskedUntil = Clock + 3; }
            }
            return;
        }
        if (front && here > 12 && i <= Main.From + 1) { bool alone = true; for (int k = Math.Max(0, i - 2); k < Math.Min(_all.Length, i + 4); k++) if (k != i && Math.Abs(_all[k].Metres - m.Metres) < 2.2) alone = false; if (alone) { m.Aim = Lane.Line(m.Metres + m.Speed * .8f); return; } }
        // the calmest place that can be reached; the one they have is worth a little, so nobody dances about
        {
            float drift = m.Drift, best = Air.Share(_at, i, drift) - .10f + Crowd(i, m.Across), to = m.Across;
            for (float x = -left; x <= right + 1e-3f; x += .3f) { if (MathF.Abs(x - m.Across) > 2.2f || !Reaches(i, x)) continue; float s = Air.Share(_at, i, drift, x) + Crowd(i, x) + .03f * MathF.Abs(x - m.Across) + .012f * MathF.Abs(x); if (s < best) (best, to) = (s, x); }
            m.Aim = Math.Clamp(to, -left, right);
        }
    }
    /// <summary>Metres of free road in front, at another place across it; those ahead who are faster anyway are in nobody's way.</summary>
    float Free(int i, float x)
    {
        var m = _all[i]; float free = 14; for (int k = i - 1; k >= 0; k--) { float far = (float)(_all[k].Metres - m.Metres) - Air.Bike; if (far > 12) break; if (_all[k].Done == null && MathF.Abs(_all[k].Across - x) < Wide * .9f && _all[k].Speed < m.Speed + 1 && far > -1.2f) free = MathF.Min(free, MathF.Max(0, far)); }
        return free;
    }
    /// <summary>Nobody rides between here and there.</summary>
    bool Reaches(int i, float x)
    {
        var m = _all[i]; float low = MathF.Min(x, m.Across) - Wide, high = MathF.Max(x, m.Across) + Wide;
        for (int d = -1; d <= 1; d += 2) for (int k = i + d; k >= 0 && k < _all.Length; k += d) { double far = Math.Abs(_all[k].Metres - m.Metres); if (far > 2.6) break; if (far < Air.Bike + .1 && _all[k].Across > low && _all[k].Across < high && _all[k].Done == null && (_all[k].Across - m.Across) * (x - m.Across) > 0) return false; }
        return true;
    }
    /// <summary>What it costs to squeeze in where others ride beside or right ahead.</summary>
    float Crowd(int i, float x)
    {
        var m = _all[i]; float c = 0; for (int d = -1; d <= 1; d += 2) for (int k = i + d; k >= 0 && k < _all.Length; k += d) { double far = Math.Abs(_all[k].Metres - m.Metres); if (far > 2.4) break; if (far < Air.Bike + .15) c += MathF.Max(0, 1 - MathF.Abs(_all[k].Across - x) / (Wide * 1.15f)) * .8f; }
        return c;
    }
    void Sideways1(Member m)
    {
        var (left, right) = Lane.Room(m.Metres); int i = Array.IndexOf(_all, m); float may = Sideways * MathF.Min(1, m.Speed / 3) * Dt, go = Math.Clamp((m.Aim - m.Across) * .35f, -may, may);
        // shoulders: those side by side make each other room, and whoever comes from behind makes most of it
        for (int d = -1; d <= 1; d += 2) for (int k = i + d; k >= 0 && k < _all.Length; k += d)
        {
            var o = _all[k]; double far = o.Metres - m.Metres; if (Math.Abs(far) > 2.6) break; if (Math.Abs(far) > Air.Bike || o.Done != null) continue; float off = o.Across - m.Across, near = Wide - MathF.Abs(off); if (near <= 0) { if (MathF.Sign(go) == MathF.Sign(off) && MathF.Abs(off) - MathF.Abs(go) < Wide) go = 0; continue; }
            int side = off > 0 || off == 0 && o.Number > m.Number ? -1 : 1; go = side * MathF.Min(may * 1.2f, near * (far > 0 ? .5f : .2f));
        }
        m.Across = Math.Clamp(m.Across + go, -left, right);
    }

    // ---- what made-up riders want

    /// <summary>The share of the wind in the middle of a bunch, for which its pace is made.</summary>
    const float Inside = .62f;
    /// <summary>What it takes to sit in the bunch, of one-hour power: on the flat and on a real hill. Those in front need up to half more on the flat and nearly the same uphill.</summary>
    (float Flat, float Hill) Efforts => Level switch { Level.Easy => (.60f, .68f), Level.Steady => (.74f, .84f), Level.Hard => (.86f, .96f), _ => (.88f, 1.02f) };
    /// <summary>Where the front of it means to be, metres; how fast it went by every two metres behind that;</summary>
    public double Ahead { get; private set; } float[] _went, _evens; /// <summary>Where the last of the others is who hasn't been dropped.</summary>
    public double Tail { get; private set; }
    /// <summary>The bunch's speed at a place. Everybody rides a bend and a rise as the first did, so nobody at the back has to brake twice and jump twice.</summary>
    float Went(double metres) { int k = (int)(metres / 2); return metres >= Ahead || k < 0 || k >= _went.Length || _went[k] == 0 ? Pace : _went[k]; }
    /// <summary>The even watts with which the first rode this place: a hill is asked for on the hill, not when the front is on it.</summary>
    float Pushed(double metres) { int k = (int)(metres / 2); return metres >= Ahead || k < 0 || k >= _evens.Length || _evens[k] == 0 ? Even : _evens[k]; }
    /// <summary>Watts that somebody of the guest's build pushes evenly to ride along inside.</summary>
    public float Even { get; private set; }

    /// <summary>
    /// Who does the work in front, and how fast. The pace is that of one who sits inside and pushes evenly: it gathers speed out of a bend and gives it away on a rise just as that rider
    /// would, so even legs are enough to stay and nobody has to answer a jump at every corner.
    /// </summary>
    void Leads()
    {
        Tail = double.MaxValue; for (int i = 0, seen = 0; i < _all.Length; i++) { var m = _all[i]; if (m == Guest || m == _fetch || m.Done != null) continue; if (seen++ > 0 && Tail - m.Metres > 9) break; Tail = m.Metres; }
        var first = _all[Main.From]; if (Ahead == 0) Ahead = first.Metres; float slope = Lane.Slope(Ahead), steep = Math.Clamp(slope / .04f, 0, 1); var (flat, hill) = Efforts; float effort = flat + (hill - flat) * steep; if (slope < -.015f) effort *= .8f;
        if (Guest is { Done: null } w && Level != Level.Race)
        {
            if (_fetch != null && (_fetch.Done != null || _fetch.Metres < w.Metres + .5 || Near(_fetch) < 3.5)) _fetch = null;
            if (_fetch == null && w.Metres < Tail - 4.5 && w.Watts > 15) for (int i = _all.Length - 1; i >= 0; i--) if (_all[i] is { MadeUp: true, Done: null, Pulls: false } f && f.Metres > w.Metres + 2) { _fetch = f; break; }
            double Near(Member f) { int i = Array.IndexOf(_all, f); return i > 0 ? _all[i - 1].Metres - f.Metres : 99; }
        }
        // nobody is left behind who only lost the wheel, and nobody rides away by themselves: a group that isn't racing finds the pace of its guest
        if (Guest is { Done: null } g && Level != Level.Race && Tail < double.MaxValue)
        {
            // by what they have pushed over the last minute, not by how far back they are: so a group never crawls because somebody stopped to drink, and never waits for one who only sits in well
            double lost = Tail - g.Metres - 4, off = g.Metres - Ahead; _mean += (g.Watts - _mean) * Dt / (Clock < 20 ? 10 : 45); float less = 1 - _mean / (effort * _ftp);
            _waits += Dt * Math.Clamp(lost > 0 ? Math.Clamp(less + .1f, 0, .65f) - _waits : off > -2 ? Math.Clamp(less - .1f, -.8f, 0) - _waits : -_waits, lost > 0 ? -.002f : off > -2 ? -.02f : -.004f, lost > 0 ? .02f : .004f); _sits = lost > 8 ? Math.Clamp((float)(lost - 8) / 60, 0, .4f) : 0;
            // a gap that opens is closed from both sides: all of them ride a little slower at once, so nobody has to chase
            _ease += (Math.Clamp((float)(Tail - g.Metres - 3.5) * .04f, 0, MathF.Min(.5f, .1f * Pace)) - _ease) * Dt;
        }
        if (Clock < 60 && Level != Level.Easy) effort *= .9f;
        float to = effort * _ftp * (1 - _waits) * (1 - _sits); Even += (to - Even) * Dt / (Even == 0 ? Dt : 4);
        float was = Pace, most = Lane.Most(Ahead), rolls = Physics.Step(was, Dt, Even, _build, Lane.Under(Ahead), Inside); if (first.Metres < Ahead - 5) rolls = MathF.Min(rolls, was - .5f * Dt);
        Pace = MathF.Max(1.2f, rolls <= most ? rolls : MathF.Max(most, rolls - Lane.Brakes(Ahead) * Dt)); double before = Ahead; Ahead += ((was + Pace) / 2 - _ease) * Dt;
        for (int k = (int)(before / 2) + 1; k <= (int)(Ahead / 2) && k < _went.Length; k++) (_went[k], _evens[k]) = (Pace, Even);
        bool done = _pulls is not { } p || p.Done != null || Clock > p.Turn || p.Tired > 0 || p.Metres < first.Metres - 14; if (!done) return;
        Member? next = null; float best = float.MinValue;
        for (int i = Main.From; i <= Main.To; i++)
        {
            var m = _all[i]; if (!m.MadeUp || m == _pulls || m.Done != null || m.Tired > 0) continue; float s = m.Reserve * 2 + m.Ftp / m.Build.Mass / (_ftp / _build.Mass) * 3 - (float)(first.Metres - m.Metres) * .16f - (m.Until > Clock ? 2 : 0) - (m.Habit == Habit.Wheel ? 1.5f : 0) + (m.Habit == Habit.Steady ? .4f : 0);
            if (s > best) (best, next) = (s, m);
        }
        if (_pulls is { } old) { old.Pulls = false; old.Until = Clock + 90; old.Wanted = 0; }
        if (next == null) { _pulls = null; return; } _pulls = next; next.Pulls = true; next.Turn = Clock + 25 + 30 * next.Reserve * _dice.NextSingle() + 15;
    }
    void Thinks(Member m)
    {
        var u = Lane.Under(m.Metres); int i = Array.IndexOf(_all, m); float most = m.Tired > 0 ? .92f * m.Ftp : (m.Reserve > .3f ? 1.9f : 1.35f) * m.Ftp, left = Lane.Length - (float)m.Metres, want; m.Wanted = 0;
        float To(float speed, float share, float keen = .5f) => Physics.Hold(speed, m.Build, u, share) + Math.Clamp((speed - m.Speed) * keen, -1.2f, 1.2f) * m.Build.Mass * MathF.Max(m.Speed, 2);
        if (Level == Level.Race && Tactics(m, left, ref most, out want)) { }
        else if (m == _fetch)
        {
            // the last of them drops back to somebody who lost the wheel, and brings them home
            float far = (float)(m.Metres - Guest!.Metres) - 2.4f - .05f * m.Speed; want = MathF.Min(To(Guest.Speed + Math.Clamp(-far * .3f, -1.8f, 1.2f) + (far < 2 ? .25f + 1.2f * MathF.Min(1, Guest.Kept / (3 * Guest.Ftp)) : 0), m.Share), 1.3f * m.Ftp); m.Aim = m.Metres - Guest.Metres > 2.2 ? Guest.Across : m.Aim;
        }
        else if (m.Pulls) want = MathF.Min(To(Pace - _ease + Math.Clamp((float)(Ahead - m.Metres) * .15f, -.6f, .8f), m.Share), 1.55f * m.Ftp);
        else
        {
            // the wheel to sit on: right ahead, or the nearest a little to the side. One who has ridden off alone isn't followed
            Member? on = m.Behind; float far = on != null ? (float)(on.Metres - m.Metres) - Air.Bike : 0, keep = .5f + .055f * m.Speed;
            if (on == null || on.Metres > Ahead + 4) { on = null; for (int k = i - 1; k >= 0; k--) if (_all[k].Done == null && _all[k].Metres - m.Metres > .9 && _all[k].Metres < Ahead + 4) { on = _all[k]; far = (float)(on.Metres - m.Metres) - Air.Bike; keep = MathF.Abs(on.Across - m.Across) < 1.3f ? .1f : keep; break; } }
            if (on == null) { on = null; far = (float)(Ahead - m.Metres); keep = .5f; }
            want = To(Went(m.Metres) - _ease + Math.Clamp((far - keep) * .22f, -.7f, 1.3f), m.Share); if (far > 9) want = Math.Clamp(want, .7f * m.Ftp, 1.15f * m.Ftp);
            if (on != null && m.Behind == on && far < 2.5f && on.Speed < Went(on.Metres) - .8f) { m.Wanted = 1; want = MathF.Max(want, To(Went(m.Metres) + .5f, m.Share)); }
            // off the front without being asked: sit up until the others are there
            if (m.Metres > Ahead + 2) want = MathF.Min(want, .5f * m.Ftp);
        }
        // legs aren't machines: they take a moment, and never turn quite evenly
        m.Mood += Dt; want *= 1 + .025f * MathF.Sin(m.Mood * 1.7f + m.Number) + .02f * MathF.Sin(m.Mood * .43f + 2 * m.Number); want = Math.Clamp(want, 0, most); m.Watts += (want - m.Watts) * Dt / .5f;
    }
    /// <summary>What is only done to win.</summary>
    bool Tactics(Member m, float left, ref float most, out float want)
    {
        want = 0; float hill = Lane.Slope(m.Metres), fresh = m.Reserve;
        if (left < (m.Habit == Habit.Sprinter ? 220 : 320) + 60 * m.Shy) { m.Wanted = 1; most = m.Tired > 0 ? 1.05f * m.Ftp : (m.Habit == Habit.Sprinter ? 3.4f : 2.5f) * m.Ftp; want = most * MathF.Min(1, .75f + fresh * .35f); return true; }
        if (m.Tired > 0 || Clock < 120 || left < 900) return false;
        bool goes = m.Habit switch { Habit.Attacker => (Clock + m.Shy * 210) % 210 < 28 && fresh > .55f, Habit.Climber => hill > .03f && fresh > .4f, Habit.Hothead => Clock < 300 && (Clock + m.Shy * 90) % 90 < 20, _ => false }; if (!goes) return false;
        m.Wanted = 1; most = 1.6f * m.Ftp; want = (m.Habit == Habit.Climber ? 1.12f : 1.38f) * m.Ftp; return true;
    }

    /// <summary>What the rider's own bike did since the last step, when the game moves it: then only the others are moved here.</summary>
    public void Told(Member m, double metres, float speed, float watts) { (m.Metres, m.Speed, m.Watts, m.Ridden) = (metres, speed, watts, true); if (metres >= Lane.Length) m.Done ??= Clock; }
}
