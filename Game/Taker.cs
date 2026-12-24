using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sapien.Engine;
using Sapien.Motion;
using Pose = Sapien.Engine.Pose;

namespace Rider.Game;

/// <summary>
/// Notes down what stands on the stage while somebody rides, and puts a noted moment back on it. It knows nothing of the game: the bodies of rider, foes and rivals with every bone, our own models by name,
/// and whatever plain shapes move. The townspeople aren't in it: in a replay they stand where they stand now, and it rains if it rains now.
/// The notes lie in one piece of memory made at the start, so noting takes none while riding; the oldest make room for the newest.
/// </summary>
/// <param name="boxes">Where the plain boxes of <see cref="Boxes"/> begin among the scene's objects, and how many there are.</param>
sealed class Taker(Scene scene, Folk? folk, Moved moved, (int First, int Count) boxes)
{
    /// <summary>Seconds that are always at hand, and notes a second.</summary>
    public const int Keeps = 40, Each = 30; const int Largest = 200 << 10, Most = Keeps * Each; const float None = -1e8f;
    readonly byte[] _ring = new byte[14 << 20], _note = new byte[Largest]; readonly (int From, int Long, double At)[] _all = new (int, int, double)[Most]; int _first, _count, _pen, _used; double _clock, _due;
    readonly List<PersonModel> _models = new(256); readonly List<Things.Made> _mades = new(256); readonly Things? _things = Things.Of(scene); readonly int[] _loose = [.. moved.Objects, .. Enumerable.Range(boxes.First, boxes.Count)];
    /// <summary>Notes and bytes at hand.</summary>
    public (int Notes, long Bytes) Holds { get { long sum = 0; for (int i = 0; i < _count; i++) sum += _all[(_first + i) % Most].Long; return (_count, sum); } }
    public string World = "";

    static int Number<T>(List<T> all, T one) where T : class { for (int i = 0; i < all.Count; i++) if (ReferenceEquals(all[i], one)) return i; all.Add(one); return all.Count - 1; }
    void Put<T>(in T v) where T : unmanaged { MemoryMarshal.Write(_note.AsSpan(_used), in v); _used += Unsafe.SizeOf<T>(); }

