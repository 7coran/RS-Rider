namespace Sapien.Abilities
{
    /// <summary>
    /// Every weapon type in the game, as far as skills care. A skill that "fires" uses the weapon in
    /// the hand it runs on: a bow looses an arrow, a rifle fires a bullet, a sword is thrown and comes
    /// back, a staff casts a bolt, an empty hand flings an ink stone. Loot will roll the numbers on
    /// top (damage, speed); these are the base values per weapon type.
    /// </summary>
    public enum WeaponKind : byte
    {
        Unarmed = 0,
        Longbow,
        Pistol,
        Rifle,
        Sword,
        Dagger,
        Greatsword,
        Hammer,
        Staff,
        Wand,
        /// <summary>A heavy rifle whose slugs stay where they hit and all go off when the bolt goes home (<c>GunSpec.Tolls</c>). Won, never rolled.</summary>
        Bellringer,
        Count,
    }

    /// <summary>How a weapon's shot travels. Bullets are too fast to deflect (Deflecting Volley).</summary>
    public enum ShotForm : byte { Arrow, Bullet, Thrown, Bolt, Stone }

    public readonly struct WeaponInfo
    {
        public readonly WeaponKind Kind;
        public readonly string Name;        // "longbow"
        public readonly string ShotNoun;    // "arrow", "bullet", "thrown sword"
        public readonly string ShotPlural;  // "arrows", "bullets", "thrown swords"
        public readonly WeaponFamily Family;
        public readonly bool TwoHanded;
        /// <summary>Can be held in the off hand (left).</summary>
        public readonly bool OffHand;
        public readonly ShotForm Form;
        /// <summary>
        /// Damage of one shot before skill coefficients and loot. Skills multiply it, so two-handed weapons stay
        /// close together here: how hard a single round of a fast gun hits is <c>GunSpec.DamageShare</c>.
        /// </summary>
        public readonly float Damage;
        /// <summary>m/s of a shot.</summary>
        public readonly float ShotSpeed;
        /// <summary>Gravity multiplier on shots (1 = 9.81 m/s²).</summary>
        public readonly float ShotGravity;

        public WeaponInfo(WeaponKind kind, string name, string noun, string plural, WeaponFamily family, bool twoHanded,
            bool offHand, ShotForm form, float damage, float speed, float gravity)
        {
            Kind = kind; Name = name; ShotNoun = noun; ShotPlural = plural; Family = family; TwoHanded = twoHanded;
            OffHand = offHand; Form = form; Damage = damage; ShotSpeed = speed; ShotGravity = gravity;
        }
    }

    public static class WeaponCatalog
    {
        static readonly WeaponInfo[] All =
        {
            new WeaponInfo(WeaponKind.Unarmed,    "bare hands", "ink stone",          "ink stones",          WeaponFamily.None,  false, true,  ShotForm.Stone,  8f,  32f, 1f),
            new WeaponInfo(WeaponKind.Longbow,    "longbow",    "arrow",              "arrows",              WeaponFamily.Bow,   true,  false, ShotForm.Arrow,  22f, 110f, 0.5f),
            new WeaponInfo(WeaponKind.Pistol,     "pistol",     "bullet",             "bullets",             WeaponFamily.Gun,   false, true,  ShotForm.Bullet, 14f, 380f, 0f),
            new WeaponInfo(WeaponKind.Rifle,      "rifle",      "rifle round",        "rifle rounds",        WeaponFamily.Gun,   true,  false, ShotForm.Bullet, 23f, 600f, 0f),
            new WeaponInfo(WeaponKind.Sword,      "sword",      "thrown sword",       "thrown swords",       WeaponFamily.Melee, false, false, ShotForm.Thrown, 26f, 38f, 1.2f),
            new WeaponInfo(WeaponKind.Dagger,     "dagger",     "thrown dagger",      "thrown daggers",      WeaponFamily.Melee, false, true,  ShotForm.Thrown, 15f, 48f, 0.9f),
            new WeaponInfo(WeaponKind.Greatsword, "greatsword", "hurled greatsword",  "hurled greatswords",  WeaponFamily.Melee, true,  false, ShotForm.Thrown, 44f, 30f, 1.4f),
            new WeaponInfo(WeaponKind.Hammer,     "hammer",     "thrown hammer",      "thrown hammers",      WeaponFamily.Melee, false, false, ShotForm.Thrown, 32f, 32f, 1.3f),
            new WeaponInfo(WeaponKind.Staff,      "staff",      "bolt",               "bolts",               WeaponFamily.Focus, true,  false, ShotForm.Bolt,   24f, 46f, 0f),
            new WeaponInfo(WeaponKind.Wand,       "wand",       "spark",              "sparks",              WeaponFamily.Focus, false, true,  ShotForm.Bolt,   13f, 52f, 0f),
            new WeaponInfo(WeaponKind.Bellringer, "Bellringer", "slug",               "slugs",               WeaponFamily.Gun,   true,  false, ShotForm.Bullet, 23f, 420f, 0f),
        };
        /// <summary>Kinds up to this one turn up by chance, in piles and shops; the rest are prizes of their own.</summary>
        public const WeaponKind LastCommon = WeaponKind.Wand;
        /// <summary>What chance gives to somebody who likes this kind.</summary>
        public static WeaponKind Common(WeaponKind kind) => kind == WeaponKind.Bellringer ? WeaponKind.Rifle : kind;

        public static int Count => All.Length;

        public static WeaponInfo Get(WeaponKind kind)
        {
            int i = (int)kind;
            return i >= 0 && i < All.Length ? All[i] : All[0];
        }

        public static WeaponFamily Family(WeaponKind kind) => Get(kind).Family;
        /// <summary>
        /// A melee Attack takes its time: 0.20 s to the hit, 0.07 s through it, 0.23 s back, where everything else keeps
        /// the times of the skill. Two blind judges found swings at those times (0.12 / 0.05 / 0.20 s) rushed.
        /// A swing hits harder by as much as it is longer, so damage per second is what it was.
        /// </summary>
        public const int SwingWindupTicks = 12, SwingActiveTicks = 4, SwingRecoveryTicks = 14;
        public const float SwingDamage = 1.36f;

        public static bool IsMelee(WeaponKind kind) => Family(kind) == WeaponFamily.Melee;
        public static bool IsTwoHanded(WeaponKind kind) => kind != WeaponKind.Unarmed && Get(kind).TwoHanded;
    }

    /// <summary>
    /// Skill descriptions are written once with tokens and read in the words of the equipped weapon:
    /// "{Shot}" → "Arrow" / "Rifle round" / "Thrown sword", "{shots}" → "arrows" ..., "{weapon}" → "longbow".
    /// Allocates (string building): call it when the text is shown, not per frame.
    /// </summary>
    public static class SkillText
    {
        public static string Resolve(string template, WeaponKind weapon)
        {
            if (string.IsNullOrEmpty(template) || template.IndexOf('{') < 0) return template;
            WeaponInfo w = WeaponCatalog.Get(weapon);
            string a = "aeiou".IndexOf(w.ShotNoun[0]) >= 0 ? "an" : "a";
            return template
                .Replace(" a {shot}", " " + a + " {shot}").Replace("A {shot}", Cap(a) + " {shot}")
                .Replace("{shot}", w.ShotNoun).Replace("{Shot}", Cap(w.ShotNoun))
                .Replace("{shots}", w.ShotPlural).Replace("{Shots}", Cap(w.ShotPlural))
                .Replace("{weapon}", w.Name).Replace("{Weapon}", Cap(w.Name));
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
