using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Motion;

namespace Sapien.Engine;

/// <summary>A body people can have: its skeleton, how it moves far off, and its shapes from the finest to the coarsest.</summary>
sealed class PersonModel
{
    public Skeleton Made = null!;
    /// <summary>An animal with a skeleton and clips of its own; it has no other skeleton and no Far.</summary>
    public Beast? Beast;
    /// <summary>None for creatures, whose bones come from elsewhere (<see cref="People.Show(int, ReadOnlySpan{Rows}, Vector3, float, bool)"/>).</summary>
    public FarMoves? Far;
    /// <summary>Where its movements start in <see cref="People.Frames"/>.</summary>
    public int FirstFrame;
    public readonly List<(Shape shape, uint material, uint levels)> Parts = [];
    /// <summary>What a creature always has in its fists: the bone, where on it (from the thing's own axes to the made body at rest), and for each the bone row after the body's own that is kept for it.</summary>
    public readonly List<(int bone, Rows at)> Carried = [];
    public readonly List<(Shape shape, uint material, uint levels, uint row)> CarriedParts = [];
    /// <summary>Its height, and the share of the screen's height from which on each level of detail is used.</summary>
    public Group Detail;
    /// <summary>Weapons of its own, in place of the plain ones, whenever that hand (0 left, 1 right) holds something.</summary>
    public readonly List<(Shape shape, uint material, uint levels, int side)> Arms = [];
    /// <summary>How far each step of its own detail is off, finest first.</summary>
    public float[] Errors = [];
    /// <summary>The levels at which weapons are still drawn.</summary>
    public uint InHand = 7;
    /// <summary>How many steps of detail its ladder has.</summary>
    public int Steps = 1;
    readonly Dictionary<Sliders, Body> _bodies = [];
    public Body Body(Sliders s) => Beast != null ? throw new InvalidOperationException("An animal has no sliders") : _bodies.TryGetValue(s, out var b) ? b : _bodies[s] = new(Made, s);
}

/// <summary>
/// Everybody on the screen, moved by Engine/Motion. The nearest are posed by the processor with everything (feet that stay planted, hands on their
/// weapons, tails and plates that swing); for the others it only says which movement they are in, and the card poses them (people.comp). Both read
/// the same <see cref="State"/>, and people pass from one to the other as they come and go. Weapons hang on bones like everything else.
/// </summary>
sealed partial class People
{
    /// <summary>Rows of bones kept for each person.</summary>
    public const int Bones = 64;
    /// <summary>How many of the first may wear anything, and the shapes everybody after them has at most; before <see cref="Ready"/>. Who only ever wears one thing then costs no more than that.</summary>
    public (int Full, int Others) Rooms = (0xffff, 0);
    int _pieces;                // objects a person: levels of the body and what is worn, and two weapons
    const int MostChanges = 128; // a frame

    sealed class Person
    {
        public PersonModel? Model;
        public Sliders Sliders;
        public Body Body = null!;
        public Actor? Actor;
        public FarMoves.Person Far;
        public Beast.Memory Beast;
        public Beast.State Does;
        public float Size;
        public uint Paint = Scene.None;
        public State State;
        public Held Left, Right;
        public bool Prize;
        public bool Shown, Near, OnlyShadow, Changed, Posed;
        public float Due, Away;
        /// <summary>What they should have on, what they are drawn in until that has come, and from which step on.</summary>
        public Wardrobe.Outfit? Worn, Shows;
        public int From;
    }

    readonly Scene _scene;
    readonly Animator _animator;
    readonly Person[] _all;
    readonly int _most;
    readonly float _reach;
    /// <summary>What each weapon looks like, finest first. A finished one is drawn as its three levels <see cref="ArmSteps"/> steps of the body apart.</summary>
    readonly (Shape shape, uint material)[][] _weapons = new (Shape, uint)[Enum.GetValues<Held>().Length][];
    (Shape shape, uint material)[] _prize = [];
    const int ArmLevels = 3, ArmSteps = 2;
    readonly Stack<Actor> _free = [];
    readonly Queue<int> _changed = [];
    readonly float[] _distances;
    readonly int _firstBone;
    int _sent;

    /// <summary>The ground that the feet of people within <see cref="Footed"/> metres are put on; none is a plain floor for everybody.</summary>
    public IGround? Ground;
    const float Footed = 20f;

