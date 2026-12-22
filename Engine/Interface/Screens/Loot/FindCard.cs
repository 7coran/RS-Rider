using System.Numerics;
using Sapien.Loot;

namespace Sapien.Interface;

/// <summary>
/// What lies at the player's feet. The best thing in it stands large, and the first line answers the only question there is: is it
/// better than mine? Then how it differs in the hand, then what else lies there. One key takes it all, another puts the thing on at once.
/// </summary>
public sealed class FindCard
{
    readonly Element _box, _picture, _row, _others, _verdict, _takeUp;
    readonly Label _name, _kind, _big, _than, _second, _feel, _trait, _lost, _more, _takeUpWords, _done;
    readonly (Element Box, Label Name, Label From, Label To)[] _lines = new (Element, Label, Label, Label)[GunWords.Most];
    readonly ItemSlot[] _slots = new ItemSlot[PileSlots.Size - 1];
    float _doneUntil;

    /// <summary>Which place in the pile the card is about, -1 = none; and whether it can be put on right here.</summary>
    public int Place { get; private set; } = -1;
    public bool CanTakeUp { get; private set; }
    public Item Thing => Place < 0 ? default : _pile.Get(Place);

    public FindCard(Element screen)
    {
        _box = Ui.Box(screen, Art.Plain ? "find-card plain" : "find-card");
        Ui.Box(_box, "find-ground"); Ui.Box(_box, "find-light"); Ui.Box(_box, "find-edge");
        _picture = Ui.Box(Ui.Box(_box, "find-stage"), "find-picture");
        _name = Ui.Text(_box, "find-name");
        _kind = Ui.Text(_box, "find-kind");
        _verdict = Ui.Box(_box, "find-verdict");
        _big = Ui.Text(_verdict, "find-big");
        _than = Ui.Text(_verdict, "find-than");
        _second = Ui.Text(_box, "find-second");
        _feel = Ui.Text(_box, "find-feel");
        _row = Ui.Box(_box, "find-lines");
        for (int i = 0; i < _lines.Length; i++)
        {
            var b = Ui.Box(_row, "find-line");
            var to = Ui.Text(b, "find-to");
            var from = Ui.Text(b, "find-from");
            _lines[i] = (b, Ui.Text(b, "find-what"), from, to);
        }
        _trait = Ui.Text(_box, "find-trait");
        _lost = Ui.Text(_box, "find-lost");
        _others = Ui.Box(_box, "find-others");
        _more = Ui.Text(_others, "find-more", "Also here");
        for (int i = 0; i < _slots.Length; i++) _others.Add(_slots[i] = new ItemSlot("slot-find"));
        var keys = Ui.Box(_box, "find-keys");
        Ui.Key(keys, "E", true); Ui.Text(keys, "find-key-words", "Take");
        _takeUp = Ui.Box(keys, "find-take-up");
        Ui.Key(_takeUp, "X", true); _takeUpWords = Ui.Text(_takeUp, "find-key-words");
        _done = Ui.Text(screen, Art.Plain ? "find-done plain" : "find-done");
    }

    /// <summary>Under the thing itself, in panel units: the plain interface has no place of its own for it.</summary>
    public void At(Vector2 at) => _box.Shift = _at = at;
    Vector2 _at;

    /// <summary>Where "in hand" stands in the plain look (.find-done.plain) and how much room it needs over the next find.</summary>
    const float DoneTop = 700f, DoneRoom = 46f;

    PileSlots _pile;
    GearSlots _gear;
    int _level = -1, _set = -1;

