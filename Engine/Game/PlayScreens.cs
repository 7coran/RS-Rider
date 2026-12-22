using System.Numerics;
using System.Runtime.InteropServices;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Engine;
using Sapien.Interface;
using Sapien.Player;
using Sapien.Progression;
using Sapien.Skills;
using Picture = Sapien.Interface.Picture;

namespace Sapien.Game;

/// <summary>
/// What is always on the picture while playing: the bar with health, mana, level and skills, the fight display (crosshair, marks, target, casting, rounds),
/// names and health over heads, numbers off a hit, and what can be used from here. Reads the game, changes nothing, and only says what is new,
/// so a frame takes no memory.
/// </summary>
sealed class PlayScreens
{
    readonly Stage _stage;
    readonly SkillBar _bar;
    readonly FightScreen _fight;
    readonly ZoneScreen _zone;
    readonly DoingsScreen _doings;
    /// <summary>The controller, or null where nobody plays.</summary>
    public OwnPad? Pad;
    bool _padKeys;
    /// <summary>For pictures: the eight places from here on look as while LB is held.</summary>
    public int ShowReach = -1;
    readonly StrikeMeter _strikes;
    readonly LessonLine _lessons;
    readonly OwnLessons _own = new();
    readonly Label _corner, _trouble;
    readonly ushort[] _shown = new ushort[AbilityLoadout.SlotCount];
    readonly int[] _mark = new int[AbilityLoadout.SlotCount];
    readonly float[] _refused = new float[AbilityLoadout.SlotCount];
    readonly List<int> _steps = [];
    int _weapons = -1, _xp = -1;
    float _now, _hitAt = -9f, _hitFor;
    FightScreen.Mark _hit;

    static readonly string[] Haste = ["", "Hailstorm x1", "Hailstorm x2", "Hailstorm x3", "Hailstorm x4", "Hailstorm x5"];
    const float MarkerTime = 0.16f;

    public PlayScreens(Stage stage)
    {
        _stage = stage;
        _zone = new(stage.Screen(0, "Hud"));
        if (Art.Steel || Art.Plain) _ground = new(stage.Screen(1, "Inventory"));
        _fight = new(stage.Screen(2, "Hud", "Fight"));
        _sensed = new(stage.Screen(1, "Map"));
        _doings = new(stage.Screen(3, "Hud", "Doings"), RaceScreen.Help);
        _bar = SkillBar.Make(stage.Screen(10, "Hud"), AbilityLoadout.SlotCount);
        _lessons = new(stage.Screen(9, "Hud", "Doings"), place => _bar.KeyOf(place));
        _strikes = new(stage.Screen(3, "Hud", "Doings", "Board"), Loot.Ore.Strikes);
        _corner = Ui.Text(stage.Screen(60, "Menu"), "frames");
        _trouble = Ui.Text(stage.Screen(59, "Menu"), "line-trouble");
        Array.Fill(_mark, int.MinValue);
    }

    /// <summary>The whole picture in panel units.</summary>
    public Vector2 Size => _stage.Size;
    public Windows Windows { get; private set; } = null!;
    /// <summary>What the player did in a tick.</summary>
    public void Did(in PlayerEvents ev) => _own.Did(in ev);
    public void Join(GameView view, OwnChoices choices, ISolids solids, IMapPainter painter, MapChart? chart, MapChart? below, Action leave) =>
        (_things, Windows) = (new(view, false), new(_stage, view, choices, view.Deep is { } deep ? new(view, deep, solids) : null, new(_stage, view, painter, chart, below), leave, (words, great) => _zone.Tell(words, great, _now + 6f), new(view, _stage, _zone.Signs)));