    public readonly List<Vector4> Frames = [];
    public readonly CardBone[] Blocks;
    /// <summary>Those whose bones come from the processor this frame.</summary>
    public readonly List<int> Near = [];
    public readonly List<PersonModel> Models = [];
    public int Count => _all.Length;
    /// <summary>Somebody new is still to be sent to the card.</summary>
    public bool Waiting => _changed.Count > 0;

    /// <param name="near">How many at most the processor poses, and within how many metres.</param>
    public People(Scene scene, Animator animator, int count, int near = 200, float reach = 30f)
    {
        (_scene, _animator, _most, _reach) = (scene, animator, near, reach);
        _all = new Person[count];
        for (int i = 0; i < count; i++) _all[i] = new();
        _distances = new float[count];
        Blocks = new CardBone[count * Bones];
        _firstBone = scene.Bones.Length;
        Array.Resize(ref scene.Bones, _firstBone + count * Bones);
        scene.People = this;
    }

    public ulong LiveSize => (ulong)(Math.Min(_most, Count) * (Bones * Marshal.SizeOf<Row3>() + 16) + MostChanges * (_pieces * (Marshal.SizeOf<Placed>() + Marshal.SizeOf<Bounds>()) + Marshal.SizeOf<Group>() + Bones * Marshal.SizeOf<CardBone>() + 64));

    /// <summary>A body without shapes yet; before <see cref="Ready"/>.</summary>
    PersonModel Add(Skeleton made)
    {
        if (made.Bones.Length > Bones) throw new InvalidDataException($"{made.Name} has {made.Bones.Length} bones; People.Bones is {Bones}");
        var far = new FarMoves(_animator, made);
        var model = new PersonModel { Made = made, Far = far, FirstFrame = Frames.Count };
        Frames.AddRange(far.Frames);
        return model;
    }

    /// <summary>All bodies are in: the weapons, then a place for everybody. Weapons that are finished come out of <paramref name="packs"/>
    /// (held/rifle: grip at the origin, z along the barrel), the others are plain ones in the material <paramref name="weapons"/>.</summary>
    public void Ready(uint weapons, string? packs = null)
    {
        foreach (var what in Enum.GetValues<Held>())
        {
            _weapons[(int)what] = packs == null || Finished(what) is not { } name ? [] : Levels(packs, name);
            if (_weapons[(int)what].Length > 0) continue;
            var (at, normal) = PlainWeapons.Make(what);
            if (at.Length == 0) continue;
            var skin = new (uint, uint)[at.Length];
            Array.Fill(skin, (0u, 255u));
            _weapons[(int)what] = [(_scene.Hung(new(at, normal, new Vector2[at.Length], [.. Enumerable.Range(0, at.Length)]), skin), weapons)];
        }
        _prize = packs == null ? [] : Levels(packs, "held/bellringer", 1);
        if (_prize.Length == 0) _prize = _weapons[(int)Held.Rifle];
        // of what is worn there is room for the two finest steps in pieces and a few of the coarser ones as one shape each
        _pieces = Math.Max(Models.Max(m => m.Parts.Count + m.CarriedParts.Count + m.Arms.Count), Wardrobe == null ? 0 : 2 * Wardrobe.MostParts) + 1 + Math.Max(_prize.Length, _weapons.Max(w => w.Length));
        _scene.Moving = new Moving[Count];
        (_scene.FirstBody, _scene.FirstBodyGroup, _scene.BodyObjects, _scene.FullBodies, _scene.PlainObjects) = (_scene.Objects.Count, _scene.Groups.Count, _pieces, Math.Min(Rooms.Full, 0xffff), Rooms.Others > 0 ? Math.Min(Rooms.Others, _pieces) : _pieces);
        for (int i = 0; i < Count; i++)
        {
            _scene.Groups.Add(new());
            for (int k = _scene.BodyRoom(i); k > 0; k--) _scene.Place(new(0, 0, 0, 0, default, 0, default, default), 0, Pose.Still, (uint)_scene.Groups.Count - 1, 0, 0, (uint)(_firstBone + i * Bones));
            _scene.Moving[i].Sphere = new(0, 0, 0, -1e9f);
        }
    }

    /// <summary>Who somebody is. Cheap when nothing changed.</summary>
    public void Dress(int i, PersonModel model, Sliders sliders = default)
    {
        var p = _all[i];
        if (p.Model == model && p.Sliders == sliders) return;
        if (p.Model != model) (p.Worn, p.Shows) = (null, null);
        p.Size = 0f;
        (p.Model, p.Sliders, p.Body, p.Far) = (model, sliders, model.Body(sliders), default);
        if (p.Actor != null) p.Actor.Start(p.Body, (uint)i + 1);
        p.Body.Card(Blocks.AsSpan(i * Bones, Bones));
        Change(i);
        if (p.Worn == null) Wear(i, default);
    }

