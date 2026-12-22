using System;
using System.Collections.Generic;

namespace Sapien.Twists
{
    /// <summary>
    /// Rules taken from other games, each of which can be switched on or off by itself. The server decides the set and sends
    /// it once when somebody joins, so client and server always play by the same ones. The numbers are saved and sent: never
    /// reuse one, add new ones at the end.
    /// </summary>
    [Flags]
    public enum Twist : ulong
    {
        None = 0,
        // movement, predicted
        LedgeClimb = 1ul << 0,
        LedgeKick = 1ul << 1,
        DashJump = 1ul << 2,
        DownhillRun = 1ul << 3,
        RailRide = 1ul << 4,
        WaterSkim = 1ul << 5,
        DropRoll = 1ul << 6,
        Slipstream = 1ul << 7,
        BlastRide = 1ul << 8,
        LegUp = 1ul << 9,
        // combat, server only
        WinBack = 1ul << 16,
        CloseCall = 1ul << 17,
        SkyShot = 1ul << 18,
        DropStrike = 1ul << 19,
        HeadBounce = 1ul << 20,
        FreshLegs = 1ul << 21,
        Spill = 1ul << 22,
        SkillMeeting = 1ul << 23,
        GroupChain = 1ul << 24,
        CloseFinish = 1ul << 25,
        LastStand = 1ul << 26,
        ShotDown = 1ul << 27,
        WallSlam = 1ul << 28,
        GunAndSkill = 1ul << 29,
        Primer = 1ul << 30,
        Rounds = 1ul << 31,
        // reasons to come back, server only
        Orders = 1ul << 32,
        Wanted = 1ul << 33,
        Scores = 1ul << 34,
        Giants = 1ul << 35,
        Ore = 1ul << 36,
        Lamps = 1ul << 37,
        Courier = 1ul << 38,
        Thieves = 1ul << 39,
        Fires = 1ul << 40,
        Ribbon = 1ul << 41,
        Convoy = 1ul << 42,
        Relay = 1ul << 43,
        Trails = 1ul << 44,
        HotBox = 1ul << 45,
        Gallery = 1ul << 46,
        Strongbox = 1ul << 47,
        Terms = 1ul << 48,
    }

    /// <summary>One rule in plain words, for the switch list and for anyone deciding what stays.</summary>
    public sealed class TwistInfo
    {
        public Twist Bit;
        public string Name, Does, From;
        /// <summary>On unless somebody says otherwise.</summary>
        public bool Recommended;
        /// <summary>May run inside extraction dungeons, whose locked ways and prices were worked out without it.</summary>
        public bool InDungeons;
    }

    public static class TwistCatalog
    {
        static TwistInfo T(Twist bit, string name, string from, bool on, bool dungeons, string does) =>
            new() { Bit = bit, Name = name, From = from, Recommended = on, InDungeons = dungeons, Does = does };