    /// <summary>
    /// Shows everything once while the game still loads. The first picture of a window is dear, because every letter of it is drawn then
    /// (some 10 ms), and nobody should feel that in a fight or when they fall.
    /// </summary>
    public void Rehearse()
    {
        var sound = Interface.Touch.Sound;
        Interface.Touch.Sound = _ => { };
        void Show() { for (int i = 0; i < 3; i++) { Windows.Frame(0f); _stage.Frame(1f, (int)Renderer.Width, (int)Renderer.Height); } }
        foreach (string name in Windows.All) if (Windows.Raid != null || name is not ("raid" or "locker" or "tasks" or "goods" or "board")) { Windows.Open(name); Show(); }
        Windows.Open("");
        _zone.SetDead(true, Fallen);
        Show();
        _zone.SetDead(false, Fallen);
        Show();
        Interface.Touch.Sound = sound;
    }

    const string Fallen = "Back on your feet in a moment";
    int _keys = -1;

    /// <summary>Everything that belongs to playing makes way for a window over the whole picture.</summary>
    void SetAway(bool away) { _bar.SetAway(away); _fight.SetAway(away); _doings.SetAway(away); _zone.SetQuiet(away, away); Windows.Bags.Away = away; if (Windows.Errands != null) Windows.Errands.Away = away; Windows.Company.SetAway(away); }

    /// <summary>A hit of this player's: the marker at the crosshair, and the number over whoever was hit.</summary>
    public void Hit(int who, Vector3 feet, int points, HitMarks marks)
    {
        _zone.Signs.Hit(who, feet + Vector3.UnitY * 1.5f + _eye.Right * 0.45f, points, false, _now, (marks & (HitMarks.Kill | HitMarks.Precise | HitMarks.Peak)) != 0);
        bool kill = (marks & HitMarks.Kill) != 0, first = _now - _hitAt < _hitFor && _hit == FightScreen.Mark.Kill;
        // a kill is not wiped out by the next ordinary hit
        _hit = kill || first ? FightScreen.Mark.Kill : (marks & (HitMarks.Precise | HitMarks.Peak)) != 0 ? FightScreen.Mark.Precise : FightScreen.Mark.Hit;
        (_hitAt, _hitFor) = (_now, _hit == FightScreen.Mark.Kill ? MarkerTime * 2 : MarkerTime);
    }

    struct Blow { public Vector3 From; public float At, Part; }
    readonly Blow[] _blows = new Blow[FightScreen.Blows];
    float _jolt;

    /// <summary>A blow landed on this player.</summary>
    /// <param name="way">Where it was going; nothing for poison and the like, which come from nowhere.</param><param name="part">The share of full health it took.</param>
    public void Struck(Vector3 way, float part)
    {
        way.Y = 0f;
        bool placed = way.LengthSquared() > 1e-4f;
        _jolt = MathF.Max(_jolt, Math.Clamp(part * 3f, placed ? 0.25f : 0.1f, 0.8f));
        if (!placed) return;
        var from = -Vector3.Normalize(way);
        // more from the same side is the same arc; otherwise the oldest makes room
        int slot = 0;
        for (int i = 0; i < _blows.Length; i++)
        {
            if (_now - _blows[i].At < BlowTime && Vector3.Dot(_blows[i].From, from) > 0.9f) { slot = i; break; }
            if (_blows[i].At < _blows[slot].At) slot = i;
        }
        _blows[slot] = new() { From = from, At = _now, Part = part };
    }
    const float BlowTime = 1.3f;

    /// <summary>When somebody last hit, was hit, fired, spent mana, had a target or saw a blow coming. What only a fight needs goes a while after.</summary>
    void Calm(GameView view, in AbilityState skills)
    {
        int rounds = view.Gun is { } gun ? GunRules.Rounds(in view.Me.State.Gun, gun, skills.DrawnSet) : 0;
        float mana = Mana.ToPoints(skills.Mana);
        if (_roundsWere >= 0 && rounds != _roundsWere || mana < _manaWas - 0.5f || _jolt > 0f || _now - _hitAt < 0.1f || _comes != 0 || view.Controls.Target != 0) _stirred = _now;
        (_roundsWere, _manaWas) = (rounds, mana);
        bool calm = _now - _stirred > CalmAfter;
        _bar.SetCalm(calm);
        _fight.SetCalm(calm);
    }
    const float CalmAfter = 5f;
    float _stirred = -99f, _manaWas;
    int _roundsWere = -1;

