using System.Numerics;
using Sapien.Abilities;
using Sapien.City;
using Sapien.Combat;
using Sapien.Dungeon;
using Sapien.Engine;
using Sapien.Events;
using Sapien.Net;
using Sapien.World;
using Sapien.Zone;
using Sapien.Player;
using Sapien.Skills;

namespace Sapien.Game;

/// <summary>
/// The game as its player sees and hears it: reads the controls, runs this player ahead (<see cref="OwnPlayer"/>), draws everybody
/// else from the server's news, and shows what happens. Nothing here decides anything.
/// </summary>
sealed class GameView : ISkillWorld
{
    const double Dt = 1 / 60.0;

    readonly ISolids _solids;
    /// <summary>With the carts and boats where this player's own body meets them: for the camera and shots.</summary>
    readonly WithMovers _around;
    public bool InSlice => PracticeGround.IsSlice(_solids);
    readonly ILink _link;
    Bystanders _near;
    readonly People _people;
    readonly PersonState[] _states;
    readonly Looks _looks;
    readonly Boxes _boxes;
    readonly Hud _hud;
    readonly GameSounds? _sound;
    readonly uint _dark, _pale, _wood, _glow;

    public readonly OwnPlayer Me;
    public readonly PlayerCamera Camera;
    public readonly Controls Controls = new();
    readonly List<BodyNews> _others = [];
    public IReadOnlyList<BodyNews> Others => _others;
    readonly SoundMap _heard = new();
    /// <summary>What the passive Sound Map puts on the compass.</summary>
    public void MarkSounds(List<Interface.CompassMark> marks) => _heard.Mark(Me, _others, Screens.Windows.Company.IsMate, marks);
    readonly HashSet<int> _gone = [];
    readonly Dictionary<int, int> _places = [];     // a body's number to its place among the drawn characters
    double _due, _time;
    /// <summary>A shot pushed the view in this picture.</summary>
    bool _kicked;
    public double Shown { get; private set; }
    public int Hits, Kills;
    public string Corner = "";
    /// <summary>Why the world stands still, or null.</summary>
    public string? Trouble => _link.Trouble;
    /// <summary>The first person hands, and where their flash and light go. None: only the body.</summary>
    public OwnHands? Own;
    public Renderer? Into;
    public readonly OwnItems Items;
    public readonly RuleList Rules = new();
    public readonly RaceScreen Races;
    /// <summary>What the creatures of open events look like, where there are any.</summary>
    public Raiders? Raiders;
    /// <summary>Their giant, its chains and bells; null = in boxes.</summary>
    public EventBodies? Giants;
    readonly EventScreen _events;
    /// <summary>This player's own time in ticks, between two of them too.</summary>
    public double OwnTime => Me.Tick + _due / Dt;
    public EventScreen Events => _events;
    readonly OreScreen _ore = new();
    readonly ErrandScreen _errands = new();
    public ErrandScreen Errands => _errands;
    public TrailScreen Trails { get; set; } = new("");
    readonly DepthsView _depths;
    public OreScreen Ore => _ore;
    public GalleryScreen Gallery { get; set; } = new("");
    /// <summary>Orders, prices and scores of the undercroft; null without one.</summary>
    /// <summary>The nearest creature that stands, for a script.</summary>
    public Vector3? Creature()
    {
        Vector3? best = null; float near = 40f;
        foreach (var o in _others) if (o.Side == Side.Monsters && o.Health > 0 && Vector3.Distance(o.Feet, Me.Feet) is var d && d < near) (best, near) = (o.Feet, d);
        return best;
    }
    readonly List<Vector3[]> _rails;
    public readonly PlayScreens Screens;
    public readonly OwnTrade Trade;
    public readonly OwnBank Bank;
    public readonly OwnMarket Market;
    public readonly OwnSenses Senses;
    /// <summary>The extraction dungeon under the city, where there is one.</summary>
    public DungeonView? Deep { get; init; }
    /// <summary>Creatures, wherever they are.</summary>
    public required FoeView Foes { get; init; }
    /// <summary>What E would do here, or why it does nothing.</summary>
    /// <summary>How dark the way between two places is now.</summary>
    public float Dark => Deep?.Dark(Shown) ?? 0f;
    public string? Prompt => Deep?.Prompt(Me.State.Position) ?? Items.Prompt(Me.State.Position) ?? _errands.Prompt(in Races.News.Errands, Me.Feet) ?? EventScreen.Prompt(in Races.News.Event, Me.Feet) ?? Trails.Prompt(in Races.News.Trails, Me.Feet) ?? Gallery.Prompt(in Races.News.Gallery, Me.Feet) ?? Races.Prompt ?? Screens.Windows.Company.Prompt;
    /// <summary>The city's people, where the level has any. They have the bodies from <see cref="_guests"/> on.</summary>
    public readonly TownCrowd? Town;
    /// <summary>Whatever else moves in the city, drawn in plain shapes: called every frame with the moment shown, that of this player's own body and this player's feet, between Begin and End of the boxes.</summary>
    public Action<double, double, Vector3, float>? Scenery;
    readonly int _guests;

    // ---- shots, marks and things
    struct Flying { public int Number; public bool Mine, Stuck; public Vector3 At, Velocity; public float Gravity, Left, Thick; public uint Tone;
        /// <summary>A bullet: seen as a streak of light.</summary>
        public bool Hot;
        /// <summary>A grenade: how often it still bounces, and the metres it has gone. It leaves the hand, not the eye: <see cref="Aside"/> is what is left of the way between.</summary>
        public bool Frag; public int Bounces; public float Flown; public Vector3 Aside; }
    struct Trace { public Vector3 From, To; public float Age; }
    struct Puff { public Vector3 At; public float Age, Size; }
    readonly List<Flying> _shots = [];
    readonly List<Trace> _traces = [];
    /// <summary>How bright dust and smoke are under the open sky: 1 by day, less in a night look.</summary>
    public float Outside = 1f;
    /// <summary>Where shots end but nothing is drawn: see <see cref="Impacts.Unseen"/>.</summary>
    public Func<System.Numerics.Vector3, bool>? Unseen { init => _impacts.Unseen = value; }
    readonly Impacts _impacts;
    /// <summary>The Bellringer's slugs in everybody.</summary>
    public readonly SlugPins Slugs;
    /// <summary>Made with the scene; without it skills show as boxes.</summary>
    public SkillProps? Props { init => _skills = new(_impacts, value, _boxes, (_dark, _pale, _wood, _glow), _around) { Punch = (tip, widen) => Camera.Punch(tip, widen) }; }
    SkillLooks _skills;
    /// <summary>Counts what goes off, for scripts that want a picture of it: the Bellringer's slugs and grenades.</summary>
    public int Rung => Slugs.Tolls + _skills.Bursts;
    bool _borrowed;
    int _lamps = -1;
    readonly List<Puff> _puffs = [];
    readonly Dictionary<int, Note> _things = [];

