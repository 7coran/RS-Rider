using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Buffer = Silk.NET.Vulkan.Buffer;

namespace Sapien.Engine;

/// <summary>What the light and the air of a place are like; the same maths serves every style.</summary>
sealed record Mood
{
    public Vector3 SunWay = -Vector3.Normalize(new(0.7784f, -0.4384f, 0.4494f)), MoonWay = Vector3.Normalize(new(0.35f, 0.6f, 0.5f));
    /// <summary>The sun's and the moon's strength before the air takes its share; the air makes a low sun red by itself.</summary>
    public Vector3 SunPower = new Vector3(1, 0.96f, 0.90f) * 32, MoonPower = new(0.16f, 0.20f, 0.30f);
    /// <summary>Colours the sky, for a place with an air of its own; the glow a night sky never loses; dust in the high air; how bright the stars are.</summary>
    public Vector3 SkyTint = Vector3.One, NightGlow = new(0.004f, 0.006f, 0.012f);
    public float Haze = 1, Stars = 0.25f;
    /// <summary>For a look with a painted sky: the light that casts shadows has this colour, whatever the hour.</summary>
    public Vector3? Painted;
    /// <summary>How wide the sun looks, in radians: wider means softer shadows.</summary>
    public float SunSize = 0.014f;
    public float FogThick = 0.0012f, FogHeight = 14; public Vector3 FogColour = new(1, 0.98f, 0.95f);
    public float FogFar = 100;
    /// <summary>Mist that hangs on the ground where <see cref="Fine.Mists"/> says: how thick it is at its thickest, how many metres it stands, and how much stronger the sun's beams show in the air than its dust alone would show them.</summary>
    public float Mist, MistHigh = 1.2f, Beams;
    /// <summary>Brightness aimed for, and the limits the eye adapts within.</summary>
    public float Exposure = 1, ExposeLow = 0.05f, ExposeHigh = 4, Bloom = 0.045f;
    /// <summary>In halls: a ray confirms the sun where its map says it shines, so that no light slips in where pieces meet.</summary>
    public bool SureSun;
    public float GlassGlow = 1.1f, GlassSun = 0.35f, FloorShine = 0.78f;
    public Vector3 Tint = new(1.0f, 0.995f, 0.98f), ShadowTint = new(0.985f, 1.0f, 1.03f);
    public float Contrast = 1.18f, Saturation = 1.12f, LampPower = 1;
    /// <summary>How much of the sky is clouded, 0 to 1, and the wind that carries them in metres a second; how soaked everything under the open sky is.</summary>
    public float Clouds = 0.45f, Wet; public Vector3 Wind = new(9, 0, 4);
    /// <summary>How much snow lies under the open sky, 0 to 1; how far what grows has turned to spring, autumn and winter (all 0: summer, as it was made).</summary>
    public float White; public Vector3 Season;
    /// <summary>How much of the light's own colour the eye gets used to, 0 to 1.</summary>
    public float Adapt = 0.3f;

    /// <summary>The same under the ground: no sky, only lamps and what they light, and the dust they hang in.</summary>
    public Mood Under(Vector3 nothing) => this with { SunPower = default, MoonPower = default, SkyTint = default, NightGlow = nothing, Stars = 0, Clouds = 0, FogThick = 0.002f };

    /// <summary>The same place at another hour (0 to 24): where the sun and the moon stand. North is ahead.</summary>
    public Mood At(float hour)
    {
        static Vector3 Way(float hour, float lean) { float a = (hour - 12) / 12 * MathF.PI; return Vector3.Normalize(new(-MathF.Sin(a), MathF.Cos(a) * MathF.Cos(lean) + 0.12f, -MathF.Cos(a) * MathF.Sin(lean))); }
        return this with { SunWay = Way(hour, 0.75f), MoonWay = Way(hour + 12.5f, 0.55f) };
    }

    /// <summary>The light that casts shadows now, and its colour here on the ground.</summary>
    public (Vector3 way, Vector3 colour) Shining()
    {
        if (Painted is { } colour) return (SunWay, colour);
        float day = Math.Clamp((SunWay.Y + 0.01f) / 0.05f, 0, 1), night = Math.Clamp((-0.02f - SunWay.Y) / 0.08f, 0, 1) * Math.Clamp(MoonWay.Y / 0.1f, 0, 1);
        return day > 0 ? (Vector3.Normalize(SunWay with { Y = MathF.Max(SunWay.Y, 0.03f) }), SunPower * Through(SunWay.Y) * day) : (Vector3.Normalize(MoonWay with { Y = MathF.Max(MoonWay.Y, 0.05f) }), MoonPower * Through(MoonWay.Y) * night);
    }

    // as sky.comp does it, from the ground up
    Vector3 Through(float mu)
    {
        mu = MathF.Max(mu, 0.005f);
        Vector3 sum = default; const float R = 6360; float far = -R * mu + MathF.Sqrt(R * R * mu * mu + 6460f * 6460 - R * R);
        for (int i = 0; i < 64; i++)
        {
            float t = far * (i + 0.5f) / 64, h = MathF.Sqrt(R * R + t * t + 2 * R * t * mu) - R;
            sum += (new Vector3(5.802f, 13.558f, 33.1f) * MathF.Exp(-h / 8) + new Vector3(4.44f * Haze * MathF.Exp(-h / 1.2f)) + new Vector3(0.650f, 1.881f, 0.085f) * MathF.Max(0, 1 - MathF.Abs(h - 25) / 15)) * (1e-3f * far / 64);
        }
        return new(MathF.Exp(-sum.X), MathF.Exp(-sum.Y), MathF.Exp(-sum.Z));
    }

