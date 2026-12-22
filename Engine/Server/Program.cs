using System;
using System.IO;

namespace NetLab
{
    static class Program
    {
        static string s_out;
        static int Main(string[] a)
        {
            string Get(string n, string d) { int i = Array.IndexOf(a, "-" + n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : d; }
            int I(string n, int d) => int.Parse(Get(n, d.ToString())); double D(string n, double d) => double.Parse(Get(n, d.ToString()));
            string mode = a.Length > 0 ? a[0] : "help"; s_out = Get("out", null); if (s_out != null) Directory.CreateDirectory(s_out);
            int one = int.TryParse(Get("players", "200"), out int some) ? some : 200;
            var scene = Get("scene", "zone") == "crowd" ? NetLabScene.Crowd(one) : NetLabScene.Zone(one); scene.Creatures = I("creatures", scene.Creatures);
            int port = I("port", 7990), seconds = (int)D("seconds", 60), warm = (int)D("warm", 12);
            switch (mode)
            {
                case "server": Say("server", new Server(scene, port, I("threads", 1), s_out).Run(seconds, warm)); return 0;
                case "clients": int first = I("first", 0); Say("clients" + first, Clients.Run(scene, first, I("count", scene.Players), port, seconds, warm, D("delay", 0), D("jitter", 0), D("loss", 0), s_out)); return 0;
                case "line": Say("line", Relay.Run(I("listen", 7991), port, D("delay", 0), D("jitter", 0), D("loss", 0), seconds, warm)); return 0;
                case "analyze": Say("result", Analyze.Run(s_out, scene.Players)); return 0;
                case "big":
                    BigClient.Late = I("late", 1) != 0; BigClient.Believe = I("believe", 1) != 0; BigClient.Spare = (float)D("spare", 1.1); Fast.Vector &= I("vector", 1) != 0; Boxes.Ask = I("ask", 1) != 0; Boxes.Vector &= I("vector", 1) != 0; Post.Works &= I("batch", 1) != 0; Teller.Share = I("share", 1) != 0; BigBench.Check = I("check", 0) != 0; BigBench.Film = Get("film", null); BigClient.Keep = (float)D("keep", .85); BigClient.Extra = (float)D("extra", 4); FarBody.AirPull = (float)D("air", 120); FarBody.GroundPull = (float)D("ground", 60);
                    foreach (var x in Get("scene", "world").Split(',')) foreach (var n in Get("players", "200").Split(',')) foreach (var t in Get("threads", "4").Split(','))
                    { var big = BigScene.Of(x, int.Parse(n)); if (Get("creatures", null) != null) big.Creatures = I("creatures", 0); Say($"big_{x}_{n}_{t}", BigBench.Run(big, int.Parse(t), I("whole", 40), D("seconds", 10), D("warm", 6), D("delay", 25), D("jitter", 4), D("loss", 1), t => { t.MayWiden = I("wide", 1) != 0; t.ByLook = I("look", 1) != 0; })); }
                    return 0;
                case "mesh":
                {
                    var m = BigScene.Of(Get("scene", "border"), I("players", 200)); if (Get("creatures", null) != null) m.Creatures = I("creatures", 0); m.Flying = D("flying", .4);
                    var plan = new MeshBench.Plan { Fronts = I("fronts", 1), Whole = I("whole", 40), Seed = I("seed", 1), Seconds = D("seconds", 10), Warm = D("warm", 4), Delay = D("delay", 25), Jitter = D("jitter", 4), Loss = D("loss", 1), LateShare = D("late", 0), Strip = (float)D("strip", 80), Moving = I("moving", 0) != 0, March = I("march", 0) != 0, Trade = I("trade", 1) != 0, KillAt = D("kill", -1), KillStage = I("stage", 0), Pause = I("pause", 0) != 0 };
                    MeshCell.Careless = I("careless", 0) != 0; Say("mesh", MeshBench.Run(m, plan)); return 0;
                }
                case "loops": Loops.Run(a[1]); return 0;
                case "selftest": return SelfTest.Run();
                default: Console.WriteLine("modes: server, clients, line, analyze, selftest (see README.md; run.sh does a whole run)"); return 1;
            }
        }
        static void Say(string name, string line) { Console.WriteLine(line); if (s_out != null) File.WriteAllText(Path.Combine(s_out, name + ".json"), line + "\n"); }
    }
}
