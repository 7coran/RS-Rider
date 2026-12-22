using System.Numerics;
using Sapien.Abilities;
using Sapien.City;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Player;
using Sapien.Skills;
using Sapien.Sound;
using Sapien.World;
using Mood = Sapien.City.Mood;

namespace Sapien.Game;

/// <summary>Where the game's sound goes: this computer's loudspeakers, a file that whoever calls <see cref="Mixer.Render"/> writes, or nowhere at the full cost.</summary>
enum SoundTo { Loudspeakers, File, Nobody }

/// <summary>
/// Tells the sound engine what this player's view of the game shows. Which file that means, and how loud, is decided in Engine/Sound.
/// </summary>
sealed class GameSounds : IDisposable
{
    const float Heard = 40f;    // no step is heard further off
    const float Gun = 1.4f;     // a muzzle's height above the feet
    const float BetweenRounds = 0.1f;

    /// <summary>What a shot in the air was, by the server's number: when it ends only the number comes.</summary>
    struct Air { public WeaponKind Weapon; public ShotStyle Style; public bool Heals; }
    struct Beam { public int By, Who, Until; public WeaponKind With; public float Next; }

    public readonly SoundEngine Engine;
    readonly ISolids _solids;
    readonly SoundTo _to;
    readonly UnseenHands _unseen = new();
    readonly BodySounds _bodies;
    readonly FightSounds _fight;
    public readonly ItemSounds Items;
    readonly Task<CityBeds>? _city;
    readonly StreetSounds? _street;
    TownSteps? _town;
    readonly DungeonSounds? _deep;
    readonly CreatureSounds? _creatures;
    bool _below;
    readonly Dictionary<int, Air> _air = [];
    readonly Dictionary<int, int> _acts = [], _things = [];
    readonly List<Beam> _beams = [];
    bool _dash;
    int _refused;

    /// <param name="folder">data/sound</param>
    /// <param name="life">Who lives in the city, if this is one.</param>
    /// <param name="street">Creatures like the dungeon's can be met above ground too.</param>
    /// <param name="to">Unless it is the loudspeakers, everything is loaded before this returns.</param>
    public GameSounds(string folder, ISolids solids, Level level, City.CityData? life, bool dungeon, bool street, SoundTo to)
    {
        (_solids, _to) = (solids, to);
        Engine = new(folder, Walls.In(solids));
        _bodies = new(Engine);
        _fight = new(Engine, _bodies);
        Items = new(Engine);
        var loading = Engine.LoadAll();
        // a level with bells has a town around them
        if (level.Place("Belfry top") != null) _city = CityBeds.Load(Engine, level, life);
        // the street its people have left, with a fight in it
        else if (level.Head.Name == HighStreet.Name) _street = new(Engine, (level.Place("Cathedral") ?? level.Place("The Minster"))?.At + Vector3.UnitY * 25f);
        if (dungeon) _deep = new(Engine);
        if (dungeon || street) _creatures = new(Engine, solids);
        // not a sound before the player's own volume is known (OwnChoices)
        if (to == SoundTo.Loudspeakers) { Engine.Volume(0f); Engine.Open(); return; }
        loading.Wait();
        _city?.Wait();
        _deep?.Loading.Wait();
        _creatures?.Loading.Wait();
        _street?.Loading.Wait();
        if (to == SoundTo.Nobody) Engine.OpenSilent();
        else Engine.OpenWithoutCard();
    }

    public void Dispose()
    {
        if (_to == SoundTo.Nobody) Console.WriteLine(Engine.Report());
        Engine.Dispose();
    }

    // ---------------------------------------------------------------- every frame

    /// <summary>What a player's body is, by their number: People.Heard.</summary>
    public Func<int, (string race, float head, int steps)>? Look;
    readonly Dictionary<string, (PlayRace race, bool woman)> _races = [];

    (PlayRace race, bool woman) RaceOf(string body)
    {
        if (!_races.TryGetValue(body, out var who)) _races[body] = who = RaceSounds.Of(body);
        return who;
    }

    /// <summary>What everybody sounds like goes by what their body looks like.</summary>
    BodySeen Of(int id, in BodySeen seen)
    {
        if (Look?.Invoke(id) is not { race.Length: > 0 } look) return seen;
        var who = RaceOf(look.race);
        return seen with { Race = who.race, Woman = who.woman, HeadHigh = look.head, Steps = look.steps };
    }