    public GameView(ISolids solids, ILink link, People people, Looks looks, Boxes boxes, OwnItems items, (uint dark, uint pale, uint wood, uint glow) tones, Hud hud, PlayScreens screens, GameSounds? sound, List<Vector3[]> rails, CityLife? town = null, int guests = int.MaxValue, int townspeople = 0)
    {
        (_solids, _link, _people, _boxes, _hud, _sound) = (solids, link, people, boxes, hud, sound);
        _around = new(solids, PracticeGround.Vehicles(solids));
        (_dark, _pale, _wood, _glow) = tones;
        (Items, Screens, _looks, Trade, Bank, Market, Senses) = (items, screens, looks, new(this), new(this), new(this), new(this));
        _guests = Math.Min(guests, people.Count);
        _states = new PersonState[_guests];
        for (int i = 0; i < _states.Length; i++) _states[i] = new();
        people.Ground = new Footground(solids);
        if (town != null) Town = new(town, solids, people, looks, _guests, townspeople);
        Races = new(_pale, _glow, _dark, _wood);
        _events = new(_pale, _wood, _glow, _dark);
        _depths = new(_dark, _wood, _dark, _glow);
        _impacts = new(_around, tones);
        Slugs = new(_impacts, tones);
        Props = null;
        Me = new(solids, PracticeGround.Scene(solids, _rails = rails));
        Camera = new(_around);
        _mirror = new(solids);
        _people.InWay = _mirror.InWay;
        if (sound != null) sound.Look = id => id == Me.Id ? people.Heard(0) : _places.TryGetValue(id, out int place) ? people.Heard(place) : default;
    }

    /// <summary>Waits for the server's first word on this player.</summary>
    public void Join(in OwnNews news)
    {
        Me.Start(_link.Me, _link.StartTick - 1, in news);
        Camera.Look(news.State.Motor.FacingYaw, 10f);
        Town?.Fill(_link.StartTick, news.State.Position);
    }

    WeaponKind Weapon => Me.Kit.Loadout.MainWeapon(Me.State.Skills.DrawnSet);
    readonly Mirror _mirror;
    bool _fallen;
    /// <summary>The sacks and packs that lie about.</summary>
    public Bundles? Bundles { get; init; }
    /// <summary>How much higher the view sits than on foot.</summary>
    float _saddle;
    public GunSpec? Gun => PlayerSim.GunOf(in Me.Kit.Loadout, Me.State.Skills.DrawnSet, out _, out _);
    /// <summary>The gun is the one beside a blade (Twin Grip): the aim button fires it and nothing looks through sights.</summary>
    bool BladeGun => PlayerSim.GunOf(in Me.Kit.Loadout, Me.State.Skills.DrawnSet, out _, out bool left) != null && left;

    // ---------------------------------------------------------------- a frame