    /// <summary>An animal instead of a person, <paramref name="size"/> times as big as it was made.</summary>
    public void Dress(int i, PersonModel animal, float size)
    {
        var p = _all[i];
        if (p.Model == animal && p.Size == size) return;
        if (p.Actor != null) Drop(p);
        (p.Worn, p.Shows) = (null, null);
        (p.Model, p.Size, p.Beast, p.Left, p.Right) = (animal, size, default, Held.Nothing, Held.Nothing);
        animal.Beast!.Card(Blocks.AsSpan(i * Bones, Bones), size);
        Change(i);
    }

    /// <summary>One material over all of somebody, for ghosts; <see cref="Scene.None"/> gives them their own back.</summary>
    public void Paint(int i, uint material) { if (_all[i].Paint == material) return; _all[i].Paint = material; Change(i); }

    void Change(int i) { if (_all[i].Changed) return; _all[i].Changed = true; _changed.Enqueue(i); Asked++; }

    /// <summary>Puts all changes into the scene's lists at once: before the renderer is made, which takes them whole.</summary>
    public void Settle() { while (_changed.Count > 0) { _sent = 0; Changed(out _); } _sent = 0; }

    /// <summary>For the renderer: the next one whose shapes are to be sent again.</summary>
    public bool Changed(out int i)
    {
        i = 0;
        if (_sent == MostChanges || _changed.Count == 0) { _sent = 0; return false; }
        _sent++;
        i = _changed.Dequeue();
        var p = _all[i];
        p.Changed = false;
        Sent++;
        int first = _scene.BodyAt(i), room = _scene.BodyRoom(i), k = 0;
        var objects = CollectionsMarshal.AsSpan(_scene.Objects).Slice(first, room);
        var bounds = CollectionsMarshal.AsSpan(_scene.BoundsList).Slice(first, room);
        uint bones = (uint)(_firstBone + i * Bones);
        if (p.Shows?.Look is { } look) foreach (var (shape, material, levels) in Seen(look, p.From)) Put(objects, bounds, shape, material, levels, bones);
        else foreach (var (shape, material, levels) in p.Model!.Parts) Put(objects, bounds, shape, material, levels, bones);
        foreach (var (shape, material, levels, row) in p.Model!.CarriedParts) Put(objects, bounds, shape, material, levels, bones, row);
        foreach (var (shape, material, levels, side) in p.Model.Arms)
            if ((side == 0 ? p.Left : p.Right) != Held.Nothing) Put(objects, bounds, shape, material, levels, bones, (uint)p.Model.Made.Find(side == 0 ? "Held.L" : "Held.R"));
        for (int side = 0; side < 2; side++)
        {
            if (p.Model.Beast != null || p.Model.Arms.Count > 0) break;
            var held = side == 0 ? p.Left : p.Right;
            var levels = held == Held.Rifle && p.Prize ? _prize : _weapons[(int)held];
            for (int l = 0; l < levels.Length; l++)
            {
                uint from = l == 0 ? 0 : ~0u << (l * ArmSteps), to = l == levels.Length - 1 ? 0 : ~0u << ((l + 1) * ArmSteps);
                if ((p.Model.InHand & (from == 0 ? ~0u : from) & ~to) is not 0 and var seen) Put(objects, bounds, levels[l].shape, levels[l].material, seen, bones, (uint)p.Model.Made.Find(side == 0 ? "Held.L" : "Held.R"));
            }
        }
        for (; k < room; k++) bounds[k].Levels = 0;
        _scene.Groups[_scene.FirstBodyGroup + i] = p.Model.Detail with { Size = Tall(p) };
        return true;

        // a weapon knows only bone 0: its row is where the fist's bone is
        void Put(Span<Placed> objects, Span<Bounds> bounds, Shape s, uint material, uint levels, uint bones, uint bone = 0)
        {
            if (k == room) return;
            if (p.Paint != Scene.None) material = p.Paint;
            ref var o = ref objects[k];
            (o.Clusters, o.ClusterCount, o.Triangles, o.TriangleCount, o.Material, o.Bones) = (s.Clusters, s.ClusterCount, s.Triangles, s.TriangleCount, material, bones + bone);
            bool holes = Scene.MayHaveHoles(_scene.Materials[(int)material]);
            o.Flags = holes ? Scene.Holes : 0;
            _scene.AnyHoles |= holes;
            bounds[k++].Levels = levels;
        }
    }

