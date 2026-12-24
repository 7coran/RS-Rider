using Sapien.Player;
using System.Collections.Generic;

namespace Sapien.Sound
{
    /// <summary>What the player can turn up and down on its own (settings, SOUND).</summary>
    public enum SoundGroup : byte { Combat, Movement, Voices, World, Interface, Count }

    /// <summary>How one sound behaves. The sheet below is the whole mix: files are all made equally loud for their kind.</summary>
    public readonly struct SoundSpec
    {
        public readonly SoundGroup Group;
        /// <summary>0 to 1, before distance.</summary>
        public readonly float Loud;
        /// <summary>Full loudness within this many metres, nothing beyond <see cref="Heard"/>.</summary>
        public readonly float Near, Heard;
        /// <summary>Each time a little higher or lower, so that takes never sound the same.</summary>
        public readonly float Detune;
        /// <summary>Who keeps a voice when there are too many: higher stays.</summary>
        public readonly byte Weight;
        /// <summary>At most this many of the same at once.</summary>
        public readonly byte Most;

        public SoundSpec(SoundGroup group, float loud, float near, float heard, float detune, byte weight, byte most)
        {
            Group = group; Loud = loud; Near = near; Heard = heard; Detune = detune; Weight = weight; Most = most;
        }
    }

    /// <summary>Every sound of the game by the name of its file (content/sound; every name without its take).</summary>
    public static class SoundSheet
    {
        static readonly Dictionary<string, SoundSpec> Sheet = Build();

        public static IEnumerable<string> Names => Sheet.Keys;

        /// <summary>Only heard in the city, and only loaded there (sound/city).</summary>
        public static readonly string[] City =
        {
            "BellHour", "BellGreat", "BellQuarter", "BellParish", "Anvil", "Mallet", "Blades", "DropHammer", "Sawing", "Horse", "Shutter", "Pigeons",
            "Cart", "Oar", "Cheer", "Sheep", "Hen", "Goose", "Pig", "Rooster", "Gull", "Crow", "Owl", "Dog", "Gust", "FrightWoman", "FrightMan",
            "AirTown", "AirPeople", "AirNight", "AirHarbour", "AirGarden", "AirHigh", "River", "Forge", "Foundry", "Tavern", "Market", "Looms", "MillWheel", "Choir", "Moored", "Nave", "Weir",
        };

        /// <summary>Wings and feet of the races (sound/races); their voices are <see cref="RaceSounds.Voice"/>.</summary>
        public static readonly string[] Bodies = { "FootClaw", "FootPaw", "FootBone", "FootHeavy", "WingBeat", "WingFold", "Feathers" };

        /// <summary>Those who live in the undercroft (sound/creatures), loaded with it. Talk first, then shouts.</summary>
        public static readonly string[] Creatures = AllCreatures();

        static string[] AllCreatures()
        {
            var all = new List<string>();
            foreach ((string name, SoundSpec spec) in Sheet) if (name[^1] == '_') all.Add(name);
            return all.ToArray();
        }

        /// <summary>A street its people have left (sound/street), and the bell at its end.</summary>
        public static readonly string[] Street = { "AirStreet", "ShutterLoose", "Hinge", "BellParish" };

        static HashSet<string>? _late;

        /// <summary>Not loaded with the game but where it is needed: the city, and the voice of a race when one of it is met.</summary>
        public static bool Late(string name)
        {
            if (_late == null)
            {
                _late = new HashSet<string>(City);
                _late.UnionWith(Creatures);
                _late.UnionWith(RoomSounds.Names);
                _late.UnionWith(Street);
                for (int r = 1; r < (int)PlayRace.Count; r++)
                    for (int s = 0; s < 2; s++) _late.UnionWith(RaceSounds.Voice((PlayRace)r, s == 1));
            }
            return _late.Contains(name);
        }

        public static bool TryGet(string name, out SoundSpec spec) => Sheet.TryGetValue(name, out spec);

        /// <summary>A name that is not in the sheet still sounds, in the middle of everything.</summary>
        public static SoundSpec Get(string name) =>
            Sheet.TryGetValue(name, out SoundSpec s) ? s : new SoundSpec(SoundGroup.Combat, 0.6f, 3f, 40f, 0.03f, 40, 4);

