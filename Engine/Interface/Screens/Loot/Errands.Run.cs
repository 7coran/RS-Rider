using Sapien.Loot;
using TaskStatus = Sapien.Loot.TaskStatus;

namespace Sapien.Interface;

// During a run: what is still to do, at the right edge, and what hurts, above the skills. Its look is Kit/Hud.uss.
public sealed partial class Errands
{
    Element _run, _tracker, _trackerList, _hurt, _tend, _tending, _roundsBox, _roundsPicture;
    readonly Element[] _wounds = new Element[3];
    static readonly string[] WoundNames = { "Bleeding", "Deep wound", "Numb" };
    Label _roundsWords;
    Bar _tendBar;
    Label _tendWord;
    bool _trackerOld = true;
    int _roundsShown = -1;

    void BuildRun()
    {
        _run = Ui.Box(_below, "run gone");
        _tracker = Ui.Box(_run, "tracker run-tracker");
        Ui.Text(Ui.Box(_tracker, "tracker-head"), "tracker-title", "Tasks");
        _trackerList = Ui.Box(_tracker, "tracker-list");

        _hurt = Ui.Box(_run, "hurt");
        Element line = Ui.Box(_hurt, "hurt-line");
        for (int i = 0; i < _wounds.Length; i++)
        {
            _wounds[i] = Ui.Box(line, i == 2 ? "wound wound-numb gone" : "wound gone");
            Ui.Box(Ui.Box(_wounds[i], "wound-ground"), "wound-sign wound-sign-" + i);
            Ui.Text(_wounds[i], "wound-word", WoundNames[i]);
        }
        _tend = Ui.Box(line, "wound-tend gone");
        Ui.Key(_tend, "B", true);
        Ui.Text(_tend, "wound-tend-word", "Tend the worst");
        _tending = Ui.Box(_hurt, "wound-tending");
        _tendWord = Ui.Text(_tending, "wound-tend-word");
        _tending.Add(_tendBar = new Bar("bar-hold tend-bar"));
        _roundsBox = Ui.Box(line, "wound wound-rounds gone");
        _roundsPicture = Ui.Box(_roundsBox, "sign-picture");
        _roundsWords = Ui.Text(_roundsBox, "wound-word");
    }

    void SyncRun()
    {
        bool on = _raid.Inside && !_open && !Away;
        Ui.On(_run, "gone", !on);
        if (!on) return;
        if (_trackerOld) WriteTracker();
        ref readonly RaidGoods ledger = ref _raid.Ledger;
        int tick = _raid.Tick;
        Wounds w = ledger.Wounds;
        bool tending = ledger.TendEnd != 0;
        Ui.On(_wounds[0], "gone", !w.Bleeding(tick));
        Ui.On(_wounds[1], "gone", !w.Deep);
        Ui.On(_wounds[2], "gone", !w.Deep || !w.Numb(tick));
        Ui.On(_tend, "gone", tending || !w.Any(tick));
        Ui.On(_tending, "quiet", !tending);
        if (tending && ledger.Carried(ledger.TendPlace) is { Def: not 0 } used) Ui.Say(_tendWord, ItemCatalog.Get(in used).Name);
        if (tending && ledger.TendLength > 0) _tendBar.Set(1f - Maths.Clamp01((ledger.TendEnd - tick) / (float)ledger.TendLength));
        int rounds = ledger.Rounds << 8 | ledger.Round;
        if (rounds == _roundsShown) return;
        _roundsShown = rounds;
        Ui.On(_roundsBox, "gone", ledger.Rounds == 0);
        if (ledger.Rounds == 0) return;
        _roundsPicture.Image = ItemPictures.Square(ItemPictures.Of(new Item { Def = ledger.Round, Count = 1 }));
        Ui.Say(_roundsWords, ItemCatalog.Get(ledger.Round).Name + ": " + ledger.Rounds + " shots");
    }

    string _order = "", _orderCount = "";
    bool _orderDone;

    /// <summary>The order taken at the gate, above the tasks. "" = none.</summary>
    public void SetOrder(string words, string count, bool done)
    {
        if (words == _order && count == _orderCount && done == _orderDone) return;
        (_order, _orderCount, _orderDone, _trackerOld) = (words, count, done, true);
    }

    void WriteTracker()
    {
        _trackerOld = false;
        _trackerList.Clear();
        bool any = false;
        if (_order != "")
        {
            any = true;
            Element q = Ui.Box(_trackerList, "quest");
            Ui.Text(q, "quest-title", "Order from the gate");
            Element goal = Ui.Box(q, _orderDone ? "goal done" : "goal");
            Ui.Box(goal, "goal-dot");
            Ui.Text(goal, "goal-words", _order);
            Ui.Text(goal, "goal-count", _orderCount);
        }
        TaskLog log = _raid.Ledger.Tasks;
        foreach (TaskDef t in TaskCatalog.All)
        {
            if (log.Get(t.Id) != TaskStatus.Active || TaskRules.Ready(in log, t)) continue;
            any = true;
            Element q = Ui.Box(_trackerList, "quest");
            Ui.Text(q, "quest-title", t.Title);
            if (t.OneRun) Ui.Text(q, "quest-note", "All in one run");
            WriteGoals(q, in log, t);
        }
        Ui.On(_tracker, "shown", any);
    }

    static void WriteGoals(Element into, in TaskLog log, TaskDef t)
    {
        for (int g = 0; g < t.Goals.Length; g++)
        {
            TaskGoal goal = t.Goals[g];
            int n = log.Progress(t.Id, g);
            bool held = log.Held(t.Id, g) && n < goal.Count;
            ZoneScreen.AddGoal(into, goal.Text, n, goal.Count);
            if (!held) continue;
            into[into.Count - 1].Set("carried-goal", true);
            Ui.Text(into, "goal-held", "You have it. Get out alive");
        }
    }
}
