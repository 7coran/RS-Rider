using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using Sapien.Combat;
using Sapien.Net;
using Sapien.Player;
using Sapien.FirstPerson;
using NetLab;
using SDL;

namespace Sapien.Engine;

/// <summary>What the player wants this tick; a person's hands or a script fill it.</summary>
struct Wish { public Vector2 Move; public bool Jump, Dash, Sprint, Fire, FirePressed, Aim, Reload; }

/// <summary>
/// The slice one can play: walk round the nave with the game's own movement code, forty armoured fighters, a rifle. The rules run on our
/// own server (Engine/Server) in another process, reached over UDP; this side predicts itself, draws the others and sends its input.
/// </summary>
sealed class Game
{
    public const float Fov = 75, AimFov = 48, EyeHeight = 1.6f, Sensitivity = 0.12f, Near = 0.01f;
    const int Me = 0;
    static readonly Vector4 White = new(0.95f, 0.93f, 0.88f, 1), Dim = new(0.95f, 0.93f, 0.88f, 0.6f), Red = new(0.80f, 0.16f, 0.12f, 1), Gold = new(1, 0.78f, 0.42f, 1);

    readonly BotClient _client;
    readonly Socket _socket;
    readonly SocketAddress _server;
    readonly byte[] _in = new byte[2048];
    readonly Stopwatch _watch = Stopwatch.StartNew();
    double _hello = -1;

    readonly Characters _people;
    readonly HandsView _hands;
    readonly Hud _hud;
    public readonly Sounds Sounds;

    public float Yaw, Pitch;
    public Wish Wish;
    /// <summary>Called before each tick with its number, for a scripted player.</summary>
    public Action<int, Vector3>? Script;
    GunState _gun = GunRules.Fresh;
    readonly GunSpec _spec = GunRules.Spec(Sapien.Abilities.WeaponKind.Rifle);
    readonly Random _luck = new(7);
    int _tick, _shots;
    float _lastYaw, _lastPitch, _kickUp, _kickSide, _aim, _hurt, _hit;
    ulong _hits, _health = 500;
    public int Health => (int)_health;
    public int Seeing { get { int n = 0; foreach (var o in _others) if (o.Known) n++; return n; } }
    public int Rounds => GunRules.Rounds(_gun, _spec, 0);
    public long Fired, Landed;
    public bool Joined => _client.Joined;
    public long Corrections => _client.Corrections;
    public Vector3 Feet => _client.Self.Pos;
    public float Speed { get { var v = _client.Self.M.Velocity; return MathF.Sqrt(v.X * v.X + v.Z * v.Z); } }

    struct Trail { public Vector3 From, To; public double Born; public bool Stone, Ours; }
    readonly List<Trail> _trails = [];

    struct Other { public Vector3 At; public float Speed, Yaw; public int Shots; public bool Known; public double Seen, DeadSince; public int Clip; }
    readonly Other[] _others = new Other[NaveMap.Players];

    public double Now => _watch.Elapsed.TotalSeconds;

    public Game(Characters people, HandsView hands, Hud hud, string data, int port)
    {
        (_people, _hands, _hud) = (people, hands, hud);
        Sounds = new(Path.Combine(data, "firstperson"));
        hands.Rig.Sounded = name => Sounds.Play(name, 0.6f);
        hands.Rig.Take(Held.Rifle);
        NetLab.World.Build();
        _client = new BotClient(Me, NaveMap.Rules, null, null) { Hand = Think };
        _socket = NetLab.Net.Socket(0);
        _server = new IPEndPoint(IPAddress.Loopback, port).Serialize();
        for (int i = 0; i < people.Bodies.Length; i++) people.Bodies[i] = new() { At = Pose.Still, From = -1, Hidden = true };
    }

    // ---- the line and our own ticks

    /// <summary>Takes in what the server sent and runs every tick that is due.</summary>
    public void Serve()
    {
        double now = Now;
        if (!_client.Joined && now - _hello > 0.25) { _hello = now; Send(_client.Hello()); }
        while (_socket.Available > 0)
        {
            int n;
            try { n = _socket.Receive(_in); } catch (SocketException) { break; }
            if (n >= 8 && _in[0] == 2 && (_in[1] | _in[2] << 8) == Me) _client.Read(_in, n, now);
        }
        for (int i = 0; i < 8 && _client.Due(now); i++) Send(_client.Tick(now, false));
        ulong health = _client.Private(GamePlayer.HpAt) & 0xFFFF, hits = _client.Private(GamePlayer.HitsAt);
        if (health < _health) _hurt = MathF.Min(1, _hurt + (_health - health) / 80f);
        if (hits > _hits) { Landed += (long)(hits - _hits); _hit = 1; Sounds.Play(health == 0 ? "Kill" : "Hit", 0.8f); }
        (_health, _hits) = (health, hits);
    }

