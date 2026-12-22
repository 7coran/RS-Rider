using System;
using System.Collections.Generic;
using Sapien;
using Sapien.Combat;
using Sapien.Loot;
using Sapien.Net;
using System.Numerics;


namespace NetLab
{
    /// <summary>Where a big crowd is and what it does. Four in ten fly, up to 60 m/s; the rest fight on foot in groups of twenty.</summary>
    sealed class BigScene
    {
        public string Name; public int Players, Creatures; public float Half, AreaX, AreaZ, Roam = 28f; public bool One, Peace; public double Flying = 0.4;
        public static BigScene Of(string name, int players, int creatures = -1) => name switch
        {
            "world" => new() { Name = name, Players = players, Creatures = creatures < 0 ? Math.Min(1500, players) : creatures, Half = 2080f, AreaX = 1900f, AreaZ = 1900f },
            "city" => new() { Name = name, Players = players, Creatures = creatures < 0 ? players / 10 : creatures, Half = 800f, AreaX = 600f, AreaZ = 450f, Roam = 40f },
            // Everybody lives on the border: ten places along it, so people walk, jump, fight and fly across all the time
            "border" => new() { Name = name, Players = players, Creatures = creatures < 0 ? 300 : creatures, Half = 480f, AreaX = 150f, AreaZ = 150f },
            "one" => new() { Name = name, Players = players, Creatures = creatures < 0 ? 100 : creatures, Half = 480f, AreaX = 100f, AreaZ = 100f, Roam = 40f, One = true },
            // A crowd in town: half stand about, some walk, some spam skills all the time, one in ten flies; nobody gets hurt
            "hub" => new() { Name = name, Players = players, Creatures = 0, Half = 480f, AreaX = 100f, AreaZ = 100f, Roam = 60f, One = true, Peace = true, Flying = 0.1 },
            _ => throw new ArgumentException(name),
        };
        public INetLabBot Bot(int id) => Flies(id) ? new FlyBot(id, this) : Peace ? new TownBot(id, Roam) : new NetLabBot(id, Place(id), Roam);
        /// <summary>Whole parties of five fly together.</summary>
        public bool Flies(int player) => (player / 5 * 7 % 10) < Flying * 10;
        public Vector3 Place(int e)
        {
            if (One) return default; if (Name == "border") return new Vector3(0f, 0f, -135f + (e < Players ? e / 5 : e - Players) % 10 * 30f);
            uint s = (uint)((e < Players ? e / 20 : (e - Players) % Math.Max(1, Players / 20)) + 1) * 2654435761u | 1u; NetLabMap.Next(ref s); NetLabMap.Next(ref s);
            return new Vector3(NetLabMap.Range(ref s, -AreaX, AreaX), 0f, NetLabMap.Range(ref s, -AreaZ, AreaZ));
        }
    }

    /// <summary>The 320 m test zone laid side by side until the world is big enough.</summary>
    static class BigMap
    {
        const float Tile = 320f; static NetLabBox[] s_tile;
        public static NetLabBox[] TileBoxes { get { if (s_tile == null) { var b = NetLabMap.Build(); s_tile = b; } return s_tile; } }
        static float Mid(float v) => MathF.Round(v / Tile) * Tile;
        public static void Build(float half)
        {
            int n = (int)MathF.Round((half * 2 / Tile - 1) / 2); var solid = new Solid((2 * n + 1) * (2 * n + 1) * 601 + 16);
            for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++) for (int i = 0; i < TileBoxes.Length; i++)
            {
                if (i >= 1 && i <= 4) continue; var b = TileBoxes[i]; solid.Box((Vector3)b.Centre + new Vector3(x * Tile, 0, z * Tile), b.Half, Solid.Turned(b.Pitch, b.Yaw));
            }
            solid.Finish();
        }
        public static Vector3 Spot(Vector3 around, float radius, uint seed) { var o = new Vector3(Mid(around.X), 0f, Mid(around.Z)); return NetLabMap.Spawn(TileBoxes, around - o, radius, seed) + o; }

