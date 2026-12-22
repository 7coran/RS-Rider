using System.Diagnostics;
using System.Net;
using System.Numerics;
using Sapien.Abilities;
using Sapien.City;
using Sapien.Courses;
using Sapien.Engine;
using Sapien.Loot;
using Sapien.Online;
using Sapien.Player;
using Sapien.Sound;
using Sapien.World;

namespace Sapien.Game;

/// <summary>Starts the game: level, bodies, picture, sound and a host in this program, then runs it in a window or by a script without one.</summary>
static class GameRun
{
    static bool s_bare;
    /// <param name="window">None: a script plays, a sixtieth of a second a step, and only the asked-for moments are drawn.</param>
    public static int Play(Gpu gpu, string data, Window? window, Action<string, byte[]> save, string[] args)
    {
        string? Option(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var clock = Stopwatch.StartNew();
        string named = Path.Combine(data, "levels", Option("-level") ?? "Vespergate");
        using var level = new Level(named + ".level");
        var there = level.Arranged(int.TryParse(Option("-arrangement"), out int asks) ? asks : 1);
        using var late = args.Contains("-late") ? new Late() : null;
        var warm = Warm.Start("Sapien.Bake", "Sapien.Trials", "Sapien.Tests");
        using var solids = new LevelSolids(level, chosen: there);
        solids.LoadAll();
        Console.WriteLine($"Collision {clock.Elapsed.TotalSeconds:0.0} s");

        // an extraction dungeon lies under the city; server and player each have their own doors in it
        using var dungeon = DungeonPlace.Find(data, level, solids);
        using var below = dungeon == null ? null : new TwoGrounds(solids, dungeon);
        using var belowServer = dungeon == null || args.Contains("-join") || args.Contains("-signin") || args.Contains("-meet") ? null : new TwoGrounds(solids, dungeon);
        ISolids world = below != null ? below : solids;
        // finished models where the level has been baked, its collision in greys where it has not
        string packs = Option("-packs") ?? Path.Combine(data, "packs"), dressed = "levels/" + (Option("-level") ?? "Vespergate").ToLowerInvariant();
        bool finished = !args.Contains("-grey") && File.Exists(Path.Combine(packs, dressed + ".pack")), under = args.Contains("-under");
        // so with the dungeon under it, whether the city is finished or not
        const string halls = "levels/undercroft";
        if (!finished && window != null) Core.Log.Warn($"No {dressed}.pack in {packs}: the city shows its collision shapes. Sapien bake CONTENT {packs}");
        bool stone = dungeon != null && !args.Contains("-grey") && File.Exists(Path.Combine(packs, halls + ".pack"));
        // the slice's painted street stands whole; everything else is a level round the camera or its collision in greys
        var painted = HighStreet.Is(Option("-level")) && !args.Contains("-grey") ? HighStreet.Look(data, Option("-look")) : null;
        var scene = painted != null ? HighStreet.Open(data, painted) : finished && (dungeon == null || stone) ? Scene.Empty(Path.Combine(data, "maps")) : Scene.Grey(finished ? null : level, Path.Combine(data, "maps"), stone ? null : dungeon?.Level, DungeonPlace.Origin);
        if (finished && (dungeon == null || stone)) scene.Close();
        if (under) scene.Below = Scene.Underground;
        uint Tone(float r, float g, float b) => scene.Material(Scene.Plain, Scene.Srgb(r, g, b), Scene.None, Scene.None, 0.3f, Scene.None);
        var tones = (Tone(0.12f, 0.12f, 0.13f), Tone(0.85f, 0.83f, 0.8f), Tone(0.3f, 0.2f, 0.12f), Tone(0.9f, 0.5f, 0.2f));
        var (planks, sails, trim) = (Tone(0.42f, 0.36f, 0.33f), Tone(0.45f, 0.42f, 0.38f), Tone(0.55f, 0.52f, 0.47f));
        uint[] rarities = [Tone(0.84f, 0.83f, 0.8f), Tone(0.25f, 0.84f, 0.17f), Tone(0.16f, 0.53f, 0.91f), Tone(0.69f, 0.32f, 0.95f), Tone(1f, 0.54f, 0.12f)];
        // the first bodies are for whoever plays and fights, the others for the city's people
        string lives = Path.Combine(data, "levels", (Option("-level") ?? "Vespergate") + ".life.bytes");
        var town = Option("-townspeople") != "0" && File.Exists(lives) ? new CityLife(CityData.Read(lives)) : null;
        int guests = int.TryParse(Option("-most"), out int most) ? most : 256;
        int townspeople = town == null ? 0 : int.TryParse(Option("-townspeople"), out int asked) ? asked : 400;
        var street = FoeStreet.PlanOf(data, Option("-level") ?? "Vespergate");
        bool creatures = (dungeon != null || street != null) && FoeBodies.Packed(packs);
        bool giants = !args.Contains("-raid") && EventBodies.Packed(packs);
        bool four = dungeon != null && Givers.Packed(packs);
        // their places among the drawn characters, in this order: players, townspeople, creatures, those before the dungeon, the giant, boatmen and beasts (who count from the end)
        int beasts = town == null ? 0 : TownBoats.Crew + TownBeasts.Most, ahead = guests + townspeople + (creatures ? FoeBodies.Most : 0), large = ahead + (four ? Givers.Most : 0);
        var people = new People(scene, new(Motion.Clips.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "people.clips")))), large + (giants ? EventBodies.Most : 0) + beasts);
        if (town != null) TownBeasts.Load(people, packs);
        // characters are chosen before the game, unless whoever started it said which
        bool entrance = args.Contains("-entrance") || window != null && !new[] { "-place", "-name", "-race", "-sliders", "-class", "-gunner", "-summoner", "-meet", "-raid" }.Any(args.Contains);
        // one race is this player's wish for a new character; whoever is kept, and others on a server, have their own
        bool own = window != null || new[] { "-keep", "-join", "-signin" }.Any(o => Option(o) != null);
        using var looks = new Looks(gpu, scene, people, data, packs, own && Option("-race") is { } wish && wish != "knight" && !wish.Contains(',') ? null : Option("-race"), Option("-wear") ?? (painted != null ? HighStreet.Worn : null));
        var foes = creatures ? FoeBodies.Load(people, packs, guests + townspeople) : null;
        var raiders = args.Contains("-raid") ? null : new Raiders(people, packs);      // a scripted run below meets none
        var giant = giants ? EventBodies.Load(people, packs, large) : null;
        var givers = four ? Givers.Load(people, dungeon!.Layout, packs, ahead) : null;
        people.Ready(tones.Item1, packs);
        givers?.Dress();
        foes?.Dress();
        giant?.Dress();
        if (giant != null) giant.Ground = at => solids.Ray(at, -Vector3.UnitY, 30f, out var floor) ? floor.Point.Y : null;
        // last of all bones: everybody else's come first, and nothing without bones that moves (the boxes) may come before
        // a look has its own gloves; its rifle pictures do not fit the model of the rifle that is held now
        bool gloved = File.Exists(Path.Combine(data, "firstperson", "Case.bytes"));
        if (gloved && !scene.Has("firstperson/Arm_col")) { gloved = false; Console.WriteLine("No hands in first person: their pictures (maps/firstperson) are not there"); }
        var hands = gloved ? new HandsView(scene, Path.Combine(data, "firstperson"), painted == null ? null : name => !name.StartsWith("Arm") ? "firstperson/" + name : painted.Kind.Pick(Path.Combine(data, "maps"), name, "firstperson/" + name)) : null;
        var boxes = new Boxes(scene, town == null ? 1600 : 2400) { Models = new(scene, packs, town == null ? 300 : 1500) };
        var rubble = dungeon == null ? null : new Rubble(scene);
        var bundles = new Bundles(scene);
        var props = new SkillProps(scene, hands?.Ball());
        var hud = new Hud(Path.Combine(data, "letters.bin"));
        Console.WriteLine($"Scene {clock.Elapsed.TotalSeconds:0.0} s: {scene.Objects.Count} objects, {scene.Triangles.Count / 3} triangles");
        string look = Path.Combine(AppContext.BaseDirectory, "look");
        // for pictures to design on: the world alone
        s_bare = Option("-hud") == "none";
        var stage = new Interface.Stage(look, (Option("-hud") ?? (HighStreet.Is(level.Head.Name) ? "bare" : "")) switch { "steel" => "Steel", "bare" => "Bare", "line" => "Line", _ => "" });
        Interface.Art.Open(stage, look);
        List<Engine.Stream.Part> drawn = [];
        if (finished) drawn.Add(new(dressed, default, there, LevelFile.Loose));
        int quay = dungeon != null && File.Exists(Path.Combine(packs, Givers.Quay + ".pack")) ? drawn.Count : -1;
        if (quay >= 0) drawn.Add(new(Givers.Quay, More: Givers.Wanted(dungeon!.Layout)));
        if (stone) drawn.Add(new(halls, DungeonPlace.Origin, Changes: true, More: DungeonModels.Wanted(dungeon!)));
        using var stream = drawn.Count > 0 ? new Engine.Stream(gpu, scene, packs, drawn, 1536L << 20) : null;
        scene.Stream = stream;
        if (quay >= 0) givers?.Stand(stream!, quay);
        var flats = new Flats(gpu, stage, 1);
        var renderer = new Renderer(gpu, scene, 1, hud.Sheet) { Over = flats };
        bool fine = (args.Contains("-fine") || painted != null && window != null && !args.Contains("-plain")) && gpu.Rays;       // the street that gets finished first is played in the light it is judged in
        if (fine) { renderer.UseFine(); if (Option("-mood") is { } mood) renderer.Fine!.Mood = renderer.Fine.Own.With(mood); }
        if (painted != null) renderer.Show(painted);
        var map = new MapPainter(gpu, stage, flats, Renderer.Width, Renderer.Height, 1);

        string sounds = Path.Combine(data, "sound");
        // -silent-sound wins over -sound: it is for computers where nothing may be heard
        bool silent = args.Contains("-silent-sound"), film = window == null && !args.Contains("-run-only");
        if (silent && !Directory.Exists(sounds)) Console.WriteLine("Sound: no folder " + sounds);
        using GameSounds? sound = (silent || args.Contains("-sound")) && Directory.Exists(sounds) ? new(sounds, world, level, town?.Data, dungeon != null, street != null, silent || !film && window == null ? SoundTo.Nobody : film ? SoundTo.File : SoundTo.Loudspeakers) : null;

        if (sound != null) Interface.Touch.Sound = s => sound.Engine.Own(s.ToString());
        var (at, yaw) = Arrival(level, solids, Option("-at") ?? (args.Contains("-raid") ? "The Undercroft" : null));
        if (HighStreet.Is(level.Head.Name) && Option("-at") == null) yaw = level.Head.Spawns[0].Yaw;
        if (float.TryParse(Option("-facing"), System.Globalization.CultureInfo.InvariantCulture, out float facing)) yaw = facing;
        Script.Errands = args.Contains("-errand");
        Script.Boxes = args.Contains("-strongbox"); Script.Errands |= Script.Boxes;
        Script.Shoots = args.Contains("-shooting-run");
        bool gunner = args.Contains("-gunner");
        var kit = StartingKit.Of(gunner ? SkillClass.Gunner : args.Contains("-summoner") ? SkillClass.Summoner : Enum.TryParse(Option("-class"), true, out SkillClass c) ? c : SkillClass.Archer);
        if (HighStreet.Is(level.Head.Name) && gunner) kit = HighStreet.Kit(kit);
        if (Option("-weapon") is { } with && Enum.TryParse(with, true, out WeaponKind held)) kit.Loadout.SetWeapons(0, held, WeaponKind.Unarmed);
        // skills by number onto the first keys, and passives, for trying them out
        if (Option("-skills") is { } wanted)
        {
            int key = 1, passive = 0;
            foreach (ushort id in wanted.Split(',').Select(ushort.Parse))
                if (SkillCatalog.TryGet(id, out var info) && info.Kind == AbilityKind.Passive) kit.Loadout.SetPassive(passive++, id); else kit.Loadout.SetSlot(key++, id);
        }
        ulong.TryParse(Option("-seed"), out Realm.Seed);
        int.TryParse(Option("-gift"), out Realm.Gift);
        int.TryParse(Option("-lag"), out int lag);
        var rules = Twists.TwistCatalog.Parse(Option("-rules") ?? "", Twists.TwistCatalog.World);
        // -yard: as in a window, for pictures
        PracticeGround.Choose(level, solids, args, args.Contains("-meet") || window == null && !new[] { "-join", "-signin", "-yard" }.Any(args.Contains));
        var rails = PracticeGround.Rails(solids, at, yaw);

        // on whose server: one far away, one in this program with somebody else on it, or one for this player alone
        ILink line;
        OwnNews first;
        Action<double>? meanwhile = null;
        Meeting? meeting = null;
        LocalHost? scare = null;
        var who = new Who(args, window != null);
        if (entrance && !args.Contains("-meet") && who.Folder != null)
        {
            // choose or make a character first, in the same world that is loaded already
            warm.Wait();
            byte? place;
            using (var lobby = new Lobby(who, Option("-join"), Option("-level") ?? "Vespergate"))
            {
                var (stand, behind) = Entrance.Stand(world, at, yaw, -Vector3.Normalize(new(StreetCrowd.SunWay[0], StreetCrowd.SunWay[1], StreetCrowd.SunWay[2])));
                var hall = new Entrance(people, looks, lobby, world, stand, behind, Environment.TickCount);
                var before = new Way { Sun = !under, Corners = true, Mesh = !args.Contains("-nomesh"), KeepSun = true, Interface = true, Lamps = true, Effects = true };
                stage.Frame(0f, (int)Renderer.Width, (int)Renderer.Height);
                renderer.Load(hall.Frame(0f, default, stage.Size), before, 60);
                Console.WriteLine($"Entrance {clock.Elapsed.TotalSeconds:0.0} s, {gpu.Used >> 20} MB on the card");
                var choosing = new EntranceScreens(stage, hall);
                place = window != null ? EntranceRun.Loop(window, renderer, hall, choosing, stage, before) : EntranceRun.Script(renderer, hall, choosing, stage, before, Option("-entrance") ?? "", save);
                choosing.Close();
            }
            people.Hide(0);
            if (place == null) return 0;
            stage.Frame(0f, (int)Renderer.Width, (int)Renderer.Height);
            who.Choose(place.Value);
        }
        // only now, or its bars would lie under the screens of the entrance
        var screens = new PlayScreens(stage);
        Action<string> told = _ => { };
        if (Option("-join") is not null || who.SignsIn)
        {
            var net = new NetLink(Knock(who, Option("-join"), world, PracticeGround.Scene(solids, rails)), () => clock.Elapsed.TotalSeconds, last => On(who, last, world), () => Knock(who, Option("-join"), world, PracticeGround.Scene(solids, rails)));
            (line, first) = (net, net.Join(() => Thread.Sleep(1)));
        }
        else if (args.Contains("-meet"))
        {
            meeting = new Meeting(solids, at, yaw, lag / 60.0 / 2, rules, dungeon, args.Contains("-raid"), args.Contains("-trade"));
            var net = new NetLink(new Link(meeting.Open(), meeting.Door, world, GameServer.Ticket(gunner)) { Scene = PracticeGround.Scene(solids, rails) }, () => meeting.Now);
            (line, first) = (net, net.Join(() => meeting.Step(1 / 120.0)));
            meanwhile = meeting.Step;
        }
        else
        {
            // this player's own world, kept on their computer
            string at_ = Option("-level") ?? "Vespergate";
            var roster = who.Folder == null ? null : new Accounts.Roster(new Accounts.LocalStore(Who.World(Path.Combine(who.Folder, "own")).file), "", null, true, at_) { Log = Console.Error.WriteLine, WhereIs = b => Around(level, b.Feet, level.Head.Name) };
            var host = new LocalHost(belowServer != null ? belowServer : solids, at, yaw, in kit, rules, (lag + 1) / 2, lag / 2, float.TryParse(Option("-hour"), System.Globalization.CultureInfo.InvariantCulture, out float hour) ? City.CityClock.Tick(hour < City.CityClock.FirstHour + 0.1f ? 1 : 0, hour) : 600,
                roster, roster == null ? null : Who.Load(roster, who.Guest(0)), at_, dungeon);
            host.Realm.Open(level);
            if (street != null)
            {
                var place = host.Realm.Settle(street);
                // some to fight with, ahead of the player, for trying them out
                if (Option("-foes") is { } come)
                {
                    var kinds = come.Split(',').Select(Enum.Parse<Zone.MobKind>).ToArray();
                    place.Ready = s => { var ahead = Realm.On(solids, at, yaw, 0f, 25f); s.Ground.Come(kinds, ahead, ahead, 30f, yaw + 180f, float.TryParse(Option("-tough"), out float times) ? times : 1f); };
                }
            }
            if (HighStreet.Is(at_) && Option("-foes") == null && host.Realm.Street is { } fighting) _ = new HighStreetFight(host.Realm, fighting) { Say = words => told(words), AtOnce = args.Contains("-prize") };
            // the whole fight in one go, for looking at its end
            if (args.Contains("-unhurt")) host.Player.Untouchable = true;
            if (args.Contains("-stroll")) scare = host;
            if (args.Contains("-company")) host.Accompany();
            if (Option("-expedition") is { } down) host.Realm.Explore(host.Player, int.TryParse(down, out int way0) ? way0 : 1);
            if (window != null && !HighStreet.Is(at_) || Option("-events") != null) host.Realm.Hold(level, host.StartTick + (int.TryParse(Option("-events"), out int soon) ? soon : 90) * 60, args.Contains("-event-here"), args.Contains("-giant"), args.Contains("-thief") ? "Chase" : Option("-event-kind"));
            host.Realm.Races.NameOf = p => Around(level, p);
            if (Option("-races") is { } file || window != null && (file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sapien", level.Head.Name + ".races.json")) != null) host.Keep(new(file, host.Realm.Races));
            first = host.First;
            host.Figure = roster == null ? who.Chosen : host.Realm.Roster!.Of(host.Player)!.Save.Figure;
            // the host's word on where this player stands comes with its first tick
            host.Send(host.StartTick, default);
            host.Poll();
            for (int t = host.StartTick; !host.Own(out _) && t < host.StartTick + 64; t++) { host.Send(t, default); host.Poll(); }
            line = host;
        }
        using var closing = line;
        using var closingToo = meeting;
        var view = new GameView(world, line, people, looks, boxes, new OwnItems(Realm.Around(solids, at, yaw).Open(level), rarities, tones.Item3), tones, hud, screens, sound, rails, town, guests, townspeople) { Deep = dungeon == null ? null : new(dungeon, below!, scene, rarities, tones, rubble!, bundles) { Givers = givers, Finished = finished, Models = stone ? new(dungeon, stream!, drawn.Count - 1) : null }, Foes = new(tones, world) { Bodies = foes }, Bundles = bundles, Props = props, Raiders = raiders, Giants = giant, Unseen = HighStreet.Is(level.Head.Name) ? HighStreetPlan.Unseen : null, Outside = painted is { } sky && sky.SunColour.Length() < 3f ? 0.35f : 1f };
        view.Trails = new(level.Head.Name);
        view.Gallery = new(level.Head.Name);
        told = view.Rules.Say;
        view.Rules.Quiet = stage.Skin is "Bare" or "Line";
        view.Scenery = TownScenery.Of(view.Town, solids, level.Head.Water, boxes, (planks, sails, trim), tones.Item1, tones.Item2, people, looks, packs);
        view.Into = renderer;
        if (hands != null) view.Own = new(hands, sound);
        view.Controls.Shooter = args.Contains("-shooter");
        var choices = new OwnChoices(window);
        // for pictures: as with a controller in hand, LB held
        if (args.Contains("-pad")) { Interface.KeyNames.Use(true); screens.ShowReach = 1; }
        if (args.Contains("-lessons")) (choices.Now.Hints, choices.Now.Learnt) = (true, 0);
        choices.Serve(view, sound?.Engine);
        using var kept = choices;
        screens.Join(view, choices, world, map, Interface.MapChart.Read(look, Option("-level") ?? "Vespergate"), dungeon == null ? null : Interface.MapChart.Read(look, "Undercroft"), () => { if (window != null) window.Closed = true; });
        screens.Windows.Company.Plots = Realm.Plots(level);
        view.Join(in first);
        screens.Rehearse();
        // on a server the keys are its own to give: ask for them as the skill book does
        if (args.Contains("-meet") && Option("-skills") is { } keyed)
        {
            int key = 0, passive = 0;
            foreach (ushort id in keyed.Split(',').Select(ushort.Parse))
                if (SkillCatalog.TryGet(id, out var info) && info.Kind == AbilityKind.Passive) screens.Windows.Book.SetPassive(passive++, id); else screens.Windows.Book.SetSlot(++key, id);
        }
        if (Option("-open") is { } window0) screens.Windows.Open(window0);
        if (args.Contains("-trade")) view.Trade.Script = new(view.Trade.Ask, 2, 0, false);
        view.Rules.Open = args.Contains("-rule-list");
        view.Races.Scripted = args.Contains("-racer");
        int.TryParse(Option("-moving"), out Moving);
        if (args.Contains("-orders")) screens.Windows.Open("board");
        warm.Wait();
        Console.WriteLine($"Ready {clock.Elapsed.TotalSeconds:0.0} s");

        var way = new Way { Sun = !under, Corners = true, Mesh = !args.Contains("-nomesh"), KeepSun = true, Interface = !args.Contains("-no-interface"), Lamps = true, Effects = true };
        if (fine) way = way with { Fine = true, HalfCorners = true, Parts = uint.TryParse(Option("-parts"), out uint parts) ? parts : painted != null ? Fine.Play & ~Fine.Glass : Fine.Play };
        if (painted != null) way = way with { Style = true, HalfCorners = true };
        if (window != null || args.Contains("-run-only"))
        {
            var from = at + Vector3.UnitY * 1.7f;
            bool all = renderer.Load(Renderer.Camera(from, Maths.Look(yaw, 0f), 60, 0.1f, 0), way, 60);
            Console.WriteLine($"{(all ? "Loaded" : "Not all loaded")} {clock.Elapsed.TotalSeconds:0.0} s");
        }
        // What loading left behind is cleaned up now, unseen; the first cleaning in play would otherwise go through all of it while the game stands still.
        // Whole cleanings later on go on beside the game (ConcurrentGarbageCollection).
        long heap = GC.GetTotalMemory(false);
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
        Console.WriteLine($"Memory of the program {GC.GetTotalMemory(false) >> 20} MB, before cleaning {heap >> 20}");
        if (window == null && args.Contains("-run-only"))
            return Measure(renderer, view, way, Path.Combine(args.Length > 1 ? args[1] : ".", "game.csv"), int.TryParse(Option("-rounds"), out int rounds) ? rounds : 1, int.TryParse(Option("-rest"), out int rest) ? rest : 0,
                float.TryParse(Option("-seconds"), System.Globalization.CultureInfo.InvariantCulture, out float seconds) ? seconds : 40f, gunner, meanwhile, args.Contains("-raid") && view.Deep != null ? new RaidRuns.Diver(view.Deep, args.Contains("-meek")) : null, late);
        if (window == null && args.Contains("-answers")) return Answers.Play(view, meanwhile);
        if (Option("-press") is { } presses) Script.Presses = [.. presses.Split(',').Select(p => p.Split('@')).Select(p => (int.Parse(p[0]), double.Parse(p[1])))];
        if (window == null && args.Contains("-raid") && int.TryParse(Option("-runs"), out int many)) return RaidRuns.Play(view, many, args.Contains("-meek"));
        if (window == null && args.Contains("-raid"))
        {
            int came = RaidScript.Play(renderer, view, way, Lit, save, float.TryParse(Option("-seconds"), System.Globalization.CultureInfo.InvariantCulture, out float longest) ? longest : 300f, int.TryParse(Option("-pictures"), out int pictures) ? pictures : 8, args.Contains("-meek"), Option("-show")?.Split(',') ?? [], silent || sound == null ? null : new(sound.Engine, 1 / 120f), args.Length > 1 ? args[1] : ".", meanwhile);
            if (meeting?.Report is { } mate) Console.WriteLine(mate);
            return came;
        }
        s_whenToll = Option("-when") == "toll";
        if (window == null && Option("-do") is { } errands) return ErrandRun.Play(renderer, view, level, eye => Lit(renderer, view, way), errands, save, meanwhile, line is NetLink && meeting == null);
        double Seconds(string option, double none) => double.TryParse(Option(option), System.Globalization.CultureInfo.InvariantCulture, out double given) ? given : none;
        if (window == null && Option("-play") is { } play) return PlayFilm.Play(renderer, view, eye => Lit(renderer, view, way), play, silent ? null : sound?.Engine, args.Length > 1 ? args[1] : ".", (int)Seconds("-fps", 60), Seconds("-from", 0), Seconds("-to", 1e9), meanwhile);
        return window != null ? Loop(window, renderer, view, way, meanwhile) : Scripted(renderer, view, way, save, silent ? null : sound?.Engine, args.Length > 1 ? args[1] : ".", gunner, (Option("-moments") ?? "1,3,5,7,9").Split(',').Select(double.Parse).ToArray(), meanwhile, line is NetLink && meeting == null, meeting != null, scare);
    }

    /// <summary>The line to the server somebody joins: at an address, or where the sign-in service sends them.</summary>
    public static Link Knock(Who who, string? address, ISolids solids, Twists.MoveScene rails)
    {
        if (who.SignsIn)
        {
            var (door, ticket) = who.SignIn();
            return new Link(new UdpWire(), door.Serialize(), solids, Always(who.With(ticket))) { Scene = rails };
        }
        return new Link(new UdpWire(), Address(address!).Serialize(), solids, name => who.Guest(name)) { Scene = rails };
    }

    public static IPEndPoint Address(string text)
    {
        if (!IPEndPoint.TryParse(text, out var server)) throw new ArgumentException("-join wants an address like 127.0.0.1:7777");
        if (server.Port == 0) server.Port = GameServer.Port;
        return server;
    }

    static Func<ulong, Papers> Always(Papers papers) => _ => papers;

    /// <summary>The line to the server that this one names.</summary>
    public static Link On(Who who, Link last, ISolids solids) => new(new UdpWire(), last.GoTo!.Serialize(), solids, Always(who.With(last.Pass))) { Scene = last.Scene };

    /// <summary>What people call the place somebody stands at.</summary>
    public static string Around(Level level, Vector3 at, string none = "Race")
    {
        string name = none; float near = 200f * 200f;
        foreach (var p in level.Head.Places) if (Vector3.DistanceSquared(p.At, at) is var d && d < near) (name, near) = (p.Name, d);
        return name;
    }

    /// <summary>A named place, looking along the most open way from there.</summary>
    public static (Vector3 at, float yaw) Arrival(Level level, ISolids solids, string? name)
    {
        var place = level.Place(name ?? "Great Market");
        var at = place?.At ?? level.Head.Spawns[0].At;
        // or a spot in metres, "x,z"
        if (name?.Split(',') is [var x, var z] && float.TryParse(x, System.Globalization.CultureInfo.InvariantCulture, out float east) && float.TryParse(z, System.Globalization.CultureInfo.InvariantCulture, out float north)
            && solids.Ray(new(east, 300f, north), -Vector3.UnitY, 400f, out var ground)) at = ground.Point;
        // or "x,z,height" for what is not the topmost: under a bridge, on a boat's deck
        if (name?.Split(',') is [var x2, var z2, var y2] && float.TryParse(x2, System.Globalization.CultureInfo.InvariantCulture, out float e2) && float.TryParse(z2, System.Globalization.CultureInfo.InvariantCulture, out float n2) && float.TryParse(y2, System.Globalization.CultureInfo.InvariantCulture, out float h2)) at = new(e2, h2, n2);
        float yaw = place?.Yaw ?? level.Head.Spawns[0].Yaw;
        // look along the most open way
        for (float best = 0, a = 0; a < 360; a += 15)
        {
            float far = 80f, low = 80f;
            foreach (float off in new[] { -10f, 0f, 10f }) { far = solids.Ray(at + Vector3.UnitY * 1.7f, Maths.Look(a + off, 0f), 80f, out var wall) ? wall.Far : 80f; low = MathF.Min(low, far); }
            if (low > best) (best, yaw) = (low, a);
        }
        return (at, yaw);
    }

    static Way? s_below;
    /// <summary>What is switched on in this picture: under the ground there are lamps and no sun.</summary>
    static Way Lit(Renderer renderer, GameView view, Way way)
    {
        return view.Deep is { Below: true } or { InDepths: true } ? s_below ??= way with { Sun = false, KeepSun = false, Lamps = true, Under = true } : way;
    }

    static int Loop(Window window, Renderer renderer, GameView view, Way way, Action<double>? meanwhile)
    {
        window.OwnEscape = true;
        var watch = Stopwatch.StartNew();
        double before = 0, second = 0;
        int frames = 0;
        using var plugged = new Pad();
        var pad = view.Screens.Pad = new OwnPad(plugged);
        while (true)
        {
            renderer.Ready();
            // before mouse and keys are read, so that what is drawn is as fresh as can be
            if (view.Screens.Windows.Choices.Limit is > 0 and var limit) window.Rest(before + 1.0 / limit - watch.Elapsed.TotalSeconds);
            window.Read();
            if (window.Closed) break;
            pad.Read(window, view, (float)Math.Min(watch.Elapsed.TotalSeconds - before, 0.1));
            view.Screens.Windows.Read(window);
            view.Controls.Read(window);
            view.Rules.Read(window, view.Me.Kit.Twists);
            view.Races.Read(window);
            double now = watch.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(now - before, 0.1);
            before = now;
            meanwhile?.Invoke(dt);
            renderer.Quads.Clear();
            { var eye = view.Frame(dt, renderer.Quads); renderer.Draw(eye, Lit(renderer, view, way), window); }
            frames++;
            if (now - second > 0.5) { view.Corner = $"{frames / (now - second):0} FPS"; (second, frames) = (now, 0); }
        }
        renderer.Finish();
        return 0;
    }

    /// <summary>Plays the script over and over in real time without a window and writes the frame rate, like the other scenes of the standard set (Trials/Street.cs).</summary>
    static int Measure(Renderer renderer, GameView view, Way way, string file, int rounds, int rest, float seconds, bool gunner, Action<double>? meanwhile, RaidRuns.Diver? diver = null, Late? late = null)
    {
        const float Warm = 3f;
        string row = diver == null ? "playing" : "dungeon";
        if (!File.Exists(file)) File.WriteAllText(file, "row,round,frames,fps,fps_1pct_low,processor_fps,card_fps,rules_fps," + string.Join(",", Renderer.Steps.Select(s => s.Replace(' ', '_') + "_us")) + "\n");
        var frames = new List<double>(200000);
        var steps = new double[Renderer.Steps.Length];
        var longest = new PriorityQueue<string, double>();      // the longest frames, and what fell into them
        for (int round = 1; round <= rounds; round++)
        {
            Thread.Sleep(rest * 1000);
            if (diver != null) { var from = diver.GoDown(view, meanwhile); if (!renderer.Load(from, Lit(renderer, view, way), 60)) Console.WriteLine("Not all of the dungeon is loaded"); }
            frames.Clear();
            Array.Clear(steps);
            longest.Clear();
            GC.Collect();
            int cleaned = GC.CollectionCount(0), timed = 0, cleanings = cleaned;
            long given = GC.GetAllocatedBytesForCurrentThread(), all = GC.GetTotalAllocatedBytes(true);
            TimeSpan paused = GC.GetTotalPauseDuration();
            double stopped = paused.TotalMilliseconds, compiled = 0;
            string last = "";
            double own = 0, rules = 0, card = 0, slowest = 0;
            renderer.Cut();
            var since = DateTime.UtcNow;
            long begin = Stopwatch.GetTimestamp(), before = begin;
            while (true)
            {
                double t = Stopwatch.GetElapsedTime(begin).TotalSeconds;
                if (t > Warm + seconds && frames.Count > 2 || t > 600) break;
                var ready = renderer.Ready();
                long start = Stopwatch.GetTimestamp();
                meanwhile?.Invoke(Stopwatch.GetElapsedTime(before, start).TotalSeconds);
                view.Controls.Take(diver?.Next(Stopwatch.GetElapsedTime(before, start).TotalSeconds, view) ?? Script.At(0.5 + t % 10, view, gunner));
                renderer.Quads.Clear();
                var eye = view.Frame((float)Math.Min(Stopwatch.GetElapsedTime(before, start).TotalSeconds, 0.1), renderer.Quads);
                long played = Stopwatch.GetTimestamp();
                renderer.Draw(eye, Lit(renderer, view, way));
                long after = Stopwatch.GetTimestamp();
                if (t > Warm && (diver == null || view.Deep!.Below))     // the way back down is not the dungeon
                {
                    double whole = Stopwatch.GetElapsedTime(before, start).TotalSeconds;
                    frames.Add(whole);
                    longest.Enqueue($"{t:0.00} s: {1 / whole:0} FPS, {last}", whole);
                    if (longest.Count > 6) longest.Dequeue();
                    double mine = Stopwatch.GetElapsedTime(start, played).TotalSeconds;
                    (own, rules, slowest) = (own + Stopwatch.GetElapsedTime(start, after).TotalSeconds, rules + mine, Math.Max(slowest, mine));
                    if (ready is { } k) { card += k.Gpu; for (int i = 0; i < steps.Length; i++) steps[i] += k.Steps[i]; timed++; }
                }
                before = start;
                int now = GC.CollectionCount(0);
                double pause = GC.GetTotalPauseDuration().TotalMilliseconds;
                last = $"game {Stopwatch.GetElapsedTime(start, played).TotalMilliseconds:0.0} ms, drawing {Stopwatch.GetElapsedTime(played, after).TotalMilliseconds:0.0} ms, memory cleaned {now - cleanings} times ({pause - stopped:0.0} ms), code made ready {System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds - compiled:0.0} ms";
                compiled = System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds;
                (cleanings, stopped) = (now, pause);
            }
            renderer.Finish();
            Console.WriteLine($"this thread took {(GC.GetAllocatedBytesForCurrentThread() - given) / (double)Math.Max(1, frames.Count):0} bytes a frame, all threads {(GC.GetTotalAllocatedBytes(true) - all) / (double)Math.Max(1, frames.Count):0}; the longest frames:");
            while (longest.TryDequeue(out var what, out _)) Console.WriteLine("  " + what);
            if (late != null) { var made = late.Since(since).ToList(); Console.WriteLine($"{made.Count} methods were made ready while it ran:"); foreach (var m in made) Console.WriteLine("  late " + m); }
            frames.Sort();
            int n = frames.Count;
            double fps = n / frames.Sum(), low = Street.Slowest(frames);
            timed = Math.Max(timed, 1);
            File.AppendAllText(file, $"{row},{round},{n},{fps:0},{low:0},{n / own:0},{1000 * timed / card:0},{n / rules:0},{string.Join(",", steps.Select(s => (s / timed * 1000).ToString("0")))}\n");
            Console.WriteLine($"{row}: {fps:0} FPS, slowest 1% {low:0}, slowest frame {1 / frames[^1]:0}; processor alone {n / own:0}, card alone {1000 * timed / card:0}, rules and frame building alone {n / rules:0}, at the slowest {1 / slowest:0}; "
                + $"{view.Me.Corrections} corrections; memory cleaned {GC.CollectionCount(0) - cleaned} times");
        }
        return 0;
    }

    static bool s_whenToll;
    /// <summary>How many steps of 1/120 s the scripted game draws before each of its pictures.</summary>
    static int Moving;
    static int Scripted(Renderer renderer, GameView view, Way way, Action<string, byte[]> save, SoundEngine? sound, string dir, bool gunner, double[] moments, Action<double>? meanwhile, bool real, bool meets, LocalHost? stroll)
    {
        const float Dt = 1 / 120f;
        var watch = Stopwatch.StartNew();
        int saved = 0, wanted = 0, steps = (int)(moments.Max() / Dt) + 1;
        double worst = 0, total = 0;
        long taken = 0;
        int rung = 0, rangAt = -1000;
        float fastest = 0;
        var film = sound == null ? null : new SoundFilm(sound, Dt);
        for (int i = 0; i <= steps; i++)
        {
            double t = i * Dt;
            meanwhile?.Invoke(Dt);
            // a server far away does not wait for this one
            if (real) while (watch.Elapsed.TotalSeconds < t) Thread.Sleep(1);
            view.Controls.Take(meets && Script.Presses.Length == 0 && Script.Meet(t, view) is { } greeting ? greeting : view.Races.Scripted ? Script.Race(t, view) : Script.Shoots ? Script.Shoot(t, view) : Script.Errands ? Script.Errand(t, view) : view.Races.News.Event is { Id: > 0, State: Events.EventState.Running } ? Script.Help(t, view) : stroll != null ? Script.Stroll(t) : view.InSlice && Script.Presses.Length == 0 ? HighStreet.Walk(t, view) : Script.At(t, view, gunner));
            if (i == (int)(7.5 / Dt)) stroll?.Frighten(view.Me.Feet + Maths.Turn(view.Camera.Yaw, new Vector3(4f, 0f, 14f)), view.Me.Tick);
            if (i == 120 && view.Rules.Open) view.Rules.Ask(Twists.Twist.LastStand, true);      // to see a wish go there and back
            renderer.Quads.Clear();
            long start = Stopwatch.GetTimestamp(), had = GC.GetAllocatedBytesForCurrentThread();
            var eye = view.Frame(Dt, renderer.Quads);
            if (i > 60) taken += GC.GetAllocatedBytesForCurrentThread() - had;
            double took = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (i > 60) { worst = Math.Max(worst, took); total += took; }
            film?.Take();
            var v = view.Me.State.Motor.Velocity;
            fastest = MathF.Max(fastest, new Vector2(v.X, v.Z).Length());
            // every step up to a moment drawn as it is played, the last few kept: what somebody sees who is moving, trails and flicker included. The settled picture of the last comes after it
            if (Moving > 0 && wanted < moments.Length && t >= moments[wanted] - Moving * Dt)
            {
                var (quads, shine) = (renderer.Quads.ToArray(), renderer.Sparks.ToArray());
                if (t < moments[wanted] - (Moving - 1) * Dt && !renderer.Load(eye, way, 600)) Console.WriteLine("Not all of the level is there");       // which forgets the last picture: once
                renderer.Draw(eye, Lit(renderer, view, way)); renderer.Finish();
                if (t >= moments[wanted] - 3.5 * Dt) save($"moving{saved + 1}_{Math.Max((int)Math.Ceiling((moments[wanted] - t) / Dt - 0.01), 0)}.png", renderer.Read());
                renderer.Quads.Clear(); renderer.Quads.AddRange(quads); renderer.Sparks.Clear(); renderer.Sparks.AddRange(shine);
            }
            // -when toll: the first moments of every bell that rings and every grenade, too
            if (s_whenToll && view.Rung != rung) (rung, rangAt) = (view.Rung, i);
            bool rings = i - rangAt is 0 or 2 or 5 or 9 or 16 or 30;
            if (!rings && (wanted >= moments.Length || t < moments[wanted])) continue;
            if (!rings) wanted++;
            // seen from further on than the picture before: draw a few, so that hiding has something to go by
            var flat = renderer.Quads.ToArray(); var sparks = renderer.Sparks.ToArray();       // each picture uses them up
            if (!renderer.Load(eye, way, 600)) Console.WriteLine("Not all of the level is there");
            if (view.Wardrobe is { } w) Console.WriteLine("Wardrobe: " + w.State);
            renderer.Cut();
            for (int k = 0; k < (way.Fine ? 14 : 2) || view.Dressing; k++) { renderer.Quads.Clear(); renderer.Quads.AddRange(flat); renderer.Sparks.Clear(); renderer.Sparks.AddRange(sparks); renderer.Draw(eye, Lit(renderer, view, s_bare ? way with { Interface = false } : way)); }
            renderer.Finish();
            save($"game{++saved}.png", renderer.Read());
            var p = view.Me.Feet;
            Console.WriteLine($"game{saved}: {t:0.0} s, at {p.X:0.0} {p.Y:0.0} {p.Z:0.0}, {new Vector2(v.X, v.Z).Length():0.0} m/s, health {view.Me.Health}, {view.Hits} hits, {view.Kills} kills, {view.Me.Corrections} corrections, level {view.Items.Goods.Level}, {Inventory.Used(in view.Items.Goods.Bag)} in the bag, gear level {GearRules.GearLevel(in view.Items.Goods.Gear, 0)}, {view.Me.MaxHealth} health at most");
        }
        Console.WriteLine($"Game without drawing: {total / (steps - 60):0.000} ms a frame, worst {worst:0.00}, {taken / 1024.0 / (steps - 60):0.0} KB taken a frame; fastest {fastest:0.0} m/s; {view.Me.Corrections} corrections, last by {view.Me.LastCorrection:0.000} m");
        film?.Save(Path.Combine(dir, "game.wav"));
        return 0;
    }
}

