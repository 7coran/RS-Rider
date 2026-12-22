using System;
using System.Numerics;

namespace Sapien.FirstPerson
{
    /// <summary>What the player is doing this frame, as far as the hands care.</summary>
    public struct ViewFrame
    {
        public float Dt;
        /// <summary>0 hip, 1 sights (already eased by the camera).</summary>
        public float Aim;
        /// <summary>Degrees the view turned this frame.</summary>
        public float LookYaw, LookPitch;
        /// <summary>Speed over the ground, sideways (right is positive) and in all, as a share of running speed.</summary>
        public float Strafe, Speed;
        public float VerticalSpeed;
        public bool Grounded, Sprinting;
        /// <summary>Shots that left the gun since the last frame.</summary>
        public int Shots;
        public bool TriggerHeld;
        /// <summary>Nothing in the magazine: the bolt or slide stays back.</summary>
        public bool Dry;
        /// <summary>Seconds into a reload, below 0 without one.</summary>
        public float ReloadTime;
        public bool ReloadEmpty;
        /// <summary>The left hand is casting: 0 to 1.</summary>
        public float Cast;
        /// <summary>The left hand holds a grenade ready to throw. When this ends the grenade flies, unless <see cref="Kept"/>.</summary>
        public bool Grenade;
        /// <summary>The throw was called off: the hand takes the grenade down again.</summary>
        public bool Kept;
        /// <summary>Down on the ground, sliding.</summary>
        public bool Sliding;
    }

    /// <summary>
    /// The first person hands and gun, posed from scratch every frame: a base pose (hip, sights, sprint), a clip's keys
    /// on top (reload, taking up, looking over), then springs for everything that has weight. Engine free, so the same
    /// code draws the previews and the films.
    /// </summary>
    public sealed class ViewModelPose
    {
        public GunPose Gun { get; private set; } = GunPoses.Rifle;
        /// <summary>Result: the bones of both arms in view space (order of <see cref="Hands"/>).</summary>
        public readonly Rigid[] ArmRight = new Rigid[Hands.Bones], ArmLeft = new Rigid[Hands.Bones];
        /// <summary>Result: the gun, and its moving parts relative to where they sit in it.</summary>
        public Rigid GunAt { get; private set; }
        public Rigid ActionAt { get; private set; }
        public Rigid TriggerAt { get; private set; }
        public Rigid HammerAt { get; private set; }
        /// <summary>The old magazine is in the air.</summary>
        public bool Falling => _fell;
        /// <summary>The magazine in view space.</summary>
        public Rigid MagazineAt { get; private set; }
        /// <summary>There are rounds in the magazine that is shown (for the bone "Rounds").</summary>
        public bool Loaded { get; private set; }
        /// <summary>How far the rounds sink into an empty magazine.</summary>
        public const float Sunk = 0.030f;
        /// <summary>The grenade in view space, and whether the hand has it.</summary>
        public Rigid GrenadeAt { get; private set; }
        public bool GrenadeShown { get; private set; }
        /// <summary>How this pair of hands lies round a grenade.</summary>
        public Hold OnGrenade = GunPoses.Ball;

        /// <summary>A moment of a clip passed: play this sound.</summary>
        public Action<string>? Sounded;

        Recoil6 _kick;
        Spring6 _jolt, _heave, _snap, _elbowRight, _elbowLeft;
        Carry _carry;
        float _sprint, _sinceShot = 10f, _trigger, _seen, _aim, _breath, _away, _ready, _hurry;
        bool _reloading, _slammed = true;
        int _shot;
        Clip? _own;
        float _ownTime = -1f;
        bool _started;
        // What the last clip did to the gun, the left hand and the magazine (both seen from the gun), and how much of it is
        // still there after something cut it short: a skill that loads the gun at once, a reload in the middle of a look.
        const float LetGo = 0.18f;
        Clip? _lastClip;
        float _lastTime, _cut;
        Rigid _bent, _bentFrom, _magazineWas, _magazineFrom;
        Hold _leftWas, _leftFrom;