    /// <returns>The camera for this picture.</returns>
    public Eye Frame(float dt, List<Quad> quads)
    {
        _time += dt;
        _link.Frame();
        if (_link.Anew(out var anew)) Join(in anew);
        Camera.Shooter = Controls.Shooter;
        Camera.FirePullsIn = Controls.Target == 0 && Gun != null;
        Camera.Turn(Controls.Now.Right, Controls.Now.Down, Controls.Now.Zoom, dt);
        if (Controls.TakesUp()) Screens.Windows.Bags.TakeUp();
        if (Controls.LockPressed) Controls.Target = Controls.Target == 0 ? Pick() : (ushort)0;

        _due += dt * _link.Pace;
        for (int i = 0; _due >= Dt; _due -= Dt)
            if (++i <= 8) Tick(Me.Tick + 1);
            else { _due %= Dt; break; }        // after a long halt the world does not race to catch up
        // a key that went down is answered in this picture, not when the next tick would have come: that tick is played now, and the one after it at its usual time
        if (_due >= 0 && Controls.Waiting) { Tick(Me.Tick + _due / Dt); _due -= Dt; }
        if (_kicked) { Camera.Recoil(dt); _kicked = false; }
        float part = (float)(_due / Dt), acts = MathF.Max(0f, part);        // what hands and body do goes by the newest tick, even if played early
        Shown = _link.Shown(Me.Tick + part);
        _link.See(Shown, _others);

        // back on one's feet somewhere else: the view faces the way one stands there
        if (_fallen && Me.Health > 0 && Vector3.DistanceSquared(Me.State.Position, Me.Kit.Home) < 9f) Camera.Look(Me.Kit.HomeYaw, 4f);
        _fallen = Me.Health <= 0;
        var next = Input(false);
        _link.Beside(in next, Me.State.Position, ref _near);
        Me.Show(part, in next, in _near, dt);
        _around.Tick = Me.Tick;
        Deep?.Frame(Camera, Me.Feet, Me.Tick + part, dt);
        _saddle = Maths.MoveTowards(_saddle, Me.State.Motor.Mode switch { MotorMode.Ride => BodyShape.Saddle, MotorMode.Beast when Me.State.Motor.AnchorB.X == (float)BodyKind.Hound => -0.6f, _ => 0f }, dt * 5f);
        Camera.Follow(new() { Feet = Me.Feet + Vector3.UnitY * _saddle, Motor = Me.State.Motor, RunSpeed = Me.Kit.Motor.runSpeed, Tick = Me.Tick, Aim = Controls.Now.Aim && !BladeGun, Fire = Controls.Now.Fire }, dt);
        var eye = Renderer.Camera(Camera.At, Camera.Ahead, Camera.FovNow, Camera.Near, (float)_time, Camera.Up);
        eye = _mirror.Look(in eye, Screens.Windows.Figure, Screens.Size, Me.Feet, Me.Facing, Camera.FovNow, dt);

        if (Into != null)
        {
            // the lights and sparks of the picture before go, whether that was drawn or not
            if (_lamps < 0) _lamps = Into.Lamps.Count;
            Into.Lamps.RemoveRange(_lamps, Into.Lamps.Count - _lamps);
            Into.Sparks.Clear();
            Deep?.Lights(Into.Lamps, Camera.At);
        }
        if (Own != null && Into != null) Own.Frame(Me, Camera, Controls, Me.Tick + acts, in eye, Into, dt, _looks.Shown(Me.Id, Me.Race, Me.Woman), _mirror.Shown);
        Bodies(acts, dt);
        if (_boxes.Models is { } models) (models.Eye, models.Tall) = (Camera.At, 2f * MathF.Tan(Camera.FovNow * Maths.ToRadians / 2f));
        _boxes.Begin();
        ThrallFigures.Draw(_boxes, _others, _pale, _dark, Shown, Giants == null);
        Carried();
        _skills.Begin(Camera.At, dt);
        Shots(dt);
        Skilled(Me.Tick + acts, dt);
        _skills.End(dt);
        _impacts.Daylight = Deep is { Below: true } or { InDepths: true } ? 0.12f : Outside;
        Slugs.Draw(_boxes, Into?.Sparks, _others, Foes, Camera.At, dt);
        _impacts.Draw(_boxes, Into?.Sparks, Into?.Lamps, Camera.At, dt);
        Things();
        Bundles?.Begin();
        Items.Draw(_boxes, Bundles, Into?.Sparks, Into?.Lamps, dt, Rules.Quiet);
        if (Deep != null) Deep.LooksIntoLocker = Screens.Windows is { Bags.IsOpen: true, Raid.AtLocker: true };
        if (Deep != null) Deep.Draw(_boxes, Me.Feet, _others, Shown, dt);
        Bundles?.End();
        Foes.Draw(_boxes, _others, Camera.At, Shown, dt);
        if (Deep is not { Below: true } && !Screens.Windows.Cover)
        {
            Races.Draw(_boxes, Me.Feet, Me.Tick + part);
            _depths.Draw(_boxes, in Races.News.Depths, Me.Feet);
            _events.Draw(_boxes, in Races.News.Event, Me.Feet, Holder(), Shown, dt);
            ref readonly var here = ref Races.News.Event;
            if (Giants == null) foreach (var o in _others) if (o.Kind == BodyKind.Giant) GiantFigures.Giant(_boxes, in o, here.Giant.Body == o.Id && here.Giant.Open, _pale, _dark, _glow, Shown);
            Trails.Draw(_boxes, in Races.News.Trails, Shown, _glow, _pale, _dark, _wood);
            Gallery.Draw(_boxes, in Races.News.Gallery, Me.Feet, Shown, _glow, _pale, _dark, _wood);
            _errands.Draw(_boxes, in Races.News.Errands, Me.Feet, Shown, _glow, _pale, _dark, _wood);
            _ore.Draw(_boxes, in Races.News.Ore, _others, Me.Feet, Shown, _glow, _pale);
            GiantFigures.Ground(_boxes, in here, Shown, _pale, _wood, _glow, Giants == null);
            PracticeGround.Draw(_boxes, _rails, _pale, _dark);
            Scenery?.Invoke(Shown, Me.Tick + part, Me.Feet, dt);
        }
        _boxes.End();
        _hud.Into = quads;
        Interface(in eye, dt);
        _sound?.Frame(Camera, Me, _others, Deep, Shown, dt);
        _sound?.Loading(Me, Me.Tick + acts, Own is { Shown: true });
        if (Town != null && Deep is not ({ Below: true } or { InDepths: true })) _sound?.Town(Town, dt);
        _sound?.Items.Frame(ref Items.Goods);
        return eye;
    }

    /// <summary>A letter to the server.</summary>
    public bool Write(ReadOnlySpan<byte> letter) => _link.Write(letter);

    PlayerInput Input(bool take) => Controls.Input(Camera.Yaw, Camera.Pitch, Camera.At, Shown, Gun != null, take);

    /// <summary>Where whoever has the ribbon of an event stands, when that is somebody else in sight.</summary>
    public Vector3? Holder()
    {
        int who = Races.News.Event.Holder;
        if (who != 0) foreach (var o in _others) if (o.Id == who) return o.Feet;
        return null;
    }

    /// <param name="at">The moment the player saw when they gave this input, in own ticks: hits are judged by it.</param>
    void Tick(double at)
    {
        if (_link.StartTick > Me.Tick + 1) Me.Skip(_link.StartTick - 1);
        Shown = _link.Shown(at);
        Deep?.Tick(Me.Tick + 1, _link, in Races.News.Depths);
        Trade.Hear(_link, _others);
        Bank.Hear(_link);
        Market.Hear(_link);
        Senses.Hear(_link);
        Controls.CanUse = Deep != null && Deep.InReach(Me.State.Position, out _) || Items.InReach(Me.State.Position) || Items.AtBench(Me.State.Position) || Bank.Here || Market.AtHall || Me.Health <= 0 || Screens.Windows.Raid?.Prompt != null || Screens.Windows.Bags.TradePrompt != null || Screens.Windows.Company.Prompt != null || _errands.Prompt(in Races.News.Errands, Me.Feet) != null || EventScreen.Prompt(in Races.News.Event, Me.Feet) != null || Trails.Prompt(in Races.News.Trails, Me.Feet) != null || Gallery.Prompt(in Races.News.Gallery, Me.Feet) != null || Races.Prompt != null;
        Aimed();
        Controls.CanTakeUp = Screens.Windows.Bags.CanTakeUp;
        var input = Input(true);
        Items.Send(ref input);
        Deep?.Send(ref input);
        Trade.Send(ref input);
        Bank.Send(ref input);
        Market.Send(ref input);
        Senses.Send(ref input);
        Screens.Windows.Book.Send(ref input, Me.Tick + 1);
        Races.Send(ref input);
        Rules.Send(ref input, Me.Kit.Twists);
        _link.Beside(in input, Me.State.Position, ref _near);
        var ev = Me.Step(in input, in _near, this);
        _link.Send(Me.Tick, in input);
        Rules.Did(ev.Twist);
        if (ev.Shot && Gun is { } gun)
        {
            int run = Me.State.Gun.Run;
            float aim = Me.State.Gun.Aim / (float)gun.AimTicks;
            GunRules.Kick(gun, Me.Tick, run, aim, Controls.Shooter, out float up, out float right);
            GunRules.Weight(gun, Me.Tick, run, aim, Controls.Shooter, out float tip, out float widen);
            Camera.Kick(up, right); Camera.Punch(tip, widen); _kicked = true;
            Camera.AimSeconds = gun.AimTicks / 60f;
            Own?.Shot();
            Fired(in ev);
        }
        if (ev.Motor.Landed) Camera.Land(ev.Motor.LandingSpeed);
        Screens.Did(in ev);
        _sound?.Did(in ev, Me, Weapon, Gun);
        if (ev.Caught == 1) Screens.Caught();
        for (int i = 0; i < ev.Skills.Count; i++)
            if (ev.Skills[i].Type == AbilityEventType.Rejected) Screens.Refused(ev.Skills[i].Slot);
        _link.Poll();
        while (_link.Own(out var news)) Me.Hear(in news);
        while (_link.Read(out var letter)) Screens.Windows.Company.Circle.Read(letter);
        _link.Owned(ref Items.Goods);
        _link.Heard(ref Races.News);
        // this player's own rounds were shown and heard when they were fired
        while (_link.Next(out var note)) if (note.Kind != NoteKind.Round || note.By != Me.Id) Hear(in note);
        if (Controls.Target != 0 && !_others.Exists(o => o.Id == Controls.Target && !o.Dead)) Controls.Target = 0;
    }

