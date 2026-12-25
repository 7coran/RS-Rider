using System.Numerics;

namespace Rider.Body.Eyes;

/// <summary>Why the player can't be followed, in the order in which it should be told.</summary>
public enum Sight : byte { Good, Nobody, TooDark, TooClose, TooFar, LegsHidden, SomebodyInTheWay }

public static class Sights
{
    /// <summary>Steps can be told: without the legs too, by head and shoulders.</summary>
    public static bool Works(this Sight s) => s is Sight.Good or Sight.LegsHidden;
}

/// <summary>
/// Follows one person from picture to picture and stays with them when others walk by. The joints of the last picture say where to look in the next, so the finder only runs at the start,
/// after losing somebody, and a little more than once a second to see who else is there.
/// </summary>
public sealed class Watcher : IDisposable
{
    readonly PoseNet pose; readonly PersonNet person; readonly List<(Box Box, float Sure)> people = [];
    Box box; Box home, found; float face; double looked = -10, lost = -10, sawAt = -10; float trunk; bool has;
    public Sight Sight { get; private set; } = Sight.Nobody;
    /// <summary>How many people were in the picture at the last look.</summary>
    public int People { get; private set; }
    public float Light { get; private set; }
    public bool Has => has;
    /// <summary>Somebody on a bike: the bars, a table or the edge of the picture may hide the hips and legs, so only head and shoulders have to show.</summary>
    public bool Seated { get; init; }

    /// <param name="folder">Where pose.onnx and person.onnx are.</param>
    public Watcher(string folder, int threads = 2) { pose = new(Path.Combine(folder, "pose.onnx"), threads); person = new(Path.Combine(folder, "person.onnx")); }

    public bool Look(Picture p, out Skeleton s)
    {
        s = default; if (p.Time < looked) Forget(); // the clock was set back
        var due = p.Time - looked > (has ? .8 : .15);
        if (due) { looked = p.Time; Light = p.Light(); person.Look(p, people); People = people.Count(x => x.Sure > .45f && x.Box.Size.Y > p.High * .25f); }
        if (!has)
        {
            if (!due) return false;
            if (!Choose(p)) { Sight = Light < .06f ? Sight.TooDark : Sight.Nobody; return false; }
        }
        s = pose.Look(p, box); if (!Seated) Edge(p, ref s);
        var next = s.Around(); float sure = (s[Joint.ShoulderL].Z + s[Joint.ShoulderR].Z + s[Joint.HipL].Z + s[Joint.HipR].Z) / 4; var top = (s[Joint.ShoulderL].Z + s[Joint.ShoulderR].Z) / 2; if (Seated) sure = top;
        var gap = Math.Max(1 / 60f, (float)(p.Time - sawAt));
        // whoever stands so close that the picture ends at the chest is still there
        var hips = s.Has(Joint.HipL, Joint.HipR); var near = !Seated && !hips && Head(s, gap, ref next); if (near) sure = Math.Max(sure, Math.Max(top, s[Joint.Nose].Z));
        if (next.Empty || sure < .3f) return Lose(p, Light < .06f ? Sight.TooDark : Sight.Nobody);
        // guessed hips jump about, so a seated rider is measured by the box
        var t = Seated ? next.Size.Length() * .4f  : hips ? (s.Shoulders - s.Hips).Length() : top < Skeleton.Sure ? face * Gait.Whole.Heads * Gait.Whole.Usual : (s.Point(Joint.ShoulderL) - s.Point(Joint.ShoulderR)).Length() * Gait.Whole.Usual;
        // somebody walked in front: the joints jump to another body, of another size or at another place, faster than anybody moves
        if (sawAt > 0 && gap < .5f && trunk > 0 && (next.Middle.X - box.Middle.X is var dx && MathF.Abs(dx) > trunk * (.35f + 4 * gap) || !Seated && t > trunk * 1.8f)) return Lose(p, Sight.SomebodyInTheWay);
        trunk = trunk <= 0 ? t : trunk + (t - trunk) * Math.Min(1, gap * 3); sawAt = p.Time; box = next;
        home = home.Empty ? next : new(Vector2.Lerp(home.A, next.A, gap * .3f), Vector2.Lerp(home.B, next.B, gap * .3f));
        if (due) foreach (var (b, _) in people) if (b.Shared(next) > next.Area * .6f) { found = b; break; }
        if (due && Stranger(next)) return Lose(p, Sight.SomebodyInTheWay);
        // legs that come back into the picture are outside the box of the joints: the finder knows
        if (due && !Seated) foreach (var (b, _) in people) if (b.Shared(next) > next.Area * .8f && b.Size.Y > next.Size.Y * 1.2f && b.Size.X < next.Size.X * 1.8f) { box = new(Vector2.Min(b.A, next.A), Vector2.Max(b.B, next.B)); break; }
        Sight = Judge(p, s); return true;
    }