        // A throw lies over whatever the left hand was doing: how far the hand is off the gun, seconds since the grenade left, and
        // where the hand was (seen from the eye) when the last change came, fading out.
        const float ArmUp = 0.10f, Whip = 0.055f, Through = 0.135f, Back = 0.36f;
        // Whatever begins or ends, gun, hand and magazine go on from where they were seen last.
        Carried _gunCarried, _handCarried, _magazineCarried;
        int _doing;
        Clip? _doingClip;
        float _rising = 1f, _throwing = 1f;               // which way the sights and the sprint are going: eased, or turning back half way is a jump
        float _off, _threw = -1f, _turned, _belt, _slide;
        bool _armed, _slid, _kept, _fell;
        Hold _was, _from;

        /// <summary>Bone heads at rest, from the models (Blender/viewmodel).</summary>
        public Vector3[] RestRight = [], RestLeft = [];
        /// <summary>Where the gun's magazine and action bones sit in it.</summary>
        public Vector3 MagazineSeat, ActionSeat;

        /// <summary>The gun is being looked over.</summary>
        public bool Inspecting => _own != null && Gun != null && _own == Gun.Inspect;

        /// <summary>Take another gun in hand: it comes up from below. A shot or a reload cuts this short; it never holds anything up.</summary>
        public void Draw(GunPose gun, Vector3 magazineSeat, Vector3 actionSeat = default)
        {
            Gun = gun;
            MagazineSeat = magazineSeat;
            ActionSeat = actionSeat;
            Play(gun.Raise);
            _away = 0f;
            _reloading = false;
            _sinceShot = 10f;
            _slammed = true;
            _kick = default;
            _heave = _snap = _jolt = default;
            _started = false;
            _lastClip = null;
            _cut = 0f;
            _off = _turned = _belt = _slide = 0f;
            _threw = -1f;
            _armed = _slid = _fell = GrenadeShown = false;
            _gunCarried = _handCarried = _magazineCarried = default;
        }

        /// <summary>Look the gun over. Anything else the player does ends it.</summary>
        public void Inspect() { if (_own == null && !_reloading && Gun.Inspect != null) Play(Gun.Inspect); }

        /// <summary>Put the gun away; <see cref="Away"/> says when it is out of sight.</summary>
        public void Holster() { if (_away <= 0f) { _away = 1e-3f; Sounded?.Invoke("Cloth"); } }
        public bool Away => _away >= 1f;

        void Play(Clip clip) { _own = clip; _ownTime = 0f; _seen = -1f; _hurry = 1f; }

