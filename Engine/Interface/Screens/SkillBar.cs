namespace Sapien.Interface;

/// <summary>
/// The foot of the picture: health, mana, skills, what is in hand, experience. Knows nothing of the game: <c>PlayScreens</c> feeds it, and every
/// setter returns at once when nothing changed. Each skin of the fight has its own (<see cref="ActionBar"/>, <see cref="SteelBar"/>, <see cref="LineBar"/>).
/// </summary>
public abstract class SkillBar
{
    [System.Flags]
    public enum Look { None = 0, Locked = 1, NoMana = 2, Busy = 4, Combo = 8, Next = 16, On = 32 }

    public static SkillBar Make(Element parent, int slots) => Art.Steel ? new SteelBar(parent, slots) : Art.Line ? new LineBar(parent, slots) : new ActionBar(parent, slots);

    /// <summary>Out of the way of a full screen window.</summary>
    public abstract void SetAway(bool away);
    /// <summary>Smaller and paler, for first person: the gun and what it points at come first.</summary>
    public abstract void SetQuiet(bool quiet);
    /// <summary>Nothing has happened for a while: what only a fight needs may go.</summary>
    public virtual void SetCalm(bool calm) { }
    /// <summary>A gun is drawn, whose rounds are shown (<see cref="FightScreen.SetAmmo"/>).</summary>
    public virtual void SetGun(bool gun) { }

    /// <summary>With a controller: the eight places from here on are under the thumbs now, or -1.</summary>
    public abstract void SetReach(int first);
    public abstract string KeyOf(int i);
    /// <param name="pad">A controller's button, which may be an arrow.</param>
    public abstract void SetKey(int i, string key, bool pad = false);
    /// <param name="id">The skill, 0 for none.</param><param name="word">Shown when it has no picture.</param>
    public abstract void SetSkill(int i, int id, string? word, string? level);
    /// <summary>A combo shows its first four steps as quarters.</summary>
    public abstract void SetCombo(int i, IReadOnlyList<int> steps);
    public abstract void SetLook(int i, Look look);
    /// <summary>How much of the recharge is left, 1 to 0.</summary>
    public abstract void SetSweep(int i, float part);
    /// <summary>The red blink of a refused press: on for a moment, the style sheet fades it out.</summary>
    public abstract void SetRefused(int i, bool on);

    public abstract void SetHealth(int now, int most);
    /// <summary>Health that hitting back can still win, as a paler end of the bar.</summary>
    public abstract void SetWinnable(float points);
    /// <summary>Health just won back, small beside the bar; 0 lets it fade.</summary>
    public abstract void SetWon(int points);
    public abstract void SetMana(int now, int most);
    public abstract void SetLevel(int level, float part);
    /// <summary>The four weapons by their numbers in <see cref="ItemPictures"/>, below 0 for none (set one right and left, set two right and left), and which set is drawn.</summary>
    public abstract void SetWeapons(int a, int b, int c, int d, int drawn);
    /// <summary>A sign over the bar while something is on you: the skill it comes from and a word ("Hidden", "x3"); null takes it away.</summary>
    public abstract void SetSign(int i, string? text, int skill = 0);
}
