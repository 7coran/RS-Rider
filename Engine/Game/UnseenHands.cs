using Sapien.Abilities;
using Sapien.Combat;
using Sapien.FirstPerson;

namespace Sapien.Game;

/// <summary>
/// Loading and taking up a gun while the camera is behind the shoulder: the first person hands are away then and cannot say
/// when something clicks, so the same moments are read from their clips.
/// </summary>
sealed class UnseenHands
{
    /// <summary>Longer than this between two pictures and what fell into it is let go.</summary>
    const float Gap = 0.25f;

    Clip? _clip;
    float _seen;
    WeaponKind _held;
    double _raised = -1;

    /// <param name="tick">The moment shown: whole ticks and the part of the next one.</param>
    /// <param name="hands">The first person hands are up and speak for themselves.</param>
    /// <param name="say">Gets the name of each sound at its moment.</param>
    public void Frame(OwnPlayer me, double tick, bool hands, Action<string> say)
    {
        ref var s = ref me.State;
        int set = s.Skills.DrawnSet;
        var kind = me.Kit.Loadout.MainWeapon(set);
        bool taken = kind != _held && _held != WeaponKind.Unarmed;
        _held = kind;
        if (hands || me.Health <= 0 || GunRules.Spec(kind) is not { } gun) { _clip = null; _raised = -1; return; }
        if (taken) _raised = tick;
        var pose = kind == WeaponKind.Pistol ? GunPoses.Pistol : GunPoses.Rifle;
        Clip? clip = null;
        float into = 0f;
        if (s.Gun.ReloadEnd != 0 && tick < s.Gun.ReloadEnd)
        {
            clip = s.Gun.EmptyReload ? pose.Empty : pose.Tactical;
            into = (float)GunRules.Into(in s.Gun, gun, tick) / 60f;
        }
        else if (_raised >= 0 && (into = (float)(tick - _raised) / 60f) < pose.Raise.Length) clip = pose.Raise;
        else _raised = -1;
        if (clip != _clip) (_clip, _seen) = (clip, -1f);
        if (clip == null) return;
        // the server may have put the moment back a little: nothing is said twice
        if (into - _seen <= Gap || _seen < 0f)
            foreach (var j in clip.Jolts)
            {
                float at = MathF.Max(0f, j.Time - j.Lead);
                if (at > _seen && at <= into && into - at < Gap && j.Sound.Length > 0) say(j.Sound);
            }
        _seen = MathF.Max(_seen, into);
    }
}