        static Dictionary<string, SoundSpec> Build()
        {
            var all = new Dictionary<string, SoundSpec>(288);
            void Add(SoundGroup g, float loud, float near, float heard, float detune, byte weight, byte most, params string[] names)
            {
                foreach (string n in names) all.Add(n, new SoundSpec(g, loud, near, heard, detune, weight, most));
            }

            // Guns: heard furthest, and never dropped for anything smaller.
            Add(SoundGroup.Combat, 0.95f, 5f, 140f, 0.03f, 90, 6, "RifleShot", "PistolShot", "PrizeShot");
            Add(SoundGroup.Combat, 0.90f, 12f, 260f, 0.04f, 70, 5, "RifleFar", "PistolFar", "PrizeFar");
            Add(SoundGroup.Combat, 0.55f, 4f, 60f, 0.03f, 80, 2, "RifleTail", "PistolTail", "RifleTailIn", "PistolTailIn", "PrizeTail", "PrizeTailIn");
            // Houses on both sides: what each front gives back, and what then runs down the street.
            Add(SoundGroup.Combat, 0.60f, 4f, 60f, 0.02f, 79, 2, "RifleTailStreet", "PrizeTailStreet");
            Add(SoundGroup.Combat, 0.42f, 7f, 180f, 0.03f, 58, 8, "RifleSlap", "PrizeSlap");
            Add(SoundGroup.Combat, 0.80f, 1.5f, 14f, 0.02f, 75, 3, "MagOut", "MagIn", "MagTap", "BoltBack", "BoltHome", "PistolMagOut", "PistolMagIn", "SlideHome", "Draw", "Dry", "LowClick", "Cloth", "PistolDraw", "BowTake", "GrenadePin");
            Add(SoundGroup.Combat, 0.90f, 1.5f, 18f, 0.015f, 76, 2, "PrizeMagOut", "PrizeMagIn", "PrizeBoltBack", "PrizeBoltHome");
            // Notes of one bell: never detuned.
            Add(SoundGroup.Combat, 0.70f, 6f, 60f, 0f, 77, 4, "PrizeStick");
            Add(SoundGroup.Combat, 1.00f, 10f, 180f, 0f, 94, 2, "PrizeToll");
            Add(SoundGroup.Combat, 0.60f, 1f, 8f, 0.04f, 60, 2, "GripSet");
            Add(SoundGroup.Combat, 0.35f, 1f, 12f, 0.08f, 10, 3, "Shell");
            Add(SoundGroup.Combat, 0.85f, 3f, 55f, 0.04f, 70, 5, "BowShot");
            Add(SoundGroup.Combat, 0.50f, 1f, 10f, 0.04f, 60, 2, "BowDraw", "ArrowNock");
            Add(SoundGroup.Combat, 0.70f, 2f, 35f, 0.06f, 45, 5, "ArrowHit");
            // What the player is told about their own hits cuts through everything.
            Add(SoundGroup.Combat, 0.75f, 5f, 50f, 0.03f, 100, 3, "Hit", "HitWeak");
            Add(SoundGroup.Combat, 0.90f, 5f, 50f, 0f, 100, 2, "Kill");
            Add(SoundGroup.Combat, 0.60f, 2f, 40f, 0.06f, 41, 6, "BulletFlesh");
            Add(SoundGroup.Combat, 0.85f, 3.5f, 55f, 0.06f, 40, 6, "BulletStone", "BulletDirt", "BulletWood", "BulletMetal", "BulletCloth");
            Add(SoundGroup.Combat, 0.70f, 3f, 55f, 0.05f, 48, 4, "BulletPlate");
            Add(SoundGroup.Combat, 0.45f, 4f, 60f, 0.10f, 32, 2, "Ricochet");
            Add(SoundGroup.Combat, 0.85f, 1f, 2f, 0.05f, 96, 2, "Struck");
            Add(SoundGroup.Combat, 0.80f, 2f, 12f, 0.08f, 65, 2, "Flyby");
            // Blades and fists
            Add(SoundGroup.Combat, 0.65f, 2f, 26f, 0.05f, 55, 5, "Swing", "Stab");
            Add(SoundGroup.Combat, 0.80f, 2.5f, 34f, 0.05f, 60, 4, "SwingBig");
            Add(SoundGroup.Combat, 0.80f, 2.5f, 36f, 0.05f, 62, 5, "HitFlesh", "HitBlade", "HitBone", "HitStone");
            Add(SoundGroup.Combat, 0.75f, 3f, 48f, 0.05f, 62, 4, "HitMetal");
            Add(SoundGroup.Combat, 0.40f, 1.5f, 18f, 0.04f, 40, 2, "BladeDraw");
            // Magic
            Add(SoundGroup.Combat, 0.60f, 3f, 40f, 0.05f, 55, 4, "SpellCast");
            Add(SoundGroup.Combat, 0.80f, 3f, 60f, 0.05f, 65, 6, "SpellShot", "SpellHit");
            Add(SoundGroup.Combat, 0.95f, 6f, 110f, 0.04f, 85, 3, "SpellBig");
            Add(SoundGroup.Combat, 0.65f, 3f, 32f, 0.04f, 60, 3, "Blink", "Heal", "Rope", "Smoke");
            Add(SoundGroup.Combat, 0.45f, 3f, 34f, 0f, 60, 2, "SpellBeam");
            // The gunner's throws, plates and barrels
            Add(SoundGroup.Combat, 1.00f, 9f, 180f, 0.05f, 95, 4, "Blast");
            Add(SoundGroup.Combat, 0.95f, 7f, 120f, 0.04f, 92, 3, "Concussion", "Pierce");
            Add(SoundGroup.Combat, 0.65f, 2f, 30f, 0.06f, 60, 4, "GrenadeBounce", "KegLand", "PlateDown", "PlateHit");
            // Bodies
            Add(SoundGroup.Movement, 0.45f, 1.5f, 14f, 0.06f, 30, 3, "Jump", "AirJump", "WallRun");
            Add(SoundGroup.Movement, 0.60f, 2f, 24f, 0.06f, 45, 3, "Land", "WallKick", "Slide", "SlideLong", "Roll");
            Add(SoundGroup.Movement, 0.85f, 2.5f, 34f, 0.05f, 58, 3, "LandHard");
            Add(SoundGroup.Movement, 0.60f, 2f, 22f, 0.05f, 48, 3, "Dash");
            Add(SoundGroup.Movement, 0.70f, 2f, 26f, 0.07f, 50, 8, "StepStone", "StepWood", "StepGravel", "StepGrass", "StepSand", "StepMud", "StepSnow", "StepMetal", "StepCobble");
            Add(SoundGroup.Movement, 0.40f, 1.5f, 16f, 0.08f, 26, 3, "Gear");
            Add(SoundGroup.Movement, 0.75f, 2f, 40f, 0.07f, 52, 8, "StepWater", "StepBones");
            Add(SoundGroup.Movement, 0.75f, 2.5f, 34f, 0.06f, 54, 3, "LandStone", "LandWood", "LandGravel", "LandGrass", "LandSand", "LandMud", "LandSnow", "LandMetal", "LandCobble");
            Add(SoundGroup.Movement, 0.80f, 2.5f, 50f, 0.06f, 55, 3, "LandWater", "LandBones");
            // What races add. A voice carries as far as a blow does, whoever it is.
            Add(SoundGroup.Movement, 0.35f, 1f, 12f, 0.08f, 28, 4, "FootClaw", "FootPaw", "FootBone", "FootHeavy");
            Add(SoundGroup.Movement, 0.65f, 2.5f, 26f, 0.05f, 47, 3, "WingBeat");
            Add(SoundGroup.Movement, 0.40f, 1.5f, 14f, 0.06f, 32, 2, "WingFold", "Feathers");
            for (int r = 1; r < (int)PlayRace.Count; r++)
                for (int w = 0; w < 2; w++)
                {
                    string[] v = RaceSounds.Voice((PlayRace)r, w == 1);
                    Add(SoundGroup.Voices, 0.45f, 2f, 16f, 0.05f, 44, 2, v[0]);
                    Add(SoundGroup.Voices, 0.70f, 2.5f, 36f, 0.04f, 64, 2, v[1]);
                    Add(SoundGroup.Voices, 0.85f, 3f, 45f, 0.03f, 78, 2, v[2]);
                }
            // The city's single sounds. A bell is heard over half the town.
            Add(SoundGroup.World, 0.70f, 60f, 900f, 0f, 28, 6, "BellHour", "BellGreat");
            Add(SoundGroup.World, 0.60f, 40f, 600f, 0f, 24, 6, "BellQuarter", "BellParish");
            Add(SoundGroup.World, 0.60f, 4f, 90f, 0.05f, 20, 3, "Anvil", "Mallet", "Blades");
            Add(SoundGroup.World, 0.80f, 12f, 160f, 0.05f, 24, 2, "DropHammer");
            Add(SoundGroup.World, 0.50f, 3f, 50f, 0.05f, 16, 2, "Sawing", "Horse", "Shutter", "Pigeons");
            Add(SoundGroup.World, 0.85f, 4f, 55f, 0.07f, 17, 3, "Sheep", "Goose");
            Add(SoundGroup.World, 0.75f, 3.5f, 45f, 0.07f, 17, 3, "Hen", "Pig");
            Add(SoundGroup.World, 0.55f, 3f, 45f, 0.06f, 15, 3, "Oar");
            Add(SoundGroup.World, 0.55f, 8f, 90f, 0.04f, 18, 2, "Cart", "Cheer");
            Add(SoundGroup.World, 0.50f, 10f, 130f, 0.06f, 14, 3, "Gull", "Crow", "Owl", "Dog", "Rooster");
            Add(SoundGroup.World, 0.40f, 8f, 40f, 0.08f, 12, 2, "Gust");
            // Its people when a fight breaks out. They never drown what decides it.
            Add(SoundGroup.Voices, 0.55f, 3f, 45f, 0.05f, 26, 4, "FrightWoman", "FrightMan");
            // The undercroft: what a room sounds of (loops, flat), single drops and creaks in it, and what gives a runner away.
            foreach (string bed in RoomSounds.Names) if (bed.StartsWith("Room", StringComparison.Ordinal) && !all.ContainsKey(bed)) Add(SoundGroup.World, 0.30f, 1f, 1f, 0f, 60, 1, bed);
            Add(SoundGroup.World, 0.75f, 1f, 1f, 0f, 60, 1, "Tide");
            Add(SoundGroup.World, 0.35f, 4f, 30f, 0.06f, 10, 2, "OneDrop", "OneCreak", "OneEmber", "OnePage");
            Add(SoundGroup.World, 0.80f, 4f, 60f, 0.04f, 62, 2, "Bats", "Chains", "Bones", "Gate");
            Add(SoundGroup.World, 0.70f, 6f, 130f, 0f, 62, 1, "Winch"); // whoever starts it tells half the dungeon
            Add(SoundGroup.World, 0.80f, 3f, 22f, 0.04f, 50, 3, "LampOut", "LampLit");
            Add(SoundGroup.World, 0.85f, 25f, 400f, 0f, 70, 2, "Toll", "LiftBell");
            // Who lives there. Talk is for the room it is said in, a shout for the next one too; what blows start with is as loud as a player's.
            foreach (string who in new[] { "Low_", "Dry_", "Old_", "Big_" })
            {
                foreach (string line in new[] { "Mutter_", "Chat_", "WhatWasThat_", "LostThem_", "AllClear_" }) Add(SoundGroup.Voices, 0.60f, 2.5f, 20f, 0f, 46, 2, who + line);
                foreach (string line in new[] { "Contact_", "Flanking_", "Help_", "ManDown_", "Hurt_", "Flask_", "Pinned_" }) Add(SoundGroup.Voices, 0.70f, 2.5f, 48f, 0f, 74, 2, who + line);
            }
            Add(SoundGroup.Voices, 0.80f, 2.5f, 60f, 0.04f, 72, 2, "Smuggler_Whistle_");
            // The blow to get away from: heard behind one's back, over the guns.
            Add(SoundGroup.Voices, 1.00f, 5f, 42f, 0.02f, 93, 2, "SmugglerBruiser_Wind_");
            Add(SoundGroup.Voices, 1.00f, 4f, 42f, 0.03f, 84, 2, "SmugglerBruiser_Swing_");
            Add(SoundGroup.Voices, 1.00f, 5f, 42f, 0.03f, 93, 2, "SmugglerBruiser_Drag_");
            Add(SoundGroup.Voices, 1.00f, 5f, 60f, 0.03f, 90, 2, "SmugglerBruiser_Slam_");
            Add(SoundGroup.Voices, 0.80f, 2.5f, 45f, 0.06f, 76, 4, "Smuggler_Shot_");
            Add(SoundGroup.Voices, 0.80f, 2.5f, 24f, 0.06f, 66, 4, "Any_Fall_", "Smuggler_Swing_", "Bonewalker_Swing_", "Bonewalker_Rise_", "Drowned_Swing_", "Drowned_Rise_");
            Add(SoundGroup.Voices, 0.80f, 2.5f, 38f, 0.06f, 72, 2, "Mourner_Swing_", "BellWarden_Swing_");
            Add(SoundGroup.Voices, 0.56f, 2.5f, 26f, 0.06f, 40, 2, "Drowned_Idle_", "Mourner_Idle_", "BellWarden_Idle_");
            Add(SoundGroup.Voices, 1.00f, 4f, 85f, 0.02f, 80, 2, "BellWarden_Slam_", "BellWarden_Toll_");
            // A street with nobody in it.
            Add(SoundGroup.World, 0.45f, 1f, 1f, 0f, 60, 1, "AirStreet");
            Add(SoundGroup.World, 0.50f, 5f, 60f, 0.06f, 13, 2, "ShutterLoose", "Hinge");
            // The interface
            Add(SoundGroup.Interface, 0.60f, 1f, 1f, 0.02f, 70, 2, "Break", "Close", "Found", "Open", "Pick", "Place", "Rare", "Refused", "Tick", "Upgrade", "Wear");
            // Its loops. CitySounds decides how loud each is where the listener stands.
            Add(SoundGroup.World, 1f, 1f, 1f, 0f, 60, 1, "AirTown", "AirPeople", "AirNight", "AirHarbour", "AirGarden", "AirHigh", "River");
            Add(SoundGroup.World, 1f, 1f, 1f, 0f, 60, 1, "Forge", "Foundry", "Tavern", "Market", "Looms", "MillWheel", "Choir", "Moored", "Nave", "Weir");
            // Things that break
            Add(SoundGroup.World, 0.85f, 3f, 45f, 0.07f, 55, 4, "BreakWood", "BreakClay", "BreakStone");
            // RS Rider's places (Content/sound/places, Content/world/*.sounds): single sounds, how far they carry from the saddle. Their loops need no line but one: the file says it all.
            Add(SoundGroup.World, 1f, 1f, 1f, 0f, 60, 1, "AirWaste", "AirUnease", "AirWood", "AirDawn", "Fountain", "Lapping", "Frogs", "Crickets", "LavaFlow", "LavaBubble", "Kitchen", "Campfire", "Hall", "Mead", "Murmur", "Creaks", "Mill", "Temple", "Stones");
            Add(SoundGroup.World, 0.80f, 40f, 200f, 0.03f, 15, 2, "Wolf", "ThunderFar");
            Add(SoundGroup.World, 1f, 60f, 400f, 0.03f, 40, 2, "Thunder");
            Add(SoundGroup.World, 0.80f, 20f, 95f, 0.04f, 15, 2, "Growl");
            Add(SoundGroup.World, 0.70f, 6f, 60f, 0.05f, 16, 2, "Ghost", "Bear", "Drums", "HandBell", "Pickaxe", "Cheers", "Flag", "SailSnap");
            Add(SoundGroup.World, 0.65f, 5f, 42f, 0.06f, 15, 2, "BirdSong", "Coo", "Duck", "Snort", "RockFall", "DryCreak", "Squeal", "LaughFew", "LaughMan", "Armour");
            Add(SoundGroup.World, 0.60f, 4f, 28f, 0.07f, 13, 2, "Rat", "Sparrow", "ImpChatter", "Cough", "Sigh", "BankCoins", "Chop", "Sweep");
            // ---- RS Rider: fights, creatures and work (Content/sound/deeds, tools/deeds_sound.py). A foe stands 5 to 14 metres ahead: near enough to be heard whole.
            foreach (string who in new[] { "Rat", "Imp", "Man", "Brute", "Knight", "Mage", "Bones", "Bear", "Horse", "Dead", "Ghost", "Giant", "Demon", "Dragon", "Hound", "Toll", "Curator", "Lady", "Wind" })
            {
                Add(SoundGroup.Voices, 0.70f, 8f, 60f, 0.05f, 64, 3, who + "Talk", who + "Hurt");
                Add(SoundGroup.Voices, 0.75f, 8f, 60f, 0.03f, 84, 3, who + "Wind", who + "Fall");
            }
            Add(SoundGroup.Combat, 0.85f, 8f, 60f, 0.05f, 74, 3, "FoeBite", "FoeBlade", "FoeClub", "FoeBolt", "FoeFire", "FoeGust", "FoeHoof");
            Add(SoundGroup.Combat, 0.75f, 8f, 50f, 0.05f, 62, 4, "OnFlesh", "OnHide", "OnBone", "OnPlate", "OnStone", "OnGhost", "OnScale", "IceCracks", "ArrowStick");
            Add(SoundGroup.Combat, 0.70f, 3f, 30f, 0.05f, 58, 3, "SwordSwing", "BowPull", "BowLoose");
            foreach (string of in new[] { "Air", "Earth", "Fire", "Chaos", "Nature", "Death", "Blood", "Wrath" })
            {
                Add(SoundGroup.Combat, 0.65f, 3f, 30f, 0.03f, 57, 2, "Spell" + of + "Cast", "Spell" + of + "Fly");
                Add(SoundGroup.Combat, 0.85f, 8f, 60f, 0.04f, 66, 3, "Spell" + of + "Hit");
            }
            Add(SoundGroup.Combat, 0.85f, 3f, 30f, 0.02f, 88, 2, "GreatCleave", "GreatPin", "GreatDrain", "FinishBlow");
            Add(SoundGroup.Combat, 0.85f, 3f, 30f, 0.04f, 80, 2, "DodgeBy", "BreakFree", "ShieldRing");
            // whatever has notes is never detuned
            Add(SoundGroup.Combat, 0.75f, 3f, 30f, 0f, 78, 2, "SpiritFull", "PrayerOn", "PrayerOff", "PrayerGone", "PrayerSaves", "TeleportGo", "AlchemyTurns", "GiftOfBananas", "MetalMelts");
            Add(SoundGroup.Combat, 0.75f, 3f, 30f, 0.03f, 70, 2, "EatBite", "DrinkDown");
            Add(SoundGroup.World, 0.80f, 3f, 30f, 0.05f, 50, 3, "PickRock", "SmithHammer", "BellowsBlow", "AxeChop", "ShaveLong", "ShaveFine", "NeedlePulls", "SnipLeather", "ClayTurns", "PanStirs", "FlintStrikes", "TwigsLaid", "FloatBobs", "ReelTurns", "FishFights", "StirPot", "PestleGrinds",
                "HerbPicked", "PocketRustles", "FeetPatter", "SpadeDigs", "RakePulls", "EarthStamped", "CropPulled", "BushRustles", "TwigSnaps", "PreyChirps", "HammerNail", "SawStroke", "BeamHauled");
            Add(SoundGroup.World, 0.70f, 3f, 30f, 0f, 48, 2, "StoneAnswers", "PrayerBowl");
            Add(SoundGroup.World, 0.90f, 3f, 30f, 0.03f, 60, 2, "OreLoose", "QuenchHiss", "BarPours", "LogSplit", "TreeFalls", "BlowClean", "ArrowsTied", "CraftReady", "PanBurns", "DishDone", "FoodGoesIn", "FireCatches", "LineCast", "FishLands", "PotionCorked", "PurseTaken", "SeedsFall", "CropDropped",
                "TrapSnaps", "PreyAway", "BoardLaid", "BonesRest");
            Add(SoundGroup.World, 0.85f, 3f, 30f, 0f, 60, 2, "RunesBound", "PrayerHeard");
            Add(SoundGroup.World, 1f, 1f, 1f, 0f, 60, 1, "FurnaceRoars", "PanSizzles", "FireCrackles", "PotBubbles", "AltarHums", "WheelTurns");
            Add(SoundGroup.Interface, 0.75f, 1f, 1f, 0.03f, 68, 4, "CoinsFew", "CoinsSome", "CoinsHeap", "DropsSoft", "DropsHard", "DropsWood", "DropsGlass", "DropsBone", "DropsSeed");
            Add(SoundGroup.Interface, 0.75f, 1f, 1f, 0f, 72, 3, "PieceDone", "DropsRune", "ScrollOpens", "RiddleSolved", "CasketOpens", "FindTurnsUp", "PetFound", "LogEntry", "ErrandDone", "PageDone", "RankUp", "ContractTaken", "ContractDone", "PointsCome", "RipeNow", "Superior", "EnoughNow", "GotAway", "FellHere");
            return all;
        }
    }
}