    /// <param name="shown">The tick others are drawn at, by the server's clock: everybody hears the same bell.</param>
    public void Frame(PlayerCamera camera, OwnPlayer me, List<BodyNews> others, DungeonView? deep, double shown, float dt)
    {
        // the city above is another place: none of its rooms, bells or echo come along
        if (_below != (deep?.Below ?? false)) { _below = !_below; Engine.Moved(); }
        Engine.Frame(camera.At, camera.Ahead, Vector3.Cross(camera.Up, camera.Ahead), dt);
        _fight.Frame(dt);
        if (!_below && _city is { IsCompletedSuccessfully: true }) _city.Result.Frame(shown / 60.0, dt);
        if (deep != null) _deep?.Frame(deep, me.Feet, me.Tick, dt);
        _street?.Frame(dt);
        _creatures?.Frame(others, shown, dt);

        ref var m = ref me.State.Motor;
        _bodies.Frame();
        _bodies.See(Of(me.Id, new() { Id = me.Id, Mine = true, At = me.Feet, HeadHigh = 1.7f, Under = Under(me.Feet), Grounded = m.Grounded, WallRunning = m.OnWall, Jumps = m.JumpsUsed, Health = me.Health, MaxHealth = me.MaxHealth }), dt);
        foreach (var o in others)
        {
            if (Vector3.DistanceSquared(o.Feet, me.Feet) > Heard * Heard) continue;
            _bodies.See(Of(o.Id, new() { Id = o.Id, Hushed = _below, At = o.Feet, HeadHigh = 1.7f, Under = Under(o.Feet), Grounded = o.Grounded, WallRunning = o.OnWall, Jumps = o.Jumps, Health = o.Health, MaxHealth = o.MaxHealth }), dt);
            // of somebody else's swing only the moment it was dealt is told
            if (_acts.TryGetValue(o.Id, out int was) && was != o.MainStart && o.Main == SkillIds.Attack && WeaponCatalog.IsMelee(o.Weapon))
                _fight.Cue("slash", o.Feet + Vector3.UnitY * 1.2f, false, o.Weapon, body: o.Id);
            // Glimmer's ring is heard by everybody near
            if (was != o.MainStart && was != 0 && o.Main == SkillIds.Glimmer && Vector3.DistanceSquared(o.Feet, me.Feet) < Senses.SenseRules.GlimmerHeard * Senses.SenseRules.GlimmerHeard) _fight.Cue("glimmer", o.Feet, false, o.Weapon, body: o.Id);
            _acts[o.Id] = o.MainStart;
        }
        for (int i = _beams.Count - 1; i >= 0; i--)
        {
            var b = _beams[i];
            if (b.Until <= me.Tick || Chest(b.Who, me, others) is not { } at) { _beams.RemoveAt(i); continue; }
            if (WeaponCatalog.Family(b.With) != WeaponFamily.Gun) { _fight.Bolt(at, true); continue; }
            // a gun holds somebody down with rounds, not with a beam
            if ((b.Next -= dt) > 0f || Chest(b.By, me, others) is not { } from) { _beams[i] = b; continue; }
            b.Next += BetweenRounds;
            _beams[i] = b;
            Engine.By(b.By == me.Id, b.With == WeaponKind.Pistol ? "PistolShot" : "RifleShot", from, 0.45f);
        }
    }

    /// <summary>The town's people: their feet when they pass close by, their cries when a fight breaks out.</summary>
    public void Town(TownCrowd crowd, float dt)
    {
        _town ??= new(Engine, crowd.Places);
        _town.Frame(dt);
        for (int i = 0; i < crowd.Places; i++)
        {
            if (!crowd.Near(i, TownSteps.Cries, out var who)) continue;
            var (body, _, steps) = crowd.Heard(i);
            if (_town.See(i, who.Person, who.At, who.Velocity, RaceOf(body).woman, who.Mood is Mood.Flees or Mood.Cowers, dt, steps))
                _town.Step(Under(who.At), who.Person, who.At, who.Velocity);
        }
    }

    Ground Under(Vector3 feet) => _solids.Ray(feet + Vector3.UnitY * 0.5f, -Vector3.UnitY, 1f, out var hit) ? Walls.GroundOf(hit.Surface) : Ground.Stone;

