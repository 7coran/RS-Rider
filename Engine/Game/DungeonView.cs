using System.Numerics;
using Sapien.Dungeon;
using Sapien.Engine;
using Sapien.Foes;
using Sapien.Loot;
using Sapien.Net;
using Sapien.Skills;
using Sapien.Zone;

namespace Sapien.Game;

/// <summary>
/// The extraction dungeon as its player sees it: the run's arrangement, doors and lamps, what lies about, what E
/// does here, and the dark between two places. Ways out are plain shapes only where there are no finished models. Screens read <see cref="Goods"/> and
/// <see cref="Run"/> and call <see cref="Ask"/> (OwnRaid, RaidMap).
/// </summary>
sealed class DungeonView(DungeonPlace place, TwoGrounds solids, Scene scene, uint[] rarities, (uint dark, uint pale, uint wood, uint glow) tones, Rubble rubble, Bundles bundles)
{
    /// <summary>What this player owns down there and the run they are on; and what everybody inside is told.</summary>
    public RaidGoods Goods;
    public RaidScene Run;
    public DungeonPlace Place => place;
    /// <summary>The finished models, or null where there are only greys.</summary>
    public DungeonModels? Models { get; init; }
    public RaidLayout Layout => place.Layout;

    readonly ItemRequests _line = new();
    int _tick, _turned;
    int? _shown;
    float _time;
    string? _why;

    BrokenBits _broken;
    int _brokenOf;

    /// <summary>What broke since the last picture and is near flies apart; what was broken before this player saw it just isn't there.</summary>
    void Break(Vector3 feet, IReadOnlyList<BodyNews> others)
    {
        bool live = _brokenOf == Run.Seed;
        for (int w = 0; w < BrokenBits.Words; w++)
        {
            ulong now = Run.Broken[w] & ~_broken[w];
            for (; live && now != 0; now &= now - 1)
            {
                int i = w * 64 + BitOperations.TrailingZeroCount(now);
                if (i >= Layout.Breakables.Length) break;
                ref readonly var b = ref Layout.Breakables[i];
                if (Vector3.DistanceSquared(b.Middle, feet) > 45f * 45f) continue;
                var from = feet;
                foreach (var o in others) if (o.Kind == Sapien.Combat.BodyKind.Person && o.Foe.Id == 0 && Vector3.DistanceSquared(o.Feet, b.Middle) < Vector3.DistanceSquared(from, b.Middle)) from = o.Feet;
                rubble.Burst(in b, from);
            }
        }
        (_broken, _brokenOf) = (Run.Broken, Run.Seed);
    }

    /// <summary>The player is down there.</summary>
    public bool Below { get; private set; }
    /// <summary>They are on a guild's expedition, which is under the ground too but not in the dungeon.</summary>
    public bool InDepths { get; private set; }
    static readonly Vector3[] s_depthLamps = [.. Guild.Depths.Lamps()];

    /// <summary>Asks the server for a change; requests run in order.</summary>
    public bool Ask(RaidOp op, int a = 0, int b = 0) => _line.Ask(RaidDesk.Index(op), a, b);
    public int Waiting => _line.Count;
    /// <summary>How a request went.</summary>
    public Action<RaidOp, LootResult>? Answered;

    /// <summary>What a player's own game knows of the exits: those it has not seen count as open.</summary>
    int Open => ~Goods.Exits | Goods.OpenExits;

    /// <summary>Before this player's own tick.</summary>
    /// <param name="depths">The expedition this player is on.</param>
    public void Tick(int tick, ILink link, in Guild.DepthsNews depths)
    {
        solids.Depths.Follow(in depths);
        _tick = tick;
        bool news = link.Raided(ref Goods, ref Run);
        Known |= news;
        if (news && _shown != Run.Seed) { _shown = Run.Seed; var chosen = place.Chosen(Run.Seed); if (Models != null) Models.Arrange(chosen); else scene.Arrange(chosen); }
        if (Below) Models?.Follow(in Run, in Goods, tick);
        solids.Follow(in Run, tick);
    }

    /// <summary>Once for every input, after gear has had its turn.</summary>
    public void Send(ref PlayerInput input)
    {
        if (_line.Count == 0) return;
        byte done = _line.Answered(Goods.Ack);
        if (done != 0) Answered?.Invoke(RaidDesk.Op(done), Goods.Result);
        _line.Send(Goods.Ack, ref input.EditIndex, ref input.EditValue);
    }

