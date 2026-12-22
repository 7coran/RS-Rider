using System.Numerics;
using Sapien.Abilities;
using Sapien.Combat;
using Sapien.Interface;
using Sapien.Player;
using Sapien.Skills;

namespace Sapien.Game;

/// <summary>What <see cref="LessonLine"/> has to know of the running game: what the player did, what is near, what lies in the bags.</summary>
sealed class OwnLessons
{
    Moment _did;
    float _yaw, _pitch, _look;
    int _level = -1;
    bool _seen, _better, _new;

    /// <summary>After every tick; kept until the next picture asks.</summary>
    public void Did(in PlayerEvents ev)
    {
        _did.Jumped |= ev.Motor.Jumped;
        _did.AirJumped |= ev.Motor.AirJumped;
        _did.Dashed |= ev.Motor.Dashed;
        _did.WallRan |= ev.Motor.WallrunStarted;
        _did.Struck |= ev.Shot;
        for (int i = 0; i < ev.Skills.Count; i++)
        {
            var e = ev.Skills[i];
            if (e.Type == AbilityEventType.SwapCompleted) _did.Swapped = true;
            if (e.Type != AbilityEventType.Started) continue;
            if (e.Slot == 0) _did.Struck = true; else _did.UsedSkill = true;
        }
    }

    public Moment Now(GameView view, IReadOnlyList<BodyNews> others, Windows windows, float dt)
    {
        var m = _did;
        _did = default;
        var me = view.Me;
        ref readonly var s = ref me.State;
        ref readonly var l = ref me.Kit.Loadout;
        if (_seen) m.Turned = MathF.Abs(MathF.IEEERemainder(view.Camera.Yaw - _yaw, 360f)) + MathF.Abs(view.Camera.Pitch - _pitch);
        (_yaw, _pitch, _seen) = (view.Camera.Yaw, view.Camera.Pitch, true);
        m.Speed = new Vector2(s.Motor.Velocity.X, s.Motor.Velocity.Z).Length();
        m.Moves = view.Controls.Now.Move != default;
        (m.Sprints, m.Aims, m.Shooter) = (s.Motor.Sprinting, s.Motor.Aiming, view.Controls.Shooter);

        (m.Foe, m.Player) = (float.PositiveInfinity, float.PositiveInfinity);
        for (int i = 0; i < others.Count; i++)
        {
            var o = others[i];
            if (o.Dead || o.Kind is BodyKind.Bell or BodyKind.Rock) continue;
            float far = Vector3.Distance(o.Feet, me.Feet);
            if (o.Side == Side.Monsters) m.Foe = MathF.Min(m.Foe, far); else if (o.Side == Side.Players && o.Id != me.Id) m.Player = MathF.Min(m.Player, far);
        }
        m.Locked = view.Controls.Target != 0;
        m.TwoSets = l.MainWeapon(0) != l.MainWeapon(1) && l.MainWeapon(1) != WeaponKind.Unarmed;
        if (view.Gun is { } gun)
        {
            m.Gun = true;
            m.Reloaded = s.Gun.Reloading(me.Tick);
            m.Empty = GunRules.Rounds(in s.Gun, gun, s.Skills.DrawnSet) * 4 <= gun.Magazine;
        }

        // bags and skills do not change from one picture to the next
        if ((_look -= dt) <= 0f)
        {
            _look = 0.5f;
            _better = windows.Bags.CarriesBetter;
            int level = l.Level;
            if (_level >= 0 && level > _level) foreach (var k in SkillCatalog.All) _new |= k.RequiredLevel > _level && k.RequiredLevel <= level;
            _level = level;
        }
        (m.Bags, m.Book, m.Map, m.Talks) = (windows.Bags.IsOpen, windows.Book.IsOpen, windows.Map.IsOpen, windows.Company.Typing);
        if (m.Book) _new = false;
        (m.Better, m.NewSkill) = (_better, _new);
        if (view.Deep is { Goods.Inside: true } deep && windows.Raid is { } raid)
        {
            m.Inside = true;
            m.Bleeding = deep.Goods.Wounds.Any(me.Tick);
            (m.Dark, m.Lantern) = (raid.Exposure < 0.25f, raid.Lantern);
        }
        m.Away = windows.Cover || windows.Typing || me.Health <= 0 || me.DownEnd != 0;
        return m;
    }
}