    static float Tall(Person p) => p.Model!.Detail.Size * (p.Model.Beast != null ? p.Size : p.Body.Rest[Bone.Head].Y / p.Model.Made.Joints[Bone.Head].Y);

    public void Show(int i, in State s, bool onlyShadow = false)
    {
        var p = _all[i];
        if (!p.Shown) (p.Far, p.Near) = (default, false);
        (p.State, p.Shown, p.OnlyShadow, p.Posed) = (s, true, onlyShadow, false);
    }

    /// <summary>What an animal does this frame.</summary>
    public void ShowAnimal(int i, in Beast.State s, bool onlyShadow = false)
    {
        var p = _all[i];
        (p.Does, p.State.At, p.State.Yaw, p.Shown, p.OnlyShadow, p.Posed) = (s, s.At, s.Yaw, true, onlyShadow, false);
    }

    /// <summary>
    /// Somebody posed elsewhere, like the creatures of a dungeon: rows from the made mesh at rest to the body's own axes, in the order of the bones
    /// (Motion/Body.Write, Foes/FoeFigure.Write). Again every frame it is on the screen; they count among those the processor poses, before anybody else.
    /// </summary>
    public void Show(int i, ReadOnlySpan<Rows> bones, Vector3 at, float yaw, bool onlyShadow = false)
    {
        var p = _all[i];
        if (p.Actor != null) Drop(p);
        (p.State.At, p.State.Yaw, p.Shown, p.OnlyShadow, p.Posed) = (at, yaw, true, onlyShadow, true);
        var into = MemoryMarshal.Cast<Row3, Rows>(_scene.Bones.AsSpan(_firstBone + i * Bones, Bones));
        bones[..Math.Min(bones.Length, Bones)].CopyTo(into);
        if (p.Model == null) return;
        for (int k = 0; k < p.Model.Carried.Count; k++) { var (bone, rest) = p.Model.Carried[k]; into[p.Model.Made.Bones.Length + k] = into[bone].After(rest); }
    }

    public void Hide(int i) { var p = _all[i]; p.Shown = false; Drop(p); }

    void Drop(Person p) { if (p.Actor != null) _free.Push(p.Actor); (p.Actor, p.Near) = (null, false); }

    /// <summary>Whoever stands here (feet) keeps only their shadow: they are between the camera and what it is looking at. The first of all is never asked for.</summary>
    public Func<Vector3, bool>? InWay;

    /// <summary>Moves everybody on by a frame. After every <see cref="Show"/> of the frame.</summary>
    public void Update(Vector3 eye, float dt)
    {
        int close = 0, posed = 0;
        foreach (var p in _all)
        {
            if (!p.Shown) continue;
            if (p.Posed) { posed++; continue; }
            if (p.Model?.Beast != null) continue;
            // whoever is posed already stays so a little longer, so that nobody goes back and forth
            p.Away = Vector3.Distance(p.State.At, eye) * (p.Near ? 0.87f : 1f);
            if (p.Away < _reach) _distances[close++] = p.Away;
        }
        float within = _reach;
        int most = Math.Max(_most - posed, 0);
        if (close > most) { Array.Sort(_distances, 0, close); within = _distances[most]; }

        Near.Clear();
        for (int i = 0; i < _all.Length; i++)
        {
            var p = _all[i];
            ref var m = ref _scene.Moving[i];
            if (!p.Shown || p.Model == null) { m.Sphere = new(0, 0, 0, -1e9f); continue; }
            var rows = Scene.Rows(Pose.Yaw(p.State.Yaw, p.State.At));
            (m.X, m.Y, m.Z, m.Flags) = (rows.X, rows.Y, rows.Z, p.OnlyShadow || i > 0 && InWay != null && InWay(p.State.At) ? Scene.OnlyShadow : 0);
            if (p.Model.Beast is { } beast)
            {
                m.Sphere = new(p.State.At + Vector3.UnitY * beast.Middle * p.Size, beast.Radius * p.Size);
                (m.Bones, m.Pad0, m.Pad1, m.Pad2, m.E, m.G, m.Over) = ((uint)(_firstBone + i * Bones), (uint)(i * Bones), 0u, (uint)beast.Bones.Length, (uint)p.Model.FirstFrame, (uint)p.Model.FirstFrame, 0u);
                var now = beast.Step(ref p.Beast, p.Does, p.Size, i * 0.618034f % 1f, dt);
                uint Of(int frame) => (uint)(p.Model.FirstFrame + frame * beast.Stride);
                (m.A, m.B, m.T, m.C, m.D, m.U, m.Fade) = (Of(now.A), Of(now.B), now.T, Of(now.C), Of(now.D), now.U, now.Fade);
                continue;
            }
            m.Sphere = new(p.State.At + Vector3.UnitY * p.Body.Middle, p.Body.Radius);
            (m.Bones, m.Pad0, m.Pad2) = ((uint)(_firstBone + i * Bones), (uint)(i * Bones), (uint)p.Body.Rest.Length);
            bool near = p.Posed || p.Away < within && most > 0;
            m.Pad1 = near ? 1u : 0u;
            if (near)
            {
                if (Near.Count == _most) { m.Sphere = new(0, 0, 0, -1e9f); continue; }
                if (p.Posed) Hands(i, p, Held.Nothing, Held.Nothing); else { Pose1(i, p, dt); most--; }
                Near.Add(i);
            }
            else
            {
                if (p.Near) { p.Model.Far!.Leave(ref p.Far, p.State, p.Actor!); Drop(p); }
                var f = p.Model.Far!.Step(ref p.Far, p.State, p.Body, dt);
                uint At(int frame) => (uint)(p.Model.FirstFrame + frame * p.Model.Far.Stride);
                (m.A, m.B, m.T, m.C, m.D, m.U, m.Fade, m.E, m.G, m.V) = (At(f.A), At(f.B), f.T, At(f.C), At(f.D), f.U, f.Fade, At(f.E), At(f.G), f.V);
                m.Over = (uint)(f.Over * 65535f + 0.5f) | (uint)(f.Under * 65535f + 0.5f) << 16;
                Hands(i, p, p.State.Main == Held.Bow ? Held.Bow : p.State.Off, p.State.Main == Held.Bow ? Held.Nothing : p.State.Main);
            }
        }
    }