/// <summary>Plays for a while without a person: runs, hops with strafes, turns on a target, shoots, uses skills.</summary>
static class Script
{
    /// <summary>A quiet walk through the people round the start.</summary>
    public static Wish Stroll(double t) => new() { Move = t is > 0.3 and < 11 ? new(0.02f, 0.45f) : default, Right = t is > 5 and < 7 or > 10 ? 0.25f : 0f };

    /// <summary>Runs the nearest race again and again; from 30 seconds on lays one out itself and runs that.</summary>
    public static Wish Race(double t, GameView view)
    {
        var w = new Wish();
        var races = view.Races;
        ref readonly var news = ref races.News;
        int step = (int)((t - 30) * 120 + 0.5);
        if (step is >= 0 and < 480)
        {
            w.Move = new(0f, 1f);
            if (step % 120 == 0) races.Ask(step < 360 ? RaceEdit.Gate : RaceEdit.Finish);
            return w;
        }
        if (races.Goal(view.Me.Feet) is not { } goal) return w;
        var d = goal - view.Me.Feet;
        float off = Maths.AngleBetween(view.Camera.Yaw, MathF.Atan2(d.X, d.Z) * Maths.ToDegrees);
        (w.Right, w.Down) = (Math.Clamp(off * 0.2f, -6f, 6f), (5f - view.Camera.Pitch) * 0.2f);
        w.Move = new(0f, MathF.Abs(off) < 30f ? 1f : 0f);
        w.Jump = d.Length() > 8f && t % 1.4 < 0.1;
        return w;
    }