        public void Step(in ViewFrame f)
        {
            float dt = MathF.Min(f.Dt, 0.05f);
            GunPose g = Gun;
            float sights = Ease.Smooth(f.Aim), hip = 1f - sights;
            _sinceShot += dt;

            // ---- which clip: the game's reload first, then our own
            bool reloading = f.ReloadTime >= 0f;
            if (reloading) { if (!_reloading) { _own = null; _seen = -1f; } }
            else if (_own != null)
            {
                bool busy = f.Shots > 0 || f.TriggerHeld || f.Aim > 0f || f.Cast > 0f || f.Grenade || f.Sliding || f.Sprinting;
                // Wanted now: what is left of the movement runs at several times its speed and flows into the hold.
                if (busy) _hurry = _own == g.Inspect ? 7f : f.Shots > 0 || f.TriggerHeld ? 6f : 1.6f;
                _ownTime += dt * _hurry;
                if (busy && _own == g.Inspect && _ownTime < g.Inspect.Length - 0.5f) _ownTime = MathF.Max(_ownTime, g.Inspect.Length - 0.5f);
                if (_ownTime >= _own.Length) _own = null;
            }
            _reloading = reloading;
            Clip? clip = reloading ? f.ReloadEmpty ? g.Empty : g.Tactical : _own;
            float t = reloading ? f.ReloadTime : _ownTime;

            _sprint = Toward(_sprint, f.Sprinting && !reloading && f.Aim <= 0f && f.Cast <= 0f && !f.Grenade && _threw < 0f && !f.Sliding && _sinceShot > 0.12f ? 1f : 0f, dt / (f.Sprinting ? 0.30f : 0.17f));
            float sprint = Ease.Smooth(_sprint);

            // ---- base pose; the sights come up in an arc, the gun canted into the shoulder on its way
            Rigid at = Rigid.Lerp(g.Hip, g.Sights, sights);
            float arc = 4f * sights * hip, rising = _rising = Toward(_rising, f.Aim >= _aim ? 1f : -0.7f, dt / 0.04f);
            at *= new Rigid(0f, -0.0085f * arc * rising, 0.006f * arc, 1.4f * arc * rising, 0f, -5.5f * arc * rising);
            // The stock meets the shoulder: the sights arrive a hair low and settle at once.
            if (f.Aim >= 0.96f && _aim < 0.96f && _aim > 0f) _jolt.Hit(new Vector3(0.0004f, -0.0019f, 0.0030f), new Vector3(0.42f, 0.10f, -0.9f), 22f);
            if (f.Aim <= 0.04f && _aim > 0.04f) _jolt.Hit(new Vector3(0f, -0.0050f, -0.002f), new Vector3(0.9f, 0f, -1.2f), 15f);
            _aim = f.Aim;
            Rigid run = g.Sprint;
            // Half way into the sprint the gun is thrown over, not slid over.
            float swing = 4f * sprint * (1f - sprint) * (_throwing = Toward(_throwing, f.Sprinting ? 1f : -0.6f, dt / 0.05f));
            at = Rigid.Lerp(at, run, sprint) * new Rigid(0f, -0.014f * swing, 0f, 4f * swing, 0f, -5f * swing);

            // ---- a slide: the body drops and leans back, the gun lies over and comes in; then it rides
            if (f.Sliding != _slid)
            {
                _slid = f.Sliding;
                if (_slid) _jolt.Hit(new Vector3(-0.003f, -0.016f, -0.007f) * (0.35f + 0.65f * hip), new Vector3(2.6f, 0f, -3.2f) * (0.25f + 0.75f * hip), 13f);
                else _jolt.Hit(new Vector3(0.002f, -0.010f, 0.004f) * (0.35f + 0.65f * hip), new Vector3(1.8f, 0f, 2.0f) * (0.25f + 0.75f * hip), 12f);
            }
            _slide = Toward(_slide, f.Sliding ? 1f : 0f, dt / (f.Sliding ? 0.15f : 0.20f));
            float slide = Ease.Smooth(_slide) * (reloading ? 0.5f : 1f);
            at *= new Rigid(-0.026f * slide * hip, 0.010f * slide * hip, -0.030f * slide * hip, -2.5f * slide * hip, -4f * slide * hip, slide * (2.5f + 11.5f * hip));

            // ---- a throw: the shoulder that carries the gun drops back while the other arm goes up, then the body turns after the arm
            if (f.Grenade && !_armed) { _from = _was; _turned = _off > 0.35f ? 1f : 0f; _threw = -1f; _armed = true; }
            else if (!f.Grenade && _armed)
            {
                _armed = false;
                _from = _was;
                _turned = 0f;
                _kept = f.Kept;
                if (!_kept)
                {
                    _threw = 0f;
                    _jolt.Hit(new Vector3(0.007f, -0.010f, -0.015f) * (0.25f + 0.75f * hip), new Vector3(1.6f, -4.0f, 5.0f) * (0.2f + 0.8f * hip), 13f);
                }
            }
            if (_threw >= 0f) { _threw += dt; if (_threw >= Back) _threw = -1f; }
            _turned = MathF.Max(0f, _turned - dt / 0.08f);
            // Until the arm has swung through, the hand stays off; then it finds its way back to whatever it left.
            _off = Toward(_off, _armed || _threw >= 0f && _threw < Through ? 1f : 0f, dt / (_armed || _threw >= 0f && _threw < Through ? ArmUp : Back - Through));
            float off = Ease.Smooth(_off);
            at *= new Rigid(0.012f * off * hip, -0.014f * off * hip, -0.018f * off * hip, 1.5f * off * hip, -5f * off * hip, off * (-1.5f - 7f * hip));

            // on the ground no foot falls
            ViewFrame carried = f;
            if (f.Sliding) (carried.Speed, carried.Strafe) = (0f, 0f);
            at *= _carry.Step(in carried, dt, hip, sprint, g.Weight);

            // ---- shots: a blow straight back into the shoulder, the body giving way behind it, the bolt slamming home
            for (int i = 0; i < f.Shots; i++)
            {
                _shot++;
                float braced = Ease.Clamp01((0.22f - _sinceShot) / 0.10f);     // in a burst each blow moves it less, but shakes it more
                _sinceShot = 0f;
                _slammed = false;
                float wander = MathF.Sin(_shot * 2.4f) * 0.6f + MathF.Sin(_shot * 5.3f) * 0.4f, uneven = 0.92f + 0.16f * MathF.Abs(MathF.Sin(_shot * 1.7f));
                Vector3 move = Vector3.Lerp(g.KickMove, g.AimKickMove, sights) * uneven, turn = Vector3.Lerp(g.KickTurn, g.AimKickTurn, sights) * uneven;
                _kick.Hit(new Vector3(move.X * wander, move.Y, move.Z) * (1f - 0.30f * braced), new Vector3(turn.X * (1f - 0.1f * braced), turn.Y * wander * (1f + 0.5f * braced), turn.Z * wander * (1f + 0.5f * braced)), g.KickUp, g.KickBack);
                float give = 1f - 0.80f * braced;
                _heave.Hit(new Vector3(0.0008f * wander, -0.0016f, -0.0052f) * (g.Weight * (0.12f + 0.88f * hip) * give), new Vector3(-0.75f, 0.35f * wander, 0.7f * wander) * (g.Weight * (0.05f + 0.95f * hip) * (1f - 0.55f * braced)), 10f);
            }
            _kick.Step(dt, g.KickUp, g.KickBack);
            _heave.Step(dt, 10f, 0.55f);
            if (!_slammed && _sinceShot >= g.Cycle)
            {
                _slammed = true;
                if (!f.Dry) _snap.Hit(new Vector3(0f, -0.0003f, 0.0024f) * g.Weight, new Vector3(0.28f, 0f, -0.25f) * (g.Weight * (0.25f + 0.75f * hip)), 52f);
            }
            _snap.Step(dt, 52f, 0.35f);
            // It kicks about the shoulder behind the grip, not about the eye: turn round the grip, then move.
            Vector3 kicked = _kick.Turn + _heave.Turn + _snap.Turn;
            at = new Rigid(at.P + _kick.Move + _heave.Move + _snap.Move, at.Q) * new Rigid(Vector3.Zero, Rigid.Turn(kicked.X, kicked.Y, kicked.Z));

            // ---- the clip, and what is left of one that was cut short
            if (_lastClip != null && (clip != _lastClip || t < _lastTime || t > _lastTime + 0.2f) && _lastTime < _lastClip.Length - 0.05f)
            {
                _cut = 1f;
                _bentFrom = _bent;
                _leftFrom = _leftWas;
                _magazineFrom = _magazineWas;
            }
            else _cut = MathF.Max(0f, _cut - dt / LetGo);
            _lastClip = clip;
            _lastTime = t;
            float cut = Ease.Smooth(_cut);
            _bent = Rigid.Identity;
            if (clip != null)
            {
                foreach (Jolt j in clip.Jolts)
                {
                    if (j.Time > _seen && j.Time <= t) _jolt.Hit(j.Move, j.Turn, 21f);
                    float call = j.Time - j.Lead;
                    if (call > _seen && call <= t && j.Sound.Length > 0 && (reloading || _hurry < 3f)) Sounded?.Invoke(j.Sound);
                }
                Curve.At(clip.Gun, t, out Vector3 move, out Vector3 turn);
                _bent = new Rigid(move, Rigid.Turn(turn.X, turn.Y, turn.Z));
            }
            if (_cut > 0f) _bent = Rigid.Lerp(_bent, _bentFrom, cut);
            at *= _bent;
            _seen = clip != null ? t : -1f;
            _jolt.Step(dt, 21f, 0.42f);
            at *= new Rigid(_jolt.Move, Rigid.Turn(_jolt.Turn.X, _jolt.Turn.Y, _jolt.Turn.Z));

            // ---- going away: dips, then falls out of the picture under its own weight
            if (_away > 0f)
            {
                _away = MathF.Min(1f, _away + dt / g.LowerSeconds);
                at = Rigid.Lerp(at, g.Lowered, _away * _away * _away * (1.8f - 0.8f * _away)) * new Rigid(0f, 0.022f * MathF.Sin(MathF.PI * MathF.Min(1f, _away * 2.0f)) * (1f - _away), 0f, -5f * MathF.Sin(MathF.PI * MathF.Min(1f, _away * 2.0f)));
            }
            int doing = (reloading ? 1 : 0) | (f.Grenade ? 2 : 0) | (_threw >= 0f ? 4 : 0) | (f.Cast > 0f ? 8 : 0) | (f.Sliding ? 16 : 0) | (_turned > 0f ? 32 : 0) | (f.Sprinting ? 64 : 0) | (_threw >= Whip ? 128 : 0);
            bool changed = doing != _doing || clip != _doingClip;
            (_doing, _doingClip) = (doing, clip);
            at = _gunCarried.Step(in at, changed, dt);
            GunAt = at;

            // ---- moving parts
            float cycle = _sinceShot / g.Cycle, back = cycle < 0.36f ? Ease.Out(cycle / 0.36f) : cycle < 1f ? 1f - Ease.In((cycle - 0.36f) / 0.64f) : 0f;
            bool held = reloading ? f.ReloadEmpty && t < clip!.Home : f.Dry;
            if (held && cycle >= 0.36f) back = 1f;
            if (clip?.Action != null && !(held && t < clip.Action[0].Time)) back = MathF.Max(clip.Home >= 0f || t < clip.Action[clip.Action.Length - 1].Time ? 0f : back, Curve.At(clip.Action, t));
            else if (reloading && f.ReloadEmpty && t >= clip!.Home) back = 1f - Ease.In((t - clip.Home) / 0.035f);
            ActionAt = new Rigid(0f, 0f, -g.Travel * back);
            _trigger = Toward(_trigger, f.TriggerHeld && !reloading ? 1f : 0f, dt / 0.045f);
            TriggerAt = new Rigid(0f, 0f, -0.0025f * _trigger, g.TriggerPull * _trigger);
            HammerAt = new Rigid(0f, 0f, 0f, back > 0.02f ? -48f * MathF.Min(1f, back * 1.6f) : -20f * _trigger);

            // ---- the right hand: the finger lies along the receiver until it is needed
            bool needed = f.TriggerHeld || f.Shots > 0 || f.Aim > 0f || _sinceShot < 1.4f;
            _ready = Toward(_ready, needed && !reloading ? 1f : 0f, dt / (needed ? 0.09f : 0.35f));
            FingerPose rightFingers = g.Right.Fingers;
            float on = Ease.Smooth(_ready);
            rightFingers.Index = Vector3.Lerp(g.IndexOff, g.IndexOn, on) + new Vector3(1.5f, 8f, 6f) * _trigger;
            rightFingers.Spread.X = g.SpreadOff + (g.SpreadOn - g.SpreadOff) * on;
            // It squeezes a little with every blow and with every step of a run.
            float grip = Ease.Clamp01(-_kick.Move.Z * 26f);
            rightFingers.Middle += new Vector3(0f, 2.5f, 2f) * grip;
            rightFingers.Ring += new Vector3(0f, 2.5f, 2f) * grip;
            Rigid right = at * g.Right.At;

            // ---- magazine and left hand
            Rigid seat = at * new Rigid(MagazineSeat, Quaternion.Identity), magazine = seat, handle = at * new Rigid(ActionSeat, Quaternion.Identity) * ActionAt;
            Hold left = Resolve(new GrabKey(0f, Grab.Support), g, at, seat, handle);
            bool falling = clip?.Magazine != null && clip.Dropped >= 0f && t >= clip.Dropped && t < clip.Fresh;
            if (clip?.Magazine != null && t >= clip.Taken && t < clip.Seated)
            {
                magazine = Follow(clip.Magazine, g, seat, falling ? clip.Dropped : t);
                if (falling)
                {
                    // Let go: it keeps the speed the hand gave it and falls, turning over.
                    float fall = t - clip.Dropped;
                    Rigid before = Follow(clip.Magazine, g, seat, clip.Dropped - 0.02f);
                    Vector3 speed = (magazine.P - before.P) / 0.02f;
                    magazine = new Rigid(magazine.P + speed * fall + new Vector3(0f, -4.9f * fall * fall, 0f), magazine.Q * Rigid.Turn(-130f * fall, 0f, 70f * fall));
                }
            }
            Loaded = !f.Dry || reloading && t >= clip!.Fresh;
            if (clip?.Left != null) left = Follow(clip, g, at, magazine, handle, t);
            else
            {
                // Every few seconds the hand takes a fresh hold, little finger first.
                _breath += dt * hip;
                float re = (_breath % 7.3f) / 0.9f;
                if (re < 1.6f && _sprint <= 0f) left.Fingers = Loosen(left.Fingers, re);
            }
            Rigid fromGun = at.Inverse();
            if (_cut > 0f)
            {
                left = new Hold(Rigid.Lerp(left.At, at * _leftFrom.At, cut), FingerPose.Lerp(left.Fingers, _leftFrom.Fingers, cut));
                if (!falling) magazine = Rigid.Lerp(magazine, at * _magazineFrom, cut);
            }
            MagazineAt = magazine;
            _leftWas = new Hold(fromGun * left.At, left.Fingers);
            _magazineWas = falling ? _leftWas.At * g.OnMagazine.At.Inverse() : fromGun * magazine; // a dropped one stays dropped: the hand brings another
            if (f.Cast > 0f)
            {
                float c = Ease.Smooth(f.Cast);
                left = new Hold(Rigid.Lerp(left.At, GunPoses.Cast, c), FingerPose.Lerp(left.Fingers, GunPoses.Open, c));
            }

            // ---- the throw, over all of that
            bool carrying = clip?.Magazine != null && !falling && t >= clip.Taken && t < clip.Seated;
            // A magazine the hand was carrying goes back to the belt and comes up again with the hand.
            _belt = MathF.Min(off, _belt > 0f || carrying && off > 0f ? _belt + dt / 0.10f : 0f);
            if (_belt > 0f) MagazineAt = Rigid.Lerp(MagazineAt, GunPoses.Pouch, Ease.Smooth(_belt));
            if (_off > 0f)
            {
                Hold ready = new Hold(GunPoses.Cocked * new Rigid(0f, 0.0025f * MathF.Sin(_breath * 4f), 0f, _carry.Step01, 0f, 0f), OnGrenade.Fingers), there = ready;
                if (_threw >= 0f)
                {
                    // back a hair, then through: the wrist snaps over last
                    if (_threw < Whip) { float u = _threw / Whip; there.At = Rigid.Lerp(GunPoses.Cocked, GunPoses.LetGo, u * (0.55f + 0.45f * u)); }
                    else { float u = Ease.Out((_threw - Whip) / (Through - Whip) * 0.8f); there.At = Rigid.Lerp(GunPoses.LetGo, GunPoses.Thrown, u); there.At.P += new Vector3(0f, 0f, 0.050f * MathF.Sin(MathF.PI * u)); }
                    there.Fingers = FingerPose.Lerp(OnGrenade.Fingers, GunPoses.Open, Ease.Between(Whip - 0.018f, Whip + 0.02f, _threw));
                }
                else if (!_armed) there = _from;
                if (_turned > 0f)
                {
                    float k = Ease.Smooth(_turned);
                    if (_armed) there.At.P += new Vector3(-0.04f, -0.30f, -0.04f) * (4f * k * (1f - k));      // another one: down to the belt first
                    there = new Hold(Rigid.Lerp(there.At, _from.At, k), FingerPose.Lerp(there.Fingers, _from.Fingers, k));
                }
                left = new Hold(Rigid.Lerp(left.At, there.At, off), FingerPose.Lerp(left.Fingers, there.Fingers, off));
                // from the belt, not through the gun
                if (_armed && _turned <= 0f || !_armed && _threw < 0f) left.At.P += new Vector3(-0.05f, -0.21f, -0.03f) * (4f * off * (1f - off));
            }
            left.At = _handCarried.Step(in left.At, changed, dt);
            _was = left;
            if (falling || _fell) _magazineCarried = default;       // it is gone; the next one comes from the belt
            _fell = falling;
            MagazineAt = _magazineCarried.Step(MagazineAt, changed, dt);
            GrenadeAt = left.At * OnGrenade.At.Inverse();
            GrenadeShown = _off > 0f && (_armed && (GrenadeShown || _off >= 1f && _turned <= 0f || off > 0.2f && _turned < 0.7f && GrenadeAt.P.Y < -0.56f * GrenadeAt.P.Z) || _threw >= 0f && _threw < Whip && GrenadeShown || !_armed && _kept && GrenadeShown && off > 0.4f);

            // ---- arms: the elbows go part of the way with the hands and swing after them
            Rigid restRight = g.Hip * g.Right.At, restLeft = g.Hip * g.Left.At;
            Vector3 er = g.ElbowRight + (right.P - restRight.P) * new Vector3(0.55f, 0.62f, 0.80f), el = g.ElbowLeft + (left.At.P - restLeft.P) * new Vector3(0.50f, 0.60f, 0.72f);
            el = Vector3.Lerp(el, new Vector3(-0.26f, -0.40f, 0.06f), f.Cast);
            el = Vector3.Lerp(el, new Vector3(-0.27f, -0.50f, 0.26f), off);       // under the raised hand, so the wrist stays straight
            if (!_started) { _elbowRight.Move = er; _elbowLeft.Move = el; _started = true; }
            _elbowRight.Step(dt, 24f, 0.75f, er, Vector3.Zero);
            _elbowLeft.Step(dt, 24f, 0.75f, el, Vector3.Zero);
            Hands.Pose(RestRight, true, right, _elbowRight.Move, in rightFingers, ArmRight);
            Hands.Pose(RestLeft, false, left.At, _elbowLeft.Move, in left.Fingers, ArmLeft);
        }