    /// <summary>The enemy nearest to the middle of the picture.</summary>
    static float Chest(BodyKind kind) { ref readonly var s = ref BodyShape.Of(kind); return (s.TorsoLow + s.TorsoHigh) / 2f; }

    /// <summary>0 to 1: how near to the crosshair the nearest creature is, for a controller, whose view turns more slowly there.</summary>
    public float OnFoe
    {
        get
        {
            float best = 0f;
            foreach (var o in _others)
            {
                if (o.Dead || o.Side != Side.Monsters) continue;
                var d = o.Feet + Vector3.UnitY * Chest(o.Kind) - Camera.At;
                float far = d.Length();
                if (far is < 1f or > 60f) continue;
                // a metre and a half round the chest counts, and never less than two degrees
                float off = MathF.Acos(Math.Clamp(Vector3.Dot(d / far, Camera.Ahead), -1f, 1f)), reach = MathF.Max(0.035f, 1.5f / far);
                best = MathF.Max(best, 1f - off / reach);
            }
            return best;
        }
    }

    ushort Pick()
    {
        ushort best = 0;
        float cos = MathF.Cos(LockRules.PickAngle * Maths.ToRadians);
        foreach (var o in _others)
        {
            var d = o.Feet + Vector3.UnitY * Chest(o.Kind) - Camera.At;
            float far = d.Length();
            if (o.Dead || o.Side != Side.Monsters || far > LockRules.MaxDistance) continue;
            float c = Vector3.Dot(d / far, Camera.Ahead);
            if (c > cos && !_solids.Ray(Camera.At, d / far, far - 0.5f, out _)) (cos, best) = (c, (ushort)o.Id);
        }
        return best;
    }

    // ---------------------------------------------------------------- what this player's skills do, at once and only to look at

    bool ISkillWorld.Decides => false;
    float ISkillWorld.FirstBody(int who, Vector3 from, Vector3 way, float far)
    {
        foreach (var o in _others)
        {
            if (o.Dead) continue;
            var f = Body.Volumes(in BodyShape.Of(o.Kind), o.Feet, Vector3.UnitZ, o.Sliding, 0);
            float t = f.Sweep(from, way, 0f, far, out _);
            if (t >= 0f && t < far) far = t;
        }
        return far;
    }
    bool ISkillWorld.TryLock(int who, ushort target, Vector3 eye, Vector3 aim, float maxAngle, out LockAim aimed)
    {
        aimed = default;
        foreach (var o in _others)
            if (o.Id == target && !o.Dead) { aimed = new() { Active = true, Target = target, Position = o.Feet + Vector3.UnitY * Chest(o.Kind), Velocity = o.Velocity }; return true; }
        return false;
    }
    void ISkillWorld.Shoot(in ShotLaunch launch) => _shots.Add(Fly(in launch, 0, true));
    void ISkillWorld.Hit(in AreaHit hit) { }
    void ISkillWorld.Place(in PlaceRequest request) => _skills.Place(in request);
    void ISkillWorld.Rain(in RainRequest request) { }
    void ISkillWorld.Channel(in ChannelStrike strike) { }
    void ISkillWorld.Status(int who, CombatStatus status, int ticks) { }
    void ISkillWorld.Summon(int who, string kind, int count, float seconds, Vector3 at) { }
    void ISkillWorld.Command(int who, Vector3 to) { }
    void ISkillWorld.Sense(int who, ushort skill, in SkillUse use) { }
    void ISkillWorld.Cue(string cue, Vector3 at, Vector3 way) { _sound?.Cue(cue, at, Me); _skills.Cue(cue, at, way, Hand()); }

    Flying Fly(in ShotLaunch l, int number, bool mine)
    {
        _sound?.Launched(in l, mine);
        bool orb = l.Style is ShotStyle.Orb or ShotStyle.Frag or ShotStyle.Flask or ShotStyle.Keg;
        return new() { Number = number, Mine = mine, At = l.From, Velocity = l.Velocity, Gravity = l.Gravity, Left = l.Seconds, Thick = orb ? MathF.Max(0.16f, l.Radius) : 0f, Tone = orb ? _glow : _wood,
            Frag = l.Style == ShotStyle.Frag, Bounces = l.Bounces, Aside = !mine || l.Style != ShotStyle.Frag ? default : Camera.FirstPerson > 0.5f ? Camera.At - l.From + Maths.Turn(Camera.Yaw, new Vector3(-0.24f, 0.02f, 0.45f)) : default };
    }

    // ---------------------------------------------------------------- what the server says happened

