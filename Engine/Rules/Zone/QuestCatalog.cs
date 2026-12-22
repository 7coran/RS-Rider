using Sapien.Zone;

namespace Sapien.Quests
{
    public enum ObjectiveKind : byte
    {
        /// <summary>Kill <see cref="QuestObjective.Count"/> mobs of a kind.</summary>
        Kill = 1,
        /// <summary>Loot <see cref="QuestObjective.Count"/> of an item (dropped only while needed).</summary>
        Collect = 2,
        /// <summary>Use distinct world objects of a kind (each object counts once: lantern posts, glowcaps, the lift).</summary>
        Use = 3,
    }

    public sealed class QuestObjective
    {
        public ObjectiveKind Kind;
        /// <summary>MobKind, ItemId or InteractKind, by <see cref="Kind"/>.</summary>
        public byte Target;
        public byte Count;
        public string Label;
        /// <summary>Index of this objective's progress byte in <see cref="QuestLogState"/> (assigned by the catalog).</summary>
        public int Slot;

        public QuestObjective(ObjectiveKind kind, byte target, byte count, string label)
        {
            Kind = kind;
            Target = target;
            Count = count;
            Label = label;
        }
    }

    public sealed class QuestDef
    {
        public byte Id;
        public string Title;
        public NpcId Giver;
        public NpcId TurnIn;
        /// <summary>Quest that must be turned in first (0 = none).</summary>
        public byte Prerequisite;
        public int MinLevel = 1;
        public int Xp;
        public QuestObjective[] Objectives;
        /// <summary>What the giver says when offering the quest.</summary>
        public string Offer;
        /// <summary>What the turn-in NPC says while the objectives are unfinished.</summary>
        public string Progress;
        /// <summary>What the turn-in NPC says when the quest is handed in.</summary>
        public string Complete;
        /// <summary>One-line hint for the tracker (where to go).</summary>
        public string Hint;
    }

    /// <summary>
    /// The Lantern Deep quest chain (Docs/Zones/LANTERN_DEEP.md, "Quest chain"). Engine-free; ids 1-10 are
    /// stable (they index <see cref="QuestLogState"/>).
    /// </summary>
    public static class QuestCatalog
    {
        public const int MaxQuests = 15;
        public const int MaxSlots = 16;

        public static readonly QuestDef[] All;
        static readonly QuestDef[] ById = new QuestDef[MaxQuests + 1];

        static QuestObjective Kill(MobKind mob, int n, string label) => new(ObjectiveKind.Kill, (byte)mob, (byte)n, label);
        static QuestObjective Collect(ItemId item, int n, string label) => new(ObjectiveKind.Collect, (byte)item, (byte)n, label);
        static QuestObjective Use(InteractKind kind, int n, string label) => new(ObjectiveKind.Use, (byte)kind, (byte)n, label);

