using Sapien.Abilities;
using Sapien.Combat;

namespace Sapien.Player
{
    /// <summary>What somebody new holds and has on their keys.</summary>
    public static class StartingKit
    {
        /// <summary>
        /// The keys of a class (<see cref="ClassKit"/>), dash on its own key, and its weapons in hand: archers a longbow, gunners a
        /// rifle, fighters a greatsword, everybody who casts a staff, all with sword and dagger as the other set (fighters with sword and pistol).
        /// </summary>
        public static PlayerKit Of(SkillClass c, int level = 60)
        {
            var l = AbilityLoadout.Empty;
            l.Level = (byte)level;
            var kit = ClassKit.Of(c) ?? ClassKit.Archer;
            for (int i = 0; i < kit.Keys.Length; i++) l.SetSlot(i, kit.Keys[i]);
            for (int i = 0; i < kit.Passives.Length; i++) l.SetPassive(i, kit.Passives[i]);
            l.SetSlot(DashKey, SkillIds.Dash);
            ushort[] more = { SkillIds.ChainLightning, SkillIds.Penance, SkillIds.RadiantLance };
            for (int i = 0; i < more.Length; i++) l.SetSlot(DashKey + 1 + i, more[i]);
            l.SetWeapons(0, c switch { SkillClass.Gunner => WeaponKind.Rifle, SkillClass.Summoner or SkillClass.Magic or SkillClass.Healing => WeaponKind.Staff, SkillClass.Melee => WeaponKind.Greatsword, _ => WeaponKind.Longbow }, WeaponKind.Unarmed);
            l.SetWeapons(1, WeaponKind.Sword, c == SkillClass.Melee ? WeaponKind.Pistol : WeaponKind.Dagger);
            l.Rules = LoadoutRules.ComputeRules(in l);
            return new PlayerKit { Motor = MotorSettings.Default, Loadout = l };
        }

        /// <summary>The hotbar place of the key that dashes.</summary>
        public const int DashKey = 14;
    }
}