    /// <summary>`-shooting-run`: the script begins the one it stands at, runs straight for its end and shoots at what it sees.</summary>
    public static bool Shoots;
    public static Wish Shoot(double t, GameView view)
    {
        var w = new Wish();
        ref readonly var n = ref view.Races.News.Gallery;
        var feet = view.Me.Feet;
        if (view.Gallery.Of(in n) is not { } g) return w;
        Vector3 goal = n.On ? g.End : g.Start, aim = goal + Vector3.UnitY * 1.5f;
        float near = 32f;
        if (n.On) for (int i = 0; i < g.Targets.Count; i++) if (!Events.Gallery.Saint(i) && (n.Hit >> i & 1) == 0 && Vector3.Distance(g.Targets[i], feet) is var d && d < near) (aim, near) = (g.Targets[i], d);
        // round the corners, by the streets
        if (n.On && view.Town?.Life.Data.Ways is { } ways && ways.Find(ways.Near(feet), ways.Near(goal)) is { } way) goal = ways.At[way[Math.Min(Vector3.Distance(ways.At[way[0]], feet) < 1.2f ? 1 : 0, way.Length - 1)]];
        Turn(ref w, view, near < 32f ? aim : goal + Vector3.UnitY * 1.5f);
        var to = goal - feet;
        float off = Maths.AngleBetween(view.Camera.Yaw, MathF.Atan2(to.X, to.Z) * Maths.ToDegrees) * Maths.ToRadians;
        if (n.On || new Vector2(to.X, to.Z).Length() > 1.5f) w.Move = new(MathF.Sin(off), MathF.Cos(off));
        w.Interact = !n.On && t > 2 && t % 1 < 0.1;
        w.Fire = near < 32f && t % 0.5 < 0.3;
        return w;
    }

