using System.Numerics;
using Rider.Body;
using Rider.Body.Eyes;
using Seen = Rider.Body.Eyes.Sight;

namespace Rider.Game.Old;

/// <summary>
/// The pages of the camera, for going on foot and for steering by leaning: the question before it goes on, the setup that is followed from two metres away, and the sign that stays
/// for as long as it is on. A stick figure is all that is ever drawn of what it sees.
/// </summary>
sealed partial class OldScreen
{
    /// <summary>The camera part, or null where there is none.</summary>
    public OnFoot? Camera;
    static readonly string[] s_run = ["Place", "Stand", "Jog", "Step aside", "Sprint"], s_walk = ["Place", "Stand", "Walk", "Step aside", "Brisk"];

    void CameraPage(OnFoot f)
    {
        C.Fill(0, 0, W, Tall, 0x0A0704, 110); C.Half = _wants.Letters != Letters.Always && f.Now is OnFoot.Page.Ask or OnFoot.Page.Light;
        int x = (W - AllW) / 2, y = (Tall - AllH) / 2, lx = x + 14, w = AllW - 28; var j = f.Jogger;
        switch (f.Now)
        {
            case OnFoot.Page.Ask: Question(x, y, "Walk or jog with your camera?", Setup.Promise, "Before you start", Setup.Safety, f); break;
            case OnFoot.Page.Light: Question(x, y, Setup.AskAgain, Setup.Promise, "Good to know", Setup.Again, f); break;
            case OnFoot.Page.LeanAsk: Question(x, y, LeanTry.Ask, LeanTry.Promise, "How it works", LeanTry.Tips, f); break;
            case OnFoot.Page.Setup when j.Setup is { } u: Follow(x, y, "Walk or jog on the spot", u.Gentle ? s_walk : s_run, (int)u.Part, u.Title, j.Trouble ?? (j.From == "OBS" && j.Shown.Sight is Seen.Nobody or Seen.TooFar ? Setup.WholeStream : u.Help), j.Trouble != null, u.Progress, j.Shown, j.Who.Mirrored, j.From); Other(); Large(lx + w - 220, y + AllH - 62, 220, "Not now", f.Leave); Cross(x, y); break;
            case OnFoot.Page.LeanTry when f.Leaner.Try is { } t:
                Follow(x, y, "Steer by leaning", LeanTry.Names, t.Unclear ? -1 : (int)t.Part, t.Title, f.Leaner.Trouble ?? t.Help, f.Leaner.Trouble != null || t.Unclear, t.Progress, f.Leaner.Shown, false, f.Leaner.From);
                if (t.Unclear) Large(lx + w - 450, y + AllH - 62, 220, "Again", () => f.Yes(false)); else Other(); Large(lx + w - 220, y + AllH - 62, 220, "Leave it off", f.Leave); Cross(x, y); break;
        }
        C.Half = false;
        void Other() { FindCameras(); Large(lx + 384, y + AllH - 62, 238, "Other camera", () => NextCamera(f), _cameras is { Length: > 1 }); }
        void Cross(int cx, int cy) { bool on = D.Place(cx + AllW - 34, cy + 13, 21, 21, new Option("Close", "", f.Leave)); C.Mid(Art[on ? "close_lit" : "close"], cx + AllW - 34, cy + 13, 21, 21); }
    }