        /// <summary>A small wave of letting go and closing again, <paramref name="t"/> from 0 to 1.6.</summary>
        static FingerPose Loosen(FingerPose f, float t)
        {
            static float Wave(float x) => x <= 0f || x >= 1f ? 0f : MathF.Sin(MathF.PI * Ease.Smooth(x));
            f.Little -= new Vector3(9f, 10f, 5f) * Wave(t);
            f.Ring -= new Vector3(8f, 9f, 5f) * Wave(t - 0.12f);
            f.Middle -= new Vector3(7f, 8f, 4f) * Wave(t - 0.26f);
            f.Index -= new Vector3(6f, 6f, 4f) * Wave(t - 0.40f);
            f.Thumb.W -= 8f * Wave(t - 0.30f);
            return f;
        }

        static Rigid Follow(MagazineKey[] k, GunPose g, in Rigid seat, float t)
        {
            int n = k.Length, i = 1;
            while (i < n && t >= k[i].Time) i++;
            if (i >= n) return Place(k[n - 1], seat);
            if (t <= k[0].Time) return Place(k[0], seat);
            int z = i > 1 ? i - 2 : 0, c = i + 1 < n ? i + 1 : n - 1;
            return Curve.Through(Place(k[z], seat), Place(k[i - 1], seat), Place(k[i], seat), Place(k[c], seat), k[z].Time, k[i - 1].Time, k[i].Time, k[c].Time, k[i - 1].Pass, k[i].Pass, i < 2, i + 1 >= n, t);
        }