    /// <summary>Once a frame, when everything of it was placed.</summary>
    public void Note(float dt, Fact now)
    {
        _clock += dt; if (_clock < _due) return; _due = Math.Max(_due + 1.0 / Each, _clock - 1.0 / Each); Write(_clock, now);
        if (_used > 0) Keep();
    }
    /// <summary>Everything that stands there now, into <see cref="_note"/>. A moment with more than there is room for isn't noted.</summary>
    void Write(double at, in Fact now)
    {
        var head = new Take.Head { At = at, Rider = now.Rider, Ahead = now.Ahead, Speed = now.Speed, Hour = (byte)now.Hour, Fights = (byte)(now.Foe != null ? 1 : 0), Foe = now.Foe ?? default, Tall = now.FoeTall }; _used = Unsafe.SizeOf<Take.Head>();
        for (int i = 0; folk != null && i < Folk.Movers; i++)
        {
            if (!folk.Stands(i, out var p)) continue; int n = p.Bones.Length; if (_used + 100 + n * 24 > Largest) { _used = 0; return; }
            Put(new Take.Body { Place = (byte)i, Bones = (byte)n, Model = (ushort)Number(_models, p.Model), Size = p.Size, Yaw = p.Yaw, Speed = p.Speed, Paint = p.Paint, Doing = p.Doing, At = p.At }); head.Bodies++;
            var to = MemoryMarshal.Cast<byte, short>(_note.AsSpan(_used, n * 24)); var from = MemoryMarshal.Cast<Rows, float>(p.Bones); for (int k = 0; k < to.Length; k++) to[k] = Take.Short(from[k]); _used += n * 24;
        }
        if (_things != null) for (int i = 0; i < _things.All.Count; i++)
        {
            if (_things.All[i] is not { Still: false, Now: { } t }) continue; if (_used + 100 > Largest) { _used = 0; return; }
            var one = new Take.Thing { Place = (ushort)i, Made = (ushort)Number(_mades, t.What), Tier = (byte)t.Tier, All = t.All ?? Scene.None, At = t.At.At };
            for (int k = 0; k < 3; k++) (one.Turned[k], one.Turned[3 + k], one.Turned[6 + k]) = (Take.Short(t.At.Right[k]), Take.Short(t.At.Up[k]), Take.Short(t.At.Ahead[k])); Put(one); head.Things++;
        }
        var objects = CollectionsMarshal.AsSpan(scene.Objects); var bounds = CollectionsMarshal.AsSpan(scene.BoundsList);
        for (int i = 0; i < _loose.Length; i++)
        {
            int n = _loose[i]; if (bounds[n].Sphere.W < None) continue; if (_used + 100 > Largest) { _used = 0; return; }
            ref var o = ref objects[n]; Put(new Take.Loose { Place = (ushort)i, Material = o.Material, X = o.X, Y = o.Y, Z = o.Z, Sphere = bounds[n].Sphere }); head.Loose++;
        }
        MemoryMarshal.Write(_note, in head);
    }
    void Keep()
    {
        int end = _pen + _used; bool turns = end > _ring.Length; int from = turns ? 0 : _pen; end = from + _used;
        while (_count > 0 && _all[_first] is var old && (_count == Most || old.At < _clock - Keeps || turns && old.From >= _pen || old.From < end && old.From + old.Long > from)) { _first = (_first + 1) % Most; _count--; }
        _note.AsSpan(0, _used).CopyTo(_ring.AsSpan(from)); _all[(_first + _count++) % Most] = (from, _used, _clock); _pen = end;
    }
    /// <summary>Whatever was noted belongs to another ride.</summary>
    public void Forget() => (_first, _count, _pen) = (0, 0, 0);

    /// <summary>The last seconds as a take of its own, or null when there is hardly anything yet.</summary>
    public Take? Last(double seconds)
    {
        int skip = 0; while (skip < _count && _all[(_first + skip) % Most].At < _clock - seconds) skip++; int n = _count - skip; if (n < Each) return null;
        var t = new Take { World = World, Materials = scene.Materials.Count, From = new int[n + 1] }; for (int i = 0; i < n; i++) t.From[i + 1] = t.From[i] + _all[(_first + skip + i) % Most].Long; t.Notes = GC.AllocateUninitializedArray<byte>(t.From[n]);
        for (int i = 0; i < n; i++) { var (from, many, _) = _all[(_first + skip + i) % Most]; _ring.AsSpan(from, many).CopyTo(t.Notes.AsSpan(t.From[i])); }
        t.Models = [.. _models.Select(m => folk?.Called(m) ?? "")]; t.Mades = [.. _mades.Select(m => _things!.Called(m) ?? "")]; t.Read(); return t;
    }

    // ---- and back onto the stage
    Take? _on; PersonModel?[] _bodies = []; Things.Made?[] _shapes = []; bool _tones;
    readonly (Take.Loose At, bool Set)[] _hadLoose = new (Take.Loose, bool)[moved.Objects.Count() + boxes.Count]; (Things.Made What, Pose At, int Tier, uint? All)?[] _hadThings = []; readonly (PersonModel? Model, float Size, uint Paint)[] _hadBodies = new (PersonModel?, float, uint)[Folk.Movers];
    public bool Shows => _on != null;
    /// <summary>Whether a take can be shown here: another world has other roads.</summary>
    public bool Knows(Take t) => t.World == World && t.Count > 1;