    static Vector3? Chest(int id, OwnPlayer me, List<BodyNews> others)
    {
        if (id == me.Id) return me.Feet + Vector3.UnitY * 1.2f;
        foreach (var o in others) if (o.Id == id) return o.Feet + Vector3.UnitY * 1.2f;
        return null;
    }

    // ---------------------------------------------------------------- what this player does, at once

    /// <summary>After each tick this player played ahead.</summary>
    public void Did(in PlayerEvents ev, OwnPlayer me, WeaponKind held, GunSpec? gun)
    {
        if (ev.Caught != 0) Engine.Own(ev.Caught == 1 ? "BoltHome" : "MagTap", 1f);
        if (ev.Shot && gun != null && PlayerSim.GunOf(in me.Kit.Loadout, me.State.Skills.DrawnSet, out var fired, out _) != null) _fight.Gun(true, fired, me.Feet + Vector3.UnitY * Gun, me.Feet, null, GunRules.Rounds(in me.State.Gun, gun, me.State.Skills.DrawnSet), gun.Magazine);
        if (ev.Motor.Dashed && !_dash) _fight.Cue("dash", me.Feet, true, held);
        _dash = false;
        for (int i = 0; i < ev.Skills.Count; i++)
        {
            var e = ev.Skills[i];
            if (e.Type == AbilityEventType.Rejected) { if (me.Tick > _refused + 15) Engine.Own("Refused", 0.6f); _refused = me.Tick; }
            if (e.Type != AbilityEventType.Started) continue;
            ref var hand = ref e.Hand == Hand.Off ? ref me.State.Skills.Off : ref me.State.Skills.Main;
            float windup = hand.Ability == e.AbilityId ? MathF.Max(0f, (hand.Active - me.Tick) / 60f) : 0f;
            bool channeled = SkillCatalog.TryGet(e.AbilityId, out var skill) && skill.Target == TargetMode.Target;
            _fight.Started(e.AbilityId, me.Kit.Loadout.WeaponFor(me.State.Skills.DrawnSet, e.Hand), e.Hand, windup, channeled, me.Id);
        }
    }

    /// <summary><see cref="ISkillWorld.Cue"/> of this player's own skills.</summary>
    public void Cue(string cue, Vector3 at, OwnPlayer me)
    {
        if (cue == "dash") _dash = true;
        if (cue == "pierce") { _fight.Pierced(true, at); return; }
        int set = me.State.Skills.DrawnSet;
        _fight.Cue(cue, at, true, me.Kit.Loadout.MainWeapon(set), me.Kit.Loadout.WeaponFor(set, Hand.Off), me.Id);
    }

    /// <summary>The hands and the weapon this player holds up in the shooter style.</summary>
    public void Hands(string name) => _fight.Hands(name);

    /// <summary>Every frame: loading is heard from behind the shoulder too, where no hands are drawn.</summary>
    /// <param name="tick">The moment shown: whole ticks and the part of the next one.</param>
    /// <param name="hands">The first person hands are up and say it themselves.</param>
    public void Loading(OwnPlayer me, double tick, bool hands) => _unseen.Frame(me, tick, hands, _say ??= Hands);
    Action<string>? _say;
    /// <summary>A shot begins to be drawn.</summary>
    public void Launched(in ShotLaunch shot, bool mine) => _fight.Launched(shot.Weapon, shot.Style, shot.From, mine);

    // ---------------------------------------------------------------- what the server says happened

