using System.Numerics;
using Sapien.City;
using Sapien.Engine;
using Mood = Sapien.City.Mood;

namespace Sapien.Game;

/// <summary>
/// The city's people as one player sees them: the nearest few hundred who are out of doors, each in a place among the drawn bodies for
/// as long as they stay near. Where they are is the rules' word (<see cref="CityLife"/>); here they only turn, step aside for whoever
/// walks into them and look up at whoever stops before them, which nobody else needs to know of.
/// </summary>
sealed class TownCrowd
{
    public struct Drawn
    {
        public int Person;
        public Vector3 At, Aside;
        public float Yaw, Lift, Far;
        public bool Fresh, Runs;
        /// <summary>What they do at the spot they stand at.</summary>
        public Motion.Work Work;
        /// <summary>The door they are in, or None, and how many metres from its step.</summary>
        public int Door;
        public float In;
        /// <summary>Where the rules have them at the tick before this moment and the one after.</summary>
        public Folk Was, Next;
    }

    const int None = -1, Slices = 20;
    /// <summary>Nobody is drawn beyond this, metres.</summary>
    const float Reach = 170f;

    public readonly CityLife Life;
    readonly ISolids _solids;
    readonly People _people;
    readonly Looks _looks;
    readonly int _first;
    readonly Drawn[] _drawn;
    public Drawn[] All => _drawn;
    public TownDoors? Doors;
    readonly int[] _place;          // a person's place among the drawn, or None
    readonly Stack<int> _free;
    int _slice, _tick = int.MinValue;

    /// <param name="first">The first of the bodies that are the crowd's; the rest up to the last one are, too.</param>
    public TownCrowd(CityLife life, ISolids solids, People people, Looks looks, int first, int count)
    {
        (Life, _solids, _people, _looks, _first) = (life, solids, people, looks, first);
        _thinker = new(life.Data);
        _drawn = new Drawn[count];
        _place = new int[life.Count];
        _free = new(count);
        Array.Fill(_place, None);
        for (int i = count - 1; i >= 0; i--) { _drawn[i].Person = None; _free.Push(i); }
    }

    /// <summary>A fight: whoever is near runs. Their ways are worked out beside the frame; they are startled for longer than that takes.</summary>
    public void Alarm(Alarm a)
    {
        var near = Life.Near(a);
        _thinking = _thinking.ContinueWith(_ =>
        {
            var plans = _thinker.Plan(a, near);
            _thinker.Take(plans);
            _thought.Enqueue(plans);
        }, TaskScheduler.Default);
    }
    readonly CityLife _thinker;
    readonly System.Collections.Concurrent.ConcurrentQueue<CityLife.Upsets> _thought = new();
    Task _thinking = Task.CompletedTask;

    public int Shown => _drawn.Length - _free.Count;

    /// <summary>One of the crowd's bodies as it stands in this picture.</summary>
    public readonly record struct Passer(int Person, Vector3 At, Vector3 Velocity, Mood Mood);
    public int Places => _drawn.Length;
    /// <summary>The body in this place, if it is somebody within so many metres of the player.</summary>
    public bool Near(int place, float reach, out Passer who)
    {
        ref readonly var d = ref _drawn[place];
        bool near = d.Person != None && !d.Fresh && d.Far < reach;
        who = near ? new(d.Person, d.At, (d.Next.At - d.Was.At) * 60f, d.Next.Mood) : default;
        return near;
    }
    /// <summary>Both hands and the right elbow of the body in this place, while it is close enough to have any.</summary>
    public (Vector3 left, Vector3 right, Vector3 elbow)? Hands(int place) =>
        _people.Joint(_first + place, Motion.Bone.HandL) is { } l && _people.Joint(_first + place, Motion.Bone.HandR) is { } r && _people.Joint(_first + place, Motion.Bone.HandR - 1) is { } e ? (l, r, e) : null;
    /// <summary>For the sounds of a body, by its place.</summary>
    public (string race, float head, int steps) Heard(int place) => _people.Heard(_first + place);
    /// <summary>Puts everybody in place at once, for the first picture and after a leap. The first time everybody's way is worked out: half a second.</summary>
    public void Fill(double shown, Vector3 eye) { for (int i = 0; i < Slices; i++) Look((int)shown, eye); }