        public static readonly IReadOnlyList<TwistInfo> All = new[]
        {
            T(Twist.LedgeClimb, "Climb ledges", "Titanfall 2, Dishonored", true, false, "Push against a ledge in the air and you pull yourself up, hands free to fight."),
            T(Twist.LedgeKick, "Kick off a ledge", "Apex Legends", true, false, "Press jump at the end of a climb to leave the top faster than you came."),
            T(Twist.DashJump, "Jump out of a dash", "Celeste", true, true, "Jump in the last moments of a ground dash and the jump keeps most of its speed."),
            T(Twist.DownhillRun, "Run with the slope", "Tribes", true, true, "Sprinting downhill builds speed that lasts into the next climb or jump."),
            T(Twist.RailRide, "Ride rails and ridges", "Sunset Overdrive, Tony Hawk", true, true, "Land on a rail or roof ridge and ride it, shooting as you go. Jump leaves with your speed."),
            T(Twist.WaterSkim, "Skim over water", "Super Mario Odyssey, skipping stones", true, true, "Fast enough, you run over the river until your speed runs out. A jump off it costs a little."),
            T(Twist.DropRoll, "Turn a fall into speed", "Mirror's Edge", true, true, "Press jump just before a hard landing and part of the fall becomes speed ahead."),
            T(Twist.Slipstream, "Run in somebody's wake", "Mario Kart, cycling", true, true, "Sprinting close behind another player is a little faster, so groups travel together."),
            T(Twist.BlastRide, "Ride any blast", "Quake, Team Fortress 2", true, true, "Your own blasts, and kegs anyone lights, throw you without hurting you."),

            T(Twist.LegUp, "Off a friend's shoulders", "New Super Mario Bros., It Takes Two", true, true, "Jump again right above a friend who stands on the ground, and you go up a floor and a half."),

            T(Twist.WinBack, "Win back health", "Bloodborne", true, true, "Part of the health a hit takes can be won back for 5 seconds by hitting, more so from close up."),
            T(Twist.CloseCall, "Close call", "Bayonetta", true, true, "Dash out of an attack at the last moment: mana back, and your next hit counts as a weak spot hit."),
            T(Twist.SkyShot, "Hit them in the air", "Quake, Tribes", true, true, "A shot that has to fly, landing on somebody in the air from afar, counts as a weak spot hit."),
            T(Twist.DropStrike, "Strike from above", "Team Fortress 2", true, true, "A melee hit at the end of a real drop counts as a weak spot hit."),
            T(Twist.HeadBounce, "Bounce off heads", "Hollow Knight, DuckTales", true, true, "A melee hit on something below you throws you up again and gives back your air jump and dash."),
            T(Twist.FreshLegs, "A kill frees your legs", "Ghostrunner", true, true, "A kill gives back your dash and one air jump."),
            T(Twist.Spill, "Spill over", "Diablo", true, true, "Damage beyond what a kill needed goes on to the nearest enemy."),
            T(Twist.SkillMeeting, "Skills that meet", "Guild Wars 2", true, true, "A shot, leap or blast through a friend's fire, smoke or light takes something of it along."),
            T(Twist.GroupChain, "Group chain", "Final Fantasy XI", true, true, "Players take turns: three different skills in a row, each from somebody else than the last, and the creature is wide open to everybody for 3 seconds."),
            T(Twist.CloseFinish, "Finish up close", "Doom", true, true, "A kill from arm's length gives health and mana."),
            T(Twist.LastStand, "Last stand", "Borderlands", false, false, "Brought to nothing you go down instead of dying: win a kill or a friend's hand within 8 seconds and you are up again."),

            T(Twist.ShotDown, "Shoot shots down", "Doom Eternal, Ultrakill", true, true, "A bullet stops an enemy's arrow or flask in the air. Your own or a friend's grenade goes off where you hit it."),
            T(Twist.WallSlam, "Shove into walls", "Dark Messiah, Half-Life 2", true, true, "A creature shoved into a wall stands wide open for a second and a half; shoved into another one, both stumble."),
            T(Twist.GunAndSkill, "Gun and skill feed each other", "Destiny 2, Doom Eternal", true, true, "Every skill used puts a few rounds back into your gun. Weak spot hits with a gun give a little mana."),
            T(Twist.Primer, "A skill primes, a friend's bullet sets off", "Mass Effect, Destiny 2", true, true, "A creature your skill hit is primed for four seconds. A bullet from somebody else sets it off: it and all around it stand wide open for a moment."),
            T(Twist.Rounds, "Your last skill loads the gun", "Metal: Hellsinger, Outriders", true, true, "Reload within ten seconds of a skill and the magazine takes after its class: rounds that slow, break wind-ups, mend a friend or blind."),

            T(Twist.Orders, "Orders for the undercroft", "Deep Rock Galactic", true, true, "One order a day, picked from three: each asks for another way to play a run. Up to three wait for you."),
            T(Twist.Wanted, "A price on killers", "Sea of Thieves", true, true, "Kill strangers in the undercroft and part of what you bring out becomes the price on your head."),
            T(Twist.Scores, "Scores to settle", "Shadow of Mordor", true, true, "Bring out the tag of the one who killed you and win back part of what you lost."),
            T(Twist.Giants, "A giant in the city", "Guild Wars 2, Monster Hunter", true, false, "Its shell opens only when different jobs are done: chains held, bells broken, embers brought to its feet."),
            T(Twist.Ore, "Ore worked by aim", "Rust, Monster Hunter", true, false, "A flaw runs over the rock. Hit it in time and better pieces come out."),
            T(Twist.Lamps, "Lamps on the roofs", "Breath of the Wild, Crackdown", true, false, "Sixty lamps stand where only climbers get to. Light one and it stays lit for you, and shows where the next ones are."),
            T(Twist.Courier, "Parcels across the city", "Death Stranding, Crazy Taxi", true, false, "A letter wants speed, glass wants soft landings, pies must never slow down. Hand it to a friend for more time."),
            T(Twist.Thieves, "Stop the thief", "Assassin's Creed, Lost Ark", true, false, "Now and then a thief runs through streets and over roofs. Whoever joins the chase is paid."),
            T(Twist.Fires, "Signal fires", "It Takes Two, Overwatch", true, false, "Several fires must burn at the same moment, and each goes out soon after you leave it. Alone you run between them, together you split up."),
            T(Twist.Ribbon, "Keep the ribbon", "Tag, Halo's oddball", true, false, "One runs with it, everybody else wants it, a touch is enough. Stand still and it slips away. Comes only where two or more are."),
            T(Twist.Convoy, "See the barge home", "Overwatch, Guild Wars 2", true, false, "A barge comes down the river while somebody goes along with it. Raiders on the banks hold it up."),
            T(Twist.Relay, "Relay races", "Track relays, Mario Kart", true, false, "Hand your run on to a friend beside you with E, anywhere on any race. Relays have their own best time."),
            T(Twist.Trails, "Torn notes", "Red Dead Redemption 2, Sea of Thieves", true, false, "A note tells of a place without naming it. Work out where, find the next one there, and dig at the end. Friends who come along find it with you."),
            T(Twist.HotBox, "The hot box", "Team Fortress 2, hot potato", true, false, "It burns whoever holds it longer than seven seconds. Throw it to somebody whose hands are cool, or ahead of you, until it is across the city."),
            T(Twist.Gallery, "Shooting runs", "Titanfall 2's gauntlet", true, false, "From one square to another as fast as you can, past targets high on the walls. A hit in the bright middle takes a second off, a target left standing adds three. Leave the saints alone."),
            T(Twist.Strongbox, "Strongboxes", "Sea of Thieves, Red Dead Online", true, false, "Take one and raiders come for it all the way across the city. Every blow knocks it out of your hands, so it wants somebody who carries and somebody who guards."),
            T(Twist.Terms, "Harder terms, better pay", "Hades, Deep Rock Galactic", true, false, "Three strongboxes stand side by side: a plain one, one with twice the raiders after it, and one that breaks the third time it hits the ground."),
        };