    /// <param name="others">As they are drawn now.</param>
    public void Hear(in Note n, OwnPlayer me, List<BodyNews> others)
    {
        bool mine = n.By == me.Id;
        switch (n.Kind)
        {
            case NoteKind.Foe: _street?.Fought(); _creatures?.Hear(in n.Foe, others); break;
            case NoteKind.ShotLeft:
                _air[n.Number] = new() { Weapon = n.Shot.Weapon, Style = n.Shot.Style, Heals = n.Shot.Heal > 0f };
                break;
            case NoteKind.ShotEnded:
                if (!_air.Remove(n.Number, out var shot)) break;
                if (shot.Style is ShotStyle.Frag or ShotStyle.Orb) _fight.Thing(shot.Heals ? "Heal" : "Blast", n.At);
                else _fight.Stopped(shot.Weapon, shot.Style, n.How, n.At);
                break;
            case NoteKind.Round:
                _street?.Fought();
                // into a body it is heard as the blow, into a wall as what the wall is made of
                Matter? met = null;
                Vector3 from = (mine ? me.Feet : Chest(n.By, me, others) ?? n.At) + (mine ? Vector3.UnitY * Gun : default), way = n.At - from;
                if (n.Who == 0 && way.LengthSquared() > 0.01f && _solids.Ray(n.At - Vector3.Normalize(way) * 0.4f, Vector3.Normalize(way), 0.8f, out var wall)) met = Walls.MatterOf(wall.Surface);
                if (!mine) _fight.Gun(false, Fired(n.By, others), from, n.At, met);
                else if (met is { } matter) _fight.Meets(matter, n.At);
                break;
            case NoteKind.Hurt:
                var at = Chest(n.Who, me, others) ?? n.At;
                bool kill = (n.Marks & HitMarks.Kill) != 0, weak = (n.Marks & HitMarks.Precise) != 0;
                WeaponKind held = mine ? me.Kit.Loadout.MainWeapon(me.State.Skills.DrawnSet) : Weapon(n.By, others);
                if (!n.Periodic) _fight.Blow(n.By == 0 ? null : held, KindOf(n.Who, others), at, n.Who == me.Id, weak);
                if (mine && (kill || !n.Periodic)) _fight.Confirmed(weak, kill, held, KindOf(n.Who, others), at);
                break;
            case NoteKind.Healed:
                if (n.Who == me.Id && n.Amount > 5) Engine.Own("Heal", 0.7f);
                break;
            case NoteKind.Channelled:
                WeaponKind with = mine ? me.Kit.Loadout.MainWeapon(me.State.Skills.DrawnSet) : Weapon(n.By, others);
                if (n.End > n.Tick && IsBeam(n.Skill)) { _beams.Add(new() { By = n.By, Who = n.Who, Until = n.End, With = with }); break; }
                // a beam that was let go is told like a bolt
                bool ended = false;
                for (int i = _beams.Count - 1; i >= 0; i--) if (_beams[i].By == n.By && _beams[i].Who == n.Who) { _beams.RemoveAt(i); ended = true; }
                if (!ended && WeaponCatalog.Family(with) != WeaponFamily.Gun && Chest(n.Who, me, others) is { } struck) _fight.Bolt(struck, false);
                break;
            case NoteKind.Placed:
                bool gone = n.End <= n.Tick, isNew = !gone && (!_things.TryGetValue(n.Number, out int start) || start != n.Start);
                if (gone) _things.Remove(n.Number); else _things[n.Number] = n.Start;
                if (n.Thing == PlacedKind.Keg && n.B.Y < 0f) _fight.Thing("Blast", n.At);
                else if (isNew && n.Thing == PlacedKind.Keg) _fight.Thing("KegLand", n.At);
                else if (isNew && n.Thing == PlacedKind.Cover && !mine) _fight.Thing("PlateDown", n.At);
                break;
        }
    }

    /// <summary>A slug went in, so many are in there now; or so many went off at once.</summary>
    public void Slug(int slugs, bool tolls, Vector3 at) { if (tolls) _fight.Tolled(slugs, at); else _fight.Stuck(slugs, at); }

    /// <summary>A beam holds on while its key is held; what merely burns on is heard once.</summary>
    static bool IsBeam(ushort skill)
    {
        if (SkillTable.Get(skill) is { } entry) foreach (var e in entry.Effects) if (e is ChannelEffect { whileChanneling: true }) return true;
        return false;
    }

    static Zone.MobKind KindOf(int id, List<BodyNews> others)
    {
        foreach (var o in others) if (o.Id == id) return o.Foe.Kind;
        return default;
    }

    static WeaponKind Weapon(int id, List<BodyNews> others)
    {
        foreach (var o in others) if (o.Id == id) return o.Weapon;
        return WeaponKind.Unarmed;
    }

    /// <summary>What somebody's round came from: the gun in the right hand, or the one beside his blade.</summary>
    static WeaponKind Fired(int id, List<BodyNews> others)
    {
        foreach (var o in others) if (o.Id == id) return GunRules.Spec(o.Weapon) == null && GunRules.Spec(o.OffWeapon) != null ? o.OffWeapon : o.Weapon;
        return WeaponKind.Unarmed;
    }
}