        static QuestCatalog()
        {
            All = new[]
            {
                new QuestDef
                {
                    Id = 1, Title = "Lights in the Dark", Giver = NpcId.Halvra, TurnIn = NpcId.Ysolde, Xp = 100,
                    Objectives = new QuestObjective[0],
                    Offer = "You came down the long stair on your own? Brave, or lost. Either way, Lanternfall can use you. " +
                            "The dark has been creeping back into the galleries. Speak with Ysolde by the great lantern; she knows the old lights.",
                    Progress = "Ysolde is by the great lantern, at the heart of camp.",
                    Complete = "Halvra sent you? Good. I have more lanterns than hands, and the galleries are going dark one by one.",
                    Hint = "Find Lamplighter Ysolde by the great lantern",
                },
                new QuestDef
                {
                    Id = 2, Title = "Rekindle the Galleries", Giver = NpcId.Ysolde, TurnIn = NpcId.Ysolde, Prerequisite = 1, Xp = 300,
                    Objectives = new[] { Use(InteractKind.LanternPost, 3, "Lantern posts relit") },
                    Offer = "Three lantern posts stand dark in the Rubble Galleries, west of camp. Hold your hand to each wick until it takes. " +
                            "Mind the rats; they love the dark more than we do.",
                    Progress = "The galleries are still dark. Three posts, west through the tunnels.",
                    Complete = "I can see the glow from here! The miners will sleep easier tonight.",
                    Hint = "Light the lantern posts in the Rubble Galleries (hold E)",
                },
                new QuestDef
                {
                    Id = 3, Title = "Gnawing Problem", Giver = NpcId.Dobb, TurnIn = NpcId.Dobb, Xp = 350,
                    Objectives = new[] { Kill(MobKind.GloomRat, 8, "Gloom Rats slain") },
                    Offer = "Rats. In the flour, in the rope, in my boots. Gloom Rats, from the galleries. Thin them out, would you? Eight should teach the rest manners.",
                    Progress = "Still hearing them scratch. Eight Gloom Rats, in the galleries.",
                    Complete = "Quiet at last. Here, for your trouble. Don't tell Halvra I'm generous.",
                    Hint = "Gloom Rats nest in the Rubble Galleries",
                },
                new QuestDef
                {
                    Id = 4, Title = "Shell Game", Giver = NpcId.Dobb, TurnIn = NpcId.Dobb, Prerequisite = 3, MinLevel = 2, Xp = 400,
                    Objectives = new[] { Collect(ItemId.BeetleCarapace, 5, "Beetle Carapace") },
                    Offer = "Burrow Beetle shells make the best lantern hoods there are. Five carapaces. They charge, so step aside when they lower their heads.",
                    Progress = "No shells yet? The beetles dig in the deeper halls of the galleries.",
                    Complete = "Lovely, barely cracked. Ysolde will have new hoods by morning.",
                    Hint = "Burrow Beetles roam the far pillar halls of the galleries",
                },
                new QuestDef
                {
                    Id = 5, Title = "Down the Lift", Giver = NpcId.Halvra, TurnIn = NpcId.Pell, Prerequisite = 2, MinLevel = 3, Xp = 200,
                    Objectives = new[] { Use(InteractKind.LiftTop, 1, "Ride the lift down") },
                    Offer = "You've lit the galleries and kept the camp fed. Time you saw the Stillmere. Take the rope lift at the Drop. " +
                            "Old Pell fishes from the dock below; he'll have work for steady hands.",
                    Progress = "Pell's dock is at the foot of the lift.",
                    Complete = "A visitor! Mind the boards, they're older than me. Halvra sends her best, I suppose?",
                    Hint = "Ride the rope lift at the Drop, then find Old Pell on the dock",
                },
                new QuestDef
                {
                    Id = 6, Title = "Claws at the Shore", Giver = NpcId.Pell, TurnIn = NpcId.Pell, Prerequisite = 5, MinLevel = 4, Xp = 600,
                    Objectives = new[] { Kill(MobKind.MireCrawler, 6, "Mire Crawlers slain") },
                    Offer = "Mire Crawlers. They sit under the shallows and snip at my lines, my nets, my ankles. Six of them, and I'll fish in peace. They hit twice, mind.",
                    Progress = "Still snapping at the shore. Six Mire Crawlers.",
                    Complete = "Not a ripple. You've a fisher's patience and a soldier's arm.",
                    Hint = "Mire Crawlers hide in the Stillmere shallows",
                },
                new QuestDef
                {
                    Id = 7, Title = "What the Mushrooms Know", Giver = NpcId.Pell, TurnIn = NpcId.Myco, Prerequisite = 6, MinLevel = 5, Xp = 200,
                    Objectives = new QuestObjective[0],
                    Offer = "Across the boardwalk there's a glow that isn't lantern light. Myco lives there, talks to the mushrooms. Strange sort, but kind. Go see what's troubling the grove.",
                    Progress = "Myco is at the edge of the grove, past the boardwalk.",
                    Complete = "Shh. They were whispering about you. They said you'd come.",
                    Hint = "Cross the boardwalk to Lantern Grove and find Myco",
                },
                new QuestDef
                {
                    Id = 8, Title = "Spore Silence", Giver = NpcId.Myco, TurnIn = NpcId.Myco, Prerequisite = 7, MinLevel = 5, Xp = 800,
                    Objectives = new[]
                    {
                        Kill(MobKind.SporeSprite, 6, "Spore Sprites calmed"),
                        Use(InteractKind.Glowcap, 4, "Glowcaps picked"),
                    },
                    Offer = "The sprites are sick, spitting spores at everything that moves. Calm six of them. And bring me four glowcaps; " +
                            "their light keeps the grove's dreams sweet.",
                    Progress = "The grove is still restless.",
                    Complete = "Listen... quieter already. The mushrooms say thank you. They also say: deeper. Something deeper.",
                    Hint = "Spore Sprites and glowcaps fill Lantern Grove",
                },
                new QuestDef
                {
                    Id = 9, Title = "Into the Underhollow", Giver = NpcId.Myco, TurnIn = NpcId.Halvra, Prerequisite = 8, MinLevel = 7, Xp = 1000,
                    Objectives = new[] { Kill(MobKind.DeepStalker, 5, "Deep Stalkers slain") },
                    Offer = "Below the north shore the Sunken Stair spirals down to the warrens. Stalkers hang from the ceilings there and drop on whatever passes. " +
                            "Slay five, then tell Halvra what you saw. She'll want the old gate opened.",
                    Progress = "The stalkers still haunt the warrens?",
                    Complete = "Five stalkers, and the brood beneath them. Then it's true: a Matriarch. I'll have the gate cleared.",
                    Hint = "Take the Sunken Stair down to the Stalker Warrens",
                },
                new QuestDef
                {
                    Id = 10, Title = "The Matriarch", Giver = NpcId.Halvra, TurnIn = NpcId.Halvra, Prerequisite = 9, MinLevel = 8, Xp = 2000,
                    Objectives = new[]
                    {
                        Kill(MobKind.GloomMatriarch, 1, "Gloom Matriarch slain"),
                        Collect(ItemId.MatriarchFang, 1, "Matriarch's Fang"),
                    },
                    Offer = "The gate to Brood Hollow is open. The Matriarch nests there, and every rat, beetle and stalker in the deep answers to her. " +
                            "Kill her and bring me her fang. Her broodlings come when she bleeds; don't let them swarm you.",
                    Progress = "The Matriarch still lives. Brood Hollow, beyond the warrens' gate.",
                    Complete = "Her fang. Lanternfall owes you its light. The lift up the Matriarch's shaft will always carry you home.",
                    Hint = "Brood Hollow lies past the gate at the bottom of the warrens",
                },
            };

            int slot = 0;
            foreach (var q in All)
            {
                ById[q.Id] = q;
                foreach (var o in q.Objectives) o.Slot = slot++;
            }
            SlotCount = slot;
        }

        /// <summary>Progress bytes in use (at most <see cref="MaxSlots"/>).</summary>
        public static readonly int SlotCount;

        public static QuestDef Get(int id) => id > 0 && id <= MaxQuests ? ById[id] : null;
    }
}
