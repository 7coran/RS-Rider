using Sapien.Loot;
using TaskStatus = Sapien.Loot.TaskStatus;

namespace Sapien.Interface;

/// <summary>
/// What a player sees of tasks, trade and wounds: a giver's window (Errands.Page: tasks, goods, selling, insurance, bets), and during a run
/// (Errands.Run) the open tasks at the right edge and the wounds with the tending bar. This file says when it opens and what is told in passing.
/// Everything is asked for through <see cref="RaidView.Ask"/>; <see cref="Bags"/> says why when the server refuses.
/// </summary>
public sealed partial class Errands
{
    readonly LootView _loot;
    readonly RaidView _raid;
    readonly Element _below;
    readonly Action<string, bool> _say;
    Giver _giver;
    bool _open;
    float _openFor;

    TaskLog _shown;
    bool _haveShown;
    byte _runs, _returned, _notes;

    public bool IsOpen => _open;
    /// <summary>Some other window lies over the picture: tasks and wounds step back.</summary>
    public bool Away;

    /// <param name="screen">Over everything that belongs to playing.</param><param name="below">Beside the action bar.</param>
    /// <param name="say">Tells something in passing; true for what is worth a cheer.</param>
    public Errands(Element screen, Element below, LootView loot, RaidView raid, Action<string, bool> say)
    {
        (_screen, _below, _loot, _raid, _say) = (screen, below, loot, raid, say);
        BuildPage();
        BuildRun();
    }

    /// <summary>Talk to a giver.</summary>
    public void Open(Giver giver, bool goods = false)
    {
        _giver = giver;
        Turn(goods ? Tab.Buy : Tab.Tasks);
        SetOpen(true);
    }

    public void SetOpen(bool open)
    {
        if (_open == open) return;
        _open = open;
        _openFor = 0f;
        Touch.Sound(open ? HudSound.Open : HudSound.Close);
    }

    /// <param name="near">The player still stands with the giver.</param>
    public void Frame(in Hands hands, bool near, float dt)
    {
        _openFor += dt;
        if (_open && (hands.Escape || _raid.Inside || !near)) SetOpen(false);
        Watch();
        if (_open) SyncPage(in hands);
        else Ui.On(_page, "open", false);
        SyncRun();
    }

    // ------------------------------------------------------------------ what changed

    void Watch()
    {
        if (!_raid.Known) return;
        ref readonly var g = ref _raid.Ledger;
        ref readonly var log = ref g.Tasks;
        bool changed = !_haveShown || !Same(in log, in _shown);
        if (_haveShown)
        {
            if (g.Runs != _runs && g.GotOut && g.RunMarks > 0) _say("+" + g.RunMarks + " marks for what you carried out", true);
            if (g.Runs != _runs && g.RunTags > 0) _say("+" + g.RunTags + " marks from the sexton for the tags you brought", true);
            if (g.Runs != _runs && g.RunOrder > 0) _say("Order done: +" + g.RunOrder + " marks", true);
            if (g.Runs != _runs && g.RunWager != 0) _say(g.RunWager > 0 ? "You won your bet: +" + g.RunWager + " marks" : "You lost your bet with the boatman", g.RunWager > 0);
            if (g.Notes != _notes) Tell(g.Note, g.NoteOf);
            if (g.Returned != _returned) _say("Insured kit is back in your Locker", true);
            if (changed) foreach (var t in TaskCatalog.All) Compare(in log, t);
        }
        (_runs, _returned, _notes, _haveShown) = (g.Runs, g.Returned, g.Notes, true);
        if (!changed) return;
        _trackerOld = _listOld = true;
        _shown = log;
    }

    void Tell(RaidNote note, int of)
    {
        string words = note switch
        {
            RaidNote.Offered => "You hold out a hand",
            RaidNote.SeesOffer => "A stranger holds out a hand. N to take it",
            RaidNote.SeesOathbreaker => "A stranger holds out a hand. The bells call them an oathbreaker. N to take it all the same",
            RaidNote.Truce => "Truce, until one of you is out",
            RaidNote.YouBroke => "You broke the truce. Your word is worth nothing for three runs",
            RaidNote.TheyBroke => "They broke the truce",
            RaidNote.LeftTogether => "Out together: +" + of + " marks",
            RaidNote.SentTreasure => "Sent ahead: +" + of + " marks",
            RaidNote.SentHome => "Sent ahead to your Locker",
            RaidNote.NothingToSend => "Nothing in your pack fits down the chute",
            RaidNote.PaidInstead => "Your Locker is full. They sold it for you: +" + of + " marks",
            RaidNote.TagHome => "Your tag was brought home: +" + of + " raid rank",
            RaidNote.CrewTurned => "The smugglers have seen what you are",
            RaidNote.PriceSet => "You killed strangers. The sexton holds " + of + " marks back: the price on your head",
            RaidNote.PriceBack => "Nobody came for your head. The sexton gives back " + of + " marks",
            RaidNote.PricePaid => "The price on that head is yours: +" + of + " marks",
            RaidNote.ScoreOpen => "You know who did it. Their tag is worth " + of + " marks to you",
            RaidNote.ScoreSettled => "Score settled: +" + of + " marks",
            RaidNote.TooQuick => "Too quick to count for your tasks and bets. Stay " + (int)(TaskRules.RealSeconds / 60f) + " minutes, or bring out more",
            _ => null,
        };
        if (words != null) _say(words, note is not (RaidNote.YouBroke or RaidNote.TheyBroke or RaidNote.CrewTurned or RaidNote.NothingToSend or RaidNote.PriceSet or RaidNote.ScoreOpen or RaidNote.TooQuick));
    }

    static bool Same(in TaskLog a, in TaskLog b) => a.Status == b.Status && a.Held0 == b.Held0 && a.Held1 == b.Held1
        && a.P0 == b.P0 && a.P1 == b.P1 && a.P2 == b.P2 && a.P3 == b.P3 && a.P4 == b.P4 && a.P5 == b.P5 && a.P6 == b.P6 && a.P7 == b.P7;

    void Compare(in TaskLog now, TaskDef t)
    {
        TaskStatus was = _shown.Get(t.Id), isNow = now.Get(t.Id);
        if (was != isNow)
        {
            if (isNow == TaskStatus.Active) { Touch.Sound(HudSound.Found); _say("Task taken: " + t.Title, false); }
            else if (isNow == TaskStatus.Done) { Touch.Sound(HudSound.Rare); _say(t.Title + ": done, +" + t.Marks + " marks", true); }
            return;
        }
        if (isNow != TaskStatus.Active) return;
        for (int g = 0; g < t.Goals.Length; g++)
        {
            var goal = t.Goals[g];
            if (now.Held(t.Id, g) && !_shown.Held(t.Id, g)) _say(goal.Text + ": you have it. Get out with it.", true);
            int a = _shown.Progress(t.Id, g), b = now.Progress(t.Id, g);
            if (b > a) _say(goal.Count > 1 ? goal.Text + ": " + b + "/" + goal.Count : goal.Text + ": done", b >= goal.Count);
        }
        if (TaskRules.Ready(in now, t) && !TaskRules.Ready(in _shown, t)) _say(t.Title + ": go back to " + TaskCatalog.NameOf(t.Giver), true);
    }
}