    /// <summary>What the camera is for, what it never does, and yes or no.</summary>
    void Question(int x, int y, string asks, string promise, string head, string[] about, OnFoot f)
    {
        int lx = x + 14, w = AllW - 28, by = y + AllH - 62, ly = y + 52; Sheet2(x, y, asks);
        foreach (string l in D.Plain.Break(promise, (w - 16) / 2)) { D.Text(D.Plain, l, lx + 8, ly, Tint.White, true, 2); ly += 28; }
        ly += 6; int high = by - 8 - ly; D.Sunk(lx, ly, w, high); D.Text(D.Bold, head, lx + 12, ly + 5, Tint.Orange, true, 2); ly += 33;
        foreach (string s in about) { C.Fill(lx + 14, ly + 13, 6, 6, Tint.Orange); foreach (string l in D.Plain.Break(s, (w - 48) / 2)) { D.Text(D.Plain, l, lx + 30, ly, 0xD8D0B0, true, 2); ly += 27; } ly += 3; }
        // the keys that do the same stand on the buttons
        if (f.Now == OnFoot.Page.Ask) { Large(lx, by, 270, "Enter: jogging", () => f.Yes(false)); Large(lx + 280, by, 270, "M: walking", () => f.Yes(true)); }
        else Large(lx, by, 550, f.Now == OnFoot.Page.Light ? "Enter: yes, camera on" : "Enter: yes, watch me lean", () => f.Yes(false));
        Large(lx + w - 292, by, 292, "Esc: not now", f.Leave);
    }

    /// <summary>One thing after the other, with the player's own stick figure beside it.</summary>
    void Follow(int x, int y, string name, string[] parts, int at, string title, string help, bool wrong, float progress, in Shown s, bool mirrored, string from)
    {
        Sheet2(x, y, name); int lx = x + 14, w = AllW - 28, each = w / parts.Length, top = y + 92, high = AllH - 92 - 14, fw = 370, rx = lx + fw + 14, rw = w - fw - 14;
        for (int i = 0; i < parts.Length; i++) { bool on = i == at, done = i < at; D.Middle(D.Bold, parts[i], lx + i * each, y + 50, each, on ? Tint.White : done ? Tint.Green : Tint.Grey, true, 2); C.Fill(lx + i * each + 4, y + 79, each - 8, 4, on ? Tint.Orange : done ? 0x2F8A2F : 0x23201B); }
        D.Sunk(lx, top, fw, high); C.Fill(lx + 2, top + 2, fw - 4, high - 4, 0x0E0C09, 170); C.Clip(lx + 2, top + 2, fw - 4, high - 4); Sticks(s, lx + 6, top + 6, fw - 12, high - 12, 9, mirrored); C.Whole();
        // an empty panel must not look broken: it stays empty until somebody is found, and never shows more than sticks
        bool found = s.Sight is not (Seen.Nobody or Seen.TooDark or Seen.SomebodyInTheWay) && s.High > 0; int cy = top + 14; if (!found) foreach (string l in D.Plain.Break("You will show here as a stick figure. Your real picture is never shown.", (fw - 28) / 2)) { D.Middle(D.Plain, l, lx, cy, fw, Tint.Grey, true, 2); cy += 27; }
        string which = from == "" ? "No picture yet" : from == "OBS" ? "Camera: from OBS" : $"Camera: {from}"; while (D.Plain.Wide(which) > (fw - 20) / 2 && which.Length > 8) which = which[..^4] + "..."; if (!found || from != "") D.Middle(D.Plain, which, lx, top + high - 34, fw, from == "" ? Tint.Yellow : Tint.Green, true, 2);
        D.Sunk(rx, top, rw, high - 60); int ty = top + 26; foreach (string l in D.Bold.Break(title, (rw - 20) / 3)) { D.Middle(D.Bold, l, rx, ty, rw, Tint.Yellow, true, 3); ty += 44; }
        Words(help, rx + 12, ty + 14, rw - 24, wrong ? 0xFF7050 : Tint.White); D.Bar(rx + 14, top + high - 60 - 38, rw - 28, 22, progress, 0xE0A020, 0x23201B);
    }

