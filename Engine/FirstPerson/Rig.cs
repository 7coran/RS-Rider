using System.Numerics;

namespace Sapien.FirstPerson;

public enum Held : byte { Nothing, Rifle, Pistol, Bow, Prize }

/// <summary>Where the player looks from.</summary>
public struct Look { public Vector3 At, Right, Up, Ahead; }

/// <summary>A cartridge case in the air: from the eye, in metres, along the world's axes.</summary>
public struct Case { public Vector3 At, Speed, Spin; public Quaternion Turn; public float Left, Length, Width; }

/// <summary>
/// Both hands and what they hold, one call a frame: the game says what the player does, this answers where every bone
/// is, seen from the eye (x right, y up, z ahead). Nothing here changes what a shot does, and nothing is allocated
/// after the start. Weapons change at once: the new one is in hand, and may fire, on the very next step.
/// </summary>
public sealed class Rig
{
    public const float FlashSeconds = 0.040f, CaseSeconds = 0.7f;

    public readonly Model Right, Left, CaseModel;
    /// <summary>The frag grenade, where the content has it.</summary>
    public readonly Model? Grenade;
    /// <summary>It is in the left hand, there.</summary>
    public bool GrenadeShown => Grenade != null && Holding is not (Held.Nothing or Held.Bow) && _gun.GrenadeShown;
    public Rigid GrenadeAt => _gun.GrenadeAt;
    readonly Model[] _models = new Model[5];
    readonly ViewModelPose _gun = new();
    readonly BowPose _bow = new();
    readonly Rigid[] _bones = new Rigid[16];
    readonly Case[] _cases = new Case[10];
    readonly Random _luck = new(11);
    int _action, _trigger, _hammer, _magazine, _rounds, _nextCase;
    Vector3 _eye;

    public Held Holding { get; private set; }
    /// <summary>An orc's arms, where the content has them.</summary>
    public readonly Model? OrcRight, OrcLeft;
    /// <summary>The player is an orc. Counts from the next <see cref="Take"/>.</summary>
    public bool Orc;
    /// <summary>The orc's arms are the ones to draw. Pistol and bow are still held by the gloves of everybody else: their holds are not worked out for thick fingers yet.</summary>
    public bool Thick { get; private set; }
    /// <summary>What is in the hands, or nothing.</summary>
    public Model? Weapon => Holding == Held.Nothing ? null : _models[(int)Holding];
    public Model ModelOf(Held what) => _models[(int)what];
    /// <summary>The content has this weapon. Without the prize its owner sees the rifle.</summary>
    public bool Has(Held what) => _models[(int)what] != null;

    /// <summary>After a step: each bone's place, in the order of its model.</summary>
    public ReadOnlySpan<Rigid> RightBones => Holding == Held.Bow ? _bow.ArmRight : _gun.ArmRight;
    public ReadOnlySpan<Rigid> LeftBones => Holding == Held.Bow ? _bow.ArmLeft : _gun.ArmLeft;
    public ReadOnlySpan<Rigid> WeaponBones => _bones.AsSpan(0, Weapon?.Bones.Length ?? 0);
    /// <summary>Where shots leave (a gun's muzzle, a bow's shelf) and where cases fly out.</summary>
    public Rigid Muzzle { get; private set; }
    public Rigid Port { get; private set; }
    /// <summary>1 as a shot leaves, 0 when its flash is over; and a number from 0 to 1 that differs from shot to shot.</summary>
    public float Flash { get; private set; }
    /// <summary>1 at the sights, 0 at the hip.</summary>
    public float Aimed => _aim;
    public float FlashSeed { get; private set; }
    public float FlashSize => Holding == Held.Nothing || Holding == Held.Bow ? 0 : float.Lerp(1, _gun.Gun.FlashAimed, _aim) * (0.135f + 0.055f * FlashSeed);
    /// <summary>Cases in the air; those with nothing <see cref="Case.Left"/> are gone.</summary>
    public ReadOnlySpan<Case> Cases => _cases;
    float _aim;

    /// <summary>A sound, by its name in the game's sound table, at the moment it belongs to.</summary>
    public Action<string>? Sounded { set { _gun.Sounded = value; _bow.Sounded = value; _sounded = value; } }
    Action<string>? _sounded;

    /// <param name="folder">The models: ArmR, ArmL, Rifle, Pistol, Bow and Case, each NAME.bytes; OrcR and OrcL if there are any.</param>
    /// <param name="orcs">Their pictures are there too.</param>
    public Rig(string folder, bool orcs = true)
    {
        Model Read(string name) => Model.Load(Path.Combine(folder, name + ".bytes"));
        (Right, Left, CaseModel) = (Read("ArmR"), Read("ArmL"), Read("Case"));
        for (int i = 1; i < (int)Held.Prize; i++) _models[i] = Read(((Held)i).ToString());
        if (File.Exists(Path.Combine(folder, "Prize.bytes"))) _models[(int)Held.Prize] = Read("Prize");
        if (orcs && File.Exists(Path.Combine(folder, "OrcR.bytes"))) (OrcRight, OrcLeft) = (Read("OrcR"), Read("OrcL"));
        if (orcs && File.Exists(Path.Combine(folder, "Grenade.bytes"))) Grenade = Read("Grenade");
        _bow.RestRight = Right.Heads;
        _bow.RestLeft = Left.Heads;
    }