    /// <summary>`-errand`: the script goes for lamps and parcels; with `-strongbox` for the hunted strongbox.</summary>
    public static bool Errands, Boxes;
    /// <summary>To a torn note in sight, the nearest dark lamp, or to a parcel and off with it.</summary>
    public static Wish Errand(double t, GameView view)
    {
        var w = new Wish();
        ref readonly var n = ref view.Races.News.Errands;
        var feet = view.Me.Feet;
        ref readonly var e = ref view.Races.News.Event;
        if (e is { Id: > 0, Strongbox: true }) return Help(t, view);
        Vector3 goal = feet;
        if (n.Carries != Events.ParcelKind.None) goal = n.To;
        else if (view.Races.News.Trails is { Note: not Events.TrailNote.None } note) goal = note.At;
        else if (n.Near[0] is { Number: > 0, Lit: false } l && Vector3.Distance(l.At, feet) < 25f) goal = l.At;
        else if (Boxes && e.Offered > 1) goal = e.Offers[1];
        else if (n.Offers[1].Kind != Events.ParcelKind.None) goal = n.Offers[1].At;
        var d = goal - feet;
        float far = new Vector2(d.X, d.Z).Length();
        if (goal == feet) return w;
        float off = far < 0.5f ? 0f : Maths.AngleBetween(view.Camera.Yaw, MathF.Atan2(d.X, d.Z) * Maths.ToDegrees);
        (w.Right, w.Down) = (Math.Clamp(off * 0.2f, -6f, 6f), (8f - view.Camera.Pitch) * 0.2f);
        w.Move = new(0f, MathF.Abs(off) < 40f && (far > 1.2f || n.Carries != Events.ParcelKind.None) && t > 2.5 ? 0.7f : 0f);
        w.Interact = n.Carries == Events.ParcelKind.None && far < 1.6f && t % 1 < 0.1;
        return w;
    }