    /// <summary>E does something here; <paramref name="thing"/> is None for loose things and what is open.</summary>
    public bool InReach(Vector3 feet, out RaidThing thing)
    {
        thing = default;
        if (Goods.RideTick != 0) return false;
        if (Goods.OpenStash != 0 || Goods.HoldEnd != 0) return true;
        bool found = Layout.Find(feet, in Goods, in Run, _tick, Open, out thing, out _why);
        if (Goods.Inside && Run.Nearest(feet, RaidSense.PileReach, out float far) != 0 && (!found || far <= Belongings.Distance(feet, thing.At))) { thing = default; return true; }
        return found;
    }

    /// <summary>What E would do here, why it does nothing, or null.</summary>
    public string? Prompt(Vector3 feet)
    {
        if (Goods.OpenStash != 0) return Goods.Seen < Goods.Count ? "Searching" : "Take everything";
        if (Goods.LeaveTick != 0) return "Leaving, stay here";
        if (!InReach(feet, out var it)) return _why;
        return it.Kind switch
        {
            InteractKind.RaidGate => "Into the undercroft",
            InteractKind.RaidExit => Layout.Exits[it.Index].NoPack && Goods.WearsPack ? "Send one find ahead" : $"Leave by {Layout.Exits[it.Index].Name}",
            InteractKind.RaidStash => Layout.Containers[it.Index].Prompt,
            InteractKind.RaidDoor => $"Unlock {Layout.Doors[it.Index].Name}",
            InteractKind.RaidLever => "Start the winch",
            InteractKind.RaidLamp => Run.IsOut(it.Index) ? "Light the lamps" : "Put out the lamps",
            InteractKind.RaidTask => "For your task",
            _ => "Look through",
        };
    }

    // ---------------------------------------------------------------- a picture

    /// <summary>Once a picture, before the camera follows: a ride turns the player round in the dark.</summary>
    public void Frame(PlayerCamera camera, Vector3 feet, double shown, float dt)
    {
        _time += dt;
        bool deep = Guild.Depths.Within(feet);
        if (deep && !InDepths) camera.Look(0f, 5f);
        InDepths = deep;
        Below = feet.Y < DungeonPlace.Ceiling && !InDepths;
        Models?.Seen(Below);
        if (Goods.RideTick != 0 && _turned != Goods.RideTick && shown >= Goods.RideTick + Raider.RideSeconds * 30f) { _turned = Goods.RideTick; camera.Look(Goods.RideYaw, 5f); }
    }

    static readonly Comparer<Lamp> s_nearest = Comparer<Lamp>.Create((a, b) => a.Closest.CompareTo(b.Closest));
    /// <summary>Adds the lamps that burn nearest to the eye, for the renderer.</summary>
    public void Lights(List<Lamp> lamps, Vector3 eye, int most = 40)
    {
        int first = lamps.Count;
        if (InDepths) foreach (var at in s_depthLamps) if (Vector3.Distance(at, eye) is < 110f and var near) lamps.Add(new() { At = at, Range = 45f, Colour = new Vector3(1f, 0.86f, 0.7f) * 400f, Closest = near });
        if (!Below && !InDepths) return;
        if (Below) for (int i = 0; i < Layout.Lamps.Length; i++)
        {
            ref readonly var l = ref Layout.Lamps[i];
            if (Run.IsOut(l.Cord) || l.Number > 0 && Layout.ArrangementOf(Run.Seed, l.Room) != l.Number) continue;
            float far = Vector3.Distance(l.At, eye);
            if (far > l.Reach + 70f) continue;
            lamps.Add(new() { At = l.At, Range = l.Reach, Colour = Models?.Shine(i) ?? new Vector3(1f, 0.55f, 0.24f) * (l.Reach * 0.9f), Closest = far });
        }
        if (Goods.Lantern) lamps.Add(new() { At = eye, Range = RaidLight.LanternReach, Colour = new Vector3(1f, 0.75f, 0.45f) * 8f, Closest = 0f });
        lamps.Sort(first, lamps.Count - first, s_nearest);
        if (lamps.Count > first + most) lamps.RemoveRange(first + most, lamps.Count - first - most);
        foreach (ref var l in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(lamps)[first..]) l.Closest = 0f;
    }

