// Pure C#: nothing under Combat/Core may reference UnityEngine (Tests/CombatCore runs it without Unity).
namespace Sapien.Combat
{
    /// <summary>
    /// What the lock does in each style of play. Skills are of two kinds:
    ///
    ///  * Aimed: goes where the crosshair is. The lock never touches it.
    ///  * Channeled: has a cast bar and goes to the locked target (spells, damage over time, beams).
    ///
    /// The MMO style is third person: the basic attack goes to the locked target too, unless aim is held, and
    /// the camera turns to the target while a channel lasts. The shooter style is first person, chosen by the
    /// player and kept until switched back: nothing there moves the view or the aim, except that a player may
    /// ask for the turn during channels.
    /// </summary>
    public static class StyleRules
    {
        /// <summary>Does a use of this skill go to the locked target rather than the crosshair?</summary>
        public static bool GoesToTarget(bool channeled, bool basicAttack, bool shooter, bool aimHeld) =>
            channeled || (basicAttack && !shooter && !aimHeld);

        /// <summary>Does the camera turn to the locked target now?</summary>
        public static bool CameraTurns(bool channeling, bool shooter, bool turnInShooter) => channeling && (!shooter || turnInShooter);
    }
}