    /// <summary>"SunSize=0.02,SkyHigh=1:2:3": this mood with some values changed, for trying many at once.</summary>
    public Mood With(string? changes)
    {
        var m = this with { }; float hour = -1;
        foreach (string change in (changes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var (name, value) = (change.Split('=')[0], change.Split('=')[1].Split(':').Select(float.Parse).ToArray());
            if (name == "Hour") { hour = value[0]; continue; }
            var p = typeof(Mood).GetField(name) ?? throw new ArgumentException("No such value: " + name);
            p.SetValue(m, value.Length == 3 ? new Vector3(value[0], value[1], value[2]) : value[0]);
        }
        return hour < 0 ? m with { SunWay = Vector3.Normalize(m.SunWay) } : m.At(hour);
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
unsafe struct FineFrame
{
    public Eye Now, Before;
    public Vector2 Shift, ShiftBefore;
    public uint Frame, Fresh, Rays, First, Count, Options, Gather, Most;
    public fixed int Corner[16], CornerBefore[16];
    public Vector4 Spacing;
    public Vector4 GlassX0, GlassX1, GlassY0, GlassY1;
    public Vector3 SkyTint; public float SunSize; public Vector3 NightGlow; public float FogThick; public Vector3 FogColour; public float FogHeight; public Vector4 Mist;
    public float Bloom, Exposure, ExposeLow, ExposeHigh, GlassGlow, GlassSun, FogFar, FloorShine;
    public Vector3 Tint; public float Contrast; public Vector3 ShadowTint; public float Saturation;
    public Vector3 SunWay; public float Haze; public Vector3 SunPower; public float Stars; public Vector3 MoonWay; public float Adapt; public Vector3 MoonPower; public uint Steady; public Vector2 Wind, ShadeAt; public float Clouds, Wet; public uint SureSun, SteadyFrom; public uint WholeW, WholeH;
    public ulong ProbeRays, ProbeStates, Expose, RayParts, Bodies;
    public Vector4 GlassNextX0, GlassNextX1, GlassNextY0, GlassNextY1;
    public Vector4 Beyond, AheadBox, AheadSize; public uint AheadHour, AheadWas; public float AheadPart, Dark;
    public Vector2 CloudGone0, CloudGone1; public Vector3 CloudLit0, CloudLit1; public uint CloudShows0, CloudShows1; public float CloudPart;
    public Vector2 CloudAt; public float CloudTime, CloudMany; public Vector3 CloudWay, CloudPower; public Vector2 WindNow;
    public Vector3 Season; public float White, LampsFar;
}

/// <summary>
/// The finer lighting, from the triangle each pixel shows to the finished picture (shaders/fine.glsl and the shaders that use it):
/// light probes and half-size rays for bounced light, coloured sun through glass, mirrors, air, smooth edges, glow and the film curve.
/// Needs a card with ray tracing, or light that was worked out ahead (Settled.cs): then nothing sends a ray. Without either the renderer keeps its plain way (resolve.comp).
/// </summary>
sealed unsafe class Fine
{
    public const uint Gather = 1, Mirror = 2, Fog = 4, Glass = 8, Smooth = 16, Truth = 32, Clouds = 64, Bodies = 256, Ahead = 512, Everything = 31 | Clouds | Bodies;
    /// <summary>With these in the options: the middle setting (half the probes, less smoothing), the one the game takes (that without mirrored rays: rough stone and cobbles don't show them), and the low one (bounced light from the probes alone, no mirror rays).</summary>
    public const uint Middle = Everything | 128, Play = Middle & ~Mirror, Low = Middle & ~(Gather | Mirror | Bodies);
    /// <summary>Bounced light as it was worked out ahead (<see cref="UseAhead"/>): no probes, no rays, nothing that has to settle.</summary>
    public const uint Still = Low | Bodies | Ahead;
    static readonly uint W = Renderer.DrawnWidth, H = Renderer.DrawnHeight, HalfW = (W + 1) / 2, HalfH = (H + 1) / 2, WholeW = Renderer.Width, WholeH = Renderer.Height;
    const uint Grids = 4, Gx = 24, Gy = 12, Gz = 24, Probes = Gx * Gy * Gz * Grids, MostProbes = Probes / Grids, MostRays = 64, GlassSize = 1024, Lumps = 96, FogX = 96, FogY = 54, FogZ = 48;
    static readonly uint Dome = WholeH >= 1000 ? 1024u : 768;      // the clouds' picture; small trial pictures need less
    const int SheetCount = 50;
    public static readonly string[] Steps = ["surfaces", "coloured sun", "probes", "rays", "sharing", "air", "light", "smooth edges", "glow and finish"];
    static readonly float[] Spacing = [1.5f, 3, 6, 12];

    readonly Gpu _g; readonly Vk _vk; readonly PipelineLayout _layout; readonly DescriptorSet _set;
    readonly Dictionary<string, Pipeline> _steps = [];
    readonly Memory _frame, _expose;
    readonly uint _kinds; readonly bool _sendsRays;
    readonly QueryPool[] _times = new QueryPool[4];
    readonly bool[] _asked = new bool[4];
    /// <summary>What each step took on the card, in thousandths of a second: the running mean of the last hundred frames or so.</summary>
    public readonly double[] Taken = new double[Steps.Length];
    readonly double[] _sum = new double[Steps.Length], _last = new double[Steps.Length]; int _summed; SlowFrames? _slow;       // only a measured run asks for the slow ones
    /// <summary>Taken as the mean over everything drawn since the last call, not only over the last frames.</summary>
    public void Restart() { Array.Clear(_sum); _summed = 0; (_slow ??= new(Steps.Length)).Clear(); }
    /// <summary>The same for the newest frame the card has told of, in milliseconds.</summary>
    public double[] Newest => _last;
    double Mean(int step) => _sum[step] / Math.Max(_summed, 1);
    /// <summary>For the tables of a measured run: the steps' names, and what each took on average, in millionths of a second.</summary>
    public static string Columns => string.Join(",", Steps.Select(s => "fine_" + s.Replace(' ', '_') + "_us")) + "," + SlowFrames.Columns(Steps.Select(s => "fine " + s));
    public static string Means(Fine? f) => string.Join(",", Steps.Select((_, i) => f != null ? (f.Mean(i) * 1000).ToString("0") : "")) + "," + (f?._slow?.Means() ?? new(',', Steps.Length - 1));
    public readonly RayScene Rays;
    /// <summary>How the light is now, and how this place has it when nobody changes anything.</summary>
    public Mood Mood = new(), Own = new();
    /// <summary>For worlds that have both: the camera is under the ground (<see cref="Way.Under"/>).</summary>
    public bool Below;
    readonly Mood _below = new Mood().Under(Scene.Underground.Item2);
    /// <summary>The mood of the frame that is being drawn.</summary>
    public Mood Now => Below ? _below : Mood;
    /// <summary>The first so many lamps always burn; the others come and go (skills, shots) and are kept out of the slow light probes.</summary>
    public int SteadyLamps;
    /// <summary>From here on they burn always again: the level's own.</summary>
    public int LevelLampsFrom = int.MaxValue;
    /// <summary>Whether lamps burn that come and go: they throw their shadows by rays (light.comp).</summary>
    public bool Flashes;
    /// <summary>Rays a pixel of the half-size gather, probes looked at in a frame, rays of each, and the longest memory: more for a still picture.</summary>
    public uint GatherRays = 1, ProbesNow = 1728, ProbeRays = 32, Memory = 32, TruthStep = 1;
    FineFrame _f = new() { AheadPart = 1 };
    readonly Picture[] _smooth; readonly Picture?[] _sheets;
    uint _n, _first, _nearBefore;
    // the pictures of coloured sun, near and far: the way of the sun and the place each shows, and the same for the one in the making; how many of its bands are done
    const uint GlassBands = 16;
    readonly (Vector3 sun, Vector3 at)[] _glassShows = new (Vector3, Vector3)[2]; readonly (Vector3 sun, Vector3 at)[] _glassNext = new (Vector3, Vector3)[2]; int _glassMap = -1, _glassDone = -1; uint _glassBand; readonly bool[] _glassNow = new bool[2]; readonly bool _anyGlass;
    readonly Picture[] _glass, _glassNew;
    (Vector3, Vector3, Vector3, Vector3, Vector3, Vector3, float Haze, float Clouds) _sky; int _skyOld; bool _lumps; Vector3 _cloudSun;

    public Fine(Gpu gpu, Scene scene, DescriptorSetLayout first, ulong vertices, ulong triangles, ImageView sunMap, int rayLevel = 0, Settled? ahead = null, bool rays = true)
    {
        (_g, _vk, _kinds, _grass) = (gpu, gpu.Vk, scene.Surfaces, scene.Grass != null);
        // under the ground there is no sky for anything to come from
        Mood = Own = scene.Below is { } below ? scene.Mood.Under(below.Nothing) : scene.Mood;
        _sendsRays = rays; Rays = new RayScene(gpu, scene, vertices, triangles, rayLevel, rays); _anyGlass = rays && (scene.Stream != null || scene.Materials.Any(m => m.Pad0 == 1)); _f.RayParts = Rays.Parts; _f.Bodies = Rays.Bodies?.Jobs ?? 0;
        _frame = gpu.Room((ulong)sizeof(FineFrame)); _expose = gpu.Room(48);
        _f.ProbeRays = gpu.Room(MostProbes * MostRays * 16).Address; var states = gpu.Room(Probes * 16); _f.ProbeStates = states.Address; _f.Expose = _expose.Address;
        gpu.Once(c => { _vk.CmdFillBuffer(c, states.Buffer, 0, Vk.WholeSize, 0); _vk.CmdFillBuffer(c, _expose.Buffer, 0, Vk.WholeSize, 0); });

        const Format Half = Format.R16G16B16A16Sfloat, Small = Format.R8G8B8A8Unorm;
        const ImageUsageFlags Use = ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit | ImageUsageFlags.TransferSrcBit | ImageUsageFlags.TransferDstBit;
        var sheets = _sheets = new Picture?[SheetCount];
        void Add(int at, int count, uint w, uint h, Format f) { for (int i = 0; i < count; i++) sheets[at + i] = gpu.Canvas(w, h, f, Use); }
        // the same list as in fine.glsl
        Add(0, 1, W, H, Small); Add(1, 1, W, H, Format.R16G16B16A16SNorm); Add(2, 1, W, H, Small); Add(3, 1, W, H, Format.R32G32B32A32Sfloat);
        Add(4, 12, HalfW, HalfH, Half); Add(16, 2, HalfW, HalfH, Format.R32G32B32A32Sfloat); Add(19, 2, WholeW, WholeH, Half);
        Add(21, 1, Gx * Gz * 8, Gy * Grids * 8, Half); Add(22, 1, Gx * Gz * 16, Gy * Grids * 16, Half); Add(23, 2, GlassSize, GlassSize, Half);
        for (int i = 0; i < 6; i++) Add(25 + i, 1, Math.Max(WholeW >> i + 2, 1), Math.Max(WholeH >> i + 2, 1), Half);
        for (int i = 0; i < 5; i++) Add(32 + i, 1, Math.Max(WholeW >> i + 2, 1), Math.Max(WholeH >> i + 2, 1), Half);
        _smooth = [sheets[19]!.Value, sheets[20]!.Value];
        Add(38, 1, 256, 64, Half); Add(39, 1, 32, 32, Half); Add(40, 1, 256, 128, Half); Add(41, 1, Dome, Dome, Half); Add(47, 2, Dome, Dome, Half); Add(42, 1, 256, 256, Half); Add(43, 2, GlassSize, GlassSize, Half); Add(45, 1, HalfW, HalfH, Format.R8Unorm); Add(46, 1, 1, 1, Format.R32Sfloat);
        (_glass, _glassNew) = ([sheets[23]!.Value, sheets[24]!.Value], [sheets[43]!.Value, sheets[44]!.Value]);
        var clouds = new[] { gpu.Cloud(FogX, FogY, FogZ, Half), gpu.Cloud(FogX, FogY, FogZ, Half), gpu.Cloud(FogX, FogY, FogZ, Half), gpu.Cloud(Lumps, Lumps, Lumps, Half) };
        (_layout, _set) = Describe(first, sheets, clouds, sunMap);
        // all at once: one after the other they are most of a first start; the exact picture ("truth") is made when somebody asks for it
        Parallel.ForEach(!rays ? ["surface", "raybodies", "underbody", "smoke", "steady", "glow", "finish", "sky", "clouds"] : new[] { "surface", "light", "gather", "probetrace", "raybodies", "fog", "finish", "glassmap", "probeblend", "remember", "soften", "underbody", "smoke", "steady", "glow", "sky", "clouds" },
            s => { if (rays) Load(s); else Load(s, s, _kinds); });
        if (ahead != null) UseAhead(ahead); else if (!rays) throw new ArgumentException("Without rays the light has to be worked out ahead");
        gpu.Once(c =>
        {
            // nothing may start from whatever was in memory
            var none = new ClearColorValue(); var whole = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, 0, 1);
            foreach (var s in sheets) if (s is { } p) _vk.CmdClearColorImage(c, p.Image, ImageLayout.General, &none, 1, &whole);
            foreach (var (image, _) in clouds) _vk.CmdClearColorImage(c, image, ImageLayout.General, &none, 1, &whole);
        });
        for (int i = 0; i < _times.Length; i++)
        {
            var query = new QueryPoolCreateInfo { SType = StructureType.QueryPoolCreateInfo, QueryType = QueryType.Timestamp, QueryCount = (uint)Steps.Length + 1 };
            Gpu.Check(_vk.CreateQueryPool(gpu.Device, &query, null, out _times[i]));
        }
    }

    public bool Has(string step) => _steps.ContainsKey(step);

    public void Load(string name) { foreach (var k in _made.Keys.Where(k => k.Name == name).ToArray()) _made.Remove(k); Pick(name); }
    void Pick(string name)
    {
        if (_sendsRays || _steps.ContainsKey(name)) Load(name, name, _kinds); if ((name is "surface" or "light") && _sendsRays) Load(name, name + " with rays", _kinds | 1024); if ((name is "light" or "fog") && HasAhead) Load(name, name + " ahead", _kinds | 2048);
    }

    /// <summary>Single ways of saving work or looking better, which a measured run can switch one by one (`pace -light still,still-calm`), so that one build tells what each costs: the soft edges of shadows,
    /// the river's mirror and ripples, bones read once a pixel, bikes and carts that know where they were, calm places that ask once for four pixels, steps side by side, the clouds' pictures made seldom and carried by the wind, and the land beyond the level's edges and the wind in leaves and grass (which the game shows and hides), and the water's shallows, foam and wet banks, and the mist on the ground, the sun's shafts and the fireflies, and the short grass and pebbles near the camera (Draw/Grass.cs).</summary>
    [Flags] public enum Ways : uint { None = 0, Soft = 1, River = 2, Bones = 4, Rides = 8, Calm = 16, Side = 32, Drift = 64, Beyond = 128, Wind = 256, Grass = 512, Mist = 1024, Shore = 2048, Season = 4096, Snow = 8192 }
    /// <summary>What the game does, by what was measured on an RTX 4060 (12-23): calm places cost a third of the light's time instead of saving any, bones read once a pixel a third of the surfaces', and steps side by side took longer than one after the other.</summary>
    public const Ways Usual = Ways.Soft | Ways.River | Ways.Rides | Ways.Drift | Ways.Beyond | Ways.Wind | Ways.Grass | Ways.Mist | Ways.Shore | Ways.Season | Ways.Snow;
    Ways _ways = Usual; bool _shore; readonly bool _grass;
    /// <summary>Whoever changes it waits for the card first; a program made once is kept, so going to and fro costs nothing.</summary>
    public Ways Does { get => _ways; set { if (_ways == value) return; _ways = value; (_cloudShows, _cloudPart, _cloudMakes, _cloudDone) = ((0, 0), 1, 1, 0); Pick("surface"); Pick("light"); } }
    readonly Dictionary<(string Name, string Step, uint Kinds), Pipeline> _made = [];

    void Load(string name, string step, uint kinds)
    {
        // fine.glsl's WITHOUT_ bits, only for the two that know them
        if (name is "surface" or "light") kinds |= (~(uint)_ways & 15) << 20 | (_shore && (_ways & Ways.Shore) != 0 ? 0 : 1u << 24) | (_grass && (_ways & Ways.Grass) != 0 ? 0 : 1u << 26);
        bool each = name == "light" && (_ways & Ways.Calm) == 0; var key = (name, step + (each ? " each" : ""), kinds); lock (_steps) if (_made.TryGetValue(key, out var made)) { _steps[step] = made; return; }
        var entry = new SpecializationMapEntry(0, 0, 4);
        var special = new SpecializationInfo { MapEntryCount = 1, PMapEntries = &entry, DataSize = 4, PData = &kinds };
        var stage = new PipelineShaderStageCreateInfo { SType = StructureType.PipelineShaderStageCreateInfo, PSpecializationInfo = &special, Stage = ShaderStageFlags.ComputeBit, Module = _g.Shader((each ? "lighteach" : name) + (_sendsRays ? ".comp" : ".still.comp")), PName = (byte*)SilkMarshal.StringToPtr("main") };
        var info = new ComputePipelineCreateInfo { SType = StructureType.ComputePipelineCreateInfo, Layout = _layout, Stage = stage };
        Gpu.Check(_vk.CreateComputePipelines(_g.Device, _g.Programs.Cache, 1, &info, null, out var p));
        lock (_steps) _steps[step] = _made[key] = p;
    }

    (PipelineLayout, DescriptorSet) Describe(DescriptorSetLayout first, Picture?[] sheets, (Image image, ImageView view)[] clouds, ImageView sunMap)
    {
        const ShaderStageFlags All = ShaderStageFlags.All;
        const DescriptorType Read = DescriptorType.CombinedImageSampler, Store = DescriptorType.StorageImage;
        const int N = 7;
        var bind = stackalloc DescriptorSetLayoutBinding[N]
        {
            new(0, DescriptorType.StorageBuffer, 1, All), _sendsRays ? new(1, DescriptorType.AccelerationStructureKhr, 1, All) : new(1, DescriptorType.StorageBuffer, 0, All), new(2, Store, SheetCount, All), new(3, Read, SheetCount, All), new(4, Store, 4, All), new(5, Read, 21, All), new(6, Read, 1, All),
        };
        var flags = stackalloc DescriptorBindingFlags[N] { 0, DescriptorBindingFlags.PartiallyBoundBit, DescriptorBindingFlags.PartiallyBoundBit, DescriptorBindingFlags.PartiallyBoundBit, DescriptorBindingFlags.PartiallyBoundBit, DescriptorBindingFlags.PartiallyBoundBit, 0 };
        var partly = new DescriptorSetLayoutBindingFlagsCreateInfo { SType = StructureType.DescriptorSetLayoutBindingFlagsCreateInfo, BindingCount = N, PBindingFlags = flags };
        var li = new DescriptorSetLayoutCreateInfo { SType = StructureType.DescriptorSetLayoutCreateInfo, PNext = &partly, BindingCount = N, PBindings = bind };
        Gpu.Check(_vk.CreateDescriptorSetLayout(_g.Device, &li, null, out var second));
        var sets = stackalloc DescriptorSetLayout[2] { first, second };
        var push = new PushConstantRange(All, 0, 16);
        var pi = new PipelineLayoutCreateInfo { SType = StructureType.PipelineLayoutCreateInfo, SetLayoutCount = 2, PSetLayouts = sets, PushConstantRangeCount = 1, PPushConstantRanges = &push };
        Gpu.Check(_vk.CreatePipelineLayout(_g.Device, &pi, null, out var layout));
        var sizes = stackalloc DescriptorPoolSize[] { new(Read, SheetCount + 22), new(Store, SheetCount + 4), new(DescriptorType.StorageBuffer, 1), new(DescriptorType.AccelerationStructureKhr, 1) };
        var po = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = 1, PoolSizeCount = _sendsRays ? 4u : 3, PPoolSizes = sizes };
        Gpu.Check(_vk.CreateDescriptorPool(_g.Device, &po, null, out var pool));
        var ai = new DescriptorSetAllocateInfo { SType = StructureType.DescriptorSetAllocateInfo, DescriptorPool = pool, DescriptorSetCount = 1, PSetLayouts = &second };
        DescriptorSet given;
        Gpu.Check(_vk.AllocateDescriptorSets(_g.Device, &ai, &given));
        var set = given;

        Sampler Sample(Filter filter, SamplerAddressMode over)
        {
            var si = new SamplerCreateInfo { SType = StructureType.SamplerCreateInfo, MagFilter = filter, MinFilter = filter, MaxLod = Vk.LodClampNone, AddressModeU = over, AddressModeV = over, AddressModeW = over };
            Gpu.Check(_vk.CreateSampler(_g.Device, &si, null, out var s));
            return s;
        }
        Sampler linear = Sample(Filter.Linear, SamplerAddressMode.ClampToEdge), exact = Sample(Filter.Nearest, SamplerAddressMode.Repeat), over = Sample(Filter.Linear, SamplerAddressMode.Repeat);
        void Write(uint binding, uint at, DescriptorType type, Sampler s, ImageView view)
        {
            var ii = new DescriptorImageInfo(s, view, ImageLayout.General);
            var w = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = set, DstBinding = binding, DstArrayElement = at, DescriptorCount = 1, DescriptorType = type, PImageInfo = &ii };
            _vk.UpdateDescriptorSets(_g.Device, 1, &w, 0, null);
        }
        _aheadIn = (at, view) => Write(5, at, Read, linear, view);
        for (uint i = 0; i < sheets.Length; i++) if (sheets[i] is { } s) { Write(2, i, Store, default, s.View); Write(3, i, Read, i == 42 ? over : linear, s.View); }
        for (uint i = 0; i < clouds.Length; i++) { Write(4, i, Store, default, clouds[i].view); Write(5, i, Read, i == 3 ? over : linear, clouds[i].view); }
        Write(6, 0, Read, exact, sunMap);
        var bi = new DescriptorBufferInfo(_frame.Buffer, 0, Vk.WholeSize);
        var wb = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = set, DstBinding = 0, DescriptorCount = 1, DescriptorType = DescriptorType.StorageBuffer, PBufferInfo = &bi };
        _vk.UpdateDescriptorSets(_g.Device, 1, &wb, 0, null);
        if (!_sendsRays) return (layout, set);
        var world = Rays.World;
        var tree = new WriteDescriptorSetAccelerationStructureKHR { SType = StructureType.WriteDescriptorSetAccelerationStructureKhr, AccelerationStructureCount = 1, PAccelerationStructures = &world };
        var wt = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, PNext = &tree, DstSet = set, DstBinding = 1, DescriptorCount = 1, DescriptorType = DescriptorType.AccelerationStructureKhr };
        _vk.UpdateDescriptorSets(_g.Device, 1, &wt, 0, null);
        return (layout, set);
    }

    Action<uint, ImageView> _aheadIn = null!; string[] _aheadHours = [];
    // two hours at most are on the card, the one that shows and the one before or to come: 210 MB each for Varrock
    Settled? _aheadOf; Sending? _aheadTo; readonly Image[,] _aheadRoom = new Image[2, 4]; readonly string?[] _aheadIs = new string?[2]; string _aheadWants = ""; Task<ulong>? _aheadComes; string _aheadNext = ""; float _aheadPart = 1, _aheadFrom; uint _aheadRests;
    /// <summary>Which hour of the light worked out ahead is to be seen: one of its names. Another name leaves the last. One that isn't on the card comes from the file, about a second beside the game, and shows from then on.</summary>
    public string AheadHour { set { if (_aheadHours.Contains(value)) _aheadWants = value; } }
    /// <summary>How much of what shines after dark (Scene.AfterDark) does: 0 by day, 1 at night.</summary>
    public float Dark { set => _f.Dark = value; }
    /// <summary>The level goes on beyond its edges (Stream.Part.Again): how wide one turn is, and how steep the first, second and third rise. Zero: it ends there.</summary>
    public Vector4 Beyond { set => _f.Beyond = value; }
    /// <summary>How much of it is there already, 0 to 1; the rest is still the hour before.</summary>
    public float AheadPart { set => _aheadPart = value; }

    /// <summary>Once a frame: fetches the hour that is wanted and begins to show it when it is there.</summary>
    void Hours()
    {
        if (_aheadOf == null) return;
        uint shows = _f.AheadHour, other = 1 - shows;
        if (_aheadComes is { IsCompleted: true } done)
        {
            ulong time = done.GetAwaiter().GetResult(); if (_aheadTo!.Arrived < time) return;
            _aheadTo.Use(time); (_aheadIs[other], _aheadComes) = (_aheadNext, null);
        }
        if (_aheadWants == _aheadIs[shows]) { _f.AheadPart = _aheadFrom >= 1 ? 1 : Math.Clamp((_aheadPart - _aheadFrom) / (1 - _aheadFrom), 0, 1); if (_f.AheadPart >= 1) _aheadRests++; else _aheadRests = 0; return; }
        // the one before is given up, and must not be written while a frame on its way still reads it
        _f.AheadPart = 1; if (_aheadComes != null) return;
        if (_aheadWants == _aheadIs[other]) { (_f.AheadWas, _f.AheadHour, _aheadFrom, _aheadRests) = (shows, other, _aheadPart, 0); _f.AheadPart = _aheadPart < 1 ? 0 : 1; return; }
        if (_aheadRests++ < 4) return;
        string name = _aheadNext = _aheadWants; _aheadIs[other] = null; var to = _aheadTo!; var of = _aheadOf;
        _aheadComes = Task.Run(() => { of.Read(name, (part, texels) => to.Send(_aheadRoom[other, part], (uint)of.Box.X, (uint)of.Box.Y, texels)); to.Submit(); return to.Time; });
    }
    /// <summary>Waits until the hour that is wanted shows, for pictures that must not come out in the light of another.</summary>
    public void Sure() { if (_aheadOf == null) return; for (; ; Thread.Sleep(1)) { Hours(); if (_aheadIs[_f.AheadHour] == _aheadWants) return; } }
    /// <summary>Set before a level's light is handed over. For a place, x and z: the highest thing over it, which keeps rain and snow off (Mood.Wet, White), metres to the edge of the nearest road, less than nothing on it, and metres to its middle, for trodden snow.
    /// It is asked by place, because the light may have been worked out over other spots than the roofs were found over: once everything stayed dry 32 m beside its roof.</summary>
    public static Func<float, float, Vector3>? Over;
    /// <summary>Set before as well, one for each spot of the light, for trees: how near one stands (0 to 1), and which of the autumn's colours it has; null without any.</summary>
    public static Vector2[]? Trees;
    /// <summary>Set before as well: what stands in the way of the lamps that never move; null without any.</summary>
    public static LampShades? Shades;
    /// <summary>How far the trees have dropped their leaves.</summary>
    public float Bare => (_ways & Ways.Season) != 0 ? Now.Season.Z : 0;
    /// <summary>How much snow lies.</summary>
    public float White => (_ways & Ways.Snow) != 0 ? Now.White : 0;
    /// <summary>Set before as well: where the water ends, for twice as many places each way as the level's light has spots (less one). x: metres to the bank, below 0 on land; y: how high the water stands. And the bed: the root of its colour, and its depth in the last byte, 1.5 m at most.</summary>
    public static (Vector2[] Bank, uint[] Bed)? Shore;
    /// <summary>Set before a level's light is handed over: where mist gathers, over the same ground in wider steps, a row after the other. X: how high it lies, Y: how much of it, 0 to 1.</summary>
    public static (Vector2[] Of, int Wide)? Mists; bool _misty;
    /// <summary>Hands over what was worked out for a level, at most four hours of it; from then on <see cref="Ahead"/> among the parts takes it.</summary>
    void UseAhead(Settled of)
    {
        var s = of.Box; (_f.AheadBox, _f.AheadSize) = (new(s.X0, s.Z0, s.Cell, s.High), new(s.X, s.Y, s.Z, s.Under));
        // the highest thing over a spot in 32nds of a metre above -128, and behind the point how near a tree stands (5 bits) and its colour (6 bits): TopOf and TreeOf in fine.glsl
        static float Packed(float top, Vector2 tree) => MathF.Floor((Math.Clamp(top, -120, 120) + 128) * 32) + (MathF.Round(tree.X * 31) * 64 + MathF.Round(tree.Y * 63)) / 2048;
        var ground = new Vector4[s.Ground.Length]; bool trees = Trees != null && Trees.Length == ground.Length;
        for (int i = 0; i < ground.Length; i++) { var over = Over?.Invoke(s.X0 + i % s.X * s.Cell, s.Z0 + i / s.X * s.Cell) ?? new(-100, 8, 8); ground[i] = new(s.Ground[i], Packed(over.X, trees ? Trees![i] : default), over.Y, over.Z); }
        _aheadIn(4, _g.Solid(MemoryMarshal.AsBytes(ground.AsSpan()), (uint)s.X, (uint)s.Z, 1, Format.R32G32B32A32Sfloat).View);
        uint sx = (uint)s.X * 2 - 1, sz = (uint)s.Z * 2 - 1;
        if (Shore is { } shore && shore.Bank.Length == sx * sz)
        {
            _aheadIn(13, _g.Solid(MemoryMarshal.AsBytes(shore.Bank.Select(b => ((uint)BitConverter.HalfToUInt16Bits((Half)b.Y) << 16) | BitConverter.HalfToUInt16Bits((Half)b.X)).ToArray().AsSpan()), sx, sz, 1, Format.R16G16Sfloat).View);
            _aheadIn(14, _g.Solid(MemoryMarshal.AsBytes(shore.Bed.AsSpan()), sx, sz, 1, Format.R8G8B8A8Unorm).View); _shore = true; Pick("surface");
        }
        Shore = null;
        if (_misty = Mists != null) _aheadIn(15, _g.Solid(MemoryMarshal.AsBytes(Mists!.Value.Of.AsSpan()), (uint)Mists.Value.Wide, (uint)(Mists.Value.Of.Length / Mists.Value.Wide), 1, Format.R32G32Sfloat).View);
        (_aheadHours, _aheadOf, _aheadTo) = ([.. of.Names.Take(4)], of, new(_g)); _aheadWants = _aheadHours[0]; _aheadRests = 4;
        for (uint i = 0; i < 2; i++) for (uint k = 0; k < 4; k++) { var p = _g.Solid(default, (uint)s.X, (uint)s.Y, (uint)s.Z, k == 0 ? Format.B10G11R11UfloatPack32 : Format.R8G8B8A8SNorm); _aheadRoom[i, k] = p.Image; _aheadIn(5 + i * 4 + k, p.View); }
        if (Shades is { } lamps) { _aheadIn(16, _g.Solid(lamps.Far, LampShades.Side, LampShades.Side, (uint)lamps.Count, Format.R8Unorm).View); _f.LampsFar = lamps.Range; }
        Load("light", "light ahead", _kinds | 2048); Load("fog", "fog ahead", _kinds | 2048); _aheadIn = null!;
    }
    bool HasAhead => _aheadHours.Length > 0;

    static float Halton(uint i, uint b) { float r = 0, k = 1; for (; i > 0; i /= b) { k /= b; r += k * (i % b); } return r; }

    /// <summary>Shifts the camera by part of a pixel, so that several frames together have smooth edges.</summary>
    public Eye Shift(Eye eye, uint options, bool fresh)
    {
        _f.Before = fresh ? eye : _f.Now; _f.ShiftBefore = _f.Shift;
        _f.Now = eye;
        uint i = _n % (W == WholeW ? 16u : 32) + 1;
        _f.Shift = (options & Smooth) == 0 ? default : new Vector2((Halton(i, 2) - 0.5f) * 2 / W, (Halton(i, 3) - 0.5f) * 2 / H);
        eye.Right += eye.Ahead * (_f.Shift.X / eye.Fx);
        eye.Up -= eye.Ahead * (_f.Shift.Y / eye.Fy);
        return eye;
    }

    float _pace = 1 / 240f, _paceTime; uint _slice;         // how long a frame usually takes: by the usual one, so that a slow frame is not made slower

    void Set(uint options, bool fresh)
    {
        if (_aheadIs[_f.AheadHour] == null) Sure(); else Hours();
        var m = Now; var eye = _f.Now;
        (_f.WholeW, _f.WholeH) = (WholeW, WholeH);
        (_f.Frame, _f.Fresh, _f.Options) = (_n, fresh ? 1u : 0, options);
        (_f.Rays, _f.Count, _f.First, _f.Gather, _f.Most) = (Math.Min(ProbeRays, MostRays), Math.Min((options & 128) != 0 ? ProbesNow / 2 : ProbesNow, MostProbes), _first, GatherRays, Memory);
        _first = (_first + _f.Count) % Probes;
        (_f.Steady, _f.SteadyFrom) = ((uint)SteadyLamps, (uint)LevelLampsFrom);
        _f.Spacing = new(Spacing[0], Spacing[1], Spacing[2], Spacing[3]);
        for (int g = 0; g < Grids; g++)
        {
            float s = Spacing[g];
            var middle = eye.At + eye.Ahead * (s * 5) + new Vector3(0, s * 3, 0);
            int[] corner = [(int)MathF.Floor(middle.X / s) - (int)Gx / 2, (int)MathF.Floor(middle.Y / s) - (int)Gy / 2, (int)MathF.Floor(middle.Z / s) - (int)Gz / 2];
            for (int k = 0; k < 3; k++) { _f.CornerBefore[g * 4 + k] = fresh ? corner[k] : _f.Corner[g * 4 + k]; _f.Corner[g * 4 + k] = corner[k]; }
        }
        (_f.SunWay, _f.Haze, _f.SunPower, _f.Stars, _f.MoonWay, _f.MoonPower) = (Vector3.Normalize(m.SunWay), m.Haze, m.SunPower, m.Stars * Math.Clamp((0.02f - m.SunWay.Y) / 0.15f, 0, 1), Vector3.Normalize(m.MoonWay), m.MoonPower);
        _f.Adapt = m.Adapt; (_f.SureSun, _f.Clouds, _f.Wet, _f.Wind) = (m.SureSun ? 1u : 0, (options & Clouds) != 0 ? m.Clouds : 0, m.Wet, new(m.Wind.X, m.Wind.Z)); (_f.Season, _f.White) = ((_ways & Ways.Season) != 0 ? m.Season : default, (_ways & Ways.Snow) != 0 ? m.White : 0);
        if (_f.Clouds > 0) Drift(m);
        (_f.SkyTint, _f.NightGlow, _f.SunSize, _f.FogThick, _f.FogHeight, _f.FogColour, _f.FogFar) = (m.SkyTint, m.NightGlow, m.SunSize, m.FogThick, m.FogHeight, m.FogColour, m.FogFar);
        _f.Mist = _misty && (_ways & Ways.Mist) != 0 && (options & Ahead) != 0 ? new(m.Mist, m.MistHigh, m.Beams, 0) : default;
        (_f.Bloom, _f.Exposure, _f.ExposeLow, _f.ExposeHigh, _f.GlassGlow, _f.GlassSun, _f.FloorShine) = (m.Bloom, m.Exposure, m.ExposeLow, m.ExposeHigh, m.GlassGlow, m.GlassSun, m.FloorShine);
        (_f.Tint, _f.ShadowTint, _f.Contrast, _f.Saturation) = (m.Tint, m.ShadowTint, m.Contrast, m.Saturation);

        var sky = (m.SunWay, m.MoonWay, m.SunPower, m.MoonPower, m.SkyTint, m.NightGlow, m.Haze, m.Clouds);
        if (_sky != sky) { _skyOld = _sky.Haze != sky.Haze ? 2 : 1; _sky = sky; }
        if ((options & Glass) != 0) Glasses(eye, m.Shining().way, fresh);
    }

    // ---- the clouds. A picture of the whole sky is worked out in small pieces for one moment, while the two before it show, the older giving way to the newer; the wind carries each along meanwhile (Clouds in fine.glsl).
    // So nothing in a picture is older than the rest of it, and it costs the card next to nothing. Their shadow lies among the clouds and slides with them; it is only redone when the sun or their number changes, and slowly for the sake of its far edge.
    record struct Moment(Vector2 At, Vector3 Way, Vector3 Power, float Many, bool Day);
    const uint Pieces = 1024;            // two looks of 512
    const float Seconds = 8, Hurry = 3;  // for a picture; when the sky is changing
    readonly Moment[] _moments = new Moment[3]; (uint A, uint B) _cloudShows; float _cloudPart = 1, _cloudPast, _cloudDue, _shadeDue; uint _cloudMakes = 1, _cloudDone, _cloudFrom; bool _cloudAll, _cloudNew; Vector2 _wind; int _shadeRow, _shadeNext, _shadeLeft; (Vector3 Sun, float Many) _shadeOf;
    void Drift(Mood m)
    {
        bool rare = (_ways & Ways.Drift) != 0, day = _f.SunWay.Y > -0.03f; float dt = _cloudPast; _wind += _f.Wind * dt;
        var now = new Moment(_wind, day ? _f.SunWay : _f.MoonWay, day ? m.SunPower : m.MoonPower, m.Clouds, day);
        // only a jump of the sun needs the whole sky at once
        _cloudAll = Vector3.Dot(_f.SunWay, _cloudSun) < 0.9994f; _cloudSun = _f.SunWay; _cloudNew = false; _cloudFrom = _cloudDone;
        if (_cloudAll) { _moments[0] = now; (_cloudShows, _cloudPart, _cloudMakes, _cloudDone, _cloudFrom, _cloudDue) = ((0, 0), 1, 1, 0, 0, 0); }
        else if (!rare) _moments[0] = now;
        else
        {
            var of = _moments[_cloudDone == 0 ? _cloudShows.B : _cloudMakes]; float takes = Vector3.Dot(of.Way, now.Way) < 0.9998f || MathF.Abs(of.Many - now.Many) > 0.03f ? Hurry : Seconds;
            _cloudPart = MathF.Min(1, _cloudPart + dt / takes);
            if (_cloudDone == Pieces && _cloudPart >= 1) { _cloudShows = (_cloudShows.B, _cloudMakes); _cloudMakes = 3 - _cloudShows.A - _cloudShows.B; (_cloudPart, _cloudDone, _cloudNew) = (0, 0, true); _cloudFrom = 0; }
            if (_cloudDone == 0) _moments[_cloudMakes] = now;
            _cloudDue = MathF.Min(_cloudDue + dt * Pieces / takes, 16); if (!_cloudNew && _cloudDue >= 4) { uint n = (uint)_cloudDue & ~3u; _cloudDue -= n; _cloudDone = Math.Min(_cloudDone + n, Pieces); }
        }
        var making = _cloudAll || !rare ? now : _moments[_cloudMakes]; (_f.CloudAt, _f.CloudWay, _f.CloudPower, _f.CloudMany) = (making.At, making.Way, making.Power, making.Many); if (_cloudAll || !rare || _cloudFrom == 0) _f.CloudTime = _f.Now.Time;
        // the same lamp may have grown stronger or weaker since
        static Vector3 Lit(Moment now, Moment then) => now.Day != then.Day ? Vector3.One : Vector3.Clamp(now.Power / Vector3.Max(then.Power, new(1e-4f)), default, new(4));
        var (a, b) = (_moments[_cloudShows.A], _moments[_cloudShows.B]);
        (_f.CloudShows0, _f.CloudShows1, _f.CloudPart, _f.CloudGone0, _f.CloudGone1, _f.CloudLit0, _f.CloudLit1, _f.WindNow) = (_cloudShows.A, _cloudShows.B, _cloudPart * _cloudPart * (3 - 2 * _cloudPart), _wind - a.At, _wind - b.At, Lit(now, a), Lit(now, b), _wind);

        const float step = 2048f / 256; _f.ShadeAt = new(MathF.Round((_f.Now.At.X + _wind.X) / step) * step, MathF.Round((_f.Now.At.Z + _wind.Y) / step) * step);
        if (Vector3.Dot(_shadeOf.Sun, _f.SunWay) < 0.999999f || MathF.Abs(_shadeOf.Many - m.Clouds) > 0.001f) { _shadeOf = (_f.SunWay, m.Clouds); _shadeLeft = 32; }
        _shadeDue += dt; bool due = !rare || _shadeLeft > 0 ? _n % 2 == 0 : _shadeDue > 1; _shadeRow = due ? _shadeNext++ % 32 : -1; if (due) { _shadeDue = 0; if (_shadeLeft > 0) _shadeLeft--; }
    }

    // The pictures of coloured sun follow the camera in wide steps and the sun as it goes. Each is made a band a frame beside the one in use, for a million rays
    // at once would be seen as a jerk; only a jump of the camera or the sun has it made at once.
    // A turn never does: until the new picture is there, the wide one stands in for the near one, and it still reaches 58 m behind the back.
    void Glasses(in Eye eye, Vector3 sun, bool fresh)
    {
        _glassDone = -1;
        if (_glassMap >= 0 && _glassBand == GlassBands) { _glassDone = _glassMap; _glassShows[_glassMap] = _glassNext[_glassMap]; _glassMap = -1; }
        for (int k = 1; k <= 2; k++)
        {
            int i = (_glassDone + k) & 1;           // the other one first
            float r = i == 0 ? 22 : 90, step = r / 8;
            var (right, up) = Across(sun);
            var c = eye.At + eye.Ahead * (r * (i == 0 ? 0.7f : 0.35f));
            var want = (sun, at: new Vector3(MathF.Round(Vector3.Dot(c, right) / step) * step, MathF.Round(Vector3.Dot(c, up) / step) * step, 0));
            var here = new Vector3(Vector3.Dot(eye.At, right), Vector3.Dot(eye.At, up), 0);
            _glassNow[i] = fresh || Vector3.Dot(_glassShows[i].sun, sun) < 0.9998f || Vector3.Distance(_glassShows[i].at, here) > r;
            if (_glassNow[i]) { _glassShows[i] = _glassNext[i] = want; if (_glassMap == i) _glassMap = -1; if (_glassDone == i) _glassDone = -1; }
            else if (_glassMap < 0 && _glassShows[i] != want) (_glassMap, _glassNext[i], _glassBand) = (i, want, 0);
        }
        ((_f.GlassX0, _f.GlassY0), (_f.GlassX1, _f.GlassY1)) = (Edges(0, _glassShows[0]), Edges(1, _glassShows[1]));
        ((_f.GlassNextX0, _f.GlassNextY0), (_f.GlassNextX1, _f.GlassNextY1)) = (Edges(0, _glassNext[0]), Edges(1, _glassNext[1]));
        static (Vector3 right, Vector3 up) Across(Vector3 sun) { var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, -sun)); return (right, Vector3.Cross(-sun, right)); }
        static (Vector4, Vector4) Edges(int i, (Vector3 sun, Vector3 at) of)
        {
            if (of.sun == default) return default;
            float r = i == 0 ? 22 : 90; var (right, up) = Across(of.sun);
            return (new(right / r, -of.at.X / r), new(up / r, -of.at.Y / r));
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct Push { public ulong Frame; public uint A, B; }

    /// <summary>Everything from the triangle numbers to the finished picture; between, whatever glows by itself is drawn into the light.</summary>
    public void Draw(CommandBuffer c, DescriptorSet shared, in Picture light, in Picture depth, ulong frame, uint options, bool fresh, Action<CommandBuffer>? sparks, Buffer many = default, ulong at = 0)
    {
        var pool = _times[_n % (uint)_times.Length];
        if (_asked[_n % (uint)_times.Length]) Read(pool);
        _asked[_n % (uint)_times.Length] = true;
        _vk.ResetQueryPool(_g.Device, pool, 0, (uint)Steps.Length + 1);
        uint stamp = 0;
        void Stamp() => _vk.CmdWriteTimestamp2(c, PipelineStageFlags2.AllCommandsBit, pool, stamp++);
        void Run(string step, uint a, uint x, uint y = 1, uint b = 0, bool wait = true)
        {
            _vk.CmdBindPipeline(c, PipelineBindPoint.Compute, _steps[step]);
            var p = new Push { Frame = frame, A = a, B = b };
            _vk.CmdPushConstants(c, _layout, ShaderStageFlags.All, 0, 16, &p);
            _vk.CmdDispatch(c, x, y, 1);
            if (wait) _g.Wait(c);
        }
        if (!_sendsRays) options = options & ~(Truth | Glass) | Ahead;
        if (!_anyGlass) options &= ~Glass;
        _cloudPast = Math.Clamp(_f.Now.Time - _paceTime, 0, 0.1f); Set(options, fresh);
        _pace += (Math.Clamp(_f.Now.Time - _paceTime, 0, 1 / 30f) - _pace) * 0.05f; _paceTime = _f.Now.Time;
        uint slower = (uint)(Math.Clamp(MathF.Sqrt(_pace * 240), 1, 2.5f) * 1000);      // what is gathered over frames settles in about the same time at any FPS
        fixed (FineFrame* f = &_f) _vk.CmdUpdateBuffer(c, _frame.Buffer, 0, (ulong)sizeof(FineFrame), f);
        _g.Wait(c);
        var set = _set;
        _vk.CmdBindDescriptorSets(c, PipelineBindPoint.Compute, _layout, 1, 1, &set, 0, null);
        Rays.Coming?.Frame(c, (uint)_times.Length, (options & Bodies) != 0 ? Rays.Bodies : null, _f.Now.At, n => Run("raybodies", 0, n));
        if (!_sendsRays && (options & Bodies) != 0 && Rays.Bodies is { } bodies) { bodies.Pick(c, _f.Now.At, 0); _g.Wait(c); if (bodies.Count > 0) Run("raybodies", 0, bodies.Count); }
        uint W8 = (W + 7) / 8, H8 = (H + 7) / 8, Hw8 = (HalfW + 7) / 8, Hh8 = (HalfH + 7) / 8;
        Stamp();
        // clouds and surfaces need nothing from each other, so the card can work on both at once; what the times say of the two is then only right together
        bool mirrors = _f.Wet > 0 && _sendsRays, side = (_ways & Ways.Side) != 0;
        Run(mirrors ? "surface with rays" : "surface", 0, W8, H8, 0, mirrors || !side); Stamp();
        if (_skyOld == 2) { Run("sky", 0, 32, 8); Run("sky", 1, 4, 4); }
        if (_skyOld > 0) { Run("sky", 2, 32, 16); Run("sky", 3, 1); }
        if (_f.Clouds > 0)
        {
            if (!_lumps) { for (uint z = 0; z < Lumps; z++) Run("clouds", 0, Lumps / 8, Lumps / 8, z, z == Lumps - 1); _lumps = true; }
            bool rare = (_ways & Ways.Drift) != 0, all = _cloudAll; const uint Whole = 1 << 15, Blend = 1 << 12;
            // the shadow: whole only after a jump, else by rows
            if (all) Run("clouds", 2, 32, 32, 0, false); else if (_shadeRow >= 0) Run("clouds", 2, 32, 1, (uint)_shadeRow * 8, false);
            // the first whole look tells how much light the sky with clouds gives, which the next ones then use
            if (all) { Run("clouds", 1, Dome / 8, Dome / 8, Whole); Run("sky", 3, 1, 1, 1); for (uint i = 0; i < 3; i++) Run("clouds", 1, Dome / 8, Dome / 8, Whole | i << 9); }
            // the old way: 1/512 of the one picture every other frame, blended into what is there
            else if (!rare) { if (_n % 2 == 1) for (int i = Math.Clamp((int)MathF.Round(_pace * 240), 1, 4); i > 0; i--) Run("clouds", 1, Dome / 64, (Dome + 511) / 512, _slice++ % 512 | Blend, false); }
            // Each way through the clouds is hundreds of looks one after the other, while most of the card waits: four pieces at once take little longer than one
            else for (uint i = _cloudFrom; i < _cloudDone; i++)
                {
                    if (i == 512) _g.Wait(c);            // the second look blends into the first
                    Run("clouds", 1, Dome / 64, (Dome + 511) / 512, i % 512 | i / 512 << 9 | _cloudMakes << 13, false);
                }
            if (all || _cloudNew || !rare && _n % 128 == 0) { _g.Wait(c); Run("sky", 3, 1, 1, 1); }      // the average, now with clouds
        }
        _skyOld = 0;
        _g.Wait(c);
        if ((options & Glass) != 0)
        {
            void Show(int i) { var part = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1); var copy = new ImageCopy(part, default, part, default, new(GlassSize, GlassSize, 1)); _vk.CmdCopyImage(c, _glassNew[i].Image, ImageLayout.General, _glass[i].Image, ImageLayout.General, 1, &copy); _g.Wait(c); }
            if (_glassDone >= 0) Show(_glassDone);
            for (int i = 0; i < 2; i++) if (_glassNow[i]) { Run("glassmap", (uint)i, GlassSize / 8, GlassSize / 8); Show(i); }
            if (_glassMap >= 0) Run("glassmap", (uint)_glassMap, GlassSize / 8, GlassSize / 8 / GlassBands, _glassBand++ * (GlassSize / GlassBands));
        }
        Stamp();
        if ((options & Truth) != 0) { if (!Has("truth")) Load("truth"); for (int i = 0; i < 5; i++) Stamp(); Run("truth", TruthStep, (W8 + TruthStep - 1) / TruthStep, (H8 + TruthStep - 1) / TruthStep); sparks?.Invoke(c); _vk.CmdBindDescriptorSets(c, PipelineBindPoint.Compute, _layout, 1, 1, &set, 0, null); Stamp(); End(); return; }
        bool ahead = (options & Ahead) != 0 && HasAhead; uint near = (options & Bodies) != 0 ? Rays.Bodies?.Count ?? 0 : 0;
        if (ahead) Stamp();
        else
        {
        Run("probetrace", 0, (_f.Count * _f.Rays + 63) / 64);
        for (uint b = 0; b < 3; b++) Run("probeblend", 0, 64, (_f.Count + 63) / 64, b);
        Stamp();
        Run("gather", 0, Hw8, Hh8);
        }
        Stamp();
        if (!ahead) Run("remember", 0, Hw8, Hh8);
        if (near + _nearBefore > 0) Run("underbody", 0, Hw8, Hh8, near, !(ahead && side));       // with light worked out ahead the air can be done beside it
        _nearBefore = near;
        if (!ahead) for (uint a = 0; a < 3; a++) if (a != 1 || (options & 128) == 0) Run("soften", a, Hw8, Hh8);
        Stamp();
        if (ahead && (options & Fog) == 0) _g.Wait(c);
        if ((options & Fog) != 0) { Run(ahead ? "fog ahead" : "fog", 0, (FogX + 7) / 8, (FogY + 7) / 8, slower); Run(ahead ? "fog ahead" : "fog", 1, (FogX + 7) / 8, (FogY + 7) / 8); }
        Stamp();
        uint square = (_ways & Ways.Calm) != 0 ? 16u : 8;
        Run(ahead ? "light ahead" : _f.SureSun != 0 || Flashes ? "light with rays" : "light", 0, (W + square - 1) / square, (H + square - 1) / square);
        if ((options & Fog) != 0 && many.Handle != 0)
        {
            _vk.CmdBindPipeline(c, PipelineBindPoint.Compute, _steps["smoke"]);
            var p = new Push { Frame = frame };
            _vk.CmdPushConstants(c, _layout, ShaderStageFlags.All, 0, 16, &p);
            _vk.CmdDispatchIndirect(c, many, at);
            _g.Wait(c);
        }
        sparks?.Invoke(c);
        _vk.CmdBindDescriptorSets(c, PipelineBindPoint.Compute, _layout, 1, 1, &set, 0, null);
        Stamp();
        if (Nvidia.Dlss || Nvidia.Frames) Nvidia.Tell(c, _f.Now, _f.Before, _f.Shift, fresh, depth, _sheets[3]!.Value);
        if (Nvidia.Dlss && (options & Smooth) != 0)
        {
            // how bright the eye takes the picture, which it is told as a picture of one pixel
            var one = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(1, 1, 1) }; var exposure = _sheets[46]!.Value;
            _vk.CmdCopyBufferToImage(c, _expose.Buffer, exposure.Image, ImageLayout.General, 1, &one); _g.Wait(c);
            Nvidia.Smooth(c, light, Renderer.LightUse, _smooth[_n & 1], exposure); _g.Wait(c);
            var both = stackalloc DescriptorSet[] { shared, set }; _vk.CmdBindDescriptorSets(c, PipelineBindPoint.Compute, _layout, 0, 2, both, 0, null);
        }
        else Run("steady", 0, (WholeW + 7) / 8, (WholeH + 7) / 8, slower);
        Stamp();
        End();

        void End()
        {
        for (uint a = 0; a < 11; a++) { int l = a < 6 ? (int)a : 10 - (int)a; Run("glow", a, ((WholeW >> l + 2) + 7) / 8, ((WholeH >> l + 2) + 7) / 8); }
        Run("glow", 11, 1);
        Run("finish", 0, (WholeW + 7) / 8, (WholeH + 7) / 8);
        Stamp();
        _n++;
        }
    }

    /// <summary>The finished light before the film curve, four numbers a pixel.</summary>
    public Half[] Light()
    {
        var picture = _smooth[(_n - 1) & 1];
        var to = _g.Room(W * H * 8, true);
        _g.Once(c => { var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(W, H, 1) }; _vk.CmdCopyImageToBuffer(c, picture.Image, ImageLayout.General, to.Buffer, 1, &copy); });
        var all = new Half[W * H * 4];
        new Span<Half>((void*)to.Mapped, all.Length).CopyTo(all);
        _g.Free(to);
        return all;
    }

    /// <summary>One of its own pictures of half floats, four numbers a pixel (the numbers of fine.glsl's list); for RS Rider, whose light is worked out ahead under the same sky.</summary>
    public Half[] Sheet(int number, out int width)
    {
        var picture = _sheets[number]!.Value; width = (int)picture.Width; var to = _g.Room(picture.Width * picture.Height * 8, true);
        _g.Once(c => { var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(picture.Width, picture.Height, 1) }; _vk.CmdCopyImageToBuffer(c, picture.Image, ImageLayout.General, to.Buffer, 1, &copy); });
        var all = new Half[picture.Width * picture.Height * 4]; new Span<Half>((void*)to.Mapped, all.Length).CopyTo(all); _g.Free(to); return all;
    }

    void Read(QueryPool pool)
    {
        var t = stackalloc ulong[Steps.Length + 1];
        if (_vk.GetQueryPoolResults(_g.Device, pool, 0, (uint)Steps.Length + 1, (nuint)((Steps.Length + 1) * 8), t, 8, QueryResultFlags.Result64Bit) != Result.Success) return;
        for (int i = 0; i < Steps.Length; i++) { double now = (t[i + 1] - t[i]) * (double)_g.TickMs; Taken[i] = Taken[i] == 0 ? now : Taken[i] + (now - Taken[i]) * 0.02; _sum[i] += now; _last[i] = now; }
        _summed++; _slow?.Add(_last);
    }
}