        /// <summary>What the open world runs unless told otherwise.</summary>
        public static readonly Twist World = Sum(false);
        /// <summary>The same for extraction dungeons.</summary>
        public static readonly Twist Dungeon = Sum(true);

        static Twist Sum(bool dungeon)
        {
            var sum = Twist.None;
            foreach (var t in All) if (t.Recommended && (!dungeon || t.InDungeons)) sum |= t.Bit;
            return sum;
        }

        /// <summary>
        /// Reads a set as a person writes it: "all", "none", or names with a plus or minus against the usual set, for example
        /// "-Spill +LastStand". Unknown names are an error, so a typing mistake never passes for a choice.
        /// </summary>
        public static Twist Parse(string words, Twist usual)
        {
            var set = usual;
            foreach (var word in (words ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (word == "all") { foreach (var t in All) set |= t.Bit; continue; }
                if (word == "none") { set = Twist.None; continue; }
                bool off = word[0] == '-';
                string name = off || word[0] == '+' ? word.Substring(1) : word;
                Twist bit = Twist.None;
                foreach (var t in All) if (string.Equals(t.Bit.ToString(), name, StringComparison.OrdinalIgnoreCase)) bit = t.Bit;
                if (bit == Twist.None) throw new ArgumentException("No rule is called '" + name + "'.");
                set = off ? set & ~bit : set | bit;
            }
            return set;
        }
    }

    public static class TwistSets
    {
        /// <summary>HasFlag without its cost in older runtimes and with less to read.</summary>
        public static bool Has(this Twist set, Twist bit) => (set & bit) != 0;
    }
}