    /// <summary>In place of what the ride would show: the take's moment, on the same stage. The first time, what the ride has there is remembered.</summary>
    public void Put(Take take, double at)
    {
        if (_on == null) Remember();
        if (_on != take) { _on = take; _bodies = [.. take.Models.Select(m => folk?.Model1(m))]; _shapes = [.. take.Mades.Select(m => _things?.Known(m))]; _tones = take.Materials == scene.Materials.Count; }
        var (i, j, k) = take.Around(at); var a = new Take.Reads(take[i]); var b = new Take.Reads(take[j]); var ha = a.Next<Take.Head>(); var hb = b.Next<Take.Head>();
        Bodies(ref a, ref b, ha.Bodies, hb.Bodies, k); Models(ref a, ref b, ha.Things, hb.Things, k); Shapes(ref a, ref b, ha.Loose, hb.Loose, k);
    }
    void Bodies(ref Take.Reads a, ref Take.Reads b, int na, int nb, float k)
    {
        Take.Body then = default; ReadOnlySpan<short> bones = default; int at = -1, place = 0; Span<Rows> rows = stackalloc Rows[64]; var flat = MemoryMarshal.Cast<Rows, float>(rows);
        for (int n = 0; n < na; n++)
        {
            var now = a.Next<Take.Body>(); var own = a.Shorts(now.Bones * 12); while (nb > 0 && at < now.Place) { then = b.Next<Take.Body>(); bones = b.Shorts(then.Bones * 12); at = then.Place; nb--; }
            bool goes = at == now.Place && then.Model == now.Model && then.Bones == now.Bones && Vector3.Distance(then.At, now.At) < Take.Jump; float t = goes ? k : 0; var other = goes ? bones : own;
            for (int m = 0; m < own.Length; m++) flat[m] = (own[m] + (other[m] - own[m]) * t) / Take.Steps;
            for (; place < now.Place; place++) folk?.Gone(place); if (folk == null || now.Place >= Folk.Movers || _bodies[now.Model] is not { } model || (now.Bones == 0) != (model.Beast != null)) continue; place = now.Place + 1;
            folk.Puts(now.Place, model, now.Size, _tones ? now.Paint : Scene.None, rows[..now.Bones], goes ? Vector3.Lerp(now.At, then.At, t) : now.At, now.Yaw + (goes ? MathF.IEEERemainder(then.Yaw - now.Yaw, 360) * t : 0), now.Speed, now.Doing);
        }
        while (nb-- > 0) { then = b.Next<Take.Body>(); b.Shorts(then.Bones * 12); }
        for (; folk != null && place < Folk.Movers; place++) folk.Gone(place);
    }
    void Models(ref Take.Reads a, ref Take.Reads b, int na, int nb, float k)
    {
        Take.Thing then = default; int at = -1, place = 0;
        for (int n = 0; n < na; n++)
        {
            var now = a.Next<Take.Thing>(); while (nb > 0 && at < now.Place) { then = b.Next<Take.Thing>(); at = then.Place; nb--; }
            Hide(ref place, now.Place); if (_things == null || now.Place >= _things.All.Count || _things.All[now.Place] is not { Still: false } thing || _shapes[now.Made] is not { } made) continue; place = now.Place + 1; var pose = Set(now);
            // wheels turn far from one note to the next, so they are turned and not drawn straight across
            if (at == now.Place && then.Made == now.Made && Vector3.Distance(then.At, now.At) < Take.Jump) pose = Between(pose, Set(then), k);
            thing.Put(made, pose, now.Tier, now.All != Scene.None && _tones ? now.All : null);
        }
        while (nb-- > 0) b.Next<Take.Thing>(); if (_things != null) Hide(ref place, _things.All.Count);
        void Hide(ref int from, int to) { for (; _things != null && from < Math.Min(to, _things.All.Count); from++) if (!_things.All[from].Still) _things.All[from].Hide(); }
        static Pose Set(Take.Thing t) { Vector3 V(int i) => new Vector3(t.Turned[i], t.Turned[i + 1], t.Turned[i + 2]) / Take.Steps; return new(V(0), V(3), V(6), t.At); }
        static Pose Between(in Pose p, in Pose q, float k)
        {
            float x = p.Right.Length(), y = p.Up.Length(), z = p.Ahead.Length(); var at = Vector3.Lerp(p.At, q.At, k); if (MathF.Min(x, MathF.Min(y, z)) < 1e-3f || q.Right.Length() < 1e-3f || q.Up.Length() < 1e-3f || q.Ahead.Length() < 1e-3f) return p with { At = at };
            Quaternion T(in Pose o) { Vector3 r = Vector3.Normalize(o.Right), u = Vector3.Normalize(o.Up), f = Vector3.Normalize(o.Ahead); return Quaternion.CreateFromRotationMatrix(new(r.X, r.Y, r.Z, 0, u.X, u.Y, u.Z, 0, f.X, f.Y, f.Z, 0, 0, 0, 0, 1)); }
            // whatever is mirrored can't be turned
            if (Vector3.Dot(Vector3.Cross(p.Right, p.Up), p.Ahead) <= 0) return p with { At = at }; var t = Quaternion.Slerp(T(p), T(q), k); return new(Vector3.Transform(Vector3.UnitX * x, t), Vector3.Transform(Vector3.UnitY * y, t), Vector3.Transform(Vector3.UnitZ * z, t), at);
        }
    }
    void Shapes(ref Take.Reads a, ref Take.Reads b, int na, int nb, float k)
    {
        Take.Loose then = default; int at = -1, place = 0; var bounds = CollectionsMarshal.AsSpan(scene.BoundsList);
        for (int n = 0; n < na; n++)
        {
            var now = a.Next<Take.Loose>(); while (nb > 0 && at < now.Place) { then = b.Next<Take.Loose>(); at = then.Place; nb--; }
            for (; place < Math.Min(now.Place, _loose.Length); place++) bounds[_loose[place]].Sphere = new(0, 0, 0, -1e9f); if (now.Place >= _loose.Length || !_tones) continue; place = now.Place + 1;
            if (at == now.Place && then.Material == now.Material && Vector4.Distance(then.Sphere, now.Sphere) < 1) (now.X, now.Y, now.Z, now.Sphere) = (Vector4.Lerp(now.X, then.X, k), Vector4.Lerp(now.Y, then.Y, k), Vector4.Lerp(now.Z, then.Z, k), Vector4.Lerp(now.Sphere, then.Sphere, k));
            Lay(_loose[now.Place], now);
        }
        for (; place < _loose.Length; place++) bounds[_loose[place]].Sphere = new(0, 0, 0, -1e9f);
    }
    void Lay(int n, in Take.Loose l) { ref var o = ref CollectionsMarshal.AsSpan(scene.Objects)[n]; (o.X, o.Y, o.Z, o.Material) = (l.X, l.Y, l.Z, l.Material); CollectionsMarshal.AsSpan(scene.BoundsList)[n].Sphere = l.Sphere; }

