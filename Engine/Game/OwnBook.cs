using Sapien.Abilities;
using Sapien.Interface;
using Sapien.Net;
using Sapien.Skills;

namespace Sapien.Game;

/// <summary>
/// The skill book over a running game: wishes for keys, combos and passives go to the server with the input (<see cref="LoadoutWishes"/>), and the page
/// shows at once what was wished for.
/// </summary>
sealed class OwnBook : ISkillDesk
{
    readonly GameView _view;
    readonly Choices _choices;
    readonly SkillPage _page;
    readonly LoadoutWishes _wishes = new();
    AbilityLoadout _shown;
    int _keys = -1, _binding = -1;
    bool _show = true;

    public bool IsOpen { get; private set; }
    /// <summary>The next key goes to a place on the bar, and means nothing else.</summary>
    public bool Binding => _binding >= 0;
    public int Waiting => _wishes.Count;

    public OwnBook(Element screen, GameView view, Choices choices)
    {
        (_view, _choices) = (view, choices);
        _page = new(screen, this);
    }

    public void SetOpen(bool open)
    {
        if (open != IsOpen) Interface.Touch.Sound(open ? HudSound.Open : HudSound.Close);
        IsOpen = open;
        Bind(-1);
        if (open) Show();
        _page.SetOpen(open);
    }

    /// <summary>A place by name and number, "key3" or "card0" (<see cref="SkillPage.TryFind"/>), for a script.</summary>
    public bool TryFind(string name, out System.Numerics.Vector2 at)
    {
        at = default;
        string what = name.TrimEnd("0123456789".ToCharArray());
        return what is "tab" or "card" or "key" or "bind" or "passive" or "combo" or "step" or "kit" && (what == "kit" || what.Length < name.Length)
            && _page.TryFind(what, what == "kit" ? 0 : int.Parse(name.AsSpan(what.Length)), out at);
    }

    /// <summary>What the page answered last.</summary>
    public string Said => _page.Said;

    public void Turn(SkillClass of) => _page.Turn((int)of);

    public void Frame(in Hands hands)
    {
        if (!IsOpen) return;
        if (hands.Escape) { if (Binding) { Bind(-1); _page.Say(""); } else SetOpen(false); return; }
        if (!Binding) _page.Frame(in hands);
        if (IsOpen && (_show || _keys != _view.Controls.Keys.Version || Changed())) Show();
    }

    void Show()
    {
        (_shown, _keys, _show) = (Wanted, _view.Controls.Keys.Version, false);
        _page.Show(in _shown, _view.Controls.Keys.Names);
    }

    bool Changed()
    {
        var now = Wanted;
        if (now.Level != _shown.Level) return true;
        for (byte i = LoadoutEdit.SlotBase; i < LoadoutEdit.End; i++) if (LoadoutEdit.Read(in now, i) != LoadoutEdit.Read(in _shown, i)) return true;
        return false;
    }

    // ---------------------------------------------------------------- wishes

    AbilityLoadout Wanted => _wishes.On(in _view.Me.Kit.Loadout);

    void Ask(byte index, ushort value)
    {
        var wrong = _wishes.Ask(in _view.Me.Kit.Loadout, index, value);
        if (wrong == LoadoutError.None) return;
        _page.Say(LoadoutEdit.Words(wrong));
        Interface.Touch.Sound(HudSound.Refused);
    }

    /// <summary>Once for every input, for that tick.</summary>
    public void Send(ref PlayerInput input, int tick)
    {
        if (_wishes.Send(in _view.Me.Kit.Loadout, tick, _view.Me.Heard, ref input.EditIndex, ref input.EditValue)) return;
        _show = true;
        _page.Say("The server did not take that change.");
    }

    // ---------------------------------------------------------------- what the page asks for

    public void Close() => SetOpen(false);
    public void SetSlot(int slot, ushort value) => Ask(LoadoutEdit.Slot(slot), value);
    public void SetPassive(int i, ushort id) => Ask(LoadoutEdit.Passive(i), id);
    public void SetComboStep(int combo, int step, ushort id) => Ask(LoadoutEdit.ComboStep(combo, step), id);

    /// <summary>Places the set leaves open stay as they are, and so do those for skills of a higher level.</summary>
    public void UseKit(SkillClass of)
    {
        if (ClassKit.Of(of) is not { } kit) return;
        int level = Wanted.Level, late = 0;
        bool Allowed(ushort id) => !SkillCatalog.TryGet(id, out var info) || info.RequiredLevel <= level;
        for (int i = 0; i < kit.Keys.Length; i++)
            if (kit.Keys[i] == 0) continue; else if (Allowed(kit.Keys[i])) SetSlot(i, kit.Keys[i]); else late++;
        for (int i = 0; i < AbilityLoadout.PassiveCount; i++)
        {
            ushort id = i < kit.Passives.Length ? kit.Passives[i] : (ushort)0;
            if (id == 0 || Allowed(id)) SetPassive(i, id); else late++;
        }
        _page.Say(late == 0 ? "The " + of + "'s set is on your keys." : "On your keys, but for " + late + " that need a higher level.");
    }

    public string Describe(SkillInfo info, out string weapon)
    {
        var kind = _view.Me.Kit.Loadout.WeaponFor(_view.Me.State.Skills.DrawnSet, info.Hand);
        weapon = WeaponCatalog.Get(kind).Name;
        return SkillText.Resolve(info.Description, kind);
    }

    // ---------------------------------------------------------------- which key

    void Bind(int place) { _binding = place; _page.SetBinding(place); _show = true; }

    public void Rebind(int slot)
    {
        if (slot == 0) { _page.Say("The left mouse button always uses the first place. Put another skill there instead."); return; }
        Bind(slot);
        _page.Say("Press a key or a side button of the mouse for this place. Esc keeps it as it was.");
    }

    /// <summary>A key while a place waits for one.</summary>
    public void Press(SDL.SDL_Scancode key)
    {
        if (!Binding || key == SDL.SDL_Scancode.SDL_SCANCODE_ESCAPE) return;
        if (!_view.Controls.Keys.Set(_binding, key)) { _page.Say("That key already has a use everywhere in the game. Press another, or Esc."); return; }
        _view.Controls.Keys.Keep(_choices.Keys);
        _choices.Set(() => { });
        Bind(-1);
        _page.Say("");
    }

    public void ResetKeys()
    {
        _view.Controls.Keys.Reset();
        _choices.Keys.Clear();
        _choices.Set(() => { });
        Bind(-1);
        _page.Say("Every key is back where it was.");
    }
}