    /// <summary>Takes a weapon in hand now; it comes up from below while it is already ready.</summary>
    public void Take(Held what)
    {
        if (what == Held.Prize && !Has(what)) what = Held.Rifle;
        Holding = what;
        Flash = 0;
        Thick = Orc && what is (Held.Rifle or Held.Prize) && OrcRight != null;
        if (what == Held.Nothing) return;
        // a gun's own clip says when it is heard
        if (what == Held.Bow) { _sounded?.Invoke("BowTake"); _bow.Take(); return; }
        var pose = what == Held.Pistol ? GunPoses.Pistol : what == Held.Prize ? Thick ? GunPoses.PrizeOrc : GunPoses.Prize : Thick ? GunPoses.RifleOrc : GunPoses.Rifle;
        (_gun.RestRight, _gun.RestLeft) = Thick ? (OrcRight!.Heads, OrcLeft!.Heads) : (Right.Heads, Left.Heads);
        _gun.OnGrenade = Thick ? GunPoses.BallOrc : GunPoses.Ball;
        var m = _models[(int)what];
        (_action, _trigger, _hammer, _magazine, _rounds) = (m.Find(pose.Action), m.Find("Trigger"), m.Find("Hammer"), m.Find("Magazine"), m.Find("Rounds"));
        _gun.Draw(pose, m.Heads[_magazine], m.Heads[_action]);
    }

    /// <summary>Out of the picture now, for the camera behind the shoulder; <see cref="Take"/> brings it back.</summary>
    public void PutAway()
    {
        Holding = Held.Nothing;
        Flash = 0;
        foreach (ref var c in _cases.AsSpan()) c.Left = 0;
    }

    /// <summary>Lowers the weapon in a quarter of a second, only for show; <see cref="Lowered"/> says when it is out of sight.</summary>
    public void Lower() { if (Holding is not (Held.Nothing or Held.Bow)) _gun.Holster(); }
    public bool Lowered => Holding == Held.Nothing || Holding != Held.Bow && _gun.Away;

    /// <summary>Looks the weapon over. Anything else the player does ends it.</summary>
    public void Inspect() { if (Holding == Held.Bow) _bow.Inspect(); else if (Holding != Held.Nothing) _gun.Inspect(); }

    public void Step(in ViewFrame f, in BowFrame b, in Look look)
    {
        Fly(MathF.Min(f.Dt, 0.05f), look.At - _eye);
        _eye = look.At;
        if (Holding == Held.Nothing) return;
        _aim = f.Aim;
        Flash = MathF.Max(0, Flash - f.Dt / (FlashSeconds * (1 - 0.4f * _aim)));
        if (Holding == Held.Bow)
        {
            _bow.Step(in f, in b);
            // the order of Blender/viewmodel/longbow.py
            (_bones[0], _bones[1], _bones[2], _bones[3]) = (_bow.BowAt, _bow.Top1, _bow.Top2, _bow.StringTop);
            (_bones[4], _bones[5], _bones[6]) = (_bow.Bottom1, _bow.Bottom2, _bow.StringBottom);
            _bones[7] = _bow.ArrowShown ? _bow.ArrowAt : new Rigid(0, 0, -50);
            Muzzle = Port = _bow.BowAt * new Rigid(0, 0.07f, 0.15f);
            return;
        }
        _gun.Step(in f);
        var heads = _models[(int)Holding].Heads;
        Rigid gun = _gun.GunAt;
        static Rigid Seat(Vector3 at) => new(at, Quaternion.Identity);
        _bones[0] = gun;
        _bones[_action] = gun * Seat(heads[_action]) * _gun.ActionAt;
        _bones[_trigger] = gun * Seat(heads[_trigger]) * _gun.TriggerAt;
        if (_hammer >= 0) _bones[_hammer] = gun * Seat(heads[_hammer]) * _gun.HammerAt;
        _bones[_magazine] = _gun.MagazineAt;
        // the cartridges one sees in the lips of the magazine sink away when it is empty
        if (_rounds >= 0) _bones[_rounds] = _gun.MagazineAt * Seat(heads[_rounds] - heads[_magazine] - (_gun.Loaded ? default : new Vector3(0, ViewModelPose.Sunk, 0)));
        Muzzle = gun * Seat(_gun.Gun.Muzzle);
        Port = gun * Seat(_gun.Gun.Port);
        if (f.Shots > 0) { Flash = 1; FlashSeed = _luck.NextSingle(); }
        for (int i = 0; i < f.Shots; i++) Eject(in look);
    }

    static Vector3 World(in Look l, Vector3 v) => l.Right * v.X + l.Up * v.Y + l.Ahead * v.Z;

    void Eject(in Look look)
    {
        float R(float a, float b) => a + (b - a) * _luck.NextSingle();
        ref var c = ref _cases[_nextCase];
        _nextCase = (_nextCase + 1) % _cases.Length;
        Quaternion eye = Rigid.Look(look.Ahead, look.Up);
        c.At = World(in look, Port.P);
        c.Turn = Quaternion.Normalize(eye * Port.Q);
        // at the sights the port is in the middle of the picture: out to the side at once, and low
        c.Speed = look.Right * float.Lerp(R(2.5f, 3.5f), R(5.5f, 7.0f), _aim) + look.Up * float.Lerp(R(1.0f, 1.8f), R(0.2f, 0.7f), _aim) - look.Ahead * float.Lerp(R(-0.1f, 0.5f), R(0.6f, 1.2f), _aim);
        c.Spin = new Vector3(R(-1, 1), R(-1, 1), R(-1, 1)) * 26;
        (c.Left, c.Length, c.Width) = (CaseSeconds, _gun.Gun.CaseLength, _gun.Gun.CaseWidth);
    }

    void Fly(float dt, Vector3 moved)
    {
        foreach (ref var c in _cases.AsSpan())
        {
            if (c.Left <= 0) continue;
            c.Left -= dt;
            c.Speed.Y -= 9.8f * dt;
            c.At += c.Speed * dt - moved;
            float spin = c.Spin.Length();
            if (spin > 0) c.Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(c.Spin / spin, spin * dt) * c.Turn);
        }
    }
}
