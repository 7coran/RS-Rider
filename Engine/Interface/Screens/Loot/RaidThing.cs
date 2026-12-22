using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

/// <summary>
/// A thing of the raid side at its size in cells: the bare picture on its quality's ground, its short name on top and
/// its worth below. What nobody has made out yet shows a question mark, or a turning ring while it is looked at.
/// Only touches the panel when what it shows changes.
/// </summary>
public sealed class RaidThing : Element
{
    readonly Element _picture;
    readonly Label _name, _tag;
    Element _trait, _ring, _lens;
    Label _what;
    Item _item;
    float _wide = -1f, _high;
    bool _turned, _drawn;
    int _ghost = -1;
    ItemSlot.Mark _marks;

    public RaidThing(string classes)
    {
        Dress(classes.Length > 0 ? "thing " + classes : "thing");
        Ui.Box(this, "thing-ground");
        _picture = Ui.Box(this, "thing-picture");
        Ui.Box(this, "thing-rim");
        _name = Ui.Text(this, "thing-name");
        _tag = Ui.Text(this, "thing-tag");
    }

    /// <param name="ghost">Number of the picture an empty place hints at, or -1.</param>
    public void Show(in Item it, float wide, float high, bool turned, ItemSlot.Mark marks = ItemSlot.Mark.None, int ghost = -1)
    {
        if (!_drawn || it != _item || wide != _wide || high != _high || turned != _turned || ghost != _ghost) Draw(in it, wide, high, turned, ghost);
        if (marks == _marks) return;
        _marks = marks;
        Ui.On(this, "faded", (marks & ItemSlot.Mark.Faded) != 0);
        Ui.On(this, "held", (marks & ItemSlot.Mark.Held) != 0);
        Ui.On(this, "waiting", (marks & ItemSlot.Mark.Waiting) != 0);
    }

    float _left = -1f, _top = -1f;

    /// <summary>Where it lies in its grid.</summary>
    public void Put(float left, float top)
    {
        if (left != _left) Left = _left = left;
        if (top != _top) Top = _top = top;
    }

    void Draw(in Item it, float wide, float high, bool turned, int ghost)
    {
        if (wide != _wide || high != _high) { Width = wide; Height = high; }
        _drawn = true;
        _item = it;
        _wide = wide;
        _high = high;
        _turned = turned;
        _ghost = ghost;
        bool empty = it.IsEmpty, unknown = it.Def == ItemCatalog.UnknownThing;
        Ui.On(this, "narrow", wide < 70f);
        Ui.On(this, "empty", empty);
        Ui.On(this, "unknown", unknown);
        Ui.SetQuality(this, empty || unknown ? -1 : (int)RaidLoot.RarityOf(it));
        ref readonly var d = ref ItemCatalog.Get(it);
        int number = empty ? ghost : unknown ? -1 : ItemPictures.Of(in it);
        Picture art = ItemPictures.Bare(number, out float w, out float h);
        _picture.Image = art;
        if (art)
        {
            // Things one cell high sit a little lower, clear of their name.
            float edge = empty ? 14f : 6f, top = empty ? 14f : 17f, roomW = wide - 2f * edge, roomH = high - top - 6f;
            float k = Math.Min(roomW / (turned ? h : w), roomH / (turned ? w : h));
            _picture.Width = w * k;
            _picture.Height = h * k;
            _picture.Left = (wide - w * k) * 0.5f;
            _picture.Top = top + (roomH - h * k) * 0.5f;
            Ui.On(_picture, "turned", turned);
        }
        Ui.Say(_name, empty || unknown ? "" : ShortName(in d, wide < 70f));
        Ui.On(_tag, "worth", !empty && !unknown && !it.Loan && !it.Insured && d.Type == ItemType.Relic);
        Ui.Say(_tag, empty || unknown ? "" : it.Loan ? "Loan" : it.Insured ? "Insured" : d.Type == ItemType.Relic ? Ui.Number(d.Worth) : it.Count > 1 ? Ui.Number(it.Count) : "");
        bool trait = !empty && it.Trait != Trait.None;
        if (_trait == null && trait) _trait = Ui.Box(this, "thing-trait");
        if (_trait != null) Ui.On(_trait, "gone", !trait);
        if (_what == null && unknown)
        {
            _what = Ui.Text(this, "thing-what", "?");
            _ring = Ui.Box(this, "thing-ring");
            _lens = Ui.Box(this, "thing-lens");
        }
        if (_what != null) { Ui.On(_what, "gone", !unknown); Ui.On(_ring, "gone", true); Ui.On(_lens, "gone", true); }
    }

    /// <summary>This is the one being looked at now (only what is unknown).</summary>
    public void Search(bool now, float degrees)
    {
        if (_what == null || _item.Def != ItemCatalog.UnknownThing) return;
        Ui.On(_what, "gone", now);
        Ui.On(_ring, "gone", !now);
        Ui.On(_lens, "gone", !now);
        if (now) _ring.Turn = degrees;
    }

    /// <summary>What is written on a thing's cells: "Longbow", "Coin", "Bone Helm"; one word where there is room for one only.</summary>
    static string ShortName(in ItemDef d, bool narrow)
    {
        int key = narrow ? -d.Id : d.Id;
        return _short.TryGetValue(key, out string s) ? s
            : _short[key] = d.Name == null ? "" : !narrow && d.Type is ItemType.Armour or ItemType.Look ? d.Name : LastWord(d.Name);
    }

    static string LastWord(string name) => name.Substring(name.LastIndexOf(' ') + 1);

    static readonly Dictionary<int, string> _short = new();
}
