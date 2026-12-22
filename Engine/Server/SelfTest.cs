using Sapien.Online;
using System;
using Sapien;
using Sapien.Abilities;
using Sapien.Net;
using System.Numerics;


namespace NetLab
{
    /// <summary>The traps that make a run look fine and be wrong. Run before believing any number.</summary>
    static class SelfTest
    {
        static int s_bad;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) s_bad++; }

        public static int Run()
        {
            var boxes = World.Build();
            // Collision answers must come from where the question is asked (transposed Jolt transforms give the origin's).
            var spot = NetLabMap.Spawn(boxes, new Vector3(100, 0, -90), 5f, 3); Solid.Hit((Vector3)spot + Vector3.UnitY * 3f, -Vector3.UnitY, out var h, 20f);
            Check(Math.Abs(h.Far - 3.05f) < .02f && h.Normal.Y > .99f, $"ray down hits the floor ({h.Far:F3} m)");
            Solid.Hit(new Vector3(150, 15, 100), Vector3.UnitX, out h, 60f);
            Check(Math.Abs(h.Far - 9f) < .02f && h.Normal.X < -.99f, $"ray hits the outer wall ({h.Far:F3} m)");
            int bi = Array.FindIndex(boxes, 5, b => b.Half.Y > 1.5f && b.Half.Z < .3f); var bx = boxes[bi]; var across = Maths.Look(bx.Yaw, 0);
            Solid.Hit((Vector3)bx.Centre - across * 1.2f, across, out h, 5f);
            Check(Vector3.Dot(h.Normal, across) < -.99f || h.Far < .9f, $"turned walls stand where the map says ({h.Far:F3} m)");

            // Same inputs, same result, to the bit; and a character that ran for a while stays inside the map.
            var l = PlayerSim.Loadout(); var one = PlayerSim.Fresh(NetLabMap.Spawn(boxes, default, 20f, 9), in l); var two = one; var rng = new System.Random(5); var log = new PlayerInput[3000];
            for (int i = 0; i < log.Length; i++) { ref var p = ref log[i]; p.SetMove(new Vector2((float)rng.NextDouble() * 2 - 1, 1)); p.SetYaw(i * 1.7f); p.Held = Buttons.Sprint | Buttons.AutoHop; if (rng.Next(20) == 0) p.Jump.Set(); if (rng.Next(60) == 0) p.Dash.Set(); if (rng.Next(30) == 0) p.Hotbar = 1u << rng.Next(8); }
            for (int i = 0; i < log.Length; i++) { var ev = new AbilityEvents(); PlayerSim.Step(ref one, log[i], in l, false, 1000 + i, ref ev); }
            for (int i = 0; i < log.Length; i++) { var ev = new AbilityEvents(); PlayerSim.Step(ref two, log[i], in l, false, 1000 + i, ref ev); }
            Check(OwnWire.Same(in one, in two) && OwnWire.Hash(in one) == OwnWire.Hash(in two), "replay is identical"); Check(one.Pos.Y > -.1f && Math.Abs(one.Pos.X) < 160 && Math.Abs(one.Pos.Z) < 160, $"stayed in the map {one.Pos}");

            // The wire gives back what went in.
            var buf = new byte[4096]; var w = new BitWriter(buf); OwnWire.Write(ref w, in one); int n = w.Finish(); var r = new BitReader(buf, 0, n); var back = default(Own); OwnWire.Read(ref r, ref back);
            Check(!r.Bad && OwnWire.Same(in one, in back), $"own state survives the wire ({n} bytes)");
            two.M.Velocity.X += 1e-4f; Check(!OwnWire.Same(in one, in two) && OwnWire.Hash(in one) != OwnWire.Hash(in two), "a hair's difference is noticed");
            bool same = true; for (int i = 0; i < 20000; i++) { int v = rng.Next(4) switch { 0 => rng.Next(-40, 40), 1 => rng.Next(-600, 600), 2 => rng.Next(-20000, 20000), _ => rng.Next(int.MinValue, int.MaxValue) }; w = new BitWriter(buf); w.Diff(v); w.U(5, 3); n = w.Finish(); r = new BitReader(buf, 0, n); same &= r.Diff() == v && r.U(3) == 5; } Check(same, "numbers survive the wire");
            var s = new int[16]; var b0 = new int[16]; var got = new int[16]; same = true; for (int i = 0; i < 5000; i++) { for (int k = 0; k < 16; k++) { b0[k] = rng.Next(-50000, 50000); s[k] = rng.Next(3) == 0 ? b0[k] + rng.Next(-90, 90) : b0[k]; } w = new BitWriter(buf); Pub.Write(ref w, s, b0); n = w.Finish(); r = new BitReader(buf, 0, n); Pub.Read(ref r, got, b0); same &= s.AsSpan().SequenceEqual(got); } Check(same, "characters survive the wire");

            var nav = new Nav(boxes); var c = new Vector3[32]; int m = nav.Path(NetLabMap.Spawn(boxes, new Vector3(-60, 0, -60), 5, 1), NetLabMap.Spawn(boxes, new Vector3(60, 0, 60), 5, 2), c); Check(m >= 2, $"creatures find a way across the map ({m} corners)");
            // The fast loops, the shared news, the batched packets and the look before a collision question change no byte of what
            // anybody is told, and neither does the number of threads.
            ulong Fight(bool fast, int threads)
            {
                Fast.Vector = fast && System.Runtime.Intrinsics.X86.Avx2.IsSupported; Boxes.Ask = fast; Boxes.Vector = Fast.Vector; Teller.Share = fast; bool batch = Post.Works; Post.Works &= fast; BigBench.Check = true;
                BigBench.Run(BigScene.Of("one", 300), threads, 1, 1.5, 1.5, 20, 0, 0, _ => { }); Post.Works = batch; return BigBench.Told;
            }
            ulong slow = Fight(false, 4), quick = Fight(true, 4), alone = Fight(true, 1);
            Check(slow == quick, "vector loops tell exactly what the plain ones do"); Check(quick == alone, "one thread tells exactly what four do");

            Console.WriteLine(s_bad == 0 ? "all good" : $"{s_bad} failed"); return s_bad;
        }
    }
}
