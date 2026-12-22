using Sapien.Interface;

namespace Sapien.Game;

/// <summary>The screens for making and choosing a character with somebody on them, to look at without a server: people_make, people_pick, people_delete, people_gone.</summary>
static class PeoplePictures
{
    public static readonly string[] Names = ["people_make", "people_pick", "people_delete", "people_gone"];

    static readonly RaceChoice[] Races =
    [
        new("Starborn", "Fallen with a star and never quite landed. The night sky still moves under their skin."), new("Graveling", "They were buried once and thought better of it."),
        new("Boneborn", "Old bones that remember being a people."), new("Hellforged", "Made as weapons in a war below. They walked away from it."),
        new("Angelkin", "Heirs of the ones who came down to help, and stayed."), new("Crocguard", "River wardens. Patient, armoured, and older than the city."),
        new("Ravenfolk", "Collectors of news and shiny things. They are never lost."), new("Wolfkin", "One pack, many names. They hunt together and eat together."),
        new("Red Orc", "Loud, quick and loyal. Allies of the iron clans since before the first wall."), new("Iron Orc", "Grey as their mountains and as slow to move. Nobody has moved them yet."),
        new("Bloodmarked", "Marked at birth by something that will want its due."), new("Ember Dwarf", "Their forges never go out, and neither do their beards."), new("Storm Elf", "Tall, proud and quick to anger, like the weather they pray to."),
    ];
    static readonly ClassChoice[] Classes =
    [
        new("Archer", "Bow and rope: shoots on the run and is never where you look.", 111), new("Gunner", "Rifle, powder and blasts that carry you upwards.", 211), new("Melee", "Blade in hand, always one dash away.", 311),
        new("Magic", "Fire, frost and doors in the air.", 411), new("Healing", "Keeps others standing, and strikes with the same light.", 511), new("Summoner", "Never fights alone.", 611),
    ];

    public static Stage Live(string look, string name)
    {
        var stage = new Stage(look);
        Art.Open(stage, look);
        Hands hands = default;
        if (name == "people_make")
        {
            var make = new CharacterMake(stage.Screen(60, "Menu", "People"), Races, Classes);
            make.Show(12, true, 0);
            SliderChoice[] sliders = [new("Body", "Height", 0.62f), new("Body", "Build", 0.4f), new("Body", "Waist", 0.5f), new("Body", "Shoulders", 0.5f), new("Body", "Arms", 0.55f), new("Body", "Legs", 0.7f), new("Head", "Head size", 0.5f)];
            Colour C(uint rgb) => new((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);
            PickChoice[] picks = [new("Head", "Hair", ["None", "Long braid"], null, 1), new("Head", "Jewellery", ["None", "Ear rings"], null, 1),
                new("Colour", "Skin", null, [C(0xE6C2A4), C(0xC4926C), C(0x8A5A3C), C(0x7C8CA8), C(0x5C6E94), C(0x9A86B0)], 3), new("Colour", "Hair colour", null, [C(0xE8E4DA), C(0xC89A50), C(0x7A4426), C(0x2A2222), C(0x5470A8), C(0x8A2E2A)], 0)];
            make.Show(sliders, picks);
            make.SetOpen(true);
            Wait(() => make.Frame(in hands, 1 / 60f), 5);
            hands.Typed = "Veyra Stormhand"; Wait(() => make.Frame(in hands, 1 / 60f), 1); hands = default;
            make.Show(null, false);
            Wait(() => make.Frame(in hands, 1 / 60f), 40);
            return stage;
        }
        var pick = new CharacterPick(stage.Screen(60, "Menu", "People"));
        pick.Show([new("Veyra", "Storm Elf", "Archer", 31, "Vespergate, Great Market", "2 hours ago"), new("Dorrim Ashbeard", "Ember Dwarf", "Gunner", 18, "Vespergate, Low Harbour", "yesterday"), new("Skaal", "Ravenfolk", "Summoner", 7, "Vespergate", "last week"), new("Mother Ilse", "Angelkin", "Healing", 3, "Vespergate", "in November")],
            [new("Oskar", "Wolfkin", "Melee", 4, 12), new("Tiny", "Iron Orc", "Magic", 11, 1)], 10);
        pick.Show(0, null, false);
        pick.SetOpen(true);
        Wait(() => pick.Frame(in hands, 1 / 60f), 30);
        if (name != "people_pick" && pick.TryFind(name == "people_gone" ? "deleted" : "delete", out hands.At))
        {
            hands.Down = hands.Up = true; Wait(() => pick.Frame(in hands, 1 / 60f), 1); hands = default;
            if (name == "people_delete") { hands.Typed = "Vey"; Wait(() => pick.Frame(in hands, 1 / 60f), 1); hands = default; }
            Wait(() => pick.Frame(in hands, 1 / 60f), 30);
        }
        return stage;

        void Wait(Action frame, int n) { for (int i = 0; i < n; i++) { frame(); stage.Frame(1 / 60f, 1920, 1080); } }
    }
}