        static Rigid Place(in MagazineKey k, in Rigid seat) => (k.AtPouch ? GunPoses.Pouch : seat) * k.Off;

        static Hold Follow(Clip clip, GunPose g, in Rigid gun, in Rigid magazine, in Rigid handle, float t)
        {
            GrabKey[] k = clip.Left!;
            int n = k.Length, i = 1;
            while (i < n && t >= k[i].Time) i++;
            if (i >= n) return Resolve(k[n - 1], g, gun, magazine, handle);
            if (t <= k[0].Time) return Resolve(k[0], g, gun, magazine, handle);
            Hold a = Resolve(k[i - 1], g, gun, magazine, handle), b = Resolve(k[i], g, gun, magazine, handle);
            // Between two holds on the same thing the hand is part of that thing.
            Rigid at;
            float u = (t - k[i - 1].Time) / (k[i].Time - k[i - 1].Time);
            int z = i > 1 ? i - 2 : 0, c = i + 1 < n ? i + 1 : n - 1;
            at = Curve.Through(Resolve(k[z], g, gun, magazine, handle).At, a.At, b.At, Resolve(k[c], g, gun, magazine, handle).At,
                k[z].Time, k[i - 1].Time, k[i].Time, k[c].Time, k[i - 1].Pass, k[i].Pass, i < 2, i + 1 >= n, t);
            // The fingers do not close together: the little finger leads, the thumb comes last.
            FingerPose f;
            f.Little = Vector3.Lerp(a.Fingers.Little, b.Fingers.Little, Ease.Smooth(u * 1.35f));
            f.Ring = Vector3.Lerp(a.Fingers.Ring, b.Fingers.Ring, Ease.Smooth(u * 1.25f));
            f.Middle = Vector3.Lerp(a.Fingers.Middle, b.Fingers.Middle, Ease.Smooth(u * 1.15f));
            f.Index = Vector3.Lerp(a.Fingers.Index, b.Fingers.Index, Ease.Smooth(u * 1.05f));
            f.Spread = Vector4.Lerp(a.Fingers.Spread, b.Fingers.Spread, Ease.Smooth(u));
            f.Thumb = Vector4.Lerp(a.Fingers.Thumb, b.Fingers.Thumb, Ease.Smooth(u));
            return new Hold(at, f);
        }

        static Hold Resolve(in GrabKey k, GunPose g, in Rigid gun, in Rigid magazine, in Rigid handle)
        {
            Hold h = k.To switch { Grab.Magazine or Grab.Pouch => g.OnMagazine, Grab.UnderMagazine => g.UnderMagazine, Grab.Handle => g.OnHandle, _ => g.Left };
            Rigid on = k.To switch { Grab.Magazine or Grab.UnderMagazine => magazine, Grab.Handle => handle, Grab.Pouch => GunPoses.Pouch, _ => gun };
            return new Hold(on * new Rigid(k.Off + h.At.P, h.At.Q), k.Open > 0f ? FingerPose.Lerp(h.Fingers, GunPoses.Open, k.Open) : h.Fingers);
        }

        internal static float Toward(float x, float to, float by) => MathF.Abs(to - x) <= by ? to : x + MathF.Sign(to - x) * by;
        internal static float Limit(float x, float most) => x > most ? most : x < -most ? -most : x;
    }
}