    /// <summary>Once a frame. Costs nothing while nothing changes.</summary>
    public void Show(LootView loot, bool shown, float now)
    {
        Ui.On(_done, "shown", now < _doneUntil);
        shown &= loot.Ledger.OpenPile != 0;
        Ui.On(_box, "shown", shown);
        if (!shown) { CanTakeUp = false; return; }
        // the next thing lies there at once: what was just put on is said above it, not across its name
        if (Art.Plain && now < _doneUntil) _done.Shift = new(0f, MathF.Min(0f, _at.Y - DoneRoom - DoneTop));
        if (Same(loot)) return;
        (_pile, _gear, _level, _set) = (loot.OpenPile, loot.Gear, loot.Level, loot.ActiveSet);
        Place = Sapien.Loot.Belongings.Best(in _pile);
        if (Place < 0) { CanTakeUp = false; return; }
        Fill(loot, Thing);
        int n = 0;
        for (int i = 0; i < PileSlots.Size; i++)
        {
            Item it = _pile.Get(i);
            if (it.IsEmpty || i == Place) continue;
            Ui.On(_slots[n], "gone", false);
            _slots[n++].Show(in it, -1, ItemCatalog.Get(it).IsWorn && it.BaseLevel <= _level + GearRules.LevelsAhead && Bags.Verdict(loot, in it) > 0 ? ItemSlot.Mark.Better : ItemSlot.Mark.None);
        }
        Ui.On(_others, "gone", n == 0);
        for (; n < _slots.Length; n++) Ui.On(_slots[n], "gone", true);
    }

    bool Same(LootView loot)
    {
        if (_level != loot.Level || _set != loot.ActiveSet || Place < 0) return false;
        for (int i = 0; i < PileSlots.Size; i++) if (loot.OpenPile.Get(i) != _pile.Get(i)) return false;
        CanTakeUp = _canTakeUp;
        return Slots.Same(in loot.Gear, in _gear);
    }
    bool _canTakeUp;

    void Fill(LootView loot, Item it)
    {
        ref readonly var d = ref ItemCatalog.Get(it);
        Ui.SetQuality(_box, (int)it.Rarity);
        _picture.Image = ItemPictures.Bare(ItemPictures.Of(in it), out float wide, out float high);
        float fit = Math.Min(268f / wide, 128f / high);
        _picture.Scale = new(wide * fit / 268f, high * fit / 128f);
        Ui.Say(_name, ItemCatalog.Name(it));
        Ui.Say(_kind, it.Rarity + " " + ItemTip.KindOf(in it, in d) + (d.IsGear ? ", item level " + GearRules.ItemLevel(it) : it.Count > 1 ? ", " + it.Count + " of them" : ""));

        bool early = d.IsGear && it.BaseLevel > loot.Level + GearRules.LevelsAhead;
        GearSlot slot = d.IsWorn ? GearRules.BestSlot(it, in _gear, loot.ActiveSet) : GearSlot.Count;
        bool fits = slot < GearSlot.Count;
        Item now = fits ? _gear.Get((int)slot) : default;
        _canTakeUp = CanTakeUp = fits && !early && !loot.InRaid;
        string big = null, than = null, second = null, feel = null;
        int tone = 0, lines = 0;
        Span<GunWords.Line> differ = [default, default, default, default];
        if (early) (big, than, tone) = ("Needs level " + (it.BaseLevel - GearRules.LevelsAhead), (Art.Plain ? "and you are " : "you are ") + loot.Level, -1);
        else if (fits && d.Type == ItemType.Bag)
        {
            int more = Inventory.BagSpace(it) - Inventory.BagSpace(now);
            (big, tone) = more > 0 ? (more + " more places", 1) : ("No bigger", 0);
            than = more > 0 ? "in your bags" : "than what you have";
        }
        else if (fits)
        {
            GearRules.Compare(in _gear, it, slot, out float damage, out float health);
            bool hits = d.Type == ItemType.Weapon || MathF.Abs(damage) > MathF.Abs(health);
            float main = hits ? damage : health, other = hits ? health : damage;
            int p = (int)MathF.Round(main * 100f), q = (int)MathF.Round(other * 100f);
            tone = Math.Sign(p);
            big = p == 0 ? "As good" : Math.Abs(p) + "% " + (hits ? p > 0 ? "stronger" : "weaker" : p > 0 ? "more health" : "less health");
            string mine = ItemCatalog.Name(now) == ItemCatalog.Name(it) ? "yours" : "your " + ItemCatalog.Name(now);
            than = now.IsEmpty ? d.Type == ItemType.Weapon ? "than bare hands" : "than nothing there" : p == 0 ? "as " + mine : "than " + mine;
            if (q != 0) second = (q > 0 ? "And " : "But ") + Math.Abs(q) + "% " + (hits ? q > 0 ? "more health" : "less health" : q > 0 ? "more damage and healing" : "less damage and healing");
            if (Art.Plain) { if (!now.IsEmpty) than = p == 0 ? "as yours" : "than yours"; }
            else
            {
                feel = GunWords.Feel(in now, in it, damage);
                lines = GunWords.Compare(in now, in it, damage, differ);
            }
        }
        else if (d.Type == ItemType.Core) feel = "Lifts a fully tempered piece to the next quality at a bench.";

        Ui.On(_verdict, "gone", big == null);
        if (big != null) { Ui.Say(_big, big); Ui.Say(_than, than); }
        Ui.On(_box, "better", tone > 0); Ui.On(_box, "worse", tone < 0);
        Put(_second, second);
        Put(_feel, feel);
        Ui.On(_row, "gone", lines == 0);
        for (int i = 0; i < _lines.Length; i++)
        {
            Ui.On(_lines[i].Box, "gone", i >= lines);
            if (i >= lines) continue;
            Ui.Say(_lines[i].Name, differ[i].Name); Ui.Say(_lines[i].To, differ[i].To);
            Put(_lines[i].From, differ[i].From == "" ? null : "was " + differ[i].From);
            Ui.On(_lines[i].Box, "less", !differ[i].Better);
        }
        Put(_trait, it.Trait != Trait.None ? TraitCatalog.Describe(it) : null);
        Put(_lost, fits && now.Trait != Trait.None && now.Trait != it.Trait ? "You would give up " + TraitCatalog.Get(now.Trait).Name + "." : null);
        Ui.On(_takeUp, "gone", !_canTakeUp);
        Ui.Say(_takeUpWords, d.Type == ItemType.Weapon ? "Take it in hand" : "Put it on");
    }

