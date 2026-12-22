using System.Numerics;
using Sapien.Interface;
using Sapien.Loot;
using Sapien.World;

namespace Sapien.Game;

/// <summary>The raid side as the inventory sees it: kit, pack, pouch, Locker, what is being searched, the tide and the light one stands in.</summary>
sealed class OwnRaid : RaidView
{
    /// <summary>How near the Locker E opens it. The server lets one stand a little further off, so that a step back does not shut it.</summary>
    public const float Reach = 3f, Keeps = 5f, TalkFrom = 2.4f, BellSeconds = 7f;

    readonly GameView _view;
    readonly DungeonView _deep;
    readonly ISolids _solids;
    readonly string[] _bells;
    float _light = 1f;
    int _lit;

    public OwnRaid(GameView view, DungeonView deep, ISolids solids)
    {
        (_view, _deep, _solids) = (view, deep, solids);
        deep.Answered = (op, how) => Answered?.Invoke(op, how);
        _bells = [.. deep.Layout.Exits.Select(e => $"A bell. Somebody is leaving: {e.Name}")];
    }

    public override ref readonly RaidGoods Ledger => ref _deep.Goods;
    public override HomeNews Home { get { var h = _view.Screens.Windows.Company.Circle.Home; return new() { Laid = h.Laid, ThisWeek = h.ThisWeek, PerkTier = (byte)h.Tier }; } }
    public override int Tick => _view.Me.Tick;
    public override int Pending => _deep.Waiting;
    public override void Ask(RaidOp op, int a = 0, int b = 0) => _deep.Ask(op, a, b);

    bool AtIt(float reach) => !Inside && Belongings.Distance(_view.Me.State.Position, _deep.Layout.Locker) <= reach;
    public override bool AtLocker => AtIt(Keeps);
    /// <summary>E opens the Locker from here.</summary>
    public bool CanOpenLocker => AtIt(Reach);

    public override float TimeLeft => Inside ? _deep.Run.Left(_deep.Layout, Tick) : float.PositiveInfinity;

    public override float Exposure
    {
        get
        {
            // rays to every lamp near by: a few times a second is enough for a word on the screen
            if (Lantern) return 1f;
            if (Tick - _lit is >= 0 and < 12) return _light;
            _lit = Tick;
            return _light = _deep.Layout.Exposure(_view.Me.State.Position, in _deep.Run, default, _solids);
        }
    }

    public override CrewAnswer? Crew
    {
        get
        {
            ref readonly var run = ref _deep.Run;
            return CrewRules.Ask(run.Busy, run.Run(Tick), run.Left(_deep.Layout, Tick), run.CrewFull ? CrewRules.Most : 0, 0, 0, (Ledger.CrewRest - Tick) / 60f, Ledger.CarriesOwn);
        }
    }

    public override bool Known => _deep.Known;
    /// <summary>Whom one could talk to from here, or null.</summary>
    public Giver? Near(float reach, out string prompt)
    {
        prompt = "";
        if (Inside) return null;
        Giver? best = null;
        var givers = _deep.Layout.Givers;
        for (int i = 0; i < givers.Length && i < _talk.Length; i++)
            if (Belongings.Distance(_view.Me.State.Position, givers[i]) is var far && far <= reach) (best, reach, prompt) = ((Giver)i, far, _talk[i]);
        return best;
    }
    static readonly string[] _talk = [.. Enumerable.Range(0, (int)Giver.Count).Select(i => "Talk to " + TaskCatalog.NameOf((Giver)i))];
    /// <summary>What E does here, beside what the dungeon itself has.</summary>
    public string? Prompt => Near(TalkFrom, out var words) != null ? words : CanOpenLocker ? "Open your Locker" : null;
    public bool With(Giver g) => !Inside && Belongings.Distance(_view.Me.State.Position, _deep.Layout.Givers[(int)g]) <= Keeps;

    public override string Bell
    {
        get
        {
            ref readonly var run = ref _deep.Run;
            int exit = run.RungExit;
            if (run.RungTick == 0 || (uint)exit >= (uint)_bells.Length || Tick - run.RungTick > BellSeconds * 60f || Ledger.LeaveTick != 0) return null!;
            var e = _deep.Layout.Exits[exit];
            return e.HeardWithin <= 0f || Vector3.Distance(e.At, _view.Me.State.Position) <= e.HeardWithin ? _bells[exit] : null!;
        }
    }
}
