using System;

namespace Sapien.Loot
{
    /// <summary>The people who send others into the undercroft. Stable order: it is stored and sent.</summary>
    public enum Giver : byte { Sexton, Boatman, Founder, Canon, Count }

    public enum TaskKind : byte
    {
        /// <summary>A thing that lies in a room, for this player alone. Lost on death; counts once carried out.</summary>
        Find,
        /// <summary>Something to do at a spot in a room, holding E. Counts at once.</summary>
        Place,
        /// <summary>Set foot in a room, behind a locked door too, whoever had the key. Counts at once.</summary>
        Reach,
        /// <summary>Creatures killed, anywhere or in one room. Everyone who helped gets the credit.</summary>
        Kill,
        KillGuardian,
        /// <summary>Containers looked through to the bottom, anywhere or in one room.</summary>
        Search,
        StartWinch,
        /// <summary>Relics carried out, at least as rare as <see cref="TaskGoal.Least"/>.</summary>
        BringOut,
        /// <summary>Get out alive from a run that was one (<see cref="TaskRules.RealRun"/>), by any exit or a named one.</summary>
        Survive,
    }

    /// <summary>One line of a task.</summary>
    public sealed class TaskGoal
    {
        public TaskKind Kind;
        public string Text;
        /// <summary>Name of a room of the plan, or null for anywhere. For Survive: name of an exit, or null.</summary>
        public string Where;
        public int Count = 1;
        public Rarity Least;

        /// <summary>Has a spot of its own in the room, seen only by those who need it.</summary>
        public bool HasSpot => Kind is TaskKind.Find or TaskKind.Place;
        /// <summary>Counts only when the player gets out; until then it can be lost.</summary>
        public bool AtExit => Kind is TaskKind.Find or TaskKind.BringOut or TaskKind.Survive;
    }

    public sealed class TaskDef
    {
        /// <summary>1 to 31, stable: it is a place in saved and sent logs.</summary>
        public int Id;
        public Giver Giver;
        public string Title, Offer, Thanks;
        /// <summary>Tasks done for the giver before this one is offered.</summary>
        public int Standing;
        /// <summary>Everything in a single run: leaving or dying before it is all done starts it over.</summary>
        public bool OneRun;
        /// <summary>Offered only once every other task is done.</summary>
        public bool Last;
        public TaskGoal[] Goals;
        public int Marks, Rank;
        public (ushort def, Rarity rarity, int count)[] Gifts = Array.Empty<(ushort, Rarity, int)>();
        /// <summary>A look that is learned for good (<see cref="LookCatalog"/>), 0 = none. It takes no room.</summary>
        public byte Look;
    }

    /// <summary>
    /// The undercroft's own line of tasks. They hang on rooms by name, never on positions, so the plan can grow
    /// under them; Tests/LootCore checks every name against it. A giver opens several at once, by standing, so a
    /// hard one never blocks the rest. Rewards are raid money, rank and raid kit: main gear is never needed here
    /// and never earned here.
    ///
    /// The story: the smugglers' store is in use again. Bones of the bishops are sold as relics, somebody opens
    /// the drains from inside, and all of it leads to what the sea took with the first church.
    /// </summary>
    public static class TaskCatalog
    {
        public const int Most = 32, MostGoals = 4;

        public static string NameOf(Giver g) => g switch
        {
            Giver.Sexton => "Sexton Maude Harrow",
            Giver.Boatman => "Tallow Wick",
            Giver.Founder => "Master Orrin Vail",
            _ => "Canon Ilse Marrow",
        };

        public static string TradeOf(Giver g) => g switch
        {
            Giver.Sexton => "Buries the dead, and patches up those who are not",
            Giver.Boatman => "Boats, packs, and things put by for a rainy day",
            Giver.Founder => "Bell founder. Mends arms when there are no bells",
            _ => "Keeps the cathedral's books, and its secrets",
        };