    void Hear(in Note n)
    {
        _sound?.Hear(in n, Me, _others);
        _heard.Hear(in n, Me, _others);
        switch (n.Kind)
        {
            case NoteKind.ShotLeft:
                if (n.By == Me.Id)
                {
                    // this one is in the air here already: from now on it goes by the server's number
                    int i = _shots.FindIndex(s => s.Mine && s.Number == 0);
                    if (i >= 0) { _shots[i] = _shots[i] with { Number = n.Number }; break; }
                }
                _shots.Add(Fly(in n.Shot, n.Number, n.By == Me.Id));
                break;
            case NoteKind.ShotEnded:
                int k = -1;
                for (int i = 0; i < _shots.Count; i++) if (_shots[i].Number == n.Number) k = i;
                if (k < 0) break;
                var flew = _shots[k];
                if (n.How == ShotEnd.World && _shots[k].Thick == 0f) _shots[k] = _shots[k] with { At = n.At, Stuck = true, Left = 6f, Number = -1 };
                else _shots.RemoveAt(k);
                Ended(in n, in flew);
                break;
            case NoteKind.Alarm: Town?.Alarm(new() { Tick = n.Tick, At = n.At, Reach = n.Amount }); break;
            case NoteKind.Foe:
                Foes.Heard[(int)n.Foe.Kind]++;
                if (n.Foe.Kind == FoeEventKind.Fired) _shots.Add(new() { Number = -2, At = n.Foe.At, Velocity = n.Foe.To * n.Foe.Speed, Left = 90f / MathF.Max(1f, n.Foe.Speed), Tone = _dark, Hot = true });
                if (n.Foe.Kind == FoeEventKind.Fired) _impacts.Muzzle(n.Foe.At, n.Foe.To, 0.2f);
                else if (n.Foe.Kind == FoeEventKind.Struck) _impacts.World(n.Foe.At, n.Foe.To.LengthSquared() > 0.01f ? Vector3.Normalize(n.Foe.To) : -Vector3.UnitY);
                else if (n.Foe.Kind == FoeEventKind.Fire) _puffs.Add(new() { At = n.Foe.At, Size = n.Foe.Speed });
                break;
            case NoteKind.Round:
                bool mine = n.By == Me.Id;
                var from = mine ? Hand() : _places.TryGetValue(n.By, out int held) && _people.Weapon(held, 1) is { } gun ? gun.Move(new(0f, 0.05f, 0.5f)) : Feet(n.By) + Vector3.UnitY * 1.4f;
                var way = n.At - from;
                if (way.LengthSquared() < 0.01f) break;
                way = Vector3.Normalize(way);
                _impacts.Fly(from, n.At, dark: !mine && Feet(n.By) != default && IsFoe(n.By));
                if (!mine || Own is not { Shown: true }) _impacts.Muzzle(from, way);
                if (n.Who == 0) { if (!_skills.Meets(n.At, way)) _impacts.World(n.At, way); } else _impacts.Body(Made(n.Who), n.At, way);
                break;
            case NoteKind.Hurt:
                bool kill = (n.Marks & HitMarks.Kill) != 0, weak = (n.Marks & (HitMarks.Precise | HitMarks.Peak)) != 0;
                // a kill and a weak spot show more; a blow of steel shows here, a round or an arrow showed where it landed
                if (!n.Periodic && n.At != default && (kill || weak || !Shoots(n.By))) _impacts.Body(Made(n.Who), n.At, n.Way.LengthSquared() > 0.01f ? Vector3.Normalize(n.Way) : Vector3.UnitY, kill ? 1.8f : 1f);
                if (!n.Periodic) foreach (var o in _others) if (o.Id == n.Who && o.Foe.Id != 0) Foes.Struck(o.Foe.Id, in n);
                if (!n.Periodic && n.Way.LengthSquared() > 0.01f && (n.Who == Me.Id ? 0 : _places.GetValueOrDefault(n.Who, -1)) is >= 0 and var hurt) _states[hurt].HitFrom = -Vector3.Normalize(n.Way);
                if (n.Who == Me.Id) Screens.Struck(n.Periodic ? default : n.Way.LengthSquared() > 0.01f || Feet(n.By) == default ? n.Way : Me.Feet - Feet(n.By), n.Amount / (float)Math.Max(1, Me.MaxHealth));
                if ((n.Marks & (HitMarks.Slug | HitMarks.Toll)) != 0) Slug(in n);
                if (n.By == Me.Id)
                {
                    Hits++;
                    if (kill) { Kills++; Hold(n.Who); }
                    Screens.Hit(n.Who, Feet(n.Who), Items.Shown(Level(n.Who), n.Amount), n.Marks);
                }
                break;
            case NoteKind.Placed:
                if (SkillLooks.Is(in n) || n.End <= n.Tick && _things.TryGetValue(n.Number, out var stood) && SkillLooks.Is(in stood)) _skills.Placed(in n, n.By == Me.Id, Shown);
                if (n.End <= n.Tick) _things.Remove(n.Number); else _things[n.Number] = n;
                if (n.Thing == PlacedKind.Keg && n.B.Y < 0f) _puffs.Add(new() { At = n.At + Vector3.UnitY * 0.5f, Size = n.B.X * 0.8f });
                break;
            case NoteKind.Twisted: if (n.By == Me.Id) { Rules.Did(n.Twists); if ((n.Twists & Twists.FightMarks.WonBack) != 0) Screens.WonBack(); } break;
            case NoteKind.Channelled:
                if (n.Skill == SkillIds.PiercingRound) { _skills.Pierced(n.By == Me.Id, n.By == Me.Id ? Hand() : Feet(n.By) + Vector3.UnitY * 1.4f, Feet(n.Who) + Vector3.UnitY * 1.2f); break; }
                _traces.Add(new() { From = n.By == Me.Id ? Hand() : Feet(n.By) + Vector3.UnitY * 1.2f, To = Feet(n.Who) + Vector3.UnitY * 1.2f, Age = -0.1f });
                break;
        }
    }

    /// <summary>A round of this player's leaves the gun: flash, streak and what it hits are there in the same picture. What it does to a body is the server's to say.</summary>
    void Fired(in PlayerEvents ev)
    {
        var (from, way) = (ev.ShotFrom, ev.ShotWay);
        float far = _around.Ray(from, way, Fight.Range, out var wall) ? wall.Far : Fight.Range;
        int who = 0;
        foreach (var o in _others)
        {
            if (o.Dead || o.Id == Me.Id) continue;
            HitboxFrame f;
            if (o.Foe.Id != 0) { f = new() { Tick = 0 }; FoeGround.Volumes(ref f, FoeShape.Of(o.Foe with { Pos = o.Feet, Yaw = o.Yaw }, (int)Shown), o.Yaw, default); }
            else f = Body.Volumes(in BodyShape.Of(o.Kind), o.Feet, Maths.Turn(o.Yaw, Vector3.UnitZ), o.Sliding, 0);
            float t = f.Sweep(from, way, 0f, far, out _);
            if (t >= 0f && t < far) (far, who) = (t, o.Id);
        }
        var end = from + way * far;
        foreach (var t in _things.Values)
            if (t.Thing == PlacedKind.Cover && t.By != Me.Id && t.End > Shown && GunnerRules.CoverStops(from.X, from.Y, from.Z, end.X, end.Y, end.Z, t.At.X, t.At.Y, t.At.Z, t.B.X, t.B.Y, t.B.Z, out float part)) (end, who) = (Vector3.Lerp(from, end, part), 0);
        var note = new Note { Kind = NoteKind.Round, Tick = Me.Tick, By = Me.Id, Who = who, At = end };
        Hear(in note);
    }