    void Blows(OwnPlayer me, in Eye eye, float dt)
    {
        for (int i = 0; i < _blows.Length; i++)
        {
            ref readonly var b = ref _blows[i];
            float age = _now - b.At;
            float alpha = b.Part <= 0f || me.Health <= 0 ? 0f : Maths.Clamp01((BlowTime - age) / 0.7f) * Math.Clamp(0.55f + b.Part * 3f, 0f, 1f);
            _fight.SetBlow(i, MathF.Atan2(Vector3.Dot(b.From, eye.Right), Vector3.Dot(b.From, Vector3.Cross(eye.Right, Vector3.UnitY) is var on && Vector3.Dot(on, eye.Ahead) < 0f ? -on : on)) * Maths.ToDegrees, alpha);
        }
        _jolt = MathF.Max(0f, _jolt - dt * 2.2f);
        float left = me.Health / (float)Math.Max(1, me.MaxHealth), low = Maths.Clamp01((0.35f - left) / 0.3f) * (0.85f + 0.15f * MathF.Sin(_now * 4.5f));
        _fight.SetPeril(me.Health <= 0 ? 0f : MathF.Max(low * 0.9f, _jolt));
    }

    /// <summary>Hitting back won some health: how much stands at the health bar for a moment.</summary>
    public void WonBack() => (_won, _wonUntil) = (_now < _wonUntil ? _won : 0, _now + 1f);
    int _won, _health;
    float _wonUntil;

    /// <summary>A press that did nothing: its place blinks red.</summary>
    public void Refused(int slot) { if ((uint)slot < (uint)_refused.Length) _refused[slot] = _now + 0.09f; }

    /// <summary>Active Reload: the second press came at the right moment.</summary>
    public void Caught() => _caughtUntil = _now + 0.7f;
    float _caughtUntil;
    readonly SenseSigns _sensed;

    public void Frame(GameView view, IReadOnlyList<BodyNews> others, ISolids solids, in Eye eye, float dt)
    {
        _now += dt;
        var me = view.Me;
        ref readonly var skills = ref me.State.Skills;
        ref readonly var kit = ref me.Kit.Loadout;
        _bar.SetQuiet(view.Camera.FirstPerson > 0.5f);
        _bar.SetHealth(Math.Max(0, me.Health), me.MaxHealth);
        // the news of it and the health itself do not come in the same frame
        if (_now < _wonUntil && me.Health > _health) _won += me.Health - _health;
        _health = me.Health;
        _bar.SetWon(_now < _wonUntil ? _won : 0);
        _bar.SetWinnable(me.Tick < me.LostEnd ? me.Lost : 0f);
        _bar.SetMana((int)MathF.Round(Mana.ToPoints(skills.Mana)), (int)MathF.Round(Mana.ToPoints(kit.ManaMax)));
        if (view.Controls.Keys is var keys && (keys.Version != _keys || _padKeys != KeyNames.Pad))
        {
            (_keys, _padKeys) = (keys.Version, KeyNames.Pad);
            for (int i = 0; i < Keys.Places; i++) _bar.SetKey(i, _padKeys ? KeyNames.Skill(i) : keys.Names[i], _padKeys);
        }
        _bar.SetReach(Pad?.Reach ?? ShowReach);
        Level(view.Items.Goods.Xp);
        Skills(in skills, in kit, me.Tick);
        Fight(view, others, in eye, in skills);
        Blows(me, in eye, dt);
        Calm(view, in skills);
        Windows.Company.See(others, in eye);
        Signs(view, others, solids, in eye);
        view.Senses.Signs(_sensed, Find, dt);
        Doings(view, others);
        view.Ore.Show(_strikes, in view.Races.News.Ore, me.Tick, Windows.Cover || view.Deep is { Below: true });
        Windows.Frame(dt);
        SetAway(Windows.Cover);
        _zone.SetPrompt(Windows.Cover ? null : view.Prompt ?? Windows.Raid?.Prompt ?? Windows.Bags.TradePrompt, -1f);
        _zone.SetVeil(view.Dark, "");
        _zone.SetDead(me.Health <= 0, Fallen);
        _zone.Tick(_now);
        _corner.Text = Windows.Choices.ShowFrames ? view.Corner : "";
        Ui.Say(_trouble, view.Trouble ?? "");
        Ui.On(_trouble, "shown", view.Trouble != null);
        Teach(view, others, dt);
        _stage.Frame(dt, (int)Renderer.Width, (int)Renderer.Height);
    }

