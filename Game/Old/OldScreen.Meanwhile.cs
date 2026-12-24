using Rider.Rules;

namespace Rider.Game.Old;

public sealed partial class Wants
{
    /// <summary>On outings and in the group the adventure goes on by itself.</summary>
    public bool GoesOn { get; set; } = true;
}

/// <summary>What goes on by itself beside the ride: a small box that says so, the people who talk on the way, and the answers that can still be changed.</summary>
sealed partial class OldScreen
{
    /// <summary>What is being done meanwhile and how far it is.</summary>
    /// <returns>Where the box ends.</returns>
    int BesideBox(int x, int y, int w)
    {
        if (P.Beside is not { } b) return y; bool mine = !P.JustRiding && G.Sideline?.Doing is Doing.Fighting or Doing.Working or Doing.Hunting; int h = mine ? 56 : 41;
        Box(x, y, w, h); D.Text(D.Small, "Meanwhile", x + 7, y + 5, 0xB8B0A0); if (b.Text != "") D.Right(D.Small, b.Text, x + w - 7, y + 5, 0xB8B0A0);
        string name = b.Name; while (name.Length > 4 && D.Plain.Wide(name) > w - 14) name = name[..^2].TrimEnd('.', ' ') + "."; D.Text(D.Plain, name, x + 7, y + 16, Tint.White); D.Bar(x + 7, y + 31, w - 14, 6, b.Part, b.Fight ? 0x10C010 : 0xC8A030, b.Fight ? 0xC01010 : 0x23201B);
        if (mine) { D.Text(D.Small, "Do it yourself", x + 7, y + 42, Tint.Orange); D.Right(D.Small, P.ByKeys ? "Enter" : "OK", x + w - 7, y + 42, 0xB8B0A0); if (D.Over(x, y, w, h)) { C.Edge(x, y, w, h, Tint.Yellow); D.Tip("In your own hands it pays a little more"); } D.Place(x, y, w, h, new Option("Do yourself:", b.Name, () => P.TakesOver())); }
        return y + h + 4;
    }
    /// <summary>People who talk to somebody who only rides: where the chatbox would be, and gone again when they are done.</summary>
    bool TalksBeside(int mid) { if (P.Said == null && P.Choices.Length == 0) return false; int x = Math.Clamp(mid - ChatW / 2, 4, Math.Max(4, W - ChatW - 4)); Speaks(x, Tall - ChatH - 8); return true; }

    /// <summary>Under a quest's page: what was said when somebody asked, and the other answer for whoever would rather have given that.</summary>
    int Answers1(Quest q) => Math.Min(2, Answered(q).Count());
    IEnumerable<(Step Step, Choice Said)> Answered(Quest q) { int at = G.Journal.Finished(q.Id) ? q.Steps.Length : H.Quests.GetValueOrDefault(q.Id); return q.Steps.Take(at).Select(s => (s, Play.Said1(H, s))).Where(a => a.Item2 != null).Select(a => (a.s, a.Item2!)); }
    void ShowAnswers(Quest q, int x, int y)
    {
        foreach (var (step, said) in Answered(q).TakeLast(2))
        {
            string text = $"You said: {said.Says}"; while (text.Length > 12 && D.Plain.Wide(text) > PaneW - 140) text = text[..^2].TrimEnd('.', ' ') + "."; D.Text(D.Plain, text, x + 24, y + 4, 0x5A3A10, false);
            var other = step.Choices[(Array.IndexOf(step.Choices, said) + 1) % step.Choices.Length]; if (D.Button(x + PaneW - 104, y, 80, 20, "Change", false, "Say instead:", other.Says, () => G.Journal.Rather(step, other), D.Small)) D.Tip("Rather: " + other.Says); y += 23;
        }
    }

    [Section("Game", 46, "Outings")]
    void MeanwhileOptions(int x) => Tick(x, "The adventure goes on by itself", "On outings and in the group, quests, skills, fights and loot move forward while you only pedal. What you do yourself pays a little more.", _wants.GoesOn, () => P.Progress = _wants.GoesOn = !_wants.GoesOn);
}