    void Pose1(int i, Person p, float dt)
    {
        if (!p.Near)
        {
            if (!_free.TryPop(out var actor)) actor = new(p.Body, (uint)i + 1); else actor.Start(p.Body, (uint)i + 1);
            p.Model!.Far!.Near(p.Far, actor);
            (p.Actor, p.Near, p.Due) = (actor, true, 0f);
        }
        // beyond a few steps 90 poses a second are plenty
        p.Due += dt;
        if (p.Away > 10f && p.Due < 1f / 90f) return;
        _animator.Ground = p.Away < Footed ? Ground : null;
        _animator.Pose(p.Actor!, p.State, p.Due);
        p.Due = 0f;
        p.Body.Write(p.Actor!.Turns, p.Actor.Joints, MemoryMarshal.Cast<Row3, Rows>(_scene.Bones.AsSpan(_firstBone + i * Bones, Bones)));
        Hands(i, p, p.Actor.HeldLeft, p.Actor.HeldRight);
    }

    void Hands(int i, Person p, Held left, Held right)
    {
        if (p.Left == left && p.Right == right && p.Prize == p.State.Prize) return;
        (p.Left, p.Right, p.Prize) = (left, right, p.State.Prize);
        Change(i);
    }

    public PersonModel? Who(int i) => _all[i].Model;
    public bool Has(int i) => _all[i].Shown;
    /// <summary>Where a weapon is held in the world: its grip, z along barrel or blade. Only of somebody near.</summary>
    public Pose? Weapon(int i, int side) => _all[i] is { Near: true } p ? Pose.Yaw(p.State.Yaw, p.State.At).Then(Of(p.Actor!.Held(side))) : null;
    /// <summary>A joint in the world, only of somebody near.</summary>
    public Vector3? Joint(int i, int bone) => _all[i] is { Near: true } p ? Pose.Yaw(p.State.Yaw, p.State.At).Move(p.Actor!.Joints[bone]) : null;
    /// <summary>For the sounds of a body: its race's name (redorc_m), how high the head is, and the footfalls counted so far, 0 while nobody can tell.</summary>
    public (string race, float head, int steps) Heard(int i) => _all[i] is { Shown: true, Model: { Beast: null } m } p ? (m.Made.Name, p.Body.Rest[Bone.Head].Y, p.Near && p.Actor != null ? p.Actor.Steps : 0) : ("", 1.6f, 0);
    public Actor? Near1(int i) => _all[i].Actor;
    static Pose Of(Place p) => Pose.Turned(p.Turn, p.At);
}

sealed partial class Scene
{
    /// <summary>Everybody who moves by Engine/Motion, if the scene has such people.</summary>
    public People? People;
}
