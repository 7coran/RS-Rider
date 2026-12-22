using System.Numerics;
using Sapien.Engine;
using Sapien.Interface;
using Sapien.Loot;
using static SDL.SDL_Scancode;

namespace Sapien.Game;

/// <summary>
/// The windows the player opens: which one is open, what mouse and keys mean to it, and whether the game hears them. While one is open the
/// pointer is free, walking still works, and nothing is cast or turned.
/// </summary>
sealed class Windows
{
    readonly GameView _view;
    readonly Stage _stage;
    public readonly Bags Bags;
    /// <summary>The raid side, or null where no dungeon is near.</summary>
    public readonly OwnRaid? Raid;
    /// <summary>Tasks, trade and wounds; null like the raid side.</summary>
    public readonly Errands? Errands;
    /// <summary>The board at the gate; null like the raid side.</summary>
    public readonly OwnBoard? Board;
    Giver _with;
    public readonly Company Company;
    public readonly OwnBook Book;
    public readonly GameMenu Menu;
    public readonly OwnMap Map;
    public readonly CompanyWindow People;
    public readonly TradingWindow Trading;
    int _letters = -1;
    readonly OwnChoices _choices;
    public Choices Choices => _choices.Now;
    public void Learnt(ulong all) => _choices.Learnt(all);
    Hands _hands;

    public Windows(Stage stage, GameView view, OwnChoices choices, OwnRaid? raid, OwnMap map, Action leave, Action<string, bool> say, Company company)
    {
        Company = company;
        Map = map;
        (_stage, _view, _choices) = (stage, view, choices);
        Bags = new(stage.Screen(20, "Inventory", "Raid"), new OwnLoot(view), Raid = raid!, view.Trade, view.Bank);
        if (raid != null) Errands = new(stage.Screen(22, "Inventory", "Raid", "Hud", "Tasks"), stage.Screen(4, "Hud"), new OwnLoot(view, false), raid, say);
        if (Errands != null) Board = new(stage.Screen(23, "Hud", "Tasks", "Board"), stage.Screen(4, "Hud", "Board"), view, view.Deep!, Errands);
        People = new(stage.Screen(24, "Hud", "People", "Together"), company.Circle, company.Near) { Whisper = company.Talk };
        company.Answered = People.Answer;
        Trading = new(stage.Screen(26, "Inventory", "Raid", "People", "Together", "Menu", "Market"), view.Market, new OwnLoot(view, false));
        Bags.Post = () => Trading.Open(true);
        Book = new(stage.Screen(30, "Book"), view, Choices);
        Menu = new(stage.Screen(50, "Menu"), Choices, leave, () => raid is { Inside: true });
    }

    /// <summary>What <see cref="Open"/> knows by name.</summary>
    public static readonly string[] All = ["gear", "raid", "locker", "bank", "market", "sell", "post", "tasks", "goods", "board", "book", "map", "menu", "settings", "people", "friends", "guild"];

    /// <summary>For pictures: nothing at all, gear, raid, locker, tasks, goods, book, map, menu, settings.</summary>
    public void Open(string name)
    {
        switch (name)
        {
            case "": Turn(_ => { }, false); break;
            case "gear": Turn(Bags.SetOpen, true); break;
            case "raid": Turn(Bags.OpenRaid); break;
            case "locker": Turn(Bags.OpenLocker); break;
            case "bank": Turn(Bags.OpenBank); Bags.Anywhere = true; break;
            case "market": case "sell": case "post": Turn(() => Trading.Open()); Trading.Show(name switch { "sell" => TradingWindow.Tab.Sell, "post" => TradingWindow.Tab.Post, _ => TradingWindow.Tab.Buy }); Trading.Anywhere = true; break;
            case "tasks": Talk(Giver.Sexton, false); break;
            case "goods": Talk(Giver.Boatman, true); break;
            case "board": Turn(_ => Board?.Screen.SetOpen(true), true); break;
            case "book": Turn(Book.SetOpen, true); break;
            case "map": Turn(Map.SetOpen, true); break;
            case "people": Company.Wanted = "party"; Turn(People.SetOpen, true); People.Turn(CompanyWindow.Tab.Party); break;
            case "friends": Turn(People.SetOpen, true); People.Turn(CompanyWindow.Tab.Friends); break;
            case "guild": Turn(People.SetOpen, true); People.Turn(CompanyWindow.Tab.Guild); break;
            case "talk": case "person": case "party": Turn(_ => { }, false); Company.Wanted = name; break;
            case "menu": Turn(Menu.SetOpen, true); break;
            case "settings": Turn(Menu.SetOpen, true); Menu.Turn(true); break;
            default: throw new ArgumentException("No window is called " + name);
        }
    }

    /// <summary>One window at a time.</summary>
    void Turn(Action<bool> which, bool open)
    {
        if (Bags.IsOpen) Bags.SetOpen(false);
        if (Book.IsOpen) Book.SetOpen(false);
        if (Menu.IsOpen) Menu.SetOpen(false);
        if (Map.IsOpen) Map.SetOpen(false);
        if (People.IsOpen) People.SetOpen(false);
        if (Trading.IsOpen) Trading.SetOpen(false);
        Errands?.SetOpen(false);
        Board?.Screen.SetOpen(false);
        if (open) which(true);
    }

