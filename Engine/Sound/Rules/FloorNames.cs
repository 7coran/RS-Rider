using System;

namespace Sapien.Sound
{
    /// <summary>From the name of a thing to what it sounds like underfoot, shot at, or broken.</summary>
    public static class FloorNames
    {
        static readonly (string word, string floor)[] Words =
        {
            ("Water", "StepWater"), ("Bone", "StepBones"), ("Skull", "StepBones"), ("Snow", "StepSnow"), ("Ice", "StepSnow"),
            ("Sand", "StepSand"), ("Beach", "StepSand"), ("Mud", "StepMud"), ("Swamp", "StepMud"), ("Grass", "StepGrass"),
            ("Meadow", "StepGrass"), ("Lawn", "StepGrass"), ("Leaves", "StepGrass"), ("Moss", "StepGrass"), ("Gravel", "StepGravel"),
            ("Dirt", "StepGravel"), ("Path", "StepGravel"), ("Terrain", "StepGrass"), ("Metal", "StepMetal"), ("Iron", "StepMetal"),
            ("Grate", "StepMetal"), ("Steel", "StepMetal"), ("Wood", "StepWood"), ("Plank", "StepWood"), ("Dock", "StepWood"),
            ("Pier", "StepWood"), ("Boat", "StepWood"), ("Deck", "StepWood"), ("Crate", "StepWood"), ("Barrel", "StepWood"),
            ("Bridge", "StepWood"), ("Table", "StepWood"), ("Cart", "StepWood"),
        };

        static readonly string[] Clay = { "Pot", "Jar", "Vase", "Urn", "Bottle", "Glass", "Amphora", "Jug", "Lantern" };
        static readonly string[] Stone = { "Stone", "Rock", "Statue", "Pillar", "Column", "Brick", "Crystal", "Tomb" };

        /// <param name="soft">The zone has ground that takes footprints: what has no name of its own there is earth.</param>
        public static string Of(string name, bool soft)
        {
            string? floor = Look(name);
            if (floor != null) return floor;
            return soft && name.IndexOf("Ground", StringComparison.OrdinalIgnoreCase) >= 0 ? "StepGravel" : "StepStone";
        }

        /// <summary>Coming down on it with both feet.</summary>
        public static string Landing(string floor) => floor switch
        {
            "StepWood" => "LandWood", "StepGravel" => "LandGravel", "StepGrass" => "LandGrass", "StepSand" => "LandSand", "StepMud" => "LandMud",
            "StepSnow" => "LandSnow", "StepWater" => "LandWater", "StepMetal" => "LandMetal", "StepBones" => "LandBones", "StepCobble" => "LandCobble", _ => "LandStone",
        };

        static string? Look(string name)
        {
            foreach (var (word, floor) in Words)
            {
                int at = name.IndexOf(word, StringComparison.OrdinalIgnoreCase);
                // A whole word or the start of one: "Ice" is in "Lattice" and "Path" in "Footpath", only the second counts.
                if (at < 0) continue;
                if (at == 0 || char.IsUpper(name[at]) || !char.IsLetter(name[at - 1]) || word.Length > 3) return floor;
            }
            return null;
        }

        /// <summary>A bullet meets the same thing.</summary>
        public static string Bullet(string name, bool soft) => Of(name, soft) switch
        {
            "StepWood" => "BulletWood",
            "StepMetal" => "BulletMetal",
            "StepStone" or "StepBones" => "BulletStone",
            _ => "BulletDirt",
        };

        public static string Break(string prop)
        {
            foreach (string clay in Clay)
                if (prop.IndexOf(clay, StringComparison.OrdinalIgnoreCase) >= 0) return "BreakClay";
            foreach (string stone in Stone)
                if (prop.IndexOf(stone, StringComparison.OrdinalIgnoreCase) >= 0) return "BreakStone";
            return "BreakWood";
        }
    }
}