    void Send(int length) { try { _socket.SendTo(_client.Out.AsSpan(0, length), SocketFlags.None, _server); } catch (SocketException) { } }

    // one tick of input, as PlayerMotor.PredictionGatherInput fills it
    void Think(int tick, Vector3 feet, bool dead, ref PlayerInput input)
    {
        _tick = tick;
        Script?.Invoke(tick, feet);
        input = default;
        input.Held = Buttons.AutoHop;
        if (Wish.Sprint) input.Held |= Buttons.Sprint;
        if (Wish.Aim) input.Held |= Buttons.Aim;
        if (Wish.Fire) input.Held |= Buttons.Fire;
        input.SetMove(new(Wish.Move.X, Wish.Move.Y));
        input.SetYaw(Yaw); input.SetPitch(Pitch);
        input.SetAimOrigin(feet + Vector3.UnitY * EyeHeight);
        if (Wish.Jump) { input.Jump.Set(); input.Held |= Buttons.Jump; }
        if (Wish.Dash) input.Dash.Set();
        var pull = new GunInput { Held = Wish.Fire && !dead, Pressed = Wish.FirePressed && !dead, Reload = Wish.Reload, Aim = Wish.Aim, Shooter = true, Haste = 1 };
        bool shot = GunRules.Step(ref _gun, _spec, 0, in pull, tick);
        Wish.Jump = Wish.Dash = Wish.FirePressed = Wish.Reload = false;
        if (!shot) return;
        input.Fire.Set();
        _shots++; Fired++;
        Sounds.Play("RifleShot" + (1 + _luck.Next(5)));
        Sounds.Play("RifleTailIn" + (1 + _luck.Next(3)), 0.6f);
        Trace(feet + Vector3.UnitY * EyeHeight, Yaw, Pitch, out var end, out bool stone);
        _trails.Add(new() { To = end, Born = Now, Stone = stone, Ours = true });
        // the kick turns the view, so the next shot leaves a little higher
        _kickUp += _spec.KickUp; _kickSide += _spec.KickSide * (_luck.NextSingle() * 2 - 1);
    }

    void Trace(Vector3 from, float yaw, float pitch, out Vector3 end, out bool stone)
    {
        var d = Ahead(yaw, pitch);
        stone = Solid.Hit(from, d, out var h, 60);
        float far = stone ? h.Far : 60;
        for (int i = 1; i < _others.Length; i++)
        {
            if (!_others[i].Known || _others[i].DeadSince > 0) continue;
            var c = _others[i].At + Vector3.UnitY * 1.0f - from;
            float along = Vector3.Dot(c, d);
            var off = c - d * along;
            if (along > 0 && along < far && MathF.Abs(off.Y) < 0.95f && off.X * off.X + off.Z * off.Z < 0.1f) { far = along; stone = false; }
        }
        end = from + d * far;
    }

    static Vector3 Ahead(float yaw, float pitch)
    {
        float y = yaw * MathF.PI / 180, p = pitch * MathF.PI / 180;
        return new(MathF.Sin(y) * MathF.Cos(p), -MathF.Sin(p), MathF.Cos(y) * MathF.Cos(p));
    }

    static bool Clear(Vector3 a, Vector3 b) { var d = b - a; float l = d.Length(); return l < 0.1f || !Solid.Hit(a, d / l, l - 0.05f); }

    // ---- one picture