    static void Put(Label l, string text) { Ui.Say(l, text ?? ""); Ui.On(l, "gone", string.IsNullOrEmpty(text)); }

    /// <summary>It is on: said where the card was, in the colour of what it is.</summary>
    public void Done(in Item it, float now)
    {
        Ui.SetQuality(_done, (int)it.Rarity);
        Ui.Say(_done, ItemCatalog.Name(it) + (ItemCatalog.Get(it).Type == ItemType.Weapon ? " in hand" : " on"));
        _done.Shift = Vector2.Zero;
        _doneUntil = now + 1.6f;
    }
}

/// <summary>Names over what lies on the ground, in the colour of the best thing there, with an arrow when it beats what is worn.</summary>
public sealed class GroundNames
{
    sealed class Sign { public Element Box, Arrow; public Label Name; public Item Of; public float Alpha = -1f; public int Seen; }
    readonly Sign[] _signs = new Sign[PileMarks.Size];
    int _frame;

    public GroundNames(Element screen)
    {
        for (int i = 0; i < _signs.Length; i++)
        {
            var box = Ui.Box(screen, Art.Plain ? "ground-name plain gone" : "ground-name gone");
            var body = Ui.Box(box, "ground-body");
            _signs[i] = new() { Box = box, Arrow = Ui.Box(body, "ground-better"), Name = Ui.Text(body, "ground-words") };
            Ui.Box(box, "ground-stem");
        }
    }

    public void Begin() => _frame++;

    /// <param name="i">Which of the player's piles.</param><param name="at">Where its name ends, in panel units.</param>
    public void Put(int i, in Item best, Vector2 at, float scale, float alpha, bool better)
    {
        var s = _signs[i];
        if (s.Of != best)
        {
            s.Of = best;
            Ui.SetQuality(s.Box, (int)best.Rarity);
            Ui.Say(s.Name, ItemCatalog.Name(best));
        }
        Ui.On(s.Box, "gone", false);
        Ui.On(s.Arrow, "gone", !better);
        s.Box.Shift = at; s.Box.Scale = new(scale, scale);
        if (MathF.Abs(alpha - s.Alpha) > 0.01f) s.Box.Fade = s.Alpha = alpha;
        s.Seen = _frame;
    }

    public void End() { foreach (var s in _signs) if (s.Seen != _frame) Ui.On(s.Box, "gone", true); }
}
