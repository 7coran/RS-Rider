using System.Numerics;
using Sapien.Courses;
using Sapien.Engine;
using Sapien.Events;
using Sapien.Interface;
using Sapien.Online;

namespace Sapien.Game;

/// <summary>An open event as a player sees it: where it is, what is wanted, how far it has come, and what one has earned so far.</summary>
sealed class EventScreen(uint edge, uint thing, uint goal, uint dark)
{
    ShortText _named, _worded;
    string _name = "", _words = "", _people = "";
    int _count = -1, _over;

    Vector3 _barge; int _bargeOf; float _yaw;

    /// <param name="holder">Where somebody else runs with the ribbon.</param>
    public void Draw(Boxes boxes, in EventNews e, Vector3 from, Vector3? holder, double shown, float dt)
    {
        Chests(boxes, in e);
        if (e.Id == 0 || e.State != EventState.Running) return;
        if (e.Goal is GoalKind.Hold or GoalKind.Carry || e.Carries && e.Goal is not (GoalKind.Ribbon or GoalKind.Haul))
        {
            // a ring of low posts round the middle
            float wide = e.Goal == GoalKind.Hold ? EventGround.HoldRadius : EventGround.HoldRadius / 2f;
            for (int i = 0; i < 16; i++) { var p = e.Middle + Maths.Turn(i * 22.5f, new Vector3(0f, 0f, wide)); boxes.Stick(p - Vector3.UnitY * 0.5f, p + Vector3.UnitY * 0.7f, 0.14f, e.Inside ? goal : edge); }
        }
        if (e.Goal == GoalKind.Fires)
        {
            for (int i = 0; i < e.Things; i++)
            {
                // a bowl on a post; what burns in it gets lower until it is out
                float left = Math.Clamp((float)(e.Burns[i] - shown) / EventGround.BurnTicks, 0f, 1f);
                boxes.Stick(e.ThingsAt[i] - Vector3.UnitY * 0.2f, e.ThingsAt[i] + Vector3.UnitY * 1.1f, 0.2f, dark);
                boxes.Put(Pose.Still with { At = e.ThingsAt[i] + Vector3.UnitY * 1.25f }, new(0.9f, 0.3f, 0.9f), dark);
                if (left > 0f) boxes.Put(Pose.Still with { At = e.ThingsAt[i] + Vector3.UnitY * (1.4f + left * 0.7f) }, new(0.5f, 0.2f + left * 1.4f, 0.5f), goal);
            }
            return;
        }
        if (e.Goal == GoalKind.Ribbon)
        {
            // two bands that stream behind whoever has it
            if ((e.Carries ? from : e.Holder != 0 ? holder : e.Things > 0 ? e.ThingsAt[0] : null) is not { } at) return;
            var back = _trail == default || Vector3.Distance(_trail, at) > 12f ? at : _trail;
            _trail = Vector3.Lerp(back, at, 1f - MathF.Exp(-dt * 5f));
            Vector3 high = at + Vector3.UnitY * 2f, end = _trail + Vector3.UnitY * (1.8f + 0.2f * MathF.Sin((float)(shown * 0.12 % 6.283)));
            boxes.Put(Pose.Still with { At = high }, new(0.26f), goal);
            boxes.Stick(high, end, 0.12f, goal); boxes.Stick(high, end - Vector3.UnitY * 0.35f, 0.12f, goal);
            return;
        }
        if (e.Goal == GoalKind.Haul)
        {
            // it flies from hand to hand: where it was a moment ago it still is, almost
            var at = (e.Carries ? from + Vector3.UnitY * 1.35f : e.Holder != 0 ? (holder ?? e.Middle) + Vector3.UnitY * 1.35f : e.ThingsAt[0] + Vector3.UnitY * 0.35f);
            _box = _boxOf != e.Id || Vector3.Distance(_box, at) > 30f ? at : Vector3.Lerp(_box, at, 1f - MathF.Exp(-dt * (Vector3.Distance(_box, at) > 1.2f ? 9f : 30f)));
            _boxOf = e.Id;
            if (e.Strongbox) Chest(boxes, _box, e.Terms);
            float hot = e.Carries ? e.Held / 20f : 0.4f;
            if (!e.Strongbox) boxes.Put(Pose.Still with { At = _box }, new(0.62f, 0.5f, 0.62f), dark);
            if (!e.Strongbox) boxes.Put(Pose.Still with { At = _box }, new(0.66f, 0.1f + hot * 0.34f, 0.66f), goal);
            for (int i = 0; i < 12; i++) { var p = e.ThingsAt[1] + Maths.Turn(i * 30f, new Vector3(0f, 0f, EventGround.There)); boxes.Stick(p - Vector3.UnitY * 0.5f, p + Vector3.UnitY * 0.9f, 0.14f, goal); }
            return;
        }
        if (e.Goal == GoalKind.Convoy)
        {
            // told three times a second: between that it goes on by itself
            (_barge, _yaw) = _bargeOf != e.Id ? (e.Middle, e.Yaw) : (Vector3.Lerp(_barge, e.Middle, 1f - MathF.Exp(-dt * 2.5f)), _yaw + (((e.Yaw - _yaw) % 360f + 540f) % 360f - 180f) * (1f - MathF.Exp(-dt)));
            _bargeOf = e.Id;
            var hull = Pose.Turned(Quaternion.CreateFromAxisAngle(Vector3.UnitY, _yaw / Maths.ToDegrees), _barge);
            void Part(Vector3 at, Vector3 size, uint tone) => boxes.Put(hull with { At = hull.Move(at) }, size, tone);
            Part(new(0f, 0.35f, 0f), new(4.6f, 1.3f, 16f), dark);
            for (int i = 0; i < 4; i++) Part(new(i % 2 * 0.6f - 0.3f, 1.6f, -4f + i * 3f), new(2.8f, 1.3f, 2.2f), thing);
            Part(new(0f, 2.4f, -7f), new(0.18f, 3.6f, 0.18f), dark);
            Part(new(0f, 4.3f, -7f), new(0.7f), e.Raiders > 0 || e.Lies ? edge : goal);
            return;
        }
        for (int i = 0; i < e.Things; i++) boxes.Put(Pose.Still with { At = e.ThingsAt[i] + Vector3.UnitY * 0.45f }, new(0.8f, 0.7f, 0.8f), thing);
        if (e.Carries) boxes.Put(Pose.Still with { At = from + Vector3.UnitY * 2.35f }, new(0.6f, 0.5f, 0.6f), thing);
    }