    public Eye Frame(float dt, Renderer renderer, string corner)
    {
        double now = Now;
        ref readonly var self = ref _client.Self;
        bool dead = _health == 0;
        // the kick arrives fast and is let go slowly
        float part = 1 - MathF.Exp(-dt * 30);
        Pitch = Math.Clamp(Pitch - _kickUp * part, -85, 85); Yaw += _kickSide * part;
        _kickUp -= _kickUp * part; _kickSide -= _kickSide * part;
        bool reloading = _gun.ReloadEnd != 0 && _tick < _gun.ReloadEnd;
        _aim = Math.Clamp(_aim + (Wish.Aim && !reloading && !dead ? dt : -dt) * 60 / _spec.AimTicks, 0, 1);
        var feet = _client.Feet(now);
        var eye = Renderer.Camera(feet + Vector3.UnitY * (dead ? 0.35f : EyeHeight), Ahead(Yaw, Pitch), Fov + (AimFov - Fov) * Ease.Smooth(_aim), Near, (float)now);

        Vector3 v = self.M.Velocity;
        float run = NetLab.PlayerSim.Motor.runSpeed, length = _gun.EmptyReload ? _spec.EmptyReloadTicks : _spec.ReloadTicks;
        var view = new ViewFrame
        {
            Dt = dt, Aim = Ease.Smooth(_aim), LookYaw = MathF.IEEERemainder(Yaw - _lastYaw, 360), LookPitch = Pitch - _lastPitch, Strafe = Vector3.Dot(v with { Y = 0 }, eye.Right) / run, Speed = new Vector2(v.X, v.Z).Length() / run,
            VerticalSpeed = v.Y, Grounded = self.M.Grounded, Sprinting = self.M.Sprinting && Speed > 1, Shots = _shots, TriggerHeld = Wish.Fire, Dry = Rounds == 0,
            ReloadTime = reloading ? (length - (_gun.ReloadEnd - _tick)) / 60f : -1, ReloadEmpty = _gun.EmptyReload,
        };
        (_lastYaw, _lastPitch) = (Yaw, Pitch);
        if (dead) _hands.Rig.PutAway(); else if (_hands.Rig.Holding == Held.Nothing) _hands.Rig.Take(Held.Rifle);
        _shots = 0;

        _hud.Into = renderer.Quads;
        renderer.Lamps.RemoveRange(NaveLamps, renderer.Lamps.Count - NaveLamps);
        _hands.Step(in view, default, in eye, renderer);
        Others(dt, now, eye, renderer);
        Trails(now, eye, renderer);
        _people.Bodies[Me] = new() { At = Pose.Yaw(Yaw + 180, feet), Clip = Speed > 6 ? _people["run"] : Speed > 1 ? _people["walk"] : _people["idle"], From = -1, Time = (float)now, OnlyShadow = true, Hidden = dead };
        _people.Update();
        Flat(dt, eye, dead, reloading, corner);
        return eye;
    }

    const int NaveLamps = Scene.Bays * 2;

    void Others(float dt, double now, Eye eye, Renderer renderer)
    {
        for (int i = 1; i < _others.Length; i++)
        {
            ref var o = ref _others[i];
            ref var body = ref _people.Bodies[i];
            if (!_client.Seen(i, now, out var where, out var s)) { o.Known = false; body.Hidden = true; continue; }
            var at = where;
            int flags = s[Pub.Flags], health = s[Pub.Hp], shots = s[Pub.Shots];
            float yaw = s[Pub.Yaw] * (360f / 512), pitch = s[Pub.Pitch] / 0.7f;
            bool dead = (flags & 32) != 0;
            if (!o.Known || (at - o.At).LengthSquared() > 9) o = new() { At = at, Yaw = yaw, Shots = shots, Known = true, Clip = -1, DeadSince = dead ? now - 9 : 0 };
            float speed = new Vector2(at.X - o.At.X, at.Z - o.At.Z).Length() / MathF.Max(dt, 1e-4f);
            o.Speed += (speed - o.Speed) * (1 - MathF.Exp(-dt * 12));
            o.Yaw += MathF.IEEERemainder(yaw - o.Yaw, 360) * (1 - MathF.Exp(-dt * 18));
            o.At = at;
            if (dead && o.DeadSince == 0) o.DeadSince = now; else if (!dead) o.DeadSince = 0;

            int clip = dead ? _people["death"] : (flags & 1) == 0 ? _people["jump"] : o.Speed > 7.5f ? _people["sprint"] : o.Speed > 3 ? _people["run"] : o.Speed > 0.6f ? _people["walk"] : _people["idle"];
            if (o.Clip < 0) { body = new() { Clip = clip, From = -1, Fade = 1, Time = clip == _people["death"] ? 9 : i * 0.37f }; o.Clip = clip; }
            else if (clip != o.Clip) { (body.From, body.FromTime, body.Fade) = (body.Clip, body.Time, 0); (body.Clip, body.Time) = (clip, _people.Clips[clip].Loop && _people.Clips[body.From].Loop ? body.Time : 0); o.Clip = clip; }
            body.Hidden = false;
            body.At = Pose.Yaw(o.Yaw + 180, at);
            // legs keep up with the ground: each clip was made for one speed
            float pace = clip == _people["run"] ? Math.Clamp(o.Speed / 5.5f, 0.6f, 1.6f) : clip == _people["sprint"] ? Math.Clamp(o.Speed / 8.5f, 0.7f, 1.5f) : clip == _people["walk"] ? Math.Clamp(o.Speed / 1.6f, 0.6f, 1.8f) : 1;
            body.Time += dt * pace; body.FromTime += dt; body.Fade = MathF.Min(1, body.Fade + dt / 0.15f);

            if (shots != o.Shots)
            {
                o.Shots = shots;
                var from = at + Vector3.UnitY * 1.35f + Ahead(yaw, pitch) * 0.6f;
                Trace(at + Vector3.UnitY * EyeHeight, yaw, pitch, out var end, out bool stone);
                if (Clear(eye.At, from) || Clear(eye.At, end)) _trails.Add(new() { From = from, To = end, Born = now, Stone = stone });
                float far = (from - eye.At).Length();
                if (far < 40) Sounds.Play("RifleShot" + (1 + _luck.Next(5)), 0.5f / (1 + far * 0.2f));
            }
            var head = at + Vector3.UnitY * 2.15f;
            if (!dead && Hud.Find(eye, head, out var p, out float deep) && deep < 30 && Clear(eye.At, head))
            {
                float wide = Math.Clamp(700 / deep, 26, 90), tall = Math.Clamp(60 / deep, 4, 7);
                bool friend = i / 5 == Me / 5;
                _hud.Box(p.X - wide / 2 - 1, p.Y - 1, wide + 2, tall + 2, new(0, 0, 0, 0.55f));
                _hud.Box(p.X - wide / 2, p.Y, wide * Math.Clamp(health / 500f, 0, 1), tall, friend ? new(0.35f, 0.72f, 0.42f, 0.9f) : Red with { W = 0.9f });
                if (deep < 14) _hud.Text(friend ? $"Ally {i}" : $"Fighter {i}", p.X, p.Y - 26, 20, friend ? new(0.7f, 0.95f, 0.72f, 0.9f) : White with { W = 0.85f }, 0.5f);
            }
        }
    }

