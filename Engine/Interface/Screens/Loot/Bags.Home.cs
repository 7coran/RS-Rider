using System.Numerics;
using Sapien.Abilities;
using Sapien.Guild;
using Sapien.Loot;
using Sapien.Progression;

namespace Sapien.Interface;

// The player's home, along the bottom edge while they stand at the Locker it makes taller. Its look is Kit/Raid.uss.
public sealed partial class Bags
{
    /// <summary>What one person can build alone; higher tiers are guild houses.</summary>
    const int HighestHome = HouseRules.FirstRaised - 1;

    Element _home;
    Label _homeName, _homeRows, _homeNext, _homeWeek;
    Bar _homeBar;
    int _homeLaid = -1, _homeThisWeek = -1, _homePerks = -1;

    void BuildHome()
    {
        _home = Ui.Box(_raidPage, "home gone");
        Ui.Text(_home, "eyebrow", "YOUR HOME");
        _homeName = Ui.Text(_home, "home-name");
        _homeRows = Ui.Text(_home, "raid-note");
        _home.Add(_homeBar = new Bar("rank-bar"));
        _homeNext = Ui.Text(_home, "home-line");
        _homeWeek = Ui.Text(_home, "home-line home-week");
    }

    void SyncHome()
    {
        HomeNews v = _locker ? _raid.Home : default;
        // Nothing built yet, or a guest, who has no home until there are accounts.
        bool any = v.Laid > 0 || v.ThisWeek > 0;
        Ui.On(_home, "gone", !any);
        if (!any || v.Laid == _homeLaid && v.ThisWeek == _homeThisWeek && v.PerkTier == _homePerks) return;
        _homeLaid = v.Laid;
        _homeThisWeek = v.ThisWeek;
        _homePerks = v.PerkTier;

        int tier = v.Tier, rows = v.Perks.LockerRows;
        Ui.Say(_homeName, HouseRules.Name(tier));
        Ui.Say(_homeRows, rows > 0 ? "+" + rows + " Locker rows" : "");
        Ui.On(_homeBar, "gone", tier >= HighestHome);
        if (tier < HighestHome)
        {
            int from = HouseRules.Total(tier), to = HouseRules.Total(tier + 1);
            float part = (v.Laid - from) / (float)(to - from);
            _homeBar.Set(part);
            int more = HouseRules.LockerRows(tier + 1) - HouseRules.LockerRows(tier);
            Ui.Say(_homeNext, (int)(part * 100f) + "% of the way to a " + HouseRules.Name(tier + 1) + ": " + more + (more == 1 ? " more Locker row" : " more Locker rows"));
        }
        else Ui.Say(_homeNext, "As large as one person can build it");
        bool full = v.ThisWeek >= HouseRules.Share;
        Ui.On(_homeWeek, "done", full);
        Ui.Say(_homeWeek, full ? "This week's work is done" : "This week's work: " + (int)(v.ThisWeek * 100L / HouseRules.Share) + "%. Playing builds it");
    }
}