    void Remember()
    {
        for (int i = 0; i < _loose.Length; i++) { ref var o = ref CollectionsMarshal.AsSpan(scene.Objects)[_loose[i]]; _hadLoose[i] = (new() { Material = o.Material, X = o.X, Y = o.Y, Z = o.Z, Sphere = scene.BoundsList[_loose[i]].Sphere }, true); }
        _hadThings = _things == null ? [] : [.. _things.All.Select(t => t.Now)]; for (int i = 0; folk != null && i < Folk.Movers; i++) _hadBodies[i] = folk.Dressed(i);
    }
    /// <summary>The ride is shown again: everything stands as it did when the take began.</summary>
    public void Clear()
    {
        if (_on == null) return; _on = null; for (int i = 0; i < _loose.Length; i++) Lay(_loose[i], _hadLoose[i].At);
        for (int i = 0; i < _hadThings.Length; i++) if (_things!.All[i] is { Still: false } t) if (_hadThings[i] is { } had) t.Put(had.What, had.At, had.Tier, had.All); else t.Hide();
        for (int i = 0; folk != null && i < Folk.Movers; i++) if (_hadBodies[i] is ({ } model, var size, var paint)) { folk.Dresses(i, model, size, paint); folk.Gone(i); }
    }
    /// <summary>For trials: the stage in numbers, everything that moves.</summary>
    public byte[] Stands() { Write(0, default); return _note[..Math.Max(_used, 0)]; }
}