    void Trails(double now, Eye eye, Renderer renderer)
    {
        for (int i = _trails.Count - 1; i >= 0; i--)
        {
            var t = _trails[i];
            float age = (float)(now - t.Born);
            if (age > 0.35f) { _trails.RemoveAt(i); continue; }
            var from = t.Ours && age < 0.05f ? _hands.Muzzle : t.From;
            if (t.Ours && t.From == default) { t.From = _hands.Muzzle; _trails[i] = t; from = t.From; }
            float whole = (t.To - from).Length(), head = MathF.Min(whole, 0.6f + age * 240), tail = MathF.Max(0, head - 7);
            if (tail < whole - 0.05f && age < 0.3f)
            {
                var way = (t.To - from) / MathF.Max(whole, 0.01f);
                _hud.Streak(eye, from + way * tail, from + way * head, 0.03f, new(1, 0.84f, 0.55f, 0.85f));
            }
            if (head >= whole && Hud.Find(eye, t.To, out var p, out float deep) && (t.Ours || Clear(eye.At, t.To)))
            {
                float puff = Math.Clamp(age / 0.35f, 0, 1), r = (t.Stone ? 0.10f + 0.28f * puff : 0.07f + 0.1f * puff) * eye.Fy * Renderer.Height / 2 / deep;
                _hud.Glow(p, r, t.Stone ? new(0.72f, 0.67f, 0.58f, 0.75f * (1 - puff)) : new(0.95f, 0.30f, 0.12f, 0.8f * (1 - puff)));
            }
            if (!t.Ours && age < 0.05f)
            {
                if (Hud.Find(eye, t.From, out p, out deep) && Clear(eye.At, t.From)) _hud.Glow(p, 0.32f * eye.Fy * Renderer.Height / 2 / deep, new(1, 0.80f, 0.45f, 0.95f));
                if (renderer.Lamps.Count < 40) renderer.Lamps.Add(new() { At = t.From, Range = 6, Colour = new Vector3(1, 0.48f, 0.15f) * 3, Closest = 0.5f });
            }
        }
    }

