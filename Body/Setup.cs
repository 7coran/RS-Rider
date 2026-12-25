using Rider.Bike;
using Rider.Body.Eyes;
using Rider.Body.Gait;

namespace Rider.Body;

public enum Part : byte { Place, Stand, Jog, Aside, Sprint, Done }

/// <summary>
/// The one screen before the first run: stand in the picture, jog as if chatting, step to the right, and a short sprint for those who want one. About a minute and a half.
/// This is the text and the order; the game draws it beside the stick figure. Everything can be done from two metres away: it goes on by itself, a raised hand skips.
/// </summary>
public sealed class Setup
{
    /// <summary>Shown before the camera is turned on, with the button that turns it on.</summary>
    public const string Ask = "Run with your camera?", Promise = "Your camera watches how you move. The picture stays on this computer, is never saved and never sent. The camera is off until you press yes, and a red dot shows whenever it's on.";
    /// <summary>Asked of a player who was measured before, once after every start of the game.</summary>
    public const string AskAgain = "Switch your camera on?";
    public static readonly string[] Again = ["It sees how you move and finds you by itself. Only a stick figure is ever shown.", "J switches it off at any moment. It also goes off when you pedal, or go back to the bike.", "Without it you ride by bike or with the keyboard."];
    /// <summary>Shown once, before the first run.</summary>
    public static readonly string[] Safety =
    [
        "Clear two metres around you. Mind low lamps, rugs and pets.", "Wear shoes, and have water nearby.",
        "Stop if something hurts, or you feel dizzy. With a heart condition, an injury or in pregnancy, ask your doctor first.", "Sore knees, or no wish to run? Choose walking. The whole game works that way too.",
    ];

    const float JogFor = 32, Warm = 14, SprintFor = 7;
    double since = double.NaN, last = double.NaN; float good, sum, most; int n; bool gentle;
    public Part Part { get; private set; }
    /// <summary>How far this part has come, 0 to 1.</summary>
    public float Progress { get; private set; }
    public string Title { get; private set; } = "Step into the picture";
    /// <summary>One plain sentence: what to do now, or what is in the way.</summary>
    public string Help { get; private set; } = "Stand about two and a half metres away, with your whole body in the picture if you can. Head and shoulders are enough.";
    public bool Done => Part == Part.Done;

    public bool Gentle => gentle;

    /// <param name="gentle">Walking or marching, for low impact: one foot stays on the floor, so the last seconds are brisk steps and no sprint.</param>
    public Setup(bool gentle = false) => this.gentle = gentle;

    /// <summary>What is in the way, in words that say what to do about it.</summary>
    public static string Say(Sight s) => s switch
    {
        Sight.Nobody => "I can't see you. Stand in front of the camera, about two and a half metres away.",
        Sight.TooDark => "It's too dark to see you. Turn on a light in front of you, not behind you.",
        Sight.TooClose => "A little further back, please. Your head and shoulders should show.",
        Sight.TooFar => "Come a little closer.",
        Sight.LegsHidden => "I can't see your legs. That's fine, I'll count your steps by your head and shoulders.",
        Sight.SomebodyInTheWay => "Somebody is in the way. I'll wait for you.",
        _ => "",
    };

    /// <summary>For whoever isn't found in OBS's picture: it is the whole stream unless they say otherwise.</summary>
    public const string WholeStream = "I can't find you in the picture from OBS. In OBS, press the cog beside Start Virtual Camera, choose Source and your webcam, then stop and start it.";

    internal void Pressed(Press p)
    {
        if (p == Press.Back && Part is Part.Jog or Part.Aside or Part.Sprint) Go(Part.Stand);
        else if (p == Press.Ok && Part is Part.Aside or Part.Sprint) skip = true;
    }
    bool skip;

