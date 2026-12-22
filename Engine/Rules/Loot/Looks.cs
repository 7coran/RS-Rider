using System;

namespace Sapien.Loot
{
    /// <summary>Where a look goes. Stable order: it is the place in <see cref="LookSet"/>, which is saved.</summary>
    public enum LookSlot : byte { MainA, OffA, MainB, OffB, Embers, Count }

    public enum LookKind : byte { Weapon, Embers }

    /// <summary>A colouring of a weapon, or of the fire a character trails. It never changes a number.</summary>
    public readonly struct LookInfo
    {
        /// <summary>1 to 63, saved; 0 is a thing's own look.</summary>
        public readonly byte Id;
        public readonly string Name;
        public readonly LookKind Kind;
        /// <summary>0xRRGGBB. Weapons: what the metal and wood are multiplied by. Embers: the colour of the fire.</summary>
        public readonly uint Tint;
        /// <summary>Weapons only: the light along the edges, and a glow of its own (0 = none).</summary>
        public readonly uint Rim, Glow;
        /// <summary>Lies in extraction dungeons as a thing to carry out. The others come from raid ranks and tasks.</summary>
        public readonly bool Found;

        public LookInfo(byte id, string name, LookKind kind, uint tint, uint rim = 0xFFF2D6, uint glow = 0, bool found = false)
        {
            Id = id; Name = name; Kind = kind; Tint = tint; Rim = rim; Glow = glow; Found = found;
        }
    }

    public static class LookCatalog
    {
        public const byte Ashen = 1, Verdigris = 2, Bloodquench = 3, Moonsilver = 4, SleepersGold = 5, DrownedGlass = 6, VioletInk = 7, OldBone = 8, Nightforged = 9;
        public const byte Coldfire = 20, Ghostlight = 21, VioletFire = 22, PaleAsh = 23, LastLantern = 24;
        public const int Max = 63;

        static readonly LookInfo[] Table =
        {
            new LookInfo(Ashen, "Ashen", LookKind.Weapon, 0x8E8A92, 0xE4E0EA),
            new LookInfo(Verdigris, "Verdigris", LookKind.Weapon, 0x7CC4A8, 0xD6FFE8),
            new LookInfo(Bloodquench, "Bloodquench", LookKind.Weapon, 0xD0605A, 0xFFC0A8),
            new LookInfo(Moonsilver, "Moonsilver", LookKind.Weapon, 0xBCD2FF, 0xF4F8FF, 0x0A1020),
            new LookInfo(SleepersGold, "Sleeper's Gold", LookKind.Weapon, 0xFFC45C, 0xFFF0B0, 0x241604),
            new LookInfo(DrownedGlass, "Drowned Glass", LookKind.Weapon, 0x5CA8C4, 0xC0F4FF, 0x04141C, true),
            new LookInfo(VioletInk, "Violet Ink", LookKind.Weapon, 0x8C6CD0, 0xE0C8FF, 0x0C0418, true),
            new LookInfo(OldBone, "Old Bone", LookKind.Weapon, 0xF0E2C0, 0xFFFFF0, 0, true),
            new LookInfo(Nightforged, "Nightforged", LookKind.Weapon, 0x4A4652, 0xFF9A4A, 0x100602, true),
            new LookInfo(Coldfire, "Coldfire", LookKind.Embers, 0x3C9CFF),
            new LookInfo(Ghostlight, "Ghostlight", LookKind.Embers, 0x58FF9C, found: true),
            new LookInfo(VioletFire, "Violet Fire", LookKind.Embers, 0xB060FF, found: true),
            new LookInfo(PaleAsh, "Pale Ash", LookKind.Embers, 0xE8E4FF, found: true),
            new LookInfo(LastLantern, "Last Lantern", LookKind.Embers, 0xFFE27A),
        };

        static readonly LookInfo[] ById = Index();

        static LookInfo[] Index()
        {
            var t = new LookInfo[Max + 1];
            foreach (var l in Table) t[l.Id] = l;
            return t;
        }

        public static ReadOnlySpan<LookInfo> All => Table;
        /// <summary>The look, or an empty one (<see cref="LookInfo.Id"/> 0).</summary>
        public static ref readonly LookInfo Get(int id) => ref ById[(uint)id <= Max ? id : 0];
        public static LookKind KindOf(LookSlot slot) => slot == LookSlot.Embers ? LookKind.Embers : LookKind.Weapon;
        public static ulong Bit(int id) => id <= 0 || id > Max ? 0 : 1UL << id;
    }

    /// <summary>
    /// The looks a character has put on, eight bits a place. They belong to the place and not to the item, so a new
    /// sword takes over the colours of the old one.
    /// </summary>
    public struct LookSet
    {
        public ulong Bits;

        public readonly byte Get(LookSlot slot) => (byte)(Bits >> (8 * (int)slot));
        public void Set(LookSlot slot, byte look) => Bits = Bits & ~(0xFFUL << (8 * (int)slot)) | (ulong)look << (8 * (int)slot);

        /// <summary>Put a look on, or take it off with 0. <paramref name="owned"/> has a bit for every look the character has.</summary>
        public LootResult Wear(int slot, int look, ulong owned)
        {
            if ((uint)slot >= (uint)LookSlot.Count) return LootResult.WrongSlot;
            if (look != 0)
            {
                ref readonly var l = ref LookCatalog.Get(look);
                if (l.Id == 0 || l.Kind != LookCatalog.KindOf((LookSlot)slot)) return LootResult.WrongSlot;
                if ((owned & LookCatalog.Bit(look)) == 0) return LootResult.NotLearnt;
            }
            Set((LookSlot)slot, (byte)look);
            return LootResult.Ok;
        }

        /// <summary>Take off whatever is not owned (a save from another version).</summary>
        public void Keep(ulong owned)
        {
            for (int s = 0; s < (int)LookSlot.Count; s++) if (Wear(s, Get((LookSlot)s), owned) != LootResult.Ok) Set((LookSlot)s, 0);
            Bits &= (1UL << (8 * (int)LookSlot.Count)) - 1;
        }
    }
}
