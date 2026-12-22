namespace Sapien.Zone
{
    /// <summary>Quest-relevant NPCs (ids are stable: they are stored in quest logs).</summary>
    public enum NpcId : byte
    {
        None = 0,
        Halvra = 1,
        Ysolde = 2,
        Dobb = 3,
        Pell = 4,
        Myco = 5,
        /// <summary>Ambient characters (no quests).</summary>
        Miner = 20,
        Guard = 21,
        LiftOperator = 22,
        /// <summary>The givers of the undercroft, in the order of Sapien.Loot.Giver.</summary>
        Harrow = 30,
        Wick = 31,
        Vail = 32,
        Marrow = 33,
        /// <summary>The city, first hour (Sapien.City.FirstHour).</summary>
        Crake = 40,
        Tolley = 41,
        Loy = 42,
        Quill = 43,
        Knell = 44,
        Vey = 45,
        /// <summary>Somebody at one of the city's services; the object carries the name.</summary>
        Service = 60,
    }

    /// <summary>Mob types (stable ids, used by quest objectives and loot).</summary>
    public enum MobKind : byte
    {
        None = 0,
        GloomRat = 1,
        BurrowBeetle = 2,
        MireCrawler = 3,
        SporeSprite = 4,
        DeepStalker = 5,
        GloomMatriarch = 6,
        Broodling = 7,
        // The undercroft (Sapien.Dungeon.FoeCast)
        SmugglerHand = 8,
        SmugglerLookout = 9,
        SmugglerBruiser = 10,
        Bonewalker = 11,
        Drowned = 12,
        Mourner = 13,
        BellWarden = 14,
    }

    /// <summary>Items (stable ids). Quest items only drop while a quest needs them.</summary>
    public enum ItemId : byte
    {
        None = 0,
        RatTail = 1,
        BeetleCarapace = 2,
        GlowcapDust = 3,
        MatriarchFang = 4,
    }

    /// <summary>World objects the player uses with E (interaction targets of quest objectives).</summary>
    public enum InteractKind : byte
    {
        None = 0,
        Npc = 1,
        LanternPost = 2,
        Glowcap = 3,
        LiftTop = 4,
        LiftBottom = 5,
        Gate = 6,
        ReturnLift = 7,
        /// <summary>A climbing rope down a ledge (a short ride both ways).</summary>
        Rope = 8,
        /// <summary>Not an object: the ride back to dry land after wading into deep water.</summary>
        Water = 9,
        /// <summary>A chest: personal loot, refills after a while (index 0-63, one bit per player).</summary>
        Chest = 10,
        /// <summary>Where gear is tempered, ascended and infused.</summary>
        UpgradeBench = 11,
        /// <summary>Raid kit and treasure put away; found at bases, never inside an extraction dungeon.</summary>
        Locker = 12,
        /// <summary>The way into an extraction dungeon.</summary>
        RaidGate = 13,
        /// <summary>A way out of one: stay beside it until it opens.</summary>
        RaidExit = 14,
        /// <summary>Something to search in one (index = place in the zone's list).</summary>
        RaidStash = 15,
        /// <summary>A locked door in one: opens for the key named on it (Sapien.Loot.RaidGate).</summary>
        RaidDoor = 16,
        /// <summary>A machine in one that has to run before an exit works (Sapien.Loot.RaidLever).</summary>
        RaidLever = 17,
        /// <summary>A spot of a task in one, seen only by players who need it (index = Sapien.Loot.TaskCatalog.Spot).</summary>
        RaidTask = 18,
        /// <summary>The cord of a room's lamps in one (Sapien.Loot.RaidLamp).</summary>
        RaidLamp = 19,
        /// <summary>A stop of the city's lifts, boats or flights: a ride to its destination.</summary>
        Travel = 60,
    }

    public static class ZoneNames
    {
        public static string Npc(NpcId id) => id switch
        {
            NpcId.Halvra => "Warden Halvra",
            NpcId.Ysolde => "Lamplighter Ysolde",
            NpcId.Dobb => "Quartermaster Dobb",
            NpcId.Pell => "Old Pell",
            NpcId.Myco => "Myco the Listener",
            NpcId.Miner => "Camp Miner",
            NpcId.Guard => "Camp Guard",
            NpcId.LiftOperator => "Lift Operator",
            NpcId.Harrow => "Sexton Maude Harrow",
            NpcId.Wick => "Tallow Wick",
            NpcId.Vail => "Master Orrin Vail",
            NpcId.Marrow => "Canon Ilse Marrow",
            NpcId.Crake => "Customs Officer Odile Crake",
            NpcId.Tolley => "Jem Tolley, Porter",
            NpcId.Loy => "Smith Hesper Loy",
            NpcId.Quill => "Master Anselm Quill",
            NpcId.Knell => "Bell-ringer Perpetua Knell",
            NpcId.Vey => "Innkeeper Rosamund Vey",
            _ => "",
        };

        public static string Mob(MobKind kind) => kind switch
        {
            MobKind.GloomRat => "Gloom Rat",
            MobKind.BurrowBeetle => "Burrow Beetle",
            MobKind.MireCrawler => "Mire Crawler",
            MobKind.SporeSprite => "Spore Sprite",
            MobKind.DeepStalker => "Deep Stalker",
            MobKind.GloomMatriarch => "Gloom Matriarch",
            MobKind.Broodling => "Broodling",
            MobKind.SmugglerHand => "Smuggler",
            MobKind.SmugglerLookout => "Smuggler Lookout",
            MobKind.SmugglerBruiser => "Smuggler Bruiser",
            MobKind.Bonewalker => "Bonewalker",
            MobKind.Drowned => "Drowned",
            MobKind.Mourner => "Mourner",
            MobKind.BellWarden => "Bell Warden",
            _ => "",
        };

        public static string Item(ItemId id) => id switch
        {
            ItemId.RatTail => "Rat Tail",
            ItemId.BeetleCarapace => "Beetle Carapace",
            ItemId.GlowcapDust => "Glowcap Dust",
            ItemId.MatriarchFang => "Matriarch's Fang",
            _ => "",
        };
    }
}