    /// <summary>Joins an event: carries, holds, and fights whatever is near on the way.</summary>
    public static Wish Help(double t, GameView view)
    {
        var w = new Wish();
        ref readonly var e = ref view.Races.News.Event;
        var feet = view.Me.Feet;
        int soonest = 0;
        Vector3? goal = Vector3.Distance(feet, e.Middle) > e.Radius * 0.7f || e.Carries || e.Goal == Events.GoalKind.Hold && Vector3.Distance(feet, e.Middle) > 6f ? e.Middle : null;
        Vector3? aim = null;
        if (e.Goal == Events.GoalKind.Fires) { goal = null; for (int i = 0; i < e.Things; i++) if (goal == null || e.Burns[i] < soonest) (goal, soonest) = (e.ThingsAt[i], e.Burns[i]); }
        if (e.Goal == Events.GoalKind.Convoy && goal == null && e.Raiders == 0) aim = e.Middle;
        if (e.Goal == Events.GoalKind.Ribbon) goal = e.Things > 0 ? e.ThingsAt[0] : feet + new Vector3(MathF.Sin(e.Held * 0.3f), 0f, MathF.Cos(e.Held * 0.3f)) * 10f;
        if (e.Goal == Events.GoalKind.Haul) goal = e.Carries ? e.ThingsAt[1] : e.Things > 0 ? e.ThingsAt[0] : e.Middle;
        if (goal == null && e.Goal == Events.GoalKind.Unshell && Giant(view, in e, ref goal, ref aim)) return new() { Move = new(0f, 1f), Right = 0.4f, Sprint = true };
        if (goal == null && aim == null && e.Goal is Events.GoalKind.Carry or Events.GoalKind.Unshell) for (int i = 0; i < e.Things; i++) if (goal == null || Vector3.Distance(feet, e.ThingsAt[i]) < Vector3.Distance(feet, goal.Value)) goal = e.ThingsAt[i];
        if (goal is { } to)
        {
            var d = to - feet;
            float off = Maths.AngleBetween(view.Camera.Yaw, MathF.Atan2(d.X, d.Z) * Maths.ToDegrees);
            (w.Right, w.Down) = (Math.Clamp(off * 0.2f, -6f, 6f), (5f - view.Camera.Pitch) * 0.2f);
            w.Move = new(0f, MathF.Abs(off) < 40f ? 1f : 0f);
            w.Jump = t % 1.4 < 0.1;
            w.Interact = e.Goal == Events.GoalKind.Haul && e.Held > 15 && t % 0.5 < 0.1;
            return w;
        }
        if (aim == null && e.Giant.Open) aim = e.Middle + Vector3.UnitY * 2.6f;
        if ((aim ?? view.Creature() + Vector3.UnitY * 1.2f) is not { } at) return w;
        var foe = at - Vector3.UnitY * 1.2f;
        Turn(ref w, view, at);
        float far = Vector3.Distance(foe, feet);
        w.Move = new(t % 6 < 3 ? 0.8f : -0.8f, far > 12f ? 1f : far < 6f ? -1f : 0f);
        w.Fire = t % 0.9 < 0.6;
        return w;
    }

