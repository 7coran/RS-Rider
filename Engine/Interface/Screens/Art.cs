using Sapien.Abilities;
using Sapien.Loot;

namespace Sapien.Interface;

/// <summary>The painted pictures of things, cut out of their sheets. <see cref="Open"/> once, before any screen is made.</summary>
public static class Art
{
    static Album _album = null!;
    static readonly HashSet<int> Painted = [];

    /// <summary>The fight in cut steel, a candidate for how it will look: carved signs instead of paintings, slanted bars, nothing framed (<c>-hud steel</c>).</summary>
    public static bool Steel { get; private set; }
    /// <summary>Hardly anything on the picture (<c>-hud bare</c>), so nothing is put into words either.</summary>
    public static bool Bare { get; private set; }

    /// <summary>Thin lines and few words, nothing framed, nothing shown that is not needed now (<c>-hud line</c>).</summary>
    public static bool Line { get; private set; }
    /// <summary>A skin that says a find in words under the thing itself.</summary>
    public static bool Plain => Line || Bare;

    /// <param name="look">The folder the stage reads its look from.</param>
    public static void Open(Stage stage, string look)
    {
        _album = stage.Pictures;
        (Steel, Bare, Line) = (stage.Skin == "Steel", stage.Skin == "Bare", stage.Skin == "Line");
        Painted.Clear(); Panes.Clear();
        foreach (string s in File.ReadAllText(Path.Combine(look, "SkillPainted.txt")).Split(' ')) if (int.TryParse(s, out int known)) Painted.Add(known);
        // read now, so that no frame has to wait for a file
        if (Steel) { Sheet("Signs"); Sheet("Panes"); }
        if (Line) Sheet("Line/Glyphs");
        Sheet("SkillIcons"); Sheet("LootIcons"); Sheet("LootArt"); Sheet("Art/MapIcons");
        for (var g = (Giver)0; g < Loot.Giver.Count; g++) Giver(g);
    }

    public static Picture Sheet(string name) => _album.Find(name);

    /// <summary>The face of somebody with tasks.</summary>
    public static Picture Giver(Giver who) => Sheet("Givers/" + who);

    /// <summary>A mark of the map (Blender/mapkit/icons.py).</summary>
    public static Picture Map(MapIcon icon) => Sheet("Art/MapIcons").Part((int)icon % MapMark.Sheet * 128, (int)icon / MapMark.Sheet * 128, 128, 128);

    /// <summary>A skill (Blender/ui/skill_pictures.py, packed by skill_icons.py): 10 in a row, 128 pixels each.</summary>
    public static Picture Skill(int id)
    {
        const int PerRow = 10, Cell = 128;
        int i = Painted.Contains(id) ? Place(id) : -1;
        return i >= 0 ? Sheet("SkillIcons").Part(i % PerRow * Cell, i / PerRow * Cell, Cell, Cell) : default;
    }

    /// <summary>A skill's carved sign (Blender/ui/signs.py), which reads at any size. The large paintings are for the book.</summary>
    public static Picture Sign(int id) => Place(id) is >= 0 and var i ? Cut(i) : default;
    /// <summary>The sign of a class, from 0.</summary>
    public static Picture ClassSign(int which) => Cut(2 + 7 * 16 + Math.Clamp(which, 0, 5));
    /// <summary>A skill as the fight shows it: painted, carved in the steel skin, a line drawing in the plain one.</summary>
    public static Picture Small(int id) => Steel ? Sign(id) : Line ? Glyph(id) : Skill(id);
    /// <summary>A skill as one thin line (Blender/ui/line_signs.py), or none where nobody has drawn it yet.</summary>
    static Picture Glyph(int id) => Drawn(id) && Place(id) is >= 0 and var i ? Sheet("Line/Glyphs").Part(i % 10 * 128, i / 10 * 128, 128, 128) : default;
    static bool Drawn(int id) => id is 1 or 2 or >= 201 and <= 204 or >= 211 and <= 214 or >= 221 and <= 224 or >= 231 and <= 234;
    static Picture Cut(int i) => Sheet("Signs").Part(i % 10 * 128, i / 10 * 128, 128, 128);