    /// <summary>A frame at a moment between two ticks. <paramref name="feet"/> is this player's.</summary>
    public void Frame(double shown, Vector3 feet, float dt)
    {
        int tick = (int)Math.Floor(shown);
        float part = (float)(shown - tick);
        while (_thought.TryDequeue(out var plans)) Life.Take(plans);
        // frames come more often than ticks: only a new tick asks the rules
        bool step = tick != _tick, one = tick == _tick + 1;
        _tick = tick;
        if (step) Look(tick, feet);
        for (int i = 0; i < _drawn.Length; i++)
        {
            ref var d = ref _drawn[i];
            if (d.Person == None) continue;
            if (step || d.Fresh)
            {
                d.Was = one && !d.Fresh ? d.Next : Life.Where(d.Person, tick);
                d.Next = Life.Where(d.Person, tick + 1);
                d.Work = d.Next.Pace < 0.1f && !d.Next.Hidden && d.Next.Mood == Mood.Calm ? TownWork.Of(d.Next, Life.Data) : Motion.Work.None;
            }
            Folk a = d.Was, b = d.Next;
            d.Far = Vector3.Distance(b.At, feet);
            if (d.Far > Reach + 10f) { Leave(i); continue; }
            if (step && Doors != null && d.Door == None && (b.Hidden || d.Fresh) && d.Far < TownDoors.Reach)
            {
                // going in, or found just after coming out
                int door = Doors.Find(b.At, b.Hidden ? 0.5f : 1.5f);
                if (door != None && (b.Hidden || Vector3.Dot(b.At - a.At, Doors.All[door].In) < -0.002f)) { d.Door = door; d.In = b.Hidden ? 0f : Doors.All[door].Deep; }
            }
            if (b.Hidden && (d.Door == None || d.In >= Doors!.All[d.Door].Deep)) { Leave(i); continue; }
            if (a.Hidden) a = b;
            var at = Vector3.Lerp(a.At, b.At, part);
            var velocity = (b.At - a.At) * 60f;

            // the ways' lines cut corners over steps and slopes: feet go on the ground, but who stands still never up on a table
            if (d.Fresh || step && d.Far < 90f && (tick + i) % (d.Far < 15f ? 2 : 8) == 0)
            {
                // on a bench it is the seat that lies under them, and they are placed by the ground
                float from = b.Pace < 0.1f ? 0.55f : 1.2f;
                float lift = d.Work == Motion.Work.Sleep || Motion.Works.Seated(d.Work) ? 0f : _solids.Ray(at + Vector3.UnitY * from, -Vector3.UnitY, from + 2.3f, out var floor) ? floor.Point.Y - at.Y : 0f;
                d.Lift = d.Fresh ? lift : d.Lift + (lift - d.Lift) * 0.7f;
            }
            at.Y += d.Lift;

            float yaw = b.Yaw;
            if (d.Door != None)
            {
                ref var door = ref Doors!.All[d.Door];
                float pace = b.Hidden ? 1.4f : -1.2f;
                Doors.Use(d.Door);
                d.In = MathF.Max(0f, d.In + pace * dt);
                at += door.In * d.In;
                velocity += door.In * pace;
                if (d.In > 0f) yaw = MathF.Atan2(door.In.X * pace, door.In.Z * pace) * Maths.ToDegrees; else d.Door = None;
            }
            var apart = at - feet;
            float near = new Vector2(apart.X, apart.Z).Length();
            var aside = Vector3.Zero;
            if (MathF.Abs(apart.Y) < 1.8f && b.Mood == Mood.Calm && d.Door == None)
            {
                if (near < 1f && d.Work != Motion.Work.Sleep && !Motion.Works.Seated(d.Work)) aside = (near > 0.05f ? new Vector3(apart.X, 0f, apart.Z) / near : Maths.Turn(yaw, Vector3.UnitX)) * (1f - near);
                if (near < 3.2f && b.Pace < 0.1f && d.Work == Motion.Work.None) yaw = MathF.Atan2(-apart.X, -apart.Z) * Maths.ToDegrees;
            }
            d.Aside += (aside - d.Aside) * MathF.Min(1f, dt * 9f);
            d.Yaw = d.Fresh ? yaw : Maths.LerpAngle(d.Yaw, yaw, MathF.Min(1f, dt * 6f));
            d.Fresh = false;
            d.Runs = velocity.LengthSquared() > 6f;
            d.At = at + d.Aside;
            _people.Show(_first + i, new() { At = d.At, Velocity = velocity, Yaw = d.Yaw, Is = Motion.Is.Grounded, Health = 1f, Work = d.Door == None ? d.Work : Motion.Work.None });
        }
    }

    /// <summary>A twentieth of the city's people: does anybody come near enough to be seen?</summary>
    void Look(int tick, Vector3 eye)
    {
        _slice = (_slice + 1) % Slices;
        for (int p = _slice; p < _place.Length; p += Slices)
        {
            if (_place[p] != None) continue;
            var f = Life.Where(p, tick);
            if (f.Hidden) continue;
            float far = Vector3.Distance(f.At, eye);
            if (far > Reach) continue;
            if (_free.Count == 0)
            {
                // full: only for somebody clearly farther away
                int last = 0;
                for (int i = 1; i < _drawn.Length; i++) if (_drawn[i].Far > _drawn[last].Far) last = i;
                if (_drawn[last].Far < far + 8f) continue;
                Leave(last);
            }
            int place = _free.Pop();
            _place[p] = place;
            _drawn[place] = new() { Person = p, Far = far, Fresh = true, Door = None };
            _people.Dress(_first + place, _looks.Of(p));
            _people.Wear(_first + place, _looks.Townsfolk(p));
        }
    }

    void Leave(int place)
    {
        _place[_drawn[place].Person] = None;
        _drawn[place].Person = None;
        _free.Push(place);
        _people.Hide(_first + place);
    }
}
