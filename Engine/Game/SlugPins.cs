using System.Numerics;
using Sapien.Combat;
using Sapien.Engine;

namespace Sapien.Game;

/// <summary>
/// The Bellringer's slugs as everybody sees them: each sits where it hit and goes along with the body, glowing brighter the more there are,
/// until the bolt goes home and all of one shooter's go off, one just after the other. Told by the hits themselves (<see cref="HitMarks.Slug"/>,
/// <see cref="HitMarks.Toll"/>).
/// </summary>
sealed class SlugPins(Impacts impacts, (uint dark, uint pale, uint wood, uint glow) tones)
{
    struct Pin { public int By, Who, Foe, Bone; public Vector3 In, At, Way, Into; public double Until, Pops; }
    const int Most = 96;
    /// <summary>Seconds from one going off to the next: the eye counts them, the ear hears one blow.</summary>
    const double Apart = 0.018;
    /// <summary>How often any have gone off.</summary>
    public int Tolls { get; private set; }
    readonly List<Pin> _pins = [];
    double _now;

    /// <summary>How many of this player's sit in one body: for the sight and for sounds.</summary>
    public int In(int by, int who) { int n = 0; foreach (var p in _pins) if (p.By == by && p.Who == who && p.Pops == 0) n++; return n; }

    /// <returns>How many are in there now.</returns>
    public int Stick(int by, in BodyNews who, Vector3 at, Vector3 way, FoeView foes)
    {
        if (_pins.Count >= Most) _pins.RemoveAt(0);
        var p = new Pin { By = by, Who = who.Id, Foe = who.Foe.Id, Bone = -1, At = at, Way = way, Into = Maths.Turn(-who.Yaw, way), Until = _now + GunSpec.SlugTicks / 60.0 };
        if (p.Foe == 0 || !foes.Pin(p.Foe, at, out p.Bone, out p.In)) p.In = Maths.Turn(-who.Yaw, at - who.Feet);
        _pins.Add(p);
        return In(by, who.Id);
    }

    /// <summary>All of one shooter's in one body go off.</summary>
    /// <returns>How many there were.</returns>
    public int Toll(int by, int who)
    {
        Tolls++;
        int n = 0;
        foreach (ref var p in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_pins)) if (p.By == by && p.Who == who && p.Pops == 0) p.Pops = _now + Apart * n++ + 1e-6;
        return n;
    }

    public void Draw(Boxes boxes, List<StreetCrowd.Spark>? sparks, List<BodyNews> others, FoeView foes, Vector3 eye, float dt)
    {
        _now += dt;
        int popped = 0;
        for (int i = _pins.Count - 1; i >= 0; i--)
        {
            var p = _pins[i];
            int k = -1;
            for (int j = 0; j < others.Count && k < 0; j++) if (others[j].Id == p.Who) k = j;
            if (k >= 0)
            {
                var o = others[k];
                p.Way = Maths.Turn(o.Yaw, p.Into);
                if (p.Bone < 0 || !foes.Where(p.Foe, p.Bone, p.In, out p.At)) p.At = o.Feet + Maths.Turn(o.Yaw, p.In);
            }
            if (p.Pops != 0 && _now >= p.Pops) { impacts.Pop(p.At, -p.Way, 1f + 0.12f * popped++); _pins.RemoveAt(i); continue; }
            if (p.Pops == 0 && (_now > p.Until || k < 0 || others[k].Dead)) { _pins.RemoveAt(i); continue; }
            _pins[i] = p;
            boxes.Stick(p.At - p.Way * 0.085f, p.At + p.Way * 0.02f, 0.034f, tones.wood);
            float beat = 0.7f + 0.3f * MathF.Sin((float)_now * 9f + i), strong = (0.5f + 0.16f * In(p.By, p.Who)) * beat;
            // as far as the street is long it stays a point of light one can count
            float far = Vector3.Distance(p.At, eye);
            sparks?.Add(new() { X = p.At.X - p.Way.X * 0.06f, Y = p.At.Y - p.Way.Y * 0.06f, Z = p.At.Z - p.Way.Z * 0.06f, Size = 0.06f + 0.0045f * far, Soft = 1f, R = 2.6f * strong, G = 1.15f * strong, B = 0.25f * strong });
        }
    }
}