    void Talk(Giver who, bool goods) => Turn(() => { _with = who; Errands?.Open(who, goods); });

    void Turn(Action how) { Turn(_ => { }, false); how(); }

    /// <summary>A window lies over the picture: what belongs to playing steps back.</summary>
    public bool Cover => Bags.IsOpen || Book.IsOpen || Menu.IsOpen || Map.IsOpen || People.IsOpen || Trading.IsOpen || Errands is { IsOpen: true } || Board is { Screen.IsOpen: true };
    /// <summary>Where a window leaves room to see the player, or nothing.</summary>
    public Area Figure => Bags.Figure;
    public bool Typing => Bags.Typing || Book.Binding || Company.Typing || People.Typing || Trading.Typing;

    /// <summary>What mouse and keys did since the last picture. Before <see cref="Controls.Read"/>, which then knows what is left for the game.</summary>
    public void Read(Window w)
    {
        bool Hit(SDL.SDL_Scancode k) => w.Pressed.Contains(k);
        bool Is(SDL.SDL_Scancode k) => w.Down.Contains(k);
        _hands = new()
        {
            At = w.Point * _stage.Size, Down = w.FirePressed, Up = w.FireReleased, Right = w.AimPressed, Middle = w.MiddlePressed, Wheel = w.Wheel,
            Shift = Is(SDL_SCANCODE_LSHIFT) || Is(SDL_SCANCODE_RSHIFT), Ctrl = Is(SDL_SCANCODE_LCTRL) || Is(SDL_SCANCODE_RCTRL), Alt = Is(SDL_SCANCODE_LALT),
            Before = Hit(SDL_SCANCODE_Q), Use = Hit(SDL_SCANCODE_E), Keep = Hit(SDL_SCANCODE_F), Turn = Hit(SDL_SCANCODE_R), Escape = Hit(SDL_SCANCODE_ESCAPE), Enter = Hit(SDL_SCANCODE_RETURN) || Hit(SDL_SCANCODE_KP_ENTER),
            Back = w.Back, Typed = w.Typed,
        };
        bool cover = Cover;
        if (Company.Typing) { }
        else if (Book.Binding) foreach (var k in w.Pressed) { Book.Press(k); break; }
        else if (!Typing)
        {
            bool inside = Raid is { Inside: true };
            if (inside && !cover)
            {
                if (Hit(SDL_SCANCODE_B)) Raid!.Ask(RaidOp.Tend, LootEdit.Anywhere);
                if (Hit(SDL_SCANCODE_L)) Raid!.Ask(RaidOp.Lantern, Raid.Lantern ? 0 : 1);
                if (Hit(SDL_SCANCODE_N)) Raid!.Ask(RaidOp.Truce);
            }
            if (Board is { CanOpen: true } board && (Hit(SDL_SCANCODE_F9) || Hit(SDL_SCANCODE_J) && (board.Screen.IsOpen || !cover && board.AtGate && Company.Alone))) { bool open = !board.Screen.IsOpen; Turn(_ => board.Screen.SetOpen(true), open); }
            else if (!cover && Company.Keys(w)) { _hands.Enter = _hands.Escape = false; Settle(w); return; }
            if (Hit(SDL_SCANCODE_I) || Hit(SDL_SCANCODE_B) && !inside) Turn(Bags.SetOpen, !Bags.IsOpen);
            else if (Hit(SDL_SCANCODE_K)) Turn(Book.SetOpen, !Book.IsOpen);
            else if (Hit(SDL_SCANCODE_O)) Turn(People.SetOpen, !People.IsOpen);
            else if (Hit(SDL_SCANCODE_M)) Turn(Map.SetOpen, !Map.IsOpen);
            else if (!cover && _hands.Use && UseHere()) _hands.Use = false;
            else if (!cover && _hands.Escape) { Turn(Menu.SetOpen, true); _hands.Escape = false; }
        }
        _tab = Hit(SDL_SCANCODE_TAB);
        Settle(w);
    }
    bool _tab;

    /// <summary>E at a counter, a bench or somebody who has work: opens their window.</summary>
    public bool UseHere()
    {
        var at = _view.Me.State.Position;
        bool pile = _view.Items.InReach(at);
        if (_view.Items.BenchOnly(at)) Bags.OpenBench();
        else if (_view.Bank.Here && !pile) Turn(Bags.OpenBank);
        else if (_view.Market.AtHall && !pile) Turn(() => Trading.Open());
        else if (Raid?.Near(OwnRaid.TalkFrom, out _) is { } giver) Talk(giver, false);
        else if (Raid is { CanOpenLocker: true }) Turn(Bags.OpenLocker);
        else return false;
        return true;
    }