    /// <summary>The keys, one at a time, for whoever has not found them alone (Settings switch it off).</summary>
    void Teach(GameView view, IReadOnlyList<BodyNews> others, float dt)
    {
        var c = Windows.Choices;
        if (!c.Hints) { _lessons.Take(ulong.MaxValue); return; }
        if (_lessons.Learnt != c.Learnt) _lessons.Take(c.Learnt);
        _lessons.Frame(_own.Now(view, others, Windows, dt), dt);
        if (_lessons.Learnt != c.Learnt) Windows.Learnt(_lessons.Learnt);
    }

    void Level(int xp)
    {
        if (xp == _xp) return;
        _xp = xp;
        int level = XpCurve.LevelForXp(xp);
        XpCurve.Progress(xp, out int into, out int span);
        bool top = level >= XpCurve.MaxLevel || span <= 0;
        _bar.SetLevel(level, top ? 1f : into / (float)span);
    }

    void Skills(in AbilityState s, in AbilityLoadout l, int tick)
    {
        int main = s.Main.Busy ? s.Main.SlotIndex : -1, off = s.Off.Busy ? s.Off.SlotIndex : -1, playing = s.ComboRunning ? s.ComboSlot - 1 : -1, next = s.BufferedSlot - 1;
        for (int i = 0; i < _shown.Length; i++)
        {
            ushort value = l.GetSlot(i);
            bool combo = l.IsCombo(i);
            var skill = combo || value == 0 ? null : SkillTable.Get(l.AbilityOnSlot(i));
            AbilitySpec spec = default;
            bool has = skill != null && SkillTable.Specs.TryGetSpec(skill.Id, out spec), locked = has && spec.RequiredLevel > l.Level;
            int mark = combo ? Steps(in l, l.ComboOf(i)) : locked ? spec.RequiredLevel : 0;
            if (value != _shown[i] || mark != _mark[i])
            {
                (_shown[i], _mark[i]) = (value, mark);
                if (combo)
                {
                    _steps.Clear();
                    for (int k = 0, c = l.ComboOf(i); k < l.ComboLength(c); k++) if (Art.Small(l.GetComboStep(c, k))) _steps.Add(l.GetComboStep(c, k));
                    _bar.SetCombo(i, _steps);
                }
                else _bar.SetSkill(i, skill?.Id ?? 0, skill?.Info.Name, locked ? Ui.Number(spec.RequiredLevel) : null);
            }
            var look = SkillBar.Look.None;
            if (locked) look |= SkillBar.Look.Locked; else if (has && s.Mana < spec.ManaCost) look |= SkillBar.Look.NoMana;
            if (has && spec.Kind == AbilityKind.Toggle && AbilitySimulation.IsToggleOn(in s, i)) look |= SkillBar.Look.On;
            if (i == main || i == off) look |= SkillBar.Look.Busy;
            if (i == playing) look |= SkillBar.Look.Combo;
            if (i == next) look |= SkillBar.Look.Next;
            _bar.SetLook(i, look);
            _bar.SetSweep(i, has ? AbilitySimulation.RechargeFraction(in s, in l, spec.Id, in spec, tick) : 0f);
            _bar.SetRefused(i, _now < _refused[i]);
        }
        int weapons = s.DrawnSet | (int)l.MainWeapon(0) << 1 | (int)l.OffWeapon(0) << 7 | (int)l.MainWeapon(1) << 13 | (int)l.OffWeapon(1) << 19;
        if (weapons != _weapons)
        {
            _weapons = weapons;
            _bar.SetWeapons(Weapon(l.MainWeapon(0)), Off(in l, 0), Weapon(l.MainWeapon(1)), Off(in l, 1), s.DrawnSet);
        }
        _bar.SetSign(0, s.HasteStacks > 0 ? Haste[Math.Min((int)s.HasteStacks, 5)] : null, 112);
        _bar.SetSign(1, s.IsStealthed(tick) ? "Hidden" : null, 123);
    }

