using System.Numerics;
using Sapien.Motion;

namespace Sapien.Engine;

/// <summary>Who wears what, and which steps of it each of them is drawn with. The shapes come from the <see cref="Wardrobe"/>.</summary>
sealed partial class People
{
    /// <summary>Before <see cref="Ready"/>, once all races are in.</summary>
    public Wardrobe? Wardrobe;
    /// <summary>How many were ever put down to be sent to the card again, and how many of those have been.</summary>
    public long Asked { get; private set; }
    public long Sent { get; private set; }

    const int Look = 8;             // frames from one look at everybody to the next
    int _looked;
    readonly List<(Shape shape, uint material, uint levels)> _seen = [];

    /// <summary>What somebody has on; until it has come they stay in what they wore. After <see cref="Dress(int, PersonModel, Sliders)"/>; cheap when nothing changed.</summary>
    public void Wear(int i, in Clothes clothes)
    {
        var p = _all[i];
        if (p.Worn != null && p.Worn.Clothes == clothes || p.Model == null || Wardrobe == null || !Wardrobe.Dresses(p.Model)) return;
        p.Worn = Wardrobe.Find(p.Model, clothes);
        _looked = 0;
    }

    /// <summary>For the renderer, before it sends anybody: takes what has come and says what is wanted.</summary>
    public void Clothe(in Eye eye, float bias, ulong frame, ulong finished)
    {
        if (Wardrobe == null) return;
        bool came = Wardrobe.Frame(this, frame, finished);
        if (--_looked > 0 && Wardrobe.Asked && !came) return;
        _looked = Look;
        var outfits = Wardrobe.Outfits;
        foreach (var o in outfits) { o.Taller = 0f; o.Unworn++; }
        for (int i = 0; i < _all.Length; i++)
        {
            var p = _all[i];
            if (p.Worn == null) continue;
            p.Worn.Unworn = 0;
            if (p.Shows != null) p.Shows.Unworn = 0;
            if (!p.Shown) continue;
            // as in objects.comp
            float tall = Tall(p) * eye.Fy * 0.5f * bias / MathF.Max(Vector3.Distance(p.State.At + Vector3.UnitY * p.Body.Middle, eye.At), 0.1f);
            p.Worn.Taller = MathF.Max(p.Worn.Taller, tall);
            int early = Wardrobe.StepAt(p.Model!.Detail, p.Model.Steps, tall * Wardrobe.Early), late = Wardrobe.StepAt(p.Model.Detail, p.Model.Steps, tall * Wardrobe.Late);
            if (p.Shows != p.Worn && p.Worn.Look is { } come && (p.Shows?.Look is not { } old || come.First <= Math.Max(early, old.First))) { p.Shows = p.Worn; p.From = early; Change(i); }
            else if (early < p.From || late > p.From) { p.From = early; if (p.Shows != null) Change(i); }
            if (p.Shows != null && p.Shows != p.Worn) p.Shows.Taller = MathF.Max(p.Shows.Taller, tall);
        }
        bool first = !Wardrobe.Asked;
        for (int i = outfits.Count - 1; i >= 0; i--)
        {
            outfits[i].Tall = outfits[i].Taller;
            if (outfits[i].Unworn > 1000) Wardrobe.Forget(i);
        }
        if (first) { Wardrobe.Unsettle(); Wardrobe.Asked = true; }
    }

    /// <summary>What an outfit looks like has changed: everybody in it is sent again.</summary>
    internal void Changed(Wardrobe.Outfit o)
    {
        for (int i = 0; i < _all.Length; i++)
        {
            if (_all[i].Shows != o) continue;
            if (o.Look == null) _all[i].Shows = null;
            Change(i);
        }
    }

    /// <summary>
    /// The shapes somebody is drawn with, who is near enough for this step: that one, and of the coarser ones, for when they walk away and for their shadow,
    /// as many as there are places for. Every step of the ladder is in exactly one of them.
    /// </summary>
    List<(Shape shape, uint material, uint levels)> Seen(Wardrobe.Look look, int from)
    {
        _seen.Clear();
        int first = Math.Max(from, look.First), last = look.Steps.Length - 1, left = _pieces - 2;
        while (first < last && look.Steps[first] == null) first++;
        if (look.Steps[first] == null) first = look.First;
        uint taken = 0;
        void Take(int s) { if ((taken >> s & 1) == 0 && look.Steps[s] is { } parts && (parts.Length <= left || taken == 0)) { taken |= 1u << s; left -= parts.Length; } }
        Take(first);
        for (int s = first + 1; s <= last; s++) if (look.Steps[s]?.Length < 4) Take(s);
        for (int s = first + 1; s <= last; s++) Take(s);
        for (int s = first; s <= last; s++)
        {
            if ((taken >> s & 1) == 0) continue;
            int next = s + 1;
            while (next < 32 && (taken >> next & 1) == 0) next++;
            uint levels = (next >= 32 ? 0xffu : (1u << next) - 1) & ~(s == first ? 0u : (1u << s) - 1);
            foreach (var (shape, material) in look.Steps[s]!) _seen.Add((shape, material, levels));
        }
        return _seen;
    }
}