    /// <summary>The red dot while the camera is on, what is in its way, a quiet word, and how long a hand has been up.</summary>
    void CameraSign(OnFoot f)
    {
        var j = f.Jogger; bool leans = f.Leans, watching = j.Watching || f.Leaner.Watching; var s = leans ? f.Leaner.Shown : j.Shown;
        if (watching)
        {
            const int w = 176, h = 62; int x = 4, y = Tall - ChatH - 23 - h - 6; Box(x, y, w, h); C.Disc(x + 16, y + h / 2, 7, 0x400806); C.Disc(x + 16, y + h / 2, 5.5f, 0xFF3020); D.Text(D.Bold, "Camera on", x + 30, y + h / 2 - 8, Tint.White); C.Clip(x + w - 68, y + 2, 66, h - 4); Sticks(s, x + w - 68, y + 2, 66, h - 4, 2.6f, !leans && j.Who.Mirrored); C.Whole();
            if (s.HandsUp > 0) D.Bar(x, y - 14, w, 10, s.HandsUp, 0x22A52A, 0x23201B);
        }
        string say = !f.On || f.Rests ? "" : j.Trouble ?? (j.Step(0).Seen ? "" : Setup.Say(s.Sight)); bool wrong = say != ""; if (!wrong) say = f.Advice; if (say == "") return;
        // under whatever else is told in the middle, and never wider than what lies free between map and numbers
        int wide = Math.Min(620, W - 400), left = Mid - wide / 2; var lines = D.Bold.Break(say, (wide - 24) / 2); // two lines of about the same length, not one word alone
        for (int less = wide - 24; lines.Count > 1 && less > 200; less -= 16) { var other = D.Bold.Break(say, less / 2); if (other.Count > lines.Count) break; lines = other; } wide = lines.Max(l => D.Bold.Wide(l)) * 2 + 28; left = Mid - wide / 2; int high = lines.Count * 28 + 12, ly = Math.Max(_low + 40, Tall / 4); Box(left, ly, wide, high); if (wrong) C.Edge(left, ly, wide, high, Tint.Orange);
        for (int i = 0; i < lines.Count; i++) D.Middle(D.Bold, lines[i], left, ly + 7 + i * 28, wide, wrong ? Tint.Yellow : Tint.White, true, 2);
    }

    static readonly (Joint A, Joint B)[] s_bones = [(Joint.ShoulderL, Joint.ShoulderR), (Joint.ShoulderL, Joint.HipL), (Joint.ShoulderR, Joint.HipR), (Joint.HipL, Joint.HipR), (Joint.ShoulderL, Joint.ElbowL), (Joint.ElbowL, Joint.WristL), (Joint.ShoulderR, Joint.ElbowR), (Joint.ElbowR, Joint.WristR), (Joint.HipL, Joint.KneeL), (Joint.KneeL, Joint.AnkleL), (Joint.HipR, Joint.KneeR), (Joint.KneeR, Joint.AnkleR)];
    /// <summary>What is seen of the player, as in a mirror, since that is how people know themselves.</summary>
    void Sticks(in Shown s, int x, int y, int w, int h, float thick, bool mirrored)
    {
        if (s.High <= 0 || s.Wide <= 0) return; float k = h / (float)s.High; // as high as there is room; the edges of a wide picture are cut off
        var from = new Vector2(x + (w - s.Wide * k) / 2, y + (h - s.High * k) / 2); int wide = s.Wide; const int Bone = 0xF2D9A0;
        Vector2 At(Vector2 p) => from + new Vector2(mirrored ? p.X : wide - p.X, p.Y) * k;
        for (int pass = 0; pass < 2; pass++) foreach (var (a, b) in s_bones) if (s.Skeleton.Has(a, b)) C.Line(At(s.Skeleton.Point(a)), At(s.Skeleton.Point(b)), pass == 0 ? thick + 2 : thick, pass == 0 ? 0 : Bone);
        if (s.Skeleton[Joint.Nose].Z <= .3f) return; float r = MathF.Max(thick * 1.3f, (s.Skeleton.Shoulders - s.Skeleton.Hips).Length() * .19f * k); var n = At(s.Skeleton.Point(Joint.Nose)); C.Disc((int)n.X, (int)n.Y, r + 1, 0); C.Disc((int)n.X, (int)n.Y, r, Bone);
    }
}