    static int Weapon(WeaponKind w) => ItemPictures.Of(w);
    static int Off(in AbilityLoadout l, int set) => WeaponCatalog.IsTwoHanded(l.MainWeapon(set)) ? -1 : Weapon(l.OffWeapon(set));

    /// <summary>Tells one state of a combo's steps from another without building anything.</summary>
    static int Steps(in AbilityLoadout l, int combo)
    {
        int mark = 17;
        for (int k = 0; k < l.ComboLength(combo); k++) mark = mark * 31 + l.GetComboStep(combo, k);
        return mark;
    }

    void Fight(GameView view, IReadOnlyList<BodyNews> others, in Eye eye, in AbilityState skills)
    {
        var me = view.Me; int tick = me.Tick;
        // panel units to a unit of tangent: how large something a metre away is
        float focal = eye.Fy * _stage.Size.Y / 2, eyes = view.Camera.FirstPerson, open = 0f;
        ushort target = view.Controls.Target;
        bool aiming = !StyleRules.GoesToTarget(false, true, view.Controls.Shooter, view.Controls.Now.Aim);
        float alpha = target != 0 && !aiming ? 0.35f : 0.9f;
        if (view.Gun is { } gun)
        {
            ref readonly var state = ref me.State.Gun;
            open = MathF.Tan(GunRules.Spread(in state, gun, tick, eyes > 0.5f) * Maths.ToRadians) * focal;
            alpha *= 1f - eyes * Maths.Clamp01(view.Camera.AimBlend * 2f);      // the sights take over
            _bar.SetGun(true);
            _fight.SetAmmo(1f, GunRules.Rounds(in state, gun, skills.DrawnSet), gun.Magazine, state.Reloading(tick) ? (float)GunRules.Into(in state, gun, tick) / GunRules.Length(in state, gun) : -1f,
                skills.DrawnSet == state.Set && state.Tried == 0 && me.Kit.Loadout.HasPassive(SkillIds.ActiveReload), state.Tried == 2);
        }
        else { _bar.SetGun(false); _fight.SetAmmo(0f, 0, 0, -1f, false); }
        _fight.SetSay(_now < _caughtUntil ? "Instant reload" : null, true);
        _fight.SetCross(alpha, open);
        float age = _now - _hitAt;
        _fight.SetMarker(_hit, Maths.Clamp01((_hitFor - age) / 0.06f), Maths.Clamp01(1f - age / 0.05f));

        _fight.Begin(); _fight.End();
        bool found = false;
        if (target != 0)
            foreach (var o in others)
            {
                if (o.Id != target || o.Dead) continue;
                found = true;
                int level = o.Level > 0 ? view.Items.Goods.Level : 0;
                _fight.SetTarget(Name(in o), level, WorldSigns.ThreatOf(level, view.Items.Goods.Level), false);
                _fight.SetTargetHealth(view.Items.Shown(o.Level, o.Health), view.Items.Shown(o.Level, o.MaxHealth));
                if (Hud.Find(in eye, o.Feet + Vector3.UnitY * 1.9f, out var a, out _) && Hud.Find(in eye, o.Feet, out var b, out float far))
                    _fight.SetLock((a + b) / 2 / _stage.Scale, new(MathF.Max(14f, 0.42f / MathF.Max(0.5f, far) * focal + 6f), MathF.Max(16f, MathF.Abs(b.Y - a.Y) / _stage.Scale / 2 + 6f)), !aiming);
                else _fight.ClearLock();
                break;
            }
        if (!found) _fight.ClearTarget();
        Coming(view, others);
    }