    public void Draw(Boxes boxes, Vector3 feet, IReadOnlyList<BodyNews> others, double shown, float dt)
    {
        Hold(shown, dt);
        if (!Below) { Givers?.Frame(feet, LooksIntoLocker, dt); Front(boxes, feet); return; }
        Givers?.Hide();
        bool Near(Vector3 at, float within) => Vector3.DistanceSquared(at, feet) < within * within;
        Break(feet, others);
        rubble.Draw(solids, dt);
        for (int i = 0; i < Layout.Breakables.Length && Models == null; i++)
        {
            ref readonly var b = ref Layout.Breakables[i];
            if (!Near(b.Middle, 60f) || Run.Broken.Has(i) || !Layout.Stands(in b, Run.Seed)) continue;
            boxes.Put(Pose.Still with { At = b.Middle }, b.High - b.Low, b.Of switch { RaidLayout.Stuff.Wood => tones.wood, RaidLayout.Stuff.Clay => tones.pale, _ => tones.dark });
        }
        for (int i = 0; i < Layout.Containers.Length && Models == null; i++)
        {
            var c = Layout.Stands(i, Run.Seed);
            var at = RaidLayout.V(c);
            if (!Near(at, 30f) || !Layout.IsThere(i, Run.Seed) || Goods.SeenEmpty[i]) continue;
            boxes.Put(Pose.Yaw(c.W, at + Vector3.UnitY * 1.15f), new(0.1f, 0.1f, 0.1f), rarities[2]);     // a mark over what can be searched
        }
        for (int i = 0; i < RaidHoard.MaxLoose; i++)
            if (Run.Loose[i] is { Id: not 0 } m && Near(m.At, 60f)) bundles.Put(m.At, m.Id * 77f, m.Source == RaidSource.Fallen);
        foreach (var e in Models == null ? Layout.Exits : []) if (Near(e.At, 60f)) boxes.Put(Pose.Yaw(e.Yaw, e.At + Vector3.UnitY * 1.2f), new(1.2f, 0.06f, 0.06f), rarities[4]);
        for (int i = 0; i < Layout.Doors.Length && Models == null; i++)
            if (!Run.IsOpen(i, _tick) && Near(Layout.Doors[i].At, 80f)) boxes.Put(Pose.Still with { At = (Layout.Doors[i].Low + Layout.Doors[i].High) / 2f }, Layout.Doors[i].High - Layout.Doors[i].Low, tones.wood);
        for (int i = 0; i < Layout.Cords.Length && Models == null; i++)
            if (Near(Layout.Cords[i].at, 25f)) boxes.Stick(Layout.Cords[i].at + Vector3.UnitY * 1.2f, Layout.Cords[i].at + Vector3.UnitY * 2.6f, 0.03f, tones.pale);
        if (Models == null && Layout.Lever is { } lever && Near(lever, 60f)) boxes.Stick(lever, lever + new Vector3(0.3f, 1.3f, 0f), 0.09f, Run.LeverRuns(_tick) ? tones.glow : tones.dark);
        foreach (var l in Models == null ? Layout.Lamps : [])
            if (Near(l.At, 70f) && !Run.IsOut(l.Cord) && (l.Number == 0 || Layout.ArrangementOf(Run.Seed, l.Room) == l.Number)) boxes.Put(Pose.Still with { At = l.At }, new(0.16f), tones.glow);
    }

    /// <summary>The four before the gate and the Locker, where their models are packed.</summary>
    /// <summary>The server has told what this player owns here.</summary>
    public bool Known { get; private set; }
    public Givers? Givers;
    /// <summary>The city stands finished round the gate, the gate too.</summary>
    public bool Finished;
    /// <summary>This player has the Locker open.</summary>
    public bool LooksIntoLocker;

    /// <summary>The gate, the Locker and those who give work, in plain shapes for whatever has no model.</summary>
    void Front(Boxes boxes, Vector3 feet)
    {
        if (Vector3.DistanceSquared(Layout.Gate, feet) > 150f * 150f) return;
        if (!Finished) boxes.Put(Pose.Yaw(Layout.OutsideYaw, Layout.Gate + Vector3.UnitY * 1.4f), new(2.4f, 2.8f, 0.2f), tones.dark);
        if (Givers is not { HasLocker: true }) boxes.Put(Pose.Yaw(Layout.OutsideYaw, Layout.Locker + Vector3.UnitY * 0.8f), new(1.4f, 1.6f, 0.6f), tones.wood);
        foreach (var g in Givers == null ? Layout.Givers : []) boxes.Put(Pose.Still with { At = g + Vector3.UnitY * 0.85f }, new(0.45f, 1.7f, 0.35f), rarities[1]);
    }

    /// <summary>How dark the picture is on the way between two places, 0 to 1.</summary>
    public float Dark(double shown)
    {
        if (Goods.RideTick == 0) return Math.Clamp(_dark, 0f, 1f);
        float t = ((float)shown - Goods.RideTick) / (Raider.RideSeconds * 60f);
        return Math.Clamp(MathF.Min(t, Models != null ? 1f : 1f - t) * 3.2f, 0f, 1f);
    }

    float _dark, _waited;
    // after a ride it stays dark until what is nearest has come, but never long
    void Hold(double shown, float dt)
    {
        if (Models == null) return;
        if (Goods.RideTick != 0) { (_dark, _waited) = (Dark(shown), 0f); return; }
        if (_dark <= 0f) return;
        _waited += dt;
        if (Models.Ready || _waited > 4f) _dark -= dt * 3f;
    }
}