    Vector3 _trail, _box;
    int _boxOf;

    /// <summary>What E does here, or null.</summary>
    public static string? Prompt(in EventNews e, Vector3 feet)
    {
        if (e is { Id: > 0, Goal: GoalKind.Haul, Carries: true, State: EventState.Running }) return "Throw it where you look";
        for (int i = 0; i < e.Offered; i++) if (Vector3.DistanceSquared(e.Offers[i], feet) < EventGround.OfferReach * EventGround.OfferReach) return Takes[i];
        return null;
    }
    static readonly string[] Takes = ["Take the strongbox", "Take it, twice the raiders after you", "Take the fragile one"];
    static readonly string[] OfferNames = ["Strongbox", "Strongbox, hunted", "Strongbox, fragile"], OfferTells = ["Raiders will come for it", "Twice the raiders, better pay", "Breaks at its third fall, better pay"];
    ShortText _offerOf; short _offerFar; readonly string[] _offers = ["", "", ""];

    /// <summary>Told apart by shape: a plain chest, one with three claws' marks standing on it, one that is tall and thin.</summary>
    void Chests(Boxes boxes, in EventNews e)
    {
        for (int i = 0; i < e.Offered; i++) Chest(boxes, e.Offers[i] + Vector3.UnitY * 0.35f, (BoxTerms)i);
    }
    void Chest(Boxes boxes, Vector3 at, BoxTerms terms)
    {
        var size = terms == BoxTerms.Fragile ? new Vector3(0.45f, 0.85f, 0.45f) : new(0.95f, 0.55f, 0.6f);
        boxes.Put(Pose.Still with { At = at }, size, dark);
        for (int i = -1; i <= 1; i += 2) boxes.Put(Pose.Still with { At = at + Vector3.UnitX * (size.X * 0.3f * i) }, new(0.1f, size.Y + 0.05f, size.Z + 0.05f), goal);
        if (terms == BoxTerms.Hunted) for (int i = -1; i <= 1; i++) boxes.Stick(at + new Vector3(i * 0.25f, 0.3f, 0f), at + new Vector3(i * 0.25f + 0.12f, 0.75f, 0f), 0.08f, goal);
    }

    /// <summary>What a giant's shell asks of everybody at once.</summary>
    static readonly string[] JobNames = ["Hold the chains", "Break the bells", "Bring embers to its feet"];