    /// <summary>The blow that matters most: the target's, or else that of whoever near is about to strike this player.</summary>
    void Coming(GameView view, IReadOnlyList<BodyNews> others)
    {
        var me = view.Me; int best = -1; float nearest = float.MaxValue;
        for (int i = 0; i < others.Count; i++)
        {
            var o = others[i];
            if (o.Side != Side.Monsters || o.Dead || !Winds(in o)) continue;
            float far = o.Id == view.Controls.Target ? 0f : Strikes(in o, me.Feet, out float way) ? 1f + way : float.MaxValue;
            if (far < nearest) (best, nearest) = (i, far);
        }
        if (best < 0) { _comes = 0; _fight.SetTargetWindup(null, 0f, 0, 0); return; }
        var who = others[best];
        if (who.Id != _comes) (_comes, _comesFrom) = (who.Id, _now);
        // creatures of a dungeon say when they strike; of the others only that they are about to
        bool told = who.Foe.Id != 0 && who.Foe.Strike > who.Foe.Start, firm = told && who.Foe.Break == Dungeon.FoeState.Unbreakable;
        float part = told ? (me.Tick - who.Foe.Start) / (float)(who.Foe.Strike - who.Foe.Start) : (_now - _comesFrom) / 0.8f;
        _fight.SetTargetWindup(firm ? "Get clear" : "Break it", part, told && !firm ? who.Foe.Break * BreakSteps / Dungeon.FoeState.Whole : 0, told && !firm ? BreakSteps : 0, firm);
    }
    const int BreakSteps = 4;
    int _comes;
    float _comesFrom;

    static bool Winds(in BodyNews o) => o.WindingUp || o.Foe.Id != 0 && o.Foe.State == Mobs.MobState.Windup;
    static bool Strikes(in BodyNews o, Vector3 at, out float far)
    {
        var way = at - o.Feet;
        far = way.Length();
        bool shoots = o.Foe.Id != 0 && o.Foe.Shape is not (Mobs.AttackShape.Melee);
        return far < 1.5f || far < (shoots ? 40f : 9f) && Vector3.Dot(way / far, Maths.Turn(o.Yaw, Vector3.UnitZ)) > (shoots ? 0.95f : 0.5f);
    }

    string Name(in BodyNews o) => o.Foe.Id != 0 ? Dungeon.FoeCast.Title(o.Foe.Kind) : o.Kind switch { BodyKind.Hound => "Hound", BodyKind.Risen => "Risen", BodyKind.Colossus => "Colossus", BodyKind.Giant => "Giant", BodyKind.Bell => "Bell", _ => o.Side == Side.Monsters ? Raiders.Of(o.Raider).Name ?? "Sparring Partner" : Windows.Company.NameOf(o.Id) };