    void Slug(in Note n)
    {
        int place = -1;
        for (int i = 0; i < _others.Count; i++) if (_others[i].Id == n.Who) place = i;
        if ((n.Marks & HitMarks.Toll) != 0)
        {
            int all = Slugs.Toll(n.By, n.Who);
            _sound?.Slug(Math.Max(1, all), true, n.At);
            if (n.By == Me.Id) Camera.Punch(0f, 0.8f + 0.35f * all);
        }
        else if (place >= 0)
        {
            int all = Slugs.Stick(n.By, _others[place], n.At, n.Way.LengthSquared() > 0.01f ? Vector3.Normalize(n.Way) : Vector3.UnitZ, Foes);
            _sound?.Slug(all, false, n.At);
        }
    }

    /// <summary>An arrow, a grenade or a spell stops.</summary>
    void Ended(in Note n, in Flying was)
    {
        var way = was.Velocity.LengthSquared() > 0.01f ? Vector3.Normalize(was.Velocity) : -Vector3.UnitY;
        if (was.Frag) { _skills.Burst(n.At, GunnerRules.FragRadius); return; }
        if (was.Thick > 0f) { _puffs.Add(new() { At = n.At, Size = 0.35f }); return; }
        if (n.How == ShotEnd.World) _impacts.World(n.At, way, 0.5f); else if (n.How == ShotEnd.Target) _impacts.Body(Struck.Flesh, n.At, way, 0.8f);
    }

    /// <summary>What somebody is made of, for what flies when they are hit.</summary>
    Struck Made(int id)
    {
        foreach (var o in _others)
            if (o.Id == id)
                return o.Foe.Id != 0 ? FoeCast.Of(o.Foe.Kind).Faction switch { Faction.Dead => o.Foe.Kind == MobKind.Drowned ? Struck.Flesh : Struck.Bone, Faction.Warden => Struck.Metal, _ => Struck.Flesh }
                    : o.Kind switch { BodyKind.Bell => Struck.Metal, BodyKind.Rock => Struck.Stone, BodyKind.Risen => Struck.Bone, _ => Struck.Flesh };
        // the boards of a shooting run are nobody anybody is told of
        return Gallery.Busy ? Struck.Wood : Struck.Flesh;
    }
    bool IsFoe(int id) { foreach (var o in _others) if (o.Id == id) return o.Side == Side.Monsters; return false; }
    /// <summary>What they hold sends something off, so that its hits have shown already where they landed.</summary>
    bool Shoots(int id)
    {
        var held = Weapon;
        if (id != Me.Id) { held = default; foreach (var o in _others) if (o.Id == id) { if (o.Foe.Id != 0) return false; held = o.Weapon; } }
        return WeaponCatalog.Family(held) is WeaponFamily.Gun or WeaponFamily.Bow;
    }

    Vector3 Feet(int id)
    {
        if (id == Me.Id) return Me.Feet;
        foreach (var o in _others) if (o.Id == id) return o.Feet;
        return default;
    }
    /// <summary>A creature's home level, 0 for everybody else.</summary>
    int Level(int id) { foreach (var o in _others) if (o.Id == id && o.Side == Side.Monsters) return o.Level; return 0; }
    Vector3 Hand() => Own is { Shown: true } own ? own.Muzzle : _people.Weapon(0, Weapon == WeaponKind.Longbow || BladeGun ? 0 : 1) is { } w ? w.Move(new(0f, 0.05f, Gun != null ? 0.5f : 0.1f)) : Me.Feet + Vector3.UnitY * 1.4f;

    /// <summary>The chest of the nearest enemy that stands, for a script.</summary>
    public Vector3? Nearest()
    {
        Vector3? best = null;
        float near = float.MaxValue;
        foreach (var o in _others)
        {
            float d = Vector3.DistanceSquared(o.Feet, Me.Feet);
            var chest = o.Feet + Vector3.UnitY * 1.2f - Camera.At;
            if (!o.Dead && o.Side == Side.Monsters && d < near && !_solids.Ray(Camera.At, Vector3.Normalize(chest), MathF.Max(0f, chest.Length() - 0.5f), out _)) (near, best) = (d, o.Feet + Vector3.UnitY * 1.2f);
        }
        return best;
    }

