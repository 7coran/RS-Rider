using System.Numerics;
using Rider.Rules;
using Sapien.Engine;
using Pose = Sapien.Engine.Pose;

namespace Rider.Game;

/// <summary>
/// The rider's own side of a fight, on top of whatever their legs do: a sword goes to and fro, a bow is drawn as the shot builds up, a staff gathers its spell. What leaves the weapon flies to the foe.
/// </summary>
sealed class Blows
{
    /// <summary>Seconds of one stroke of a sword, and of a flight.</summary>
    public const float Stroke = 1.5f, Flight = 0.28f; const int Most = 4;
    struct Shot { public Vector3 From; public float Age; public int Tier; public Style Style; public bool On; public float Tilt; }
    readonly Things? _things; readonly Things.Made[] _made = []; readonly Things.Thing[] _places = []; readonly Shot[] _shots = new Shot[Most];
    float _up, _t; int _next, _count; bool _sent;

    /// <summary>0 with the weapon on the back, 1 with it in hand; and how far the blow under way is.</summary>
    public float Up => _up; public float At => _t; public bool Back => (_count & 1) == 1;
    public Outfit.Carries How => _up < 0.5f ? Outfit.Carries.Back : _style == Style.Ranged && _t > Puppet.Nocked && _t < 1 ? Outfit.Carries.Drawn : Outfit.Carries.Hand;
    /// <summary>What the blow under way is done with.</summary>
    public Style Style => _style; Style _style;

    public Blows(Scene scene)
    {
        _things = Things.Of(scene); if (_things == null || !_things.Has("things/shot_bow")) { _things = null; return; }
        _made = [_things.Get("things/shot_sword"), _things.Get("things/shot_bow"), _things.Get("things/shot_staff")]; _places = [.. _shots.Select(_ => _things.Place(_made))];
    }

    /// <summary>One frame of it. <paramref name="fight"/> null: the weapon goes back where it was.</summary>
    /// <param name="hand">Where shots begin; <paramref name="foe"/> where they end.</param>
    public void Frame(Fight? fight, Hero hero, Vector3 hand, Vector3 foe, bool near, float dt)
    {
        bool armed = hero.Worn[(int)hero.Style, (int)Slot.Weapon] != null, fights = fight != null && near && armed; _up = Math.Clamp(_up + (fights ? dt : -dt) * 3.5f, 0, 1);
        if (_up <= 0) (_t, _sent, _style) = (0, false, hero.Style);
        if (fights)
        {
            _style = fight!.Style; float before = _t;
            // a sword keeps its own time; bow and staff are as far as the rules say, and never jump there
            if (_style == Style.Melee) { _t += dt / Stroke; if (_t >= 1) { _t -= 1; _count++; _sent = false; } if (!_sent && _t > 0.40f) { _sent = true; Send(hand, hero); } }
            else { float to = fight.Drawn; if (to < before - 0.3f) { Send(hand, hero); _t = 0; _count++; } else _t = MathF.Min(0.999f, MathF.Max(before, MathF.Min(to, before + dt * 1.2f))); }
        }
        for (int i = 0; i < Most && _things != null; i++)
        {
            ref var s = ref _shots[i]; if (!s.On) continue; s.Age += dt; float t = s.Age / Flight; if (t >= 1) { s.On = false; _places[i].Hide(); continue; }
            var way = foe - s.From; var z = Vector3.Normalize(way); var x = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, z)); var y = Vector3.Cross(z, x); var roll = Quaternion.CreateFromAxisAngle(z, s.Tilt); x = Vector3.Transform(x, roll); y = Vector3.Transform(y, roll);
            _places[i].Put(_made[(int)s.Style], new(x, y, z, s.From + way * t), s.Tier);
        }
    }
    void Send(Vector3 hand, Hero hero) { if (_things != null) { _shots[_next] = new() { From = hand, On = true, Style = hero.Style, Tier = hero.Worn[(int)hero.Style, (int)Slot.Weapon]?.Tier ?? 0, Tilt = hero.Style == Style.Melee ? Back ? -0.35f : 0.5f : 0 }; _next = (_next + 1) % Most; } }
}