    /// <summary>What is left of a giant's shell, one job after the other. True when it is about to hit this place: away.</summary>
    static bool Giant(GameView view, in Courses.EventNews e, ref Vector3? goal, ref Vector3? aim)
    {
        ref readonly var g = ref e.Giant;
        var feet = view.Me.Feet;
        for (int i = 0; i < Courses.GiantSlams.Size; i++) if (g.Slams[i].Lands > view.Me.Tick && Vector3.Distance(g.Slams[i].At, feet) < SlamReach) return true;
        if (g.Done[1] < 100) foreach (var o in view.Others) if (o.Kind == Combat.BodyKind.Bell && !o.Dead) aim = o.Feet + Vector3.UnitY * 0.2f;
        if (aim == null && g.Done[0] < 100 && Vector3.Distance(feet, g.Rings[0]) > 2f) goal = g.Rings[0];
        else if (aim == null && g.Done[0] < 100) aim = e.Middle + Vector3.UnitY * 6f;
        return false;
    }
    const float SlamReach = Online.Giant.SlamRadius + 0.5f;

    /// <summary>With somebody else there: looks at them, goes round them and hops.</summary>
    public static Wish? Meet(double t, GameView view)
    {
        if (view.Friend() is not { } to) return null;
        var w = new Wish();
        // past their side, or this player's own back would hide them
        var line = Vector3.Normalize((to - view.Me.Feet) with { Y = 0f });
        Turn(ref w, view, to - new Vector3(line.Z, 0f, -line.X) * 1.6f);
        float far = Vector3.Distance(to, view.Me.Feet);
        if (view.Trade.Script != null) { w.Move = default; return w; }
        w.Move = new(t % 6 < 3 ? 0f : 0.7f, far > 6f ? 1f : far < 3f ? -0.5f : 0f);
        w.Jump = t % 4 is > 2 and < 2.2;
        return w;
    }