    void Flat(float dt, Eye eye, bool dead, bool reloading, string corner)
    {
        float W = Renderer.Width, H = Renderer.Height;
        _hurt = MathF.Max(0, _hurt - dt * 1.6f); _hit = MathF.Max(0, _hit - dt * 5);
        if (_hurt > 0 && !dead)
            foreach (var (x, y) in new[] { (0f, 0.5f), (1f, 0.5f), (0.5f, 0f), (0.5f, 1f) }) _hud.Glow(new(x * W, y * H), 620, new(0.65f, 0.05f, 0.03f, 0.32f * _hurt));
        if (dead) { _hud.Box(0, 0, W, H, new(0.05f, 0, 0, 0.45f)); _hud.Text("You are down", W / 2, 440, 84, White, 0.5f); _hud.Text("Back on your feet in a moment", W / 2, 540, 34, Dim, 0.5f); }
        else
        {
            if (_aim < 0.9f)
            {
                float gap = 6 + GunRules.Spread(in _gun, _spec, _tick, true) * 5 + Speed * 0.6f;
                var c = White with { W = 0.9f * (1 - _aim) };
                foreach (var (x, y) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    float x0 = W / 2 + x * gap, y0 = H / 2 + y * gap, w = x != 0 ? 10 : 2, h = y != 0 ? 10 : 2;
                    _hud.Box(x0 - (x < 0 ? w : x == 0 ? 1 : 0), y0 - (y < 0 ? h : y == 0 ? 1 : 0), w, h, c);
                }
            }
            if (_hit > 0)
                foreach (var (x, y) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) }) _hud.Line(new(W / 2 + x * 9, H / 2 + y * 9), new(W / 2 + x * 20, H / 2 + y * 20), 4, 4, White with { W = _hit });
        }
        // health on the left, rounds on the right
        float part = Math.Clamp(_health / 500f, 0, 1);
        _hud.Text("Health", 80, H - 146, 26, Dim);
        _hud.Box(80, H - 106, 384, 24, new(0, 0, 0, 0.55f));
        _hud.Box(82, H - 104, 380 * part, 20, part > 0.35f ? new(0.78f, 0.20f, 0.15f, 0.95f) : new(0.95f, 0.36f, 0.12f, 1));
        _hud.Text($"{_health}", 480, H - 122, 48, White);
        _hud.Text(reloading ? "Reloading" : $"{Rounds}", W - 150, H - (reloading ? 116 : 146), reloading ? 40 : 80, Rounds > 6 || reloading ? White : Gold, 1);
        if (!reloading) _hud.Text($"/ {_spec.Magazine}", W - 138, H - 108, 36, Dim);
        _hud.Text(corner, W - 40, 28, 28, Dim, 1);
        if (!_client.Joined) _hud.Text("Joining the server", W / 2, 300, 44, White, 0.5f);
    }

    /// <summary>The chest of the nearest living fighter of another party in plain sight.</summary>
    public Vector3? Nearest(Vector3 feet)
    {
        Vector3? best = null;
        float near = 40 * 40;
        for (int i = 5; i < _others.Length; i++)
        {
            if (!_client.Seen(i, Now, out var where, out var s) || (s[Pub.Flags] & 32) != 0) continue;
            var at = where + Vector3.UnitY * 1.1f;
            float d = (at - feet).LengthSquared();
            if (d < near && Clear(feet + Vector3.UnitY * EyeHeight, at)) { near = d; best = at; }
        }
        return best;
    }

    // ---- a person's hands

    public void Read(Window w)
    {
        float slow = 1 - 0.36f * _aim;
        Yaw += w.LookX * Sensitivity * slow; Pitch = Math.Clamp(Pitch + w.LookY * Sensitivity * slow, -85, 85);
        float Axis(SDL_Scancode more, SDL_Scancode less) => (w.Down.Contains(more) ? 1 : 0) - (w.Down.Contains(less) ? 1 : 0);
        Wish.Move = new(Axis(SDL_Scancode.SDL_SCANCODE_D, SDL_Scancode.SDL_SCANCODE_A), Axis(SDL_Scancode.SDL_SCANCODE_W, SDL_Scancode.SDL_SCANCODE_S));
        Wish.Sprint = w.Down.Contains(SDL_Scancode.SDL_SCANCODE_LSHIFT);
        Wish.Jump |= w.Pressed.Contains(SDL_Scancode.SDL_SCANCODE_SPACE) || w.Down.Contains(SDL_Scancode.SDL_SCANCODE_SPACE);
        Wish.Dash |= w.Pressed.Contains(SDL_Scancode.SDL_SCANCODE_LCTRL);
        Wish.Reload |= w.Pressed.Contains(SDL_Scancode.SDL_SCANCODE_R);
        Wish.Fire = w.Fire; Wish.FirePressed |= w.FirePressed; Wish.Aim = w.Aim;
        if (w.Pressed.Contains(SDL_Scancode.SDL_SCANCODE_M)) Sounds.Switch();
    }
}