    /// <summary>What lies below the picture is guessed to be at its edge, and quite surely so. Those joints are not seen.</summary>
    static void Edge(Picture p, ref Skeleton s) { for (var j = Joint.ShoulderL; j <= Joint.AnkleR; j++) if (s[j].Y > p.High * .985f) s[j] = s[j] with { Z = Math.Min(s[j].Z, .2f) }; }

    /// <summary>
    /// Somebody at a desk: the picture ends at the chest, and a microphone or the edge hides a shoulder now and then. The head alone holds them, and the box is reckoned from it,
    /// so that it doesn't shrink to the face when the shoulders are gone for a picture.
    /// </summary>
    bool Head(in Skeleton s, float gap, ref Box next)
    {
        if (!s.Has(Joint.Nose)) return false;
        var e = Gait.Whole.Face(s); if (e > 0) face = face <= 0 ? e : face + (e - face) * Math.Min(1, gap * 3); if (face <= 0) return false;
        var n = s.Point(Joint.Nose); Box b = new(n - new Vector2(1.6f, 1.1f) * face, n + new Vector2(1.6f, 2.3f) * face); if (!next.Empty) b = new(Vector2.Min(b.A, next.A), Vector2.Max(b.B, next.B));
        next = b; return true;
    }

    /// <summary>The finder sees a person, but not where the joints are: the joints hang on a chair or a coat.</summary>
    bool Stranger(Box mine) => people.Count > 0 && people[0].Sure > .6f && people.All(o => o.Box.Shared(mine) < mine.Area * .25f);

    /// <summary>Who is the player: whoever stands where the player stood, else the largest and most central.</summary>
    bool Choose(Picture p)
    {
        var best = -1f; Box pick = default;
        foreach (var (b, sure) in people)
        {
            var middle = 1 - Math.Abs(b.Middle.X / p.Wide - .5f); var tall = b.Size.Y / p.High;
            var was = !home.Empty && p.Time - lost < 20 ? b.Same(home) * 2 : 0;
            var v = sure * .3f + tall + middle * .5f + was; if (tall < .2f || v <= best) continue; best = v; pick = b;
        }
        if (best < 0) return false;
        // somebody else crossing right in front of the camera is not the player: wait a moment for the player's own place to show again
        if (!home.Empty && p.Time - lost < 2.5 && pick.Same(home) < .3f && pick.Same(found) < .3f) return false;
        if (p.Time - lost > 20) home = default;
        (box, found, has, sawAt, trunk, face) = (pick, pick, true, -10, 0, 0); return true;
    }

    /// <summary>For looking into films: why the player was lost.</summary>
    public string Note { get; private set; } = "";
    bool Lose(Picture p, Sight why) { Note = $"{p.Time:0.00} {why} at {box}"; has = false; Sight = why; lost = p.Time; looked = p.Time - .1; return false; }
    public void Forget() { has = false; home = found = default; looked = lost = sawAt = -10; }

    Sight Judge(Picture p, in Skeleton s)
    {
        if (Seated) return Sight.Good;
        if (s.Has(Joint.KneeL, Joint.KneeR)) return trunk / p.High < .085f ? Sight.TooFar : Sight.Good;
        // the head has to fit, and a little room to lean
        return (s.Has(Joint.ShoulderL, Joint.ShoulderR) ? (s.Point(Joint.ShoulderL) - s.Point(Joint.ShoulderR)).Length() : face * Gait.Whole.Heads) > p.Wide * .75f ? Sight.TooClose : Sight.LegsHidden;
    }
    public void Dispose() { pose.Dispose(); person.Dispose(); }
}