    /// <summary>From afar only where it is; up close all of it.</summary>
    /// <param name="strong">Where a creature stands that the event is about.</param><param name="find">Where a place in the world lies on the picture, in panel units.</param>
    /// <param name="over">Told once how it ended: what happened, and what the player got.</param>
    public void Interface(DoingsScreen on, WorldSigns.Place find, in EventNews e, Vector3? strong, Vector3? holder, Vector3 feet, double tick, Action<string, string> over)
    {
        if (!_named.Is(in e.Name)) (_named, _name) = (e.Name, e.Name.ToString());
        if (!_worded.Is(in e.Words)) (_worded, _words) = (e.Words, e.Words.ToString());
        bool runs = e.Id != 0 && e.State == EventState.Running;
        if (e.Id != 0 && !runs && _over != e.Id)
        {
            _over = e.Id;
            if (e.Medal != Medal.None || e.Inside)
                over(e.State == EventState.Won ? "Event won" : "Event lost", e.Medal switch { Medal.Gold => "GOLD FOR YOU", Medal.Silver => "SILVER FOR YOU", Medal.Bronze => "BRONZE FOR YOU", _ => "YOU DID NOT TAKE PART" });
        }
        if (e.Offered > 0)
        {
            if (!_offerOf.Is(in e.OfferTo) || _offerFar != e.OfferMetres)
            {
                (_offerOf, _offerFar) = (e.OfferTo, e.OfferMetres);
                for (int i = 0; i < _offers.Length; i++) _offers[i] = $"{e.OfferMetres} m to {e.OfferTo}. {OfferTells[i]}";
            }
            // all of it only of the one one stands at, or three texts lie over each other
            for (int i = 0; i < e.Offered; i++)
                if (Vector3.DistanceSquared(e.Offers[i], feet) is var d && d < 20f * 20f && find(e.Offers[i] + Vector3.UnitY * 1.7f, out var p)) on.Point(p, OfferNames[i], d < 3f * 3f ? _offers[i] : "", false);
        }
        if (!runs || !e.Inside) on.SetEvent("", "", -1, 0f, 0, 0, "", 0);
        if (!runs) return;
        float far = Vector3.Distance(e.Middle, feet);
        if (!e.Inside)
        {
            if (find(e.Middle + Vector3.UnitY * 7f, out var s)) on.Point(s, _name, DoingsScreen.Metres(far));
            return;
        }
        int count = e.Goal == GoalKind.Ribbon ? 1000 + e.Held : e.Strongbox && e.Terms == BoxTerms.Fragile ? 4000 + e.Held : e.Goal == GoalKind.Haul && !e.Strongbox && e.Held > 1 ? 3000 + e.Held : e.Goal == GoalKind.Convoy && (e.Lies || e.Raiders > 0) ? 2000 + (e.Lies ? 0 : e.Raiders) : e.People;
        if (count != _count) (_count, _people) = (count, count >= 4000 ? e.Held == 1 ? "One more fall and it breaks" : $"It takes {e.Held - 1} more falls" : count >= 3000 ? $"Your hands are {(e.Held > 13 ? "burning" : e.Held > EventGround.CoolEnough * 20f ? "hot" : "warm")}" : count >= 2000 ? (e.Lies ? "Nobody goes along with it" : e.Raiders == 1 ? "1 raider holds it up" : $"{e.Raiders} raiders hold it up") : count >= 1000 ? $"You had it for {e.Held} s" : count == 1 ? "1 helping" : $"{count} helping");
        on.SetEvent(_name, _words, Math.Max(0, (int)((e.Ends - tick) / 60.0)), e.Progress / 200f, e.Stage, e.Stages, _people, e.Medal switch { Medal.Gold => 3, Medal.Silver => 2, Medal.Bronze => 1, _ => 0 });
        bool shell = e.Goal == GoalKind.Unshell && e.Giant.Body != 0;
        for (int i = 0; i < JobNames.Length; i++) on.SetJob(i, shell ? JobNames[i] : null, e.Giant.Done[i], e.Giant.Hands[i], (int)e.Giant.Mine == i + 1);
        void Mark(Vector3 at) { if (find(at, out var p)) on.Point(p, "", ""); }
        if (strong is { } who) Mark(who + Vector3.UnitY * 2.9f);
        if (e.Goal == GoalKind.Haul)
        {
            if (find(e.ThingsAt[1] + Vector3.UnitY * 3f, out var end)) on.Point(end, _words, DoingsScreen.Metres(Vector3.Distance(e.ThingsAt[1], feet)));
            if (!e.Carries) Mark((e.Things > 0 ? e.ThingsAt[0] : holder ?? e.Middle) + Vector3.UnitY * 2.6f);
            return;
        }
        if (e.Goal is GoalKind.Fires or GoalKind.Ribbon or GoalKind.Convoy)
        {
            // only what wants somebody: a fire that is out or nearly, the ribbon, a barge that lies
            if (e.Goal == GoalKind.Fires) { for (int i = 0; i < e.Things; i++) if (e.Burns[i] < tick + 180) Mark(e.ThingsAt[i] + Vector3.UnitY * 2.4f); }
            else if (e.Goal == GoalKind.Convoy) { if (far > EventGround.Company * 0.7f || e.Lies) Mark(e.Middle + Vector3.UnitY * 5f); }
            else if (!e.Carries && (holder ?? (e.Things > 0 ? e.ThingsAt[0] : null)) is { } at) Mark(at + Vector3.UnitY * 2.6f);
            return;
        }
        if (e.Carries || e.Goal == GoalKind.Hold && far > EventGround.HoldRadius) Mark(e.Middle + Vector3.UnitY * 2f);
        else if (e.Goal == GoalKind.Carry || shell && e.Giant.Done[2] < 100) for (int i = 0; i < e.Things; i++) Mark(e.ThingsAt[i] + Vector3.UnitY * 1.4f);
    }
}