    /// <summary>What a skill is for: 0 movement, 1 attack, 2 defence, 3 utility, and 4 for none of them.</summary>
    public static int KindOf(int id) => id is 1 or 2 ? id - 1 : id < 100 ? 4 : id / 10 % 10 & 3;

    static readonly string[] Kinds = ["m", "o", "d", "u", "n", "r"], States = ["ready", "lit", "cold"];
    static readonly Dictionary<(int, int, int), Picture> Panes = [];
    /// <summary>The pane of dark steel and glass a sign lies on. It reaches <see cref="PaneRoom"/> past its size on every side.</summary>
    /// <param name="size">72, 60 or 46.</param><param name="kind">As <see cref="KindOf"/>; 5 is red.</param><param name="state">0 ready, 1 lit, 2 cold.</param>
    public static Picture Pane(int size, int kind, int state)
    {
        if (!Panes.TryGetValue((size, kind, state), out var p)) Panes[(size, kind, state)] = p = _album.Find($"Panes#t{size}_{Kinds[kind]}_{States[state]}");
        return p;
    }
    public const int PaneRoom = 8;

    /// <summary>Skills are numbered class (from 1), column (from 0), tier (from 1); 1 and 2 are the basics.</summary>
    static int Place(int id)
    {
        if (id is 1 or 2) return id - 1;
        int c = id / 100 - 1, column = id / 10 % 10, tier = id % 10 - 1;
        return (uint)c < 7u && column < 4 && tier is >= 0 and < 4 ? 2 + c * 16 + column * 4 + tier : -1;
    }
}

/// <summary>Pictures of items by number: Blender/ui/item_pictures.py paints them, loot_icons.py cuts and packs them.</summary>
public static class ItemPictures
{
    const int PerRow = 8, Cell = 128;
    public const int Weapon = 30, Trinket = 39, Satchel = 43, Core = 44, Shard = 45, Pack = 46, Relic = 47, Key = 56, Bellringer = 62, MoreRelics = 64, Learnt = 96, Used = 99;

    /// <summary>Number of an item's picture, or -1.</summary>
    public static int Of(in Item it)
    {
        ref readonly var d = ref ItemCatalog.Get(it);
        return d.Type switch
        {
            ItemType.Armour => (int)d.Set * ItemCatalog.ArmourSlots + (int)d.Slot,
            ItemType.Weapon => Of(d.Weapon),
            ItemType.Trinket => Trinket + d.Id - ItemCatalog.TrinketId(0),
            ItemType.Bag => Satchel,
            ItemType.Pack => Pack,
            ItemType.Relic when d.Id == ItemCatalog.SaintsHand => Relic + 6, // the gilt reliquary, until it has its own
            ItemType.Tag => Relic, // an old coin stands in
            ItemType.Relic => ItemCatalog.RelicIndex(d.Id) is var i && i < 9 ? Relic + i : MoreRelics + i - 9,
            ItemType.Core => Core,
            ItemType.Key => Key + d.Id - ItemCatalog.KeyId(0),
            ItemType.Medicine or ItemType.Round => Used + d.Id - ItemCatalog.Bandage,
            ItemType.Pattern => Learnt,
            ItemType.Look => Learnt + (LookCatalog.Get(ItemCatalog.LookOf(d.Id)).Kind == LookKind.Weapon ? 1 : 2),
            _ => -1,
        };
    }

    /// <summary>The thing alone, cut to its edges, with its size; the square picture when there is none of it.</summary>
    public static Picture Bare(int number, out float wide, out float high)
    {
        wide = high = Cell;
        if (!LootArt.At.TryGetValue(number, out var at)) return Square(number);
        (wide, high) = (at.Z, at.W);
        return Art.Sheet("LootArt").Part(at.X, at.Y, at.Z, at.W);
    }

    public static Picture Square(int number) => number < 0 ? default : Art.Sheet("LootIcons").Part(number % PerRow * Cell, number / PerRow * Cell, Cell, Cell);

    /// <summary>Number of a weapon's picture, or -1 for bare hands.</summary>
    public static int Of(WeaponKind w) => w == WeaponKind.Bellringer ? Bellringer : w == WeaponKind.Unarmed ? -1 : Weapon + (int)w - 1;
}