    /// <summary>Middle of something in the open window by its name (a number in the inventory, a place in the skill book, else the words on it), for a script.</summary>
    public bool TryFind(string name, out System.Numerics.Vector2 at)
    {
        at = default;
        return Trading.IsOpen ? Trading.TryFind(name, out at) : People.IsOpen ? People.TryFind(name, out at) : Bags.IsOpen && int.TryParse(name, out int id) && Bags.TryFind(id, out at) || Book.IsOpen && Book.TryFind(name, out at) || TryRead(name, out at);
    }

    /// <summary>The words a window shows, from the top one down. For a script.</summary>
    public string Words => string.Join(" | ", Texts().Select(l => l.Text));

    /// <summary>Middle of the words that say exactly this, from the top window down; "Buy#2" is the second of them.</summary>
    bool TryRead(string words, out System.Numerics.Vector2 at)
    {
        at = default;
        string[] parts = words.Split('#');
        int skip = parts.Length > 1 && int.TryParse(parts[1], out int nth) ? nth - 1 : 0;
        if (Texts().Where(l => l.Text == parts[0]).Skip(skip).FirstOrDefault() is not { } found) return false;
        at = found.World.Middle;
        return true;
    }

    /// <summary>All words of windows (they lie above the fight's screens), in the order they stand in.</summary>
    IEnumerable<Label> Texts()
    {
        static IEnumerable<Label> In(Element e)
        {
            if (e is Label { Text.Length: > 0, There: true } l) yield return l;
            for (int i = 0; i < e.Count; i++) foreach (var each in In(e[i])) yield return each;
        }
        return Cover ? _stage.Screens.Where(s => s.Shown && s.Order >= 20).OrderByDescending(s => s.Order).SelectMany(In) : [];
    }

    /// <summary>The same from a script: a hand over a window, without one.</summary>
    public void Take(in Hands hands) => _hands = hands;

    void Settle(Window w)
    {
        w.Free = Cover;
        w.Writing = Bags.Typing || Company.Typing || People.Typing || Trading.Typing;
        _view.Controls.Numbers = Company.Asks;
        (_view.Controls.Away, _view.Controls.Typing) = (Cover, Typing);
    }

    public void Frame(float dt)
    {
        var hands = _hands;
        // what happened once is only heard once
        _hands = new() { At = hands.At, Shift = hands.Shift, Ctrl = hands.Ctrl, Alt = hands.Alt };
        bool was = Cover;
        // what is typed into the line for talking is for nobody else
        bool talks = Company.Typing;
        Company.Frame(in hands, _tab, dt);
        if (talks) hands = new() { At = hands.At };
        Bags.Frame(in hands, dt);
        Errands?.Frame(in hands, Raid!.With(_with), dt);
        Board?.Frame(in hands, Cover);
        Book.Frame(in hands);
        People.Me = Company.MyName;
        People.Frame(in hands, _tab, dt);
        Trading.Frame(in hands, _tab, dt);
        int letters = _view.Market.Ledger.Letters;
        if (letters > _letters && letters > 0) Company.Tell(letters == 1 ? "Something waits in your post, at the bank or the auction hall." : letters + " things wait in your post, at the bank or the auction hall.");
        _letters = Bags.Letters = letters;
        _tab = false;
        Menu.Frame(in hands, dt);
        Map.Frame(in hands, Cover, dt);
        if (was && !Cover) _choices.Save();
        _view.Controls.Away = Cover;
    }
}

/// <summary>The player's things as the inventory sees them.</summary>
sealed class OwnLoot : LootView
{
    readonly GameView _view;
    GearStats _stats;
    GearSlots _for;
    int _xp = -1, _set;

    /// <param name="hears">It is told how requests went; only one can be.</param>
    public OwnLoot(GameView view, bool hears = true) { _view = view; if (hears) view.Items.Answered = (op, how) => Answered?.Invoke(op, how); }

    public override ref readonly Goods Ledger => ref _view.Items.Goods;
    public override int RaidRank => _view.Deep?.Goods.Rank ?? 0;
    public override bool InRaid => _view.Deep is { Goods.Inside: true };
    public override int ActiveSet => _view.Me.State.Skills.DrawnSet == 1 ? 1 : 0;
    public override int Pending => _view.Items.Waiting;
    public override bool Dead => _view.Me.Health <= 0;
    public override bool CanLoot => _view.Items.InReach(_view.Me.State.Position);
    public override bool AtBench => _view.Items.AtBench(_view.Me.State.Position, 3f);
    public override void Ask(LootOp op, int a = 0, int b = 0) => _view.Items.Ask(op, a, b);

    public override GearStats Stats
    {
        get
        {
            ref readonly var goods = ref Ledger;
            int set = ActiveSet;
            if (goods.Xp == _xp && set == _set && Slots.Same(in goods.Gear, in _for)) return _stats;
            (_xp, _set, _for) = (goods.Xp, set, goods.Gear);
            float armour = GearRules.ArmourLevel(in _for);
            return _stats = new() { Level = goods.Level, Attack = GearRules.AttackLevel(in _for, set), Armour = armour, Traits = GearRules.Traits(in _for, set), MaxHealth = WorldScaling.MaxHealth(goods.Level, armour) };
        }
    }
}