        /// <summary>Paths inside one tile, one searcher per thread.</summary>
        public sealed class Paths : INetLabNav
        {
            readonly Nav[] _n;
            public Paths(int threads) { var b = new List<NetLabBox>(TileBoxes); b.RemoveRange(1, 4); _n = new Nav[threads]; _n[0] = new Nav(b.ToArray()); for (int i = 1; i < threads; i++) _n[i] = new Nav(_n[0]); }
            public int Path(Vector3 a, Vector3 b, Vector3[] c)
            {
                var o = new Vector3(Mid(a.X), 0f, Mid(a.Z)); a -= o; b -= o; b.X = Maths.Clamp(b.X, -158f, 158f); b.Z = Maths.Clamp(b.Z, -158f, 158f);
                int n = _n[NetLabGame.Worker].Path(a, b, c); for (int i = 0; i < n; i++) c[i] += o; return n;
            }
        }
    }

    /// <summary>A scripted flyer: crosses the whole area at speed, dives at whom it meets, shoots, climbs away.</summary>
    sealed class FlyBot : INetLabBot
    {
        readonly BigScene _s; uint _r; Vector3 _goal; int _until, _target = -1, _targetUntil, _nextFire; float _yaw, _pitch;
        public int Target => _target; public Vector3 Centre; public void Follow(Vector3 home) => Centre = home;
        public FlyBot(int id, BigScene s) { _s = s; _r = (uint)(id + 77) * 2654435761u | 1u; }
        float Range(float a, float b) => NetLabMap.Range(ref _r, a, b);
        static float Turn(float d) => d - 360f * MathF.Floor((d + 180f) / 360f);
        public void Think(int tick, Vector3 feet, bool dead, INetLabView view, ref PlayerInput input)
        {
            input = default; Vector3 eye = feet + new Vector3(0f, 1.6f, 0f);
            if (tick >= _until || Vector3.Distance(_goal, feet) < 25f) { _goal = new Vector3(Range(-_s.AreaX, _s.AreaX), _s.One ? Range(6f, 60f) : Range(15f, 160f), Range(-_s.AreaZ, _s.AreaZ)) + new Vector3(Centre.X, 0f, Centre.Z); _until = tick + (int)Range(300f, 3000f); }
            if (tick >= _targetUntil && !_s.Peace) { _target = Range(0f, 1f) < 0.5f ? view.Nearest(eye, 45f, out _) : -1; _targetUntil = tick + (int)Range(60f, 200f); }
            Vector3 to = _goal - eye; bool fight = false;
            if (_target >= 0) { if (view.TryGet(_target, out var chest) && Vector3.Distance(chest, eye) < 58f) { to = chest - eye; fight = true; } else _target = -1; }
            float wy = Maths.ToDegrees * (MathF.Atan2(to.X, to.Z)), wp = -Maths.ToDegrees * (MathF.Atan2(to.Y, (new Vector2(to.X, to.Z)).Length()));
            _yaw += Math.Clamp(Turn(wy - _yaw) * .5f, -9f, 9f) + Range(-.3f, .3f); _yaw = _yaw - 360f * MathF.Floor(_yaw / 360f); _pitch = Math.Clamp(_pitch + Math.Clamp((wp - _pitch) * .5f, -7f, 7f) + Range(-.2f, .2f), -34f, 70f);
            input.SetMove(new Vector2(fight ? Range(-1f, 1f) : 0f, fight && (to).Length() < 12f ? -1f : 1f)); input.SetYaw(_yaw); input.SetPitch(_pitch); input.SetAimOrigin(eye);
            if (!fight) input.Held |= Buttons.Sprint;
            if (!dead && fight && tick >= _nextFire && Math.Abs(Turn(wy - _yaw)) + Math.Abs(wp - _pitch) < 3f) { input.Fire.Set(); input.Held |= Buttons.Fire; _nextFire = tick + NetLabBot.FireEveryTicks; }
            if (!dead && view.LootInReach(feet, out byte seq)) { input.EditIndex = LootEdit.Index(LootOp.TakeAll); input.EditValue = LootEdit.Value(0, 0, seq); }
        }
    }

    /// <summary>
    /// Somebody in a busy town. Of ten: five stand about, turn their head and now and then hop or show off a skill; three walk
    /// from place to place; two run, jump and dash about and press every skill as fast as they can.
    /// </summary>
    sealed class TownBot : INetLabBot
    {
        readonly int _kind; readonly float _roam; uint _r; Vector3 _goal; int _until, _show, _turnAt; float _yaw, _want; bool _placed;
        public int Target => -1; public void Follow(Vector3 home) { }
        public TownBot(int id, float roam) { _roam = roam; _r = (uint)(id + 991) * 2654435761u | 1u; int k = (int)((uint)id * 2654435761u >> 8) % 10; _kind = k < 5 ? 0 : k < 8 ? 1 : 2; _yaw = _want = Range(0f, 360f); }
        float Range(float a, float b) => NetLabMap.Range(ref _r, a, b);
        bool OneIn(int n) => NetLabMap.Next(ref _r) % (uint)n == 0;
        static float Turn(float d) => d - 360f * MathF.Floor((d + 180f) / 360f);
        public void Think(int tick, Vector3 feet, bool dead, INetLabView view, ref PlayerInput input)
        {
            input = default; if (!_placed) { _goal = feet; _placed = true; }
            if (_kind > 0 && (tick >= _until || Vector3.Distance(new Vector3(_goal.X, feet.Y, _goal.Z), feet) < 2f)) { float a = Range(0f, 6.2831853f), r = _roam * MathF.Sqrt(Range(0f, 1f)); _goal = new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r); _until = tick + (int)(_kind == 1 ? Range(400f, 1500f) : Range(60f, 300f)); }
            if (_kind == 0) { if (tick >= _turnAt) { _want = _yaw + Range(-70f, 70f); _turnAt = tick + (int)Range(60f, 500f); } }
            else _want = Maths.ToDegrees * (MathF.Atan2(_goal.X - feet.X, _goal.Z - feet.Z));
            _yaw += Math.Clamp(Turn(_want - _yaw) * .2f, -8f, 8f); _yaw -= 360f * MathF.Floor(_yaw / 360f); input.SetYaw(_yaw); input.SetPitch(5f); input.SetAimOrigin(feet + new Vector3(0f, 1.6f, 0f));
            if (_kind > 0) input.SetMove(new Vector2(0f, 1f)); if (_kind == 2) { input.Held |= Buttons.Sprint | Buttons.AutoHop; if (OneIn(60)) input.Jump.Set(); if (OneIn(150)) input.Dash.Set(); } else if (OneIn(500)) input.Jump.Set();
            if (tick >= _show) { input.Hotbar = 1u << (int)(NetLabMap.Next(ref _r) % 8u); _show = tick + (int)(_kind == 2 ? Range(8f, 25f) : Range(400f, 2000f)); }
        }
    }
}