    public static void Turn(ref Wish w, GameView view, Vector3 to)
    {
        var d = to - view.Camera.At;
        float yaw = MathF.Atan2(d.X, d.Z) * Maths.ToDegrees, pitch = -MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()) * Maths.ToDegrees;
        w.Right = Math.Clamp(Maths.AngleBetween(view.Camera.Yaw, yaw) * 0.2f, -6f, 6f); w.Down = (pitch - view.Camera.Pitch) * 0.2f;
    }

    /// <summary>`-press 6@4.5,1@6`: which key of the skill bar (0 = the mouse, 40 aims, 41 reloads, 42 swaps weapons, 43 runs ahead for a second and a half, 44 uses what is there) when, for a third of a second, looking at whoever is near.</summary>
    public static (int key, double at)[] Presses = [];

    public static void Press(ref Wish w, double t)
    {
        foreach (var (key, at) in Presses)
        {
            if (t < at || t >= at + (key is 41 or 42 or 44 ? 0.1 : key == 43 ? 1.5 : 0.33)) continue;
            switch (key) { case 0: w.Fire = true; break; case 40: w.Aim = true; break; case 41: w.Reload = true; break; case 42: w.Swap = true; break; case 44: w.Interact = true; break; case 43: (w.Move, w.Sprint) = (new(0f, 1f), true); break; default: w.Keys |= 1u << key; break; }
        }
    }

    public static Wish At(double t, GameView view, bool gunner)
    {
        var w = new Wish();
        if (t < 0.5) return w;
        if (Presses.Length > 0)
        {
            if (Presses[0].key != 0 && view.Nearest() is { } who) Turn(ref w, view, who);
            Press(ref w, t);
            return w;
        }
        if (t < 3.5)
        {
            // hop and strafe: turn into the side one leans to
            float s = MathF.Sin((float)t * 4f);
            (w.Move, w.Sprint, w.Jump) = (t < 1.2 ? new(0, 1) : new(MathF.Sign(s), 0), true, t > 1.2);
            w.Right = t < 1.2 ? 0f : s * 1.2f;
            return w;
        }
        if (t > 10)
        {
            // loot: go to the nearest pile or chest, take everything, wear what is better
            if (view.Items.Waiting == 0 && view.Items.Better(view.Me.State.Skills.DrawnSet, out int at, out var slot)) view.Items.Ask(LootOp.Equip, at, (int)slot);
            var feet = view.Me.State.Position;
            if (view.Items.Goal(feet) is { } goal)
            {
                var d = goal - feet;
                w.Right = Math.Clamp(Maths.AngleBetween(view.Camera.Yaw, MathF.Atan2(d.X, d.Z) * Maths.ToDegrees) * 0.2f, -6f, 6f);
                if (new Vector2(d.X, d.Z).Length() > 1.2f) w.Move = new(0, 1);
                w.Interact = view.Items.InReach(feet) && t % 0.6 < 0.2;
                return w;
            }
        }
        if (view.Nearest() is { } to) Turn(ref w, view, to);
        w.Aim = t is > 4.5 and < 6;
        w.Move = new(MathF.Sin((float)t), 0f);
        w.Fire = t is > 4 and < 7 && t % 0.5 < 0.3;
        if (t is > 7 and < 7.1) w.Keys = gunner ? 1u << 4 : 1u << 3;       // rain of arrows, or a keg
        if (t is > 8 and < 8.1) w.Keys = gunner ? 1u << 1 : 1u << 4;       // a trap, or a grenade
        if (t is > 9 and < 9.1) w.Keys = 1u << 9;
        w.Fire |= t > 9.6 && t % 0.5 < 0.3;
        // a summoner: hounds twice, sic, the shield wall, the colossus
        if (view.Me.Kit.Loadout.AbilityOnSlot(1) == Abilities.SkillIds.Hounds)
            w.Keys = (t * 10) switch { > 36 and < 37 or > 46 and < 47 => 1u << 1, > 60 and < 61 => 1u << 2, > 75 and < 76 => 1u << 5, > 90 and < 91 => 1u << 6, _ => 0u };
        return w;
    }
}
