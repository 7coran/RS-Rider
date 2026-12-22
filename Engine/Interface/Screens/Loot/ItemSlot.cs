using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

/// <summary>
/// One item on screen: its picture on a ground in its quality's colour, item level or count, tempers as studs, a
/// lock when kept and an arrow when it beats what is worn. Only touches the panel when what it shows changes.
/// </summary>
public sealed class ItemSlot : Element
{
    [System.Flags]
    public enum Mark { None = 0, Better = 1, Fresh = 2, Faded = 4, Held = 8, Chosen = 16, Waiting = 32 }

    readonly Element _ghost, _picture;
    readonly Label _number;
    Element _better, _keep, _fresh, _studs;
    Item _item;
    Mark _marks;
    int _ghostIcon = int.MinValue, _shownNumber = -1;
    bool _drawn;

    public ItemSlot(string classes)
    {
        Dress("slot empty");
        if (classes.Length > 0) Dress(classes);
        _ghost = Ui.Box(this, "slot-ghost");
        Ui.Box(this, "slot-ground");
        _picture = Ui.Box(this, "slot-picture");
        Ui.Box(this, "slot-shade");
        Ui.Box(this, "slot-rim");
        _number = Ui.Text(this, "slot-number");
    }

    /// <param name="ghost">Number of the picture an empty slot hints at, or -1.</param>
    /// <param name="number">Printed in the corner instead of the item level (a bag's size), or -1.</param>
    public void Show(in Item it, int ghost = -1, Mark marks = Mark.None, int number = -1)
    {
        if (_drawn && it == _item && marks == _marks && ghost == _ghostIcon && number == _shownNumber) return;
        if (!_drawn || it != _item || ghost != _ghostIcon || number != _shownNumber) Draw(in it, ghost, number);
        _marks = marks;
        bool better = (marks & Mark.Better) != 0;
        if (_better == null && better) Ui.Box(_better = Ui.Box(this, "slot-tab"), "slot-better");
        if (_better != null) Ui.On(_better, "gone", !better);
        Part(ref _fresh, "slot-fresh", (marks & Mark.Fresh) != 0);
        Ui.On(this, "faded", (marks & Mark.Faded) != 0);
        Ui.On(this, "held", (marks & Mark.Held) != 0);
        Ui.On(this, "chosen", (marks & Mark.Chosen) != 0);
        Ui.On(this, "waiting", (marks & Mark.Waiting) != 0);
    }

    void Draw(in Item it, int ghost, int number)
    {
        _drawn = true;
        _item = it;
        _ghostIcon = ghost;
        _shownNumber = number;
        bool empty = it.IsEmpty;
        Ui.On(this, "empty", empty);
        Ui.SetQuality(this, empty ? -1 : (int)RaidLoot.RarityOf(it));
        _ghost.Image = empty ? ItemPictures.Square(ghost) : default;
        _picture.Image = empty ? default : ItemPictures.Square(ItemPictures.Of(in it));
        int level = empty ? 0 : GearRules.ItemLevel(it);
        Ui.Say(_number, empty ? "" : number >= 0 ? Ui.Number(number) : it.Count > 1 ? Ui.Number(it.Count) : level > 0 && !it.Kit && ItemCatalog.Get(it).IsGear ? Ui.Number(level) : "");
        Part(ref _keep, "slot-keep", !empty && it.Keep);
        int step = empty ? 0 : it.Step;
        if (_studs == null && step > 0) _studs = Ui.Box(this, "slot-studs");
        if (_studs == null) return;
        while (_studs.Count < step) Ui.Box(_studs, "stud");
        for (int i = 0; i < _studs.Count; i++) Ui.On(_studs[i], "gone", i >= step);
    }

    /// <summary>A material, for prices.</summary>
    public void ShowMaterial(int picture, int quality)
    {
        _drawn = false;
        Ui.On(this, "empty", false);
        Ui.SetQuality(this, quality);
        _picture.Image = ItemPictures.Square(picture);
        Ui.Say(_number, "");
    }

    void Part(ref Element e, string look, bool on)
    {
        if (e == null && on) e = Ui.Box(this, look);
        if (e != null) Ui.On(e, "gone", !on);
    }
}