    void Signs(GameView view, IReadOnlyList<BodyNews> others, ISolids solids, in Eye eye)
    {
        var signs = _zone.Signs;
        var from = view.Camera.At;
        signs.Tick(_now);
        signs.Begin();
        signs.SetLocked(view.Controls.Target);
        bool triage = view.Me.Kit.Loadout.HasPassive(SkillIds.TriageSight);
        Aim(others, solids, in eye, from);
        _fight.SetStuck(_aimed == 0 ? 0 : view.Slugs.In(view.Me.Id, _aimed));
        for (int i = 0; i < others.Count; i++)
        {
            var o = others[i];
            // a giant's health is on its event's card, a bell has its name under it
            float over = o.Kind == BodyKind.Bell ? 1.6f : o.Raider == Events.RaiderLook.Captain ? 2.7f : 2.15f;
            if (o.Dead || o.Kind is BodyKind.Giant or BodyKind.Rock || !Hud.Find(in eye, o.Feet + Vector3.UnitY * over, out var at, out float far)) continue;
            bool mate = o.Side == Side.Players && Windows.Company.IsMate(o.Id);
            if (triage && mate)
            {
                // Triage Sight: the party's health through every wall, and who is about to be struck hard
                bool danger = Threatened(in o, others);
                signs.Put(o.Id, at / _stage.Scale, Math.Clamp(12f / far, 0.8f, 1.05f), 1f, WorldSigns.Kind.Mate, Name(in o), 0, WorldSigns.Threat.Even, o.Health / (float)Math.Max(1, o.MaxHealth), danger, danger ? "!" : null, true);
                continue;
            }
            if (far > 60f) continue;
            var line = o.Feet + Vector3.UnitY * MathF.Min(over, 1.6f) - from;
            float length = line.Length();
            if (solids.Ray(from, line / length, MathF.Max(0.1f, length - 0.5f), out _)) continue;
            bool foe = o.Side == Side.Monsters, aimed = o.Id == _aimed || o.Id == view.Controls.Target;
            // a crowd of names hides the fight: of foes one name, whose is aimed at, and the health of those hurt just now or up to something
            if (foe && !aimed && !Bleeds(in o) && !o.WideOpen && !o.Primed && !Winds(in o)) continue;
            signs.Put(o.Id, at / _stage.Scale, Math.Clamp(12f / far, 0.7f, 1.05f), Maths.Clamp01((60f - far) / 12f), foe ? WorldSigns.Kind.Foe : mate ? WorldSigns.Kind.Mate : WorldSigns.Kind.Friend, Name(in o), 0, WorldSigns.Threat.Even, foe ? o.Health / (float)Math.Max(1, o.MaxHealth) : -1f, o.WideOpen, o.WindingUp ? "!" : o.Primed ? "+" : null, true, foe && !aimed);
        }
        signs.End();
        _eye = eye;
        Ground(view, solids, in eye);
        signs.MoveNumbers(_now, Find, _stage.Size / 2);
    }

    /// <summary>What the player's own loot is called, over where it lies. The one looked into has its card instead.</summary>
    void Ground(GameView view, ISolids solids, in Eye eye)
    {
        if (_ground == null) return;
        ref readonly var goods = ref view.Items.Goods;
        var from = view.Camera.At;
        _ground.Begin();
        for (int i = 0; i < Loot.PileMarks.Size; i++)
        {
            ref readonly var p = ref goods.Piles[i];
            if (p.Id == 0) continue;
            if (p.Id == goods.OpenPile)
            {
                // straight down it is out of the picture: then the words stand in its lower half
                if (!Art.Plain) continue;
                var low = _stage.Size;
                var under = Hud.Find(in eye, p.At, out var lies, out _) ? lies / _stage.Scale : low with { X = low.X / 2 };
                Windows.Bags.FindAt(new(Math.Clamp(under.X, 260f, low.X - 260f), Math.Clamp(under.Y + 26f, low.Y * 0.56f, low.Y - 330f)));
                continue;
            }
            if (!Hud.Find(in eye, p.At + Vector3.UnitY * 0.75f, out var at, out float far) || far > (Art.Plain ? 14f : 34f)) continue;
            var line = p.At + Vector3.UnitY * 0.5f - from;
            float length = line.Length();
            if (solids.Ray(from, line / length, MathF.Max(0.1f, length - 0.4f), out _)) continue;
            _ground.Put(i, in p.Thing, at / _stage.Scale, Math.Clamp(9f / far, 0.72f, 1f), Maths.Clamp01(((Art.Plain ? 14f : 34f) - far) / 5f), Bags.Verdict(_things, in p.Thing) > 0);
        }
        _ground.End();
    }
    readonly GroundNames? _ground;
    OwnLoot _things = null!;