    /// <summary>The chest of the nearest other player, for a script.</summary>
    public Vector3? Friend()
    {
        Vector3? best = null;
        foreach (var o in _others) if (!o.Dead && o.Side == Side.Players && (best == null || Vector3.DistanceSquared(o.Feet, Me.Feet) < Vector3.DistanceSquared(best.Value, Me.Feet))) best = o.Feet + Vector3.UnitY * 1.2f;
        return best;
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>The way out of the wall somebody runs on.</summary>
    Vector3 Beside(in BodyNews o)
    {
        var right = Maths.Turn(o.Yaw, Vector3.UnitX);
        var from = o.Feet + Vector3.UnitY;
        float r = _solids.Ray(from, right, 1.5f, out var a) ? a.Far : 9f, l = _solids.Ray(from, -right, 1.5f, out var b) ? b.Far : 9f;
        return r < l ? -right : right;
    }

    /// <summary>Bodies that came into sight are still on their way to the card.</summary>
    /// <summary>Stone lies between the two.</summary>
    public bool Hidden(Vector3 from, Vector3 to) { var way = to - from; float far = way.Length(); return _solids.Ray(from, way / far, far, out _); }
    public bool Dressing => _people.Waiting;
    public Engine.Wardrobe? Wardrobe => _people.Wardrobe;

    public static Motion.Sliders Shape(in Figure f) => new(f.Height, f.Build, f.Waist, f.Shoulders, f.Arms, f.Legs, f.Head);

    void Bodies(float part, float dt)
    {
        ref var m = ref Me.State.Motor;
        _people.Dress(0, _looks.Of(Me.Id, Me.Race, Me.Woman), Shape(_link.Figure));
        var own = new Sapien.Online.Outfit();
        if (Deep is { Goods.Inside: true }) own.Put(in Deep.Goods.Kit); else own.Put(in Items.Goods.Gear);
        var picks = _link.Figure.Picks;
        _people.Wear(0, _looks.Of(in own, in picks));
        _people.Show(0, _states[0].Of(Me, part), (Camera.FirstPerson > OwnHands.From || Camera.TooClose) && !_mirror.Shown || m.Mode == MotorMode.Beast);
        // everybody keeps his place among the drawn for as long as he is in sight
        _gone.Clear();
        foreach (int id in _places.Keys) _gone.Add(id);
        foreach (var o in _others)
        {
            if (o.Foe.Id != 0 || o.Kind != BodyKind.Person) continue;       // DungeonView and ThrallFigures draw those
            _gone.Remove(o.Id);
            if (!_places.TryGetValue(o.Id, out int place))
            {
                for (place = 1; place < _guests && _people.Has(place); place++) { }
                if (place == _guests) continue;
                _places[o.Id] = place;
            }
            if (o.Id == _held && _time < _holdUntil && _people.Has(place)) continue;
            var state = _states[place].Of(o.OnWall ? o with { Wall = Beside(in o) } : o, Shown, in Me.Kit.Motor);
            if (o.Raider != RaiderLook.None && Raiders != null && Raiders.Show(_people, place, o.Raider, state)) continue;
            _people.Dress(place, _looks.Of(o.Id, o.Race, o.Woman), Shape(o.Figure));
            _people.Wear(place, _looks.Of(in o.Wears, in o.Figure.Picks));
            _people.Show(place, state);
        }
        foreach (int id in _gone) { _people.Hide(_places[id]); _places.Remove(id); }
        Giants?.Frame(_others, in Races.News.Event, Shown, dt);
        Town?.Frame(Shown, Me.Feet, dt);
        _people.Update(Camera.At, dt);
    }

    /// <summary>What carries people, or what they are for the moment.</summary>
    void Carried()
    {
        ref var m = ref Me.State.Motor;
        double now = Me.Tick;
        switch (m.Mode)
        {
            case MotorMode.Ride: ThrallFigures.Steed(_boxes, Me.Feet, Me.Facing, m.Velocity, _pale, _glow, Shown); break;
            case MotorMode.Glide: ThrallFigures.Crows(_boxes, Me.Feet, Me.Facing, 6, _dark, Shown); break;
            case MotorMode.Beast:
                if (Camera.FirstPerson < 0.5f) ThrallFigures.Beast(_boxes, new() { Kind = (BodyKind)m.AnchorB.X, Feet = Me.Feet, Yaw = Me.Facing, Velocity = m.Velocity, Grounded = m.Grounded, Health = Me.Health }, _pale, _dark, Shown);
                break;
        }
        foreach (var o in _others)
            if (o.Mode == MotorMode.Ride) ThrallFigures.Steed(_boxes, o.Feet, o.Yaw, o.Velocity, _pale, _glow, Shown);
            else if (o.Mode == MotorMode.Glide) ThrallFigures.Crows(_boxes, o.Feet, o.Yaw, 6, _dark, Shown);
    }

    const float HoldSeconds = 0.065f;
    int _held;
    double _holdUntil;
    /// <summary>A kill of this player's: whoever fell stands a moment longer in the pose the shot met, and the picture tightens round them. The world goes on.</summary>
    void Hold(int who)
    {
        (_held, _holdUntil) = (who, _time + HoldSeconds);
        Foes.Hold(who, HoldSeconds);
        Camera.Punch(0f, -1.4f);
    }

    void Shots(float dt)
    {
        for (int i = _shots.Count - 1; i >= 0; i--)
        {
            var s = _shots[i];
            s.Left -= dt;
            if (s.Left <= -0.5f || s.Stuck && s.Left <= 0f) { _shots.RemoveAt(i); continue; }
            if (!s.Stuck)
            {
                s.Velocity.Y -= s.Gravity * dt;
                var step = s.Velocity * dt;
                float far = step.Length();
                if (s.Frag)
                {
                    // it bounces just as the server has it (Fight.Fly)
                    s.Flown += far;
                    s.Aside *= MathF.Exp(-9f * dt);
                    if (far > 1e-5f && _around.Cast(s.At, s.At, GunnerRules.FragSize, step / far, far, out var met))
                    {
                        s.At += step / far * met.Far + met.Normal * 0.02f;
                        s.Velocity = s.Bounces-- > 0 ? Vector3.Reflect(s.Velocity, met.Normal) * GunnerRules.FragBounce : default;
                        if (s.Bounces < 0) s.Gravity = 0f;
                    }
                    else s.At += step;
                    _shots[i] = s;
                    _skills.Grenade(s.At + s.Aside, s.Velocity, s.Left, s.Flown, dt);
                    continue;
                }
                // stops at a wall here; what it meant is the server's to say
                if (far > 1e-5f && _around.Ray(s.At, step / far, far, out var wall))
                {
                    // an arrow in a cart that drives on would hang in the air
                    bool stays = _around.Movers == null || _solids.Ray(s.At, step / far, far + 0.05f, out _);
                    s.At = wall.Point;
                    s.Stuck = s.Number >= 0 && s.Thick == 0f;
                    if (s.Stuck) s.Left = MathF.Min(s.Left, stays ? 6f : 0.2f);
                }
                else s.At += step;
            }
            _shots[i] = s;
            if (s.Hot) _impacts.Bullet(s.At, Vector3.Normalize(s.Velocity));
            else if (s.Thick > 0f) _boxes.Put(Pose.Still with { At = s.At }, new(s.Thick * 1.5f), s.Tone);
            else { var way = Vector3.Normalize(s.Velocity); _boxes.Stick(s.At - way * 0.75f, s.At, 0.03f, s.Tone); _boxes.Stick(s.At - way * 0.8f, s.At - way * 0.62f, 0.07f, _pale); }
        }
        for (int i = _puffs.Count - 1; i >= 0; i--)
        {
            var p = _puffs[i];
            p.Age += dt;
            if (p.Age > 0.25f) { _puffs.RemoveAt(i); continue; }
            _puffs[i] = p;
            float k = MathF.Sqrt(p.Age / 0.25f), size = p.Size * 0.35f * (1f - p.Age / 0.25f);
            for (int j = 0; j < 6; j++)
            {
                float a = j * 1.05f + p.At.X;
                _boxes.Put(Pose.Still with { At = p.At + new Vector3(MathF.Sin(a) * p.Size * k, (j % 3 - 0.6f) * p.Size * 0.6f * k, MathF.Cos(a) * p.Size * k) }, new(size), _pale);
            }
        }
    }

    /// <summary>What is seen of skills while they go on: this player's, and the others'.</summary>
    void Skilled(double now, float dt)
    {
        ref var m = ref Me.State.Motor;
        if (m.IsSliding((int)now) && m.Grounded && Me.Health > 0) _skills.Slide(Me.Feet, m.Velocity, dt);
        Vector3? target = Controls.Target != 0 && Feet(Controls.Target) is var feet && feet != default ? feet + Vector3.UnitY * 1.2f : null;
        _skills.Charge(in Me.State.Skills.Main, now, Hand(), target, Into?.Sparks, dt);
        _skills.Charge(in Me.State.Skills.Off, now, Hand(), target, Into?.Sparks, dt);
        foreach (var o in _others) if (!o.Dead && o.Foe.Id == 0) _skills.Other(in o, Shown, dt);
    }

    /// <summary>A channeled skill needs somebody to go to. With nobody locked it takes whoever is nearest to the crosshair, and in the shooter style lets go of them again afterwards.</summary>
    void Aimed()
    {
        bool busy = Channels(in Me.State.Skills.Main) || Channels(in Me.State.Skills.Off);
        if (_borrowed && !busy && !Wants()) (_borrowed, Controls.Target) = (false, 0);
        if (Controls.Target != 0 || !Wants() || (Controls.Target = Pick()) == 0) return;
        _borrowed = Controls.Shooter;

        bool Channels(in HandTrack t) => t.Busy && SkillTable.Get(t.Ability) is { Channeled: true };
        bool Wants()
        {
            uint keys = Controls.Asked;
            for (int i = 1; keys >> i != 0; i++) if ((keys >> i & 1) != 0 && SkillTable.Get(Me.Kit.Loadout.AbilityOnSlot(i)) is { Channeled: true }) return true;
            return false;
        }
    }

    void Things()
    {
        double now = Shown;
        List<int>? gone = null;
        foreach (var (slot, thing) in _things)
        {
            var t = thing;
            if (now >= t.End) { (gone ??= []).Add(slot); continue; }
            switch (t.Thing)
            {
                case PlacedKind.Zipline: _boxes.Stick(t.At, t.B, 0.05f, _wood); break;
                case PlacedKind.HailstormWall: _boxes.Put(Pose.Yaw(t.B.Z, t.At + Vector3.UnitY * (t.B.Y / 2f)), new(t.B.X * 2f, t.B.Y, Fight.WallThickness * 0.4f), _glow); break;
                case PlacedKind.Cover when SkillLooks.Is(in t): break;       // SkillLooks draws it
                case PlacedKind.Cover: _boxes.Put(Pose.Yaw(t.B.Z, t.At + Vector3.UnitY * (t.B.Y / 2f)), new(t.B.X * 2f, t.B.Y, t.Skill == SkillIds.IceWall ? 0.4f : 0.12f), t.Skill == SkillIds.IceWall ? _pale : _dark); break;
                case PlacedKind.Field: ArtFigures.Draw(_boxes, in t, now, _pale, _dark, _glow); break;
                case PlacedKind.SnareTrap:
                    _boxes.Put(Pose.Still with { At = t.At + Vector3.UnitY * 0.04f }, new(0.9f, 0.08f, 0.9f), _dark);
                    if (t.B.Y > 0.5f) for (int i = 0; i < 5; i++) { float a = i * 1.26f; var foot = t.At + new Vector3(MathF.Sin(a), 0f, MathF.Cos(a)) * 0.7f; _boxes.Stick(foot, foot + Vector3.UnitY * 0.9f, 0.05f, _pale); }
                    break;
                case PlacedKind.WatchingEye:
                    // it opens after half a second, and glows for everybody to see
                    float open = Maths.Clamp01((float)(now - t.Start - 20) / 12f), size = 0.3f + 0.03f * MathF.Sin((float)now * 0.15f);
                    _boxes.Put(Pose.Yaw((float)now * 1.5f % 360f, t.At + t.B * 0.25f), new(size), _glow);
                    _boxes.Put(Pose.Yaw((float)now * -2.5f % 360f, t.At + t.B * 0.25f), new(size * 1.35f, 0.05f * open + 0.01f, size * 1.35f), _dark);
                    _boxes.Stick(t.At, t.At + t.B * 0.2f, 0.06f, _dark);
                    break;
                case PlacedKind.Keg: if (t.B.Y >= 0f) _boxes.Put(Pose.Still with { At = t.At + Vector3.UnitY * 0.4f }, new(0.55f, 0.8f, 0.55f), _wood); break;
                case PlacedKind.Rain:
                    for (int i = 0; i < 14; i++)
                    {
                        float fall = (float)((now - t.Start) / 60.0 * 2.2 + i * 0.37) % 1f, a = i * 2.4f, r = t.B.X * MathF.Sqrt((i + 0.5f) / 14f);
                        var foot = t.At + new Vector3(MathF.Sin(a) * r, 12f * (1f - fall), MathF.Cos(a) * r);
                        _boxes.Stick(foot, foot + Vector3.UnitY * 0.8f, 0.035f, _wood);
                    }
                    break;
                case PlacedKind.Smoke: for (int i = 0; i < 7; i++) { float a = i * 0.9f; _boxes.Put(Pose.Yaw(i * 30f, t.At + new Vector3(MathF.Sin(a) * 2f, 0.8f + i % 3 * 0.7f, MathF.Cos(a) * 2f)), new(2f), _pale); } break;
            }
        }
        if (gone != null) foreach (int slot in gone) _things.Remove(slot);
    }

    // ---------------------------------------------------------------- marks on the picture

    void Interface(in Eye eye, float dt)
    {
        for (int i = _traces.Count - 1; i >= 0; i--)
        {
            var t = _traces[i];
            t.Age += dt;
            if (t.Age > 0.07f) { _traces.RemoveAt(i); continue; }
            _traces[i] = t;
            _hud.Streak(in eye, t.From, t.To, 0.03f, new(1f, 0.9f, 0.7f, 0.6f));
        }
        Screens.Frame(this, _others, _solids, in eye, dt);
        if (!Screens.Windows.Cover) _depths.Interface(_hud, in Races.News.Depths, Me.Tick);
        Rules.Draw(_hud, Me.Kit.Twists, dt);
    }
}
