using Sapien.Abilities;

namespace Sapien.Player
{
    /// <summary>What the choosing screens call the races and classes, and say about them. No race is stronger or weaker: a race is a body and a way of moving.</summary>
    public static class RaceWords
    {
        static readonly (string name, string about)[] s_races =
        {
            ("", ""),
            ("Starborn", "Fallen with a star and never quite landed. The night sky still moves under their skin."),
            ("Graveling", "They were buried once and thought better of it."),
            ("Boneborn", "Old bones that remember being a people."),
            ("Hellforged", "Made as weapons in a war below. They walked away from it."),
            ("Angelkin", "Heirs of the ones who came down to help, and stayed."),
            ("Crocodile Guard", "River wardens. Patient, armoured, and older than the city."),
            ("Ravenfolk", "Collectors of news and shiny things. They are never lost."),
            ("Wolfkin", "One pack, many names. They hunt together and eat together."),
            ("Red Orc", "Loud, quick and loyal. Allies of the iron clans since before the first wall."),
            ("Iron Orc", "Grey as their mountains and as slow to move. Nobody has moved them yet."),
            ("Bloodmarked", "Marked at birth by something that will want its due."),
            ("Ember Dwarf", "Their forges never go out, and neither do their beards."),
            ("Storm Elf", "Tall, proud and quick to anger, like the weather they pray to."),
        };
        static readonly (string name, string about)[] s_classes =
        {
            ("Archer", "Bow and rope: shoots on the run and is never where you look."),
            ("Gunner", "Rifle, powder and blasts that carry you upwards."),
            ("Melee", "Blade in hand, always one dash away."),
            ("Magic", "Fire, frost and doors in the air."),
            ("Healing", "Keeps others standing, and strikes with the same light."),
            ("Summoner", "Never fights alone."),
        };

        public static string Name(PlayRace race) => race < PlayRace.Count ? s_races[(int)race].name : "";
        /// <summary>A sentence or two.</summary>
        public static string About(PlayRace race) => race < PlayRace.Count ? s_races[(int)race].about : "";
        public static int Classes => s_classes.Length;
        public static string Name(SkillClass c) => (int)c < s_classes.Length ? s_classes[(int)c].name : "";
        public static string About(SkillClass c) => (int)c < s_classes.Length ? s_classes[(int)c].about : "";
    }
}