    /// <summary>Whose name is shown: the foe nearest the crosshair, and for a moment after it has left them.</summary>
    void Aim(IReadOnlyList<BodyNews> others, ISolids solids, in Eye eye, Vector3 from)
    {
        float focal = eye.Fy * _stage.Size.Y / 2, best = 1f; int who = 0;
        for (int i = 0; i < others.Count; i++)
        {
            var o = others[i];
            if (o.Side != Side.Monsters || o.Dead) continue;
            var chest = o.Feet + Vector3.UnitY * 1.1f;
            if (!Hud.Find(in eye, chest, out var at, out float far) || far > 60f) continue;
            // a body's half width and height, and a little more for far ones
            var off = Vector2.Abs(at / _stage.Scale - _stage.Size / 2) / (new Vector2(0.55f, 1.15f) * focal / MathF.Max(far, 0.5f) + new Vector2(14f));
            float away = MathF.Max(off.X, off.Y);
            if (away >= best) continue;
            var line = chest - from; float length = line.Length();
            if (solids.Ray(from, line / length, MathF.Max(0.1f, length - 0.5f), out _)) continue;
            (best, who) = (away, o.Id);
        }
        if (who != 0) (_aimed, _aimedUntil) = (who, _now + 0.5f); else if (_now > _aimedUntil) _aimed = 0;
    }
    int _aimed;
    float _aimedUntil;

    /// <summary>They lost health within the last few seconds.</summary>
    bool Bleeds(in BodyNews o)
    {
        ref var was = ref CollectionsMarshal.GetValueRefOrAddDefault(_wounds, o.Id, out bool known);
        if (known && o.Health < was.Health) was.At = _now; else if (!known) was.At = -99f;
        was.Health = o.Health;
        return _now - was.At < 4f;
    }
    /// <summary>What everybody's health was, and when it last fell. Numbers of bodies are used again, so it stays small.</summary>
    readonly Dictionary<int, (int Health, float At)> _wounds = new(1024);

    /// <summary>Somebody near is winding up a blow and faces him.</summary>
    static bool Threatened(in BodyNews who, IReadOnlyList<BodyNews> others)
    {
        for (int i = 0; i < others.Count; i++)
        {
            var o = others[i];
            if (o.Side != who.Side && !o.Dead && Winds(in o) && Strikes(in o, who.Feet, out _)) return true;
        }
        return false;
    }

    /// <summary>Where a place in the world lies on this picture, in panel units.</summary>
    WorldSigns.Place Find => _place ??= (Vector3 world, out Vector2 at) => { bool on = Hud.Find(in _eye, world, out at, out _); at /= _stage.Scale; return on; };

    /// <summary>Races, open events, and lying down until somebody helps.</summary>
    void Doings(GameView view, IReadOnlyList<BodyNews> others)
    {
        var me = view.Me;
        _doings.SetDown(me.DownEnd != 0 ? MathF.Max(0.01f, (me.DownEnd - me.Tick) / 60f) : 0f, Twists.FightTwists.DownTicks / 60f);
        _doings.Begin();
        if (view.Races.Fault() is { } fault) _zone.Tell(fault, false, _now + 4f);
        if (view.Deep is { Below: true })
        {
            _doings.SetRace(-1, "", DoingsScreen.Tone.Plain); _doings.SetSide(0); _doings.SetKeys(false, "");
            _doings.SetEvent("", "", -1, 0f, 0, 0, "", 0);
            view.Trails.Hide(_zone);
        }
        else
        {
            view.Races.Interface(_doings, Find, _eye.At, _eye.Right, me.Feet, view.OwnTime);
            _over ??= (what, got) => _zone.ShowPlace(got, what, _now + 5f);
            view.Errands.Interface(_doings, Find, in view.Races.News.Errands, me.Feet, me.Tick, !view.Races.Busy && !view.Gallery.Busy, _over);
            view.Gallery.Interface(_doings, Find, in view.Races.News.Gallery, me.Feet, view.OwnTime);
            view.Trails.Interface(_zone, _doings, Find, in view.Races.News.Trails, me.Feet, me.Tick, _over);
            ref readonly var happening = ref view.Races.News.Event;
            Vector3? strong = null;
            if (happening.Strong != 0) for (int i = 0; i < others.Count; i++) if (others[i].Id == happening.Strong && others[i].Health > 0) strong = others[i].Feet;
            view.Events.Interface(_doings, Find, in happening, strong, view.Holder(), me.Feet, me.Tick, _over);
        }
        _doings.End();
    }
    Action<string, string>? _over;
    Eye _eye;
    WorldSigns.Place? _place;
}