        static TaskGoal Find(string where, string text) => new TaskGoal { Kind = TaskKind.Find, Where = where, Text = text };
        static TaskGoal Place(string where, string text) => new TaskGoal { Kind = TaskKind.Place, Where = where, Text = text };
        static TaskGoal Reach(string where, string text) => new TaskGoal { Kind = TaskKind.Reach, Where = where, Text = text };
        static TaskGoal Kill(int n, string text, string where = null) => new TaskGoal { Kind = TaskKind.Kill, Where = where, Count = n, Text = text };
        static TaskGoal Guardian(string text) => new TaskGoal { Kind = TaskKind.KillGuardian, Text = text };
        static TaskGoal Search(int n, string text, string where = null) => new TaskGoal { Kind = TaskKind.Search, Where = where, Count = n, Text = text };
        static TaskGoal BringOut(int n, Rarity least, string text) => new TaskGoal { Kind = TaskKind.BringOut, Count = n, Least = least, Text = text };
        static TaskGoal Survive(int n, string text, string exit = null) => new TaskGoal { Kind = TaskKind.Survive, Where = exit, Count = n, Text = text };

        public static readonly TaskDef[] All =
        {
            // ---------------------------------------------------------------- the sexton: the dead, and who disturbs them
            new TaskDef
            {
                Id = 1, Giver = Giver.Sexton, Title = "First Rounds",
                Offer = "You want to go under? Then do it properly. Walk the charnel, look through whatever is not nailed down, and come back on your own feet. Most manage two of the three.",
                Thanks = "On your own feet. Good. Take these, you will want them next time.",
                Goals = new[] { Reach("Charnel", "Walk through the charnel"), Search(3, "Search containers"), Survive(1, "Get out alive") },
                Marks = 120, Rank = 20, Gifts = new[] { (ItemCatalog.Bandage, Rarity.Common, 2) },
            },
            new TaskDef
            {
                Id = 2, Giver = Giver.Sexton, Title = "Names of the Nameless",
                Offer = "My mother kept a register of the pauper's pit. Every soul in it, by the clothes they came in. She left it down there with them. I would like it back.",
                Thanks = "Her hand. Look, she even drew the buttons.",
                Goals = new[] { Find("Pauper's pit", "Find the register of the pit") },
                Marks = 160, Rank = 25, Gifts = new[] { (ItemCatalog.Salve, Rarity.Uncommon, 1) },
            },
            new TaskDef
            {
                Id = 3, Giver = Giver.Sexton, Title = "Lamps for the Dead",
                Offer = "Three places have gone dark that never should. Leave a lit lamp in each. The dead do not mind, but whatever walks there does.",
                Thanks = "I slept last night. First time since harvest.",
                Goals = new[] { Place("Catacomb", "Leave a lamp in the catacomb"), Place("Plague crypt", "Leave a lamp in the plague crypt"), Place("First dead", "Leave a lamp among the first dead") },
                Marks = 260, Rank = 35, Gifts = new[] { (ItemCatalog.SurgeonsRoll, Rarity.Rare, 1) },
                Standing = 2,
            },
            new TaskDef
            {
                Id = 4, Giver = Giver.Sexton, Title = "Barred from Outside",
                Offer = "They barred the plague ward from the outside and wrote that everyone in it had died. The ward book will say how many were still being fed. The physician kept his own copy of nothing, but he kept a cabinet.",
                Thanks = "Eleven. They fed eleven of them for a month, and then stopped.",
                Goals = new[] { Find("Plague ward", "Find the ward book"), Reach("Physician's cabinet", "Get into the physician's cabinet") },
                Marks = 420, Rank = 45, Gifts = new[] { (ItemCatalog.PhysicsChest, Rarity.Epic, 1) },
                Standing = 2,
            },
            new TaskDef
            {
                Id = 5, Giver = Giver.Sexton, Title = "Lay Them Down",
                Offer = "Something down there is wearing what I buried. Put fifteen of them down in one night, and come out to tell me it is quiet.",
                Thanks = "Quiet, then. For now. You have a sexton's stomach.",
                Goals = new[] { Kill(15, "Put creatures down"), Survive(1, "Get out alive") },
                Marks = 520, Rank = 60, Gifts = new[] { (ItemCatalog.NumbingDraught, Rarity.Rare, 2), (ItemCatalog.SurgeonsRoll, Rarity.Rare, 1) },
                Standing = 4, OneRun = true,
            },

            // ---------------------------------------------------------------- the boatman: who uses the store
            new TaskDef
            {
                Id = 6, Giver = Giver.Boatman, Title = "Know Your Doors",
                Offer = "Any fool can get in. I carry people who can get out. See the quay, see the coffin lift, and I will know you are worth waiting for.",
                Thanks = "So you can find a door. That puts you ahead of most of my old customers.",
                Goals = new[] { Reach("Quay", "See the quay"), Reach("Coffin lift", "See the coffin lift") },
                Marks = 140, Rank = 20, Gifts = new[] { (ItemCatalog.FieldPack, Rarity.Common, 1) },
            },
            new TaskDef
            {
                Id = 7, Giver = Giver.Boatman, Title = "Somebody Else's Rope",
                Offer = "There is new rope down there. Not mine. Bring me an end of it from the ropewalk and I will tell you whose hands twisted it.",
                Thanks = "Left-handed lay. Only one yard twists it so, and that yard burned down.",
                Goals = new[] { Find("Ropewalk", "Find an end of the new rope"), Search(2, "Search the rope store", "Rope store") },
                Marks = 200, Rank = 25,
            },
            new TaskDef
            {
                Id = 8, Giver = Giver.Boatman, Title = "The Store Is in Use",
                Offer = "My father ran the smugglers' store. It has been shut for twenty years, so tell me why the hinges are oiled. Get inside. Then chalk my mark on the boat shed, so they know that I know.",
                Thanks = "Fresh barrels. Then it is not ghosts. I would have preferred ghosts.",
                Goals = new[] { Reach("Smugglers' store", "Get into the smugglers' store"), Place("Boat shed", "Chalk the mark in the boat shed") },
                Marks = 450, Rank = 45, Gifts = new[] { (ItemCatalog.FieldPack, Rarity.Uncommon, 1) },
                Standing = 2,
            },
            new TaskDef
            {
                Id = 9, Giver = Giver.Boatman, Title = "Water Finds a Way",
                Offer = "The tide comes in faster every month. Somebody opens the gates from inside. Wedge the sluice, wedge the pump, and leave before you learn whether it worked.",
                Thanks = "Two hands lower at the quay. You may have saved my boat.",
                Goals = new[] { Place("Sluice hall", "Wedge the sluice gate"), Place("Pump house", "Wedge the pump"), Survive(1, "Get out alive") },
                Marks = 480, Rank = 50, Gifts = new[] { (ItemCatalog.NumbingDraught, Rarity.Rare, 1) },
                Standing = 2, OneRun = true,
            },
            new TaskDef
            {
                Id = 10, Giver = Giver.Boatman, Title = "Paid Passage",
                Offer = "One of theirs drowned in the eel ponds with his purse on him, and a tally in it. Fetch it and leave on my boat. I want to see who watches us go.",
                Thanks = "A bishop's ring, sold by weight. They are selling the bishops.",
                Goals = new[] { Find("Eel ponds", "Find the drowned man's tally"), Survive(1, "Leave on the night boat", "Night boat") },
                Marks = 650, Rank = 60, Gifts = new[] { (ItemCatalog.FieldPack, Rarity.Rare, 1) },
                Standing = 4, OneRun = true,
            },

            // ---------------------------------------------------------------- the founder: his trade, and the bell never lifted
            new TaskDef
            {
                Id = 11, Giver = Giver.Founder, Title = "Cold Hearths",
                Offer = "I learned my trade in that foundry. Go and look at it, and at the kiln, and tell me what is left. Thin out whatever has moved in.",
                Thanks = "Still standing. They built hearths to last, I will say that.",
                Goals = new[] { Reach("Foundry", "See the foundry"), Reach("Kiln", "See the kiln"), Kill(4, "Clear out creatures") },
                Marks = 160, Rank = 25, Gifts = new[] { (ItemCatalog.ArmourId(ArmourSet.Bone, GearSlot.Head), Rarity.Uncommon, 1) },
            },
            new TaskDef
            {
                Id = 12, Giver = Giver.Founder, Title = "Turn the Wheel",
                Offer = "The winch wants running or it seizes. Start it. Half the undercroft will hear you, so think about where you will be standing afterwards.",
                Thanks = "I heard it from up here. So did everybody.",
                Goals = new[] { new TaskGoal { Kind = TaskKind.StartWinch, Text = "Start the winch" } },
                Marks = 200, Rank = 30,
            },
            new TaskDef
            {
                Id = 13, Giver = Giver.Founder, Title = "Clear Glass",
                Offer = "There is a gather of clear glass in the glassworks, down in the sunken street. Nobody has made it since. Bring it whole. If you fall on it, that is two things broken.",
                Thanks = "Look through that. No green in it at all.",
                Goals = new[] { Reach("Sunken street", "Find the sunken street"), Find("Glassworks", "Find the clear glass") },
                Marks = 420, Rank = 45, Gifts = new[] { (ItemCatalog.ArmourId(ArmourSet.Geode, GearSlot.Chest), Rarity.Rare, 1) },
                Standing = 2,
            },
            new TaskDef
            {
                Id = 14, Giver = Giver.Founder, Title = "The Master's Pattern",
                Offer = "Old Teague cast nine bells and wrote down eight. The ninth pattern is in his office, behind his door. He never trusted anybody, me least of all.",
                Thanks = "He wrote my name on it. The miserable old man wrote my name on it.",
                Goals = new[] { Reach("Master's office", "Get into the master's office"), Find("Master's office", "Find the ninth pattern") },
                Marks = 520, Rank = 50, Gifts = new[] { (ItemCatalog.ArmourId(ArmourSet.Geode, GearSlot.Head), Rarity.Rare, 1) },
                Standing = 2,
            },
            new TaskDef
            {
                Id = 15, Giver = Giver.Founder, Title = "The Bell Never Lifted",
                Offer = "The ninth bell is still in its pit. Fix a cradle to it. And there is a big one down there that sleeps wherever it likes: a bell calls to it. End that first or second, I do not mind which.",
                Thanks = "Then she can come up. Not this year. But she can come up.",
                Goals = new[] { Place("Bell pits", "Fix the cradle in the bell pits"), Guardian("Kill the guardian") },
                Marks = 800, Rank = 80, Gifts = new[] { (ItemCatalog.ArmourId(ArmourSet.Paladin, GearSlot.Chest), Rarity.Epic, 1) },
                Standing = 4,
            },

            // ---------------------------------------------------------------- the canon: relics, and what the sea took
            new TaskDef
            {
                Id = 16, Giver = Giver.Canon, Title = "An Honest Finder",
                Offer = "People bring me relics. Most were made last week. Carry out three of your own finding and I will know that you can tell the difference, or at least that you can carry.",
                Thanks = "Two of these are real. That is a better share than the bishop managed.",
                Goals = new[] { BringOut(3, Rarity.Common, "Carry out relics") },
                Marks = 160, Rank = 25,
            },
            new TaskDef
            {
                Id = 17, Giver = Giver.Canon, Title = "Overdue",
                Offer = "The library lent a book to the refectory in the year of the great frost. For reading aloud at supper. It has not been returned.",
                Thanks = "Gravy. Three hundred years, and there is gravy on it.",
                Goals = new[] { Find("Refectory", "Find the borrowed book"), Reach("Library", "See where it belongs") },
                Marks = 200, Rank = 25, Gifts = new[] { (ItemCatalog.Bandage, Rarity.Common, 2) },
            },
            new TaskDef
            {
                Id = 18, Giver = Giver.Canon, Title = "The Bishops Are Missing",
                Offer = "I am told that a finger of Bishop Aldous was sold at the fish market. Look into the tombs. Take the seal from the chapter house so that I can prove who signed for it. And bring me something of real worth, before they sell that too.",
                Thanks = "The seal is ours. The signature is mine. I did not write it.",
                Goals = new[] { Search(2, "Look into the bishops' tombs", "Bishops"), Find("Chapter house", "Find the chapter seal"), BringOut(1, Rarity.Rare, "Carry out a rare relic") },
                Marks = 480, Rank = 50, Gifts = new[] { (ItemCatalog.SurgeonsRoll, Rarity.Rare, 1) },
                Standing = 2,
            },
            new TaskDef
            {
                Id = 19, Giver = Giver.Canon, Title = "Older Than Any Saint",
                Offer = "Under the street there is a temple, and under the founder there is a door that no plan shows. Copy the writing in the temple. Then go and stand in the founder's crypt, and tell me whether you felt watched.",
                Thanks = "The same hand in both places. Then the founder did not build it. The founder found it.",
                Goals = new[] { Place("Temple", "Copy the writing in the temple"), Reach("Founder's crypt", "Stand in the founder's crypt") },
                Marks = 520, Rank = 55, Gifts = new[] { (ItemCatalog.NumbingDraught, Rarity.Rare, 2) },
                Standing = 2,
            },
            new TaskDef
            {
                Id = 20, Giver = Giver.Canon, Title = "What the Sea Took",
                Offer = "The first church drowned with its altar book inside. Everything they have sold came out of that book: it lists what lies where. Bring it out of the drowned chapel, and bring it out in one night, because they will know by morning.",
                Thanks = "Here. A list of graves, in the order they were opened. The last line has no name, only a mark. Our mark.",
                Goals = new[] { Find("Drowned chapel", "Find the altar book"), Survive(1, "Get out with it") },
                Marks = 800, Rank = 80, Gifts = new[] { (ItemCatalog.PhysicsChest, Rarity.Epic, 1) },
                Standing = 4, OneRun = true,
            },
            new TaskDef
            {
                Id = 21, Giver = Giver.Canon, Title = "The Last Line",
                Offer = "The last grave on the list is under the arena. It is empty, and it is the right size for you. Go anyway. Kill what guards it, read the stone, come back. All four of us have put something in the pot.",
                Thanks = "So the stone has all four of our names on it. Then somebody expected us to send you. We should talk, but not here.",
                Goals = new[] { Guardian("Kill the guardian"), Place("Arena", "Read the stone in the arena"), Survive(1, "Get out alive") },
                Marks = 1500, Rank = 200, Gifts = new[] { (ItemCatalog.ArmourId(ArmourSet.Dragonscale, GearSlot.Chest), Rarity.Legendary, 1) }, Look = LookCatalog.LastLantern,
                Last = true, OneRun = true,
            },
        };

        static readonly TaskDef[] ById = Index();

        static TaskDef[] Index()
        {
            var t = new TaskDef[Most];
            foreach (var d in All)
            {
                if (d.Id <= 0 || d.Id >= Most || t[d.Id] != null) throw new InvalidOperationException($"task id {d.Id} used twice or out of range");
                if (d.Goals.Length > MostGoals) throw new InvalidOperationException($"task {d.Id} has too many goals");
                t[d.Id] = d;
            }
            return t;
        }

        public static TaskDef Get(int id) => (uint)id < Most ? ById[id] : null;

        /// <summary>One number for a line of a task: the index of its spot in the scene.</summary>
        public static int Spot(int task, int goal) => task * MostGoals + goal;
        public static bool FromSpot(int spot, out TaskDef task, out int goal)
        {
            goal = spot % MostGoals;
            task = spot < 0 ? null : Get(spot / MostGoals);
            return task != null && goal < task.Goals.Length;
        }
    }
}
