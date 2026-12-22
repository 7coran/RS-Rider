using Rider.Body.Eyes;
using Rider.Body.Gait;

namespace Rider.Body;

public enum LeanPart : byte { Place, Ride, Left, Back, Right, Done, Unclear }

/// <summary>The short try before steering by leaning: ride a moment as usual, lean left, sit up, lean right. About a quarter of a minute. It is done on the bike, so it goes on by itself.</summary>
public sealed class LeanTry
{
    /// <summary>Shown before the camera is turned on, with the button that turns it on.</summary>
    public const string Ask = "Steer by leaning?", Promise = "Your camera watches which way you lean on the bike. The picture stays on this computer, is never saved and never sent. The camera is off until you press yes, and a red dot shows whenever it's on.";
    public static readonly string[] Tips =
    [
        "Put the camera in front of you, or in front and a little to one side. Your head and both shoulders should show.",
        "Lean with your head and shoulders, both hands on the bars. The bike itself stays where it is.",
        "Leave it off whenever you like. The game finds the way without you steering.",
    ];
    public static readonly string[] Names = ["Place", "Ride", "Left", "Middle", "Right"];

    double last = double.NaN; float good, at, best, calm, lost; int short_; BikeLean.Pose middle, left, spread; readonly List<BikeLean.Pose> many = []; double nextLook; bool showL, showR; (System.Numerics.Vector2 L, System.Numerics.Vector2 R) hands;
    public LeanPart Part { get; private set; }
    public float Progress { get; private set; }
    public string Title { get; private set; } = "Sit on the bike";
    public string Help { get; private set; } = "Your head and both shoulders should show.";
    public bool Done => Part == LeanPart.Done;
    /// <summary>It couldn't tell a lean to the left from one to the right. The camera has to move, then <see cref="Again"/>.</summary>
    public bool Unclear => Part == LeanPart.Unclear;
    public void Again() { short_ = 0; Go(LeanPart.Place); }

    /// <summary>What is in the way, for somebody on a bike: nobody asks to see their feet.</summary>
    public static string Say(Sight s) => s switch
    {
        Sight.Nobody => "I can't see you. Turn the camera until your head and both shoulders show.", Sight.TooDark => "It's too dark to see you. Turn on a light in front of you, not behind you.",
        Sight.SomebodyInTheWay => "Somebody is in the way. I'll wait for you.", _ => "",
    };

    public void See(BikeLean lean, Sight sight, double time)
    {
        var dt = double.IsNaN(last) ? 0 : (float)Math.Clamp(time - last, 0, .3); last = time;
        if (Part is LeanPart.Done or LeanPart.Unclear) return;
        if (Say(sight) != "" || lean.Size <= 0) { good = 0; if (Say(sight) != "") Help = Say(sight); if (Part != LeanPart.Place && (lost += dt) > 3) Go(LeanPart.Place); return; }
        lost = 0; good += dt; at += dt; var now = lean.Now; lean.Sizing = Part == LeanPart.Place;
        switch (Part)
        {
            case LeanPart.Place:
                (Title, Help, Progress) = ("Sit on the bike", "Good. Hands on the bars.", Math.Min(1, good / 1.5f)); if (good > 1.5f) Go(LeanPart.Ride); break;
            case LeanPart.Ride:
                (Title, Help) = ("Ride as usual", "Easy pedalling, both hands on the bars. This is your middle."); Progress = at / 5;
                // the first second and a half still holds how the rider sat down
                if (at > 1.5f && time >= nextLook) { many.Add(now); nextLook = time + .1; }
                if (at >= 5) { hands = lean.Hands; showL = showR = true; Hands(lean); (middle, spread) = Usual(many); Go(LeanPart.Left); } break;
            case LeanPart.Left: (Title, Help) = ("Lean left, and hold", at > 7 ? "A little further. Head and shoulders over to the left." : "Head and shoulders over to the left, hands on the bars."); if (Held(now, dt)) { left = now; Hands(lean); Go(LeanPart.Back); } break;
            case LeanPart.Back:
                (Title, Help) = ("Back to the middle", "Sit as before."); calm = Far(now) < .45f * BikeLean.Apart(left, middle) ? calm + dt : 0; Progress = Math.Min(1, calm / .8f); if (calm > .8f || at > 6) Go(LeanPart.Right); break;
            case LeanPart.Right:
                (Title, Help) = ("Lean right, and hold", at > 7 ? "A little further. Head and shoulders over to the right." : "The same to the right.");
                if (!Held(now, dt)) break; Hands(lean);
                if (lean.Learn(middle, left, now, spread, hands, (showL, showR))) { Go(LeanPart.Done); (Title, Help, Progress) = ("You're set", "Lean and hold to turn. Sit up to go straight on.", 1); }
                else if (short_++ == 0) { Go(LeanPart.Ride); }
                else { Go(LeanPart.Unclear); (Title, Help) = ("I can't tell left from right", "Move the camera in front of you, so that both shoulders show. Then try again."); }
                break;
        }
    }

    void Hands(BikeLean lean) { var (l, r) = lean.Hands; showL &= !float.IsNaN(l.X); showR &= !float.IsNaN(r.X); }
    float Far(in BikeLean.Pose now) => BikeLean.Apart(now, middle);
    /// <summary>Clearly out of the middle, and no longer on the way there.</summary>
    bool Held(in BikeLean.Pose now, float dt)
    {
        var far = Far(now); var least = MathF.Max(.09f, 3.5f * BikeLean.Length(spread));
        if (far < least) { best = calm = Progress = 0; return false; }
        if (far > best * 1.06f) { best = far; calm = 0; } else calm = far > best * .8f ? calm + dt : 0;
        Progress = Math.Min(1, calm / 1); return calm >= 1;
    }
    static (BikeLean.Pose Middle, BikeLean.Pose Spread) Usual(List<BikeLean.Pose> all)
    {
        BikeLean.Pose m = default, v = default;
        for (var i = 0; i < BikeLean.Joints; i++)
        {
            var there = all.Where(p => !float.IsNaN(p[i].X)).Select(p => p[i]).ToArray(); if (there.Length * 2 < all.Count || there.Length == 0) { m[i] = v[i] = new(float.NaN); continue; }
            foreach (var p in there) m[i] += p / there.Length; foreach (var p in there) v[i] += (p - m[i]) * (p - m[i]) / there.Length; v[i] = new(MathF.Sqrt(v[i].X), MathF.Sqrt(v[i].Y));
        }
        return (m, v);
    }
    void Go(LeanPart p) { Part = p; at = best = calm = Progress = good = lost = 0; many.Clear(); nextLook = 0; }
}
