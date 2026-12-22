using System.Numerics;
using Sapien.Abilities;
using Sapien.Interface;

namespace Sapien.Game;

/// <summary>The fight view with everything on it at once, to look at over a picture of a street: live_fight, live_gun (first person), live_hurt.</summary>
static class FightPictures
{
    public static readonly string[] Names = ["live_fight", "live_gun", "live_hurt", "live_steel_fight", "live_steel_gun", "live_steel_hurt", "live_line_fight", "live_line_gun", "live_line_hurt"];

    public static Stage Live(string look, string name)
    {
        var stage = new Stage(look, name.StartsWith("live_steel") ? "Steel" : name.StartsWith("live_line") ? "Line" : "");
        Art.Open(stage, look);
        bool gun = name.EndsWith("gun"), hurt = name.EndsWith("hurt");
        var zone = new ZoneScreen(stage.Screen(0, "Hud"));
        var fight = new FightScreen(stage.Screen(2, "Hud", "Fight"));
        var party = new PartyScreen(stage.Screen(6, "Hud", "Together"), "O", "N");
        var compass = new CompassStrip(stage.Screen(5, "Map"));
        var bar = SkillBar.Make(stage.Screen(10, "Hud"), AbilityLoadout.SlotCount);
        int[] skills = gun ? [2, 214, 213, 211, 212, 201, 221, 222, 223, 1, 202, 203, 204, 0, 313, 412, 521, 511] : [2, 111, 113, 112, 121, 114, 122, 124, 123, 101, 102, 103, 104, 0, 313, 412, 521, 511];
        string[] keys = ["LMB", "Q", "E", "R", "F", "1", "2", "3", "4", "5", "6", "Z", "C", "V", "G", "T", "7", "8", "9", "0", "", "", "", ""];
        for (int i = 0; i < keys.Length; i++)
        {
            bar.SetKey(i, keys[i]);
            int id = i < skills.Length ? skills[i] : 0;
            bar.SetSkill(i, id, SkillCatalog.TryGet((ushort)id, out var info) ? info.Name : null, null);
        }
        bar.SetLook(3, SkillBar.Look.Busy); bar.SetLook(7, SkillBar.Look.NoMana); bar.SetLook(4, SkillBar.Look.Next);
        const int Bow = ItemPictures.Weapon, Rifle = Bow + 2, Sword = Bow + 3, Dagger = Bow + 4;
        bar.SetWeapons(gun ? Rifle : Bow, -1, Sword, Dagger, 0);
        bar.SetLevel(21, 0.37f);
        bar.SetQuiet(gun);
        bar.SetGun(gun);
        bar.SetSign(0, "12", 521); bar.SetSign(1, "Hidden", 123);
        party.SetCount(3);
        party.SetWho(0, "Mother Ilse", 4, "Mender", true); party.SetWho(1, "Dorrim Ashbeard", 2, "", false); party.SetWho(2, "Skaal", 5, "", false);
        var quest = zone.AddQuest("The toll at Ferry Gate", false);
        ZoneScreen.AddGoal(quest, "Bring down the Barrow Ogre", 0, 1); ZoneScreen.AddGoal(quest, "Take back the toll chests", 2, 5);
        compass.Turn(20);
        var foe = new Vector2(1235, 640);
        for (int i = 0; i < 90; i++)
        {
            float now = i / 60f;
            bar.SetHealth(i < 70 ? 360 : hurt ? 88 : 312, 400); bar.SetMana(hurt ? 9 : 64, 100);
            party.SetHow(0, 0.92f, 0.55f, 22, MateState.Fine, 9, false); party.SetHow(1, 0.24f, 1, 21, MateState.Low, 14, false); party.SetHow(2, hurt ? 0 : 0.68f, 0.9f, 22, hurt ? MateState.Down : MateState.Fine, 31, false);
            fight.SetCross(0.95f, gun ? 9 : 0);
            fight.SetMarker(FightScreen.Mark.Precise, i > 84 ? 1 : 0, 0);
            fight.SetRhythm(3, 5, 0.6f);
            fight.SetTarget("Barrow Ogre", 24, WorldSigns.Threat.Hard, true);
            fight.SetTargetHealth(i < 70 ? 2140 : 1840, 2968);
            fight.SetTargetWindup(hurt ? "Get clear" : "Break it", 0.64f, hurt ? 0 : 2, hurt ? 0 : 4, hurt);
            fight.SetLasting(0, Art.Small(111), 0.6f, 5); fight.SetLasting(1, Art.Small(114), 0.3f, 2);
            fight.SetLock(foe, new(95, 115), true);
            if (gun) fight.SetAmmo(1, 21, 30, -1f); else fight.SetAmmo(0, 0, 0, -1f);
            fight.SetStuck(gun ? 5 : 0);
            if (hurt) fight.SetCast("Rain of Arrows", Art.Small(112), 0.55f, 0.9f, false);
            if (hurt) { fight.SetBlow(0, 150f, 0.9f); fight.SetBlow(1, -70f, 0.6f); fight.SetPeril(0.6f); }
            if (i == 78) zone.Signs.Hit(1, new(1290, 510, 0), 248, false, now, true);
            if (i == 72) zone.Signs.Hit(2, new(1180, 540, 0), 96, false, now);
            if (i == 70 && hurt) zone.Signs.Hit(3, new(980, 700, 0), 272, true, now);
            zone.Signs.Begin();
            zone.Signs.Put(1, new(1320, 632), 1, 1, WorldSigns.Kind.Foe, "Toll Runner", 0, WorldSigns.Threat.Even, 0.7f, false, bare: true);
            zone.Signs.Put(2, new(780, 578), 0.95f, 1, WorldSigns.Kind.Friend, "Oskar", 0, WorldSigns.Threat.Even, -1, false);
            zone.Signs.End();
            zone.Signs.MoveNumbers(now, (Vector3 w, out Vector2 at) => { at = new(w.X, w.Y); return true; }, stage.Size / 2);
            zone.Tick(now);
            stage.Frame(1 / 60f, 1920, 1080);
        }
        return stage;
    }
}