    /// <summary>One picture's worth of it. The jogger calls this by itself.</summary>
    public void See(Jogger j, Sight sight, double time)
    {
        var dt = double.IsNaN(last) ? 0 : (float)Math.Clamp(time - last, 0, .3); last = time; if (double.IsNaN(since)) since = time;
        if (Part == Part.Done) return;
        if (!sight.Works()) { good = 0; if (Part == Part.Place || Say(sight) != "") Help = Say(sight); if (Part != Part.Place && (lostFor += dt) > 3) Go(Part.Place); return; }
        lostFor = 0; good += dt;
        switch (Part)
        {
            case Part.Place:
                (Title, Help, Progress) = ("Step into the picture", sight == Sight.LegsHidden ? Say(sight) : "Good. Stay there.", Math.Min(1, good / 1.5f));
                if (good > 1.5f) Go(Part.Stand); break;
            case Part.Stand:
                (Title, Help) = ("Stand still", "Arms down, feet a little apart. This is your middle.");
                still = j.Going ? 0 : still + dt; Progress = Math.Min(1, still / 2);
                if (still > 2) { j.Centre(); Go(Part.Jog); } break;
            case Part.Jog:
                (Title, Help) = (gentle ? "Walk or march on the spot" : "Jog on the spot", at < Warm ? "As easy as you like. You should still be able to chat." : "Lovely. Keep that pace, as if you're chatting.");
                if (!j.Going) { if (at > 1) Help = "Keep going. Lift your feet clear of the floor."; break; }
                at += dt; Progress = at / JogFor;
                if (at > Warm) { sum += j.Working * dt; rates += j.Pace * dt; lifts += j.Lifting * dt; n++; counted += dt; }
                if (at >= JogFor && n > 20) { j.Who = j.Who with { Chat = sum / counted, Rate = rates / counted, Lift = lifts / counted, Gentle = gentle, Sprint = 0, ChatPulse = 0, Guessed = false, Other = j.Who.Gentle == gentle ? j.Who.Other : null }; Go(Part.Aside); }
                break;
            case Part.Aside:
                (Title, Help) = ("Step to your right", "One step to the side, then back. That's how you steer and dodge.");
                Progress = Math.Min(1, MathF.Abs(j.Aside) / .5f);
                // whichever way the camera says that was: it was to the right
                if (MathF.Abs(j.Aside) > .5f) { if (j.Aside < 0) j.Who = j.Who with { Mirrored = !j.Who.Mirrored }; Go(Part.Sprint); }
                else if (skip) Go(Part.Sprint);
                // at a desk there may be no room to step aside, and a hand over the head is out of the picture
                else if (sight == Sight.LegsHidden) { Help = "One step to the side, or lean over, then back. No room? Wait a moment, this can be left out."; if ((at += dt) > 14) Go(Part.Sprint); }
                break;
            case Part.Sprint:
                (Title, Help) = gentle ? ("Seven seconds, brisk", "Quicker and higher, as much as feels fine. Or raise a hand to leave it out.") : ("Seven seconds, fast feet", "As quick as feels fine. Or raise a hand to leave it out.");
                if (j.Going && at == 0 && time - since < 4) { Progress = 0; break; } // still coming back from the side
                if (j.Going) at += dt; Progress = at / SprintFor;
                if (at > 1.5f) { recent += (j.Working - recent) * Math.Min(1, dt / 1.2f); most = Math.Max(most, at > 3 ? recent : 0); }
                if (at >= SprintFor) { if (most > j.Who.ChatInUse * 1.3f) j.Who = j.Who with { Sprint = most }; Go(Part.Done); }
                else if (skip) Go(Part.Done);
                break;
        }
        if (Part == Part.Done) { j.Who = j.Who with { Ready = true, Gentle = gentle }; (Title, Help, Progress) = ("You're set", (gentle ? "Walk" : "Jog") + " to move. Step aside to steer. One hand up is yes, both are back.", 1); }
    }
    float lostFor, still, at, counted, recent, rates, lifts;
    void Go(Part p) { Part = p; since = last; Progress = good = still = at = sum = most = counted = recent = rates = lifts = 0; n = 0; skip = false; }
}

/// <summary>Looks after the player during a session: an easy start, water, breaks, and enough for today. The game shows <see cref="Advice"/> as a quiet note.</summary>
public sealed class Care
{
    float moving, resting, sinceBreak, hard; int said;
    public string? Advice { get; private set; }
    /// <summary>The hardest effort worth asking for just now: it rises over the first four minutes, and after a long rest over one.</summary>
    public float Ceiling => Math.Clamp(.75f + moving / 240 * .9f, .75f, 1.65f);
    public bool TryAdvice(out string text) { text = Advice ?? ""; Advice = null; return text != ""; }
    public void Step(float dt, float effort)
    {
        if (effort > .15f)
        {
            if (resting > 600) moving = Math.Min(moving, 180);
            moving += dt; sinceBreak += dt; resting = 0; hard = effort > 1 ? hard + dt : Math.Max(0, hard - dt * .5f);
        }
        else { resting += dt; if (resting > 90) { sinceBreak = 0; said &= ~2; } hard = Math.Max(0, hard - dt * 2); }
        Once(1, moving > 5 && moving < 60, "Take the first minutes easy. Your legs are still waking up.");
        Once(2, sinceBreak > 25 * 60, "25 minutes without a break. Have some water and stand a minute, nothing runs away.");
        Once(4, hard > 180, "That's been hard for a while. Easy steps for a bit.");
        Once(8, moving > 60 * 60, "An hour on your feet. Hard floors are tough on shins, so this is a good place to stop.");
        if (hard == 0) said &= ~4;
    }
    void Once(int bit, bool when, string text) { if (!when || (said & bit) != 0) return; said |= bit; Advice = text; }
}
