using System.Collections.Generic;

namespace Sapien.Abilities
{
    /// <summary>
    /// The full roster from the design doc ("Sapien: Classes and ability system design"):
    /// 6 classes x 4 columns x 4 tiers, plus class-less basics.
    ///
    /// This is the seed. MMO ▸ Abilities ▸ Sync Skill Catalog creates one AbilityDefinition asset per
    /// entry and keeps names, placement and descriptions in sync; numbers (timings, cooldowns, effects)
    /// are tuned on the assets afterwards and never overwritten.
    ///
    /// Timings are first guesses in seconds. Hand skills: windup / active / recovery.
    ///
    /// For now (coran, 2026-12-07): no cooldowns (the numbers stay in the source for later, switched
    /// off by <see cref="CooldownsEnabled"/>), one resource (mana), skills gated by level only, and
    /// nothing roots the caster. Descriptions use weapon tokens ({shot}, {shots}, {weapon}): every
    /// skill works with any weapon and reads in its words.
    /// </summary>
#if UNITY_2017_1_OR_NEWER
    // Immutable seed data, rebuilt identically on demand: nothing to clean up between play sessions.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class SkillCatalog
    {
        public const ushort Dash = 1;
        /// <summary>Basic attack with whatever is in hand (left mouse by default).</summary>
        public const ushort Attack = 2;
        /// <summary>Cooldowns are off for now; the catalog keeps the numbers for when they return.</summary>
        public const bool CooldownsEnabled = false;

        static List<SkillInfo> _all;
        static Dictionary<ushort, SkillInfo> _byId;

        public static IReadOnlyList<SkillInfo> All
        {
            get { if (_all == null) Build(); return _all; }
        }

        public static bool TryGet(ushort id, out SkillInfo info)
        {
            if (_byId == null) Build();
            return _byId.TryGetValue(id, out info);
        }

        static void Build()
        {
            const WeaponFamily none = WeaponFamily.None, melee = WeaponFamily.Melee;
            const TargetMode aim = TargetMode.Aim, ground = TargetMode.GroundPoint, self = TargetMode.Self,
                ally = TargetMode.Ally, any = TargetMode.AnyEntity, target = TargetMode.Target;
            const AbilityFlags hold = AbilityFlags.Hold, noCancel = AbilityFlags.NoCancel,
                air = AbilityFlags.AirborneOnly, minion = AbilityFlags.NeedsMinion, stealthy = AbilityFlags.Stealthy;
            const Hand off = Hand.Off;

            _all = new List<SkillInfo>
            {
                // ---------------------------------------------------------------- basics
                Mv(Dash, "Dash", Delivery.Self, aim, 0.55f, "Short burst in the move direction.", mana: 0),
                Wp(Attack, "Attack", Delivery.Projectile, aim, none, 0.12f, 0.05f, 0.2f, 0f,
                    "Attack with your {weapon}. Ranged weapons fire a {shot}; melee weapons swing.", mana: 0),

                // ---------------------------------------------------------------- Archer (1xx)
                // Reworked 2026-12-07 from coran's notes. Every skill works with any weapon.
                Mv(101, "Vault Shot", Delivery.Projectile, aim, 9f,
                    "Backflip away from your aim and loose a {shot} from mid-air. Enemies hit are slowed by 40% for 2 s."),
                Mv(102, "Grapple Arrow", Delivery.Link, aim, 10f,
                    "Fire a rope {shot} at any surface in sight, however far, and reel yourself in. Strafe to swing and steer; jump to let go with your speed. Press again to release."),
                Mv(103, "Zipline", Delivery.Link, aim, 30f,
                    "One {shot} strings a zipline from where you stand to where it lands. Anyone can ride it: jump into the line to hook on, jump again to let go. Lasts 20 s."),
                Mv(104, "Perch", Delivery.Self, aim, 18f,
                    "Drive a {shot} into the air beside you and hang from it, aiming freely, for up to a minute. Jump to drop. A hit from another player knocks you off."),

                Wp(111, "Pinning Shot", Delivery.Projectile, aim, none, 0.3f, 0.05f, 0.25f, 10f,
                    "A heavy {shot}. If a wall or the ground is within 3 m behind the target, it pins them to it for 2 s; from above, it pins them into the floor. Otherwise it slows them by 50% for 1 s."),
                Wp(112, "Rain of Arrows", Delivery.AreaAtPoint, aim, none, 0.1f, 0.05f, 0.25f, 14f,
                    "Instantly bring down a storm of {shots} where you aim, no marker and no delay. Each one hits as hard as your {weapon}."),
                Wp(113, "Ricochet Arrow", Delivery.Projectile, aim, none, 0.3f, 0.05f, 0.25f, 8f,
                    "A {shot} that bounces off up to three surfaces, 25% harder after each, and leaps on to the nearest enemy within 8 m after every hit (up to four)."),
                Wp(114, "Hailstorm Flask", Delivery.Zone, aim, none, 0.3f, 0.05f, 0.3f, 40f,
                    "Throw a flask that bursts into a translucent wall of molten glass for 30 s. Allies passing through gain Hailstorm: +8% attack speed per stack, up to 5, for 10 s, refreshed by every hit while the wall stands. Enemies passing through burn.",
                    hand: off, mana: 25),

                Wp(121, "Snare Trap", Delivery.Placed, aim, none, 0.15f, 0.05f, 0.15f, 12f,
                    "Point, and a ghosted dart trap appears where you look. The first enemy to come near it is snared by its darts for 1.5 s and revealed. Doesn't break stealth. Three traps at most.",
                    stealthy, hand: off),
                Wp(122, "Smoke Arrow", Delivery.Zone, aim, none, 0.25f, 0.05f, 0.2f, 18f,
                    "A {shot} that bursts into a cloud of ink smoke for 8 s. Nobody can see into or out of it, but shots still pass through."),
                In(123, "Decoy Cloak", Delivery.Summon, self, 22f,
                    "Leave a decoy of yourself that repeats your last action, and turn invisible for 3 s or until you attack."),
                Wp(124, "Deflecting Volley", Delivery.Self, self, none, 0.1f, 3f, 0.2f, 24f,
                    "For 3 s, a ring of {shots} around you knocks down every projectile that comes near. Bullets are too fast to stop. You can move freely while it lasts."),

                Ps(131, "Tracker's Eye", "Enemies you hit are outlined through walls for you and your party for 4 s."),
                Ps(132, "Retrieval", "Missed {shots} stay where they land for 15 s. Walking over one gives back 4 mana."),
                Ps(133, "Trapper's Kit", "Traps are thrown in an arc instead of appearing, and a triggered trap triggers every other trap within 6 m."),
                Ps(134, "Lob Shot", "Aiming high shows the arc; your {shots} fall as artillery and burst in a small blast."),

                // ---------------------------------------------------------------- Gunner (2xx)
                // First playable set 2026-12-22 (numbers in GunnerRules). Not made yet: 204, 222, 224, 232, 233.
                Mv(201, "Slide", Delivery.Self, aim, 3f,
                    "Drop into a low slide the way you are moving. Shooting doesn't slow it, shots at your head go over you, and a jump out of it keeps the speed. In the air it starts when you land."),
                Mv(202, "Blast Jump", Delivery.Self, aim, 8f,
                    "Set off a charge at your feet and ride the blast where you aim. Enemies beside you are hurt and thrown back."),
                Mv(203, "Combat Roll", Delivery.Self, aim, 7f,
                    "Dive the way you are moving. Whatever your hands were finishing is done, and a gun comes up loaded."),
                Ps(204, "Recoil Surf", "While airborne, each {shot} pushes you opposite your aim."),

                Wp(211, "Frag Grenade", Delivery.Projectile, aim, none, 0.1f, 0.05f, 0.25f, 10f,
                    "Hold to cook it, let go to throw. It bounces, goes off against the first enemy it touches or 2.5 s after you pulled the pin, and sets off powder kegs.", hold, holdMax: 2.4f, hand: off),
                Wp(212, "Powder Keg", Delivery.Placed, aim, none, 0.2f, 0.05f, 0.2f, 16f,
                    "Toss a keg where you aim. Any shot or blast sets it off, yours or not, and one keg sets off the next. Three at most, for 30 s."),
                Wp(213, "Piercing Round", Delivery.Hitscan, target, none, 1f, 0.05f, 0.2f, 20f,
                    "Channel, then put one heavy {shot} through your target and every enemy in line with it, in front or behind."),
                Wp(214, "Suppressing Fire", Delivery.Hitscan, target, none, 0.2f, 0.05f, 0.25f, 45f,
                    "Hold to pour {shots} into your target for up to 3 s, for as long as you can see it. It is slowed by 40%, and big attacks it winds up are likely to break.", hold, holdMax: 3f),

                Wp(221, "Deploy Cover", Delivery.Placed, self, none, 0.1f, 0.05f, 0.15f, 15f,
                    "Slam a waist-high plate down in front of you. It stops enemy shots, bullets too, and lets yours and your party's through. It lasts 8 s, less for every shot it stops, and nobody has to walk around it.",
                    hand: off),
                Wp(222, "Flashbang", Delivery.Projectile, aim, none, 0.15f, 0.05f, 0.2f, 18f, "Blinds and slows anyone who looks at it when it pops.", hand: off),
                Wp(223, "Concussion Shell", Delivery.Cone, aim, none, 0.1f, 0.05f, 0.25f, 14f,
                    "A blast from your {weapon} that throws back enemies and shots up to 6 m in front of you, breaks wind-ups, and throws you the other way."),
                Ps(224, "Last Mag", "Once a minute, a lethal hit leaves you at 1 HP for 4 s. A kill in that time restores half your health."),

                Ps(231, "Quick Hands", "Swapping weapon sets cuts short whatever your hands are finishing, and a gun you put away has reloaded itself by the time a reload takes."),
                Ps(232, "Sound Map", "Gunfire and footsteps within 30 m appear on your compass."),
                Ps(233, "Active Reload", "Press reload again in the sweet spot for an instant reload; miss it and it is slower."),
                Ps(234, "Kill Confirm", "A kill with a weak spot hit, or at full Rhythm, gives back 12 mana and loads your gun."),

                // ---------------------------------------------------------------- Melee (3xx)
                Mv(301, "Lunge", Delivery.Self, aim, 6f, "Dash to your aim point; a melee attack within 0.5 s becomes a thrust carrying its speed."),
                Wp(302, "Tether Chain", Delivery.Link, aim, none, 0.2f, 0.05f, 0.25f, 12f, "Light targets are yanked to you; heavy or anchored ones yank you to them."),
                Ps(303, "Momentum", "Melee hits do up to 60% more, the faster you are when they land."),
                Mv(304, "Phase Step", Delivery.Self, any, 10f, "During any melee windup, step through the enemy to their back; the swing carries on.", charges: 2),

                Wp(311, "Whirling Edge", Delivery.Melee, self, melee, 0.15f, 0.05f, 0.3f, 12f, "Spin for up to 2.5 s with full movement and air strafing.", hold, holdMax: 2.5f),
                Wp(312, "Execution", Delivery.Melee, aim, melee, 0.35f, 0.1f, 0.4f, 15f, "Only on a staggered, knocked-down, pinned or rooted enemy. A huge finisher."),
                Wp(313, "Ground Slam", Delivery.AreaAtPoint, self, melee, 0.1f, 0.1f, 0.45f, 10f, "From the air, slam down; damage scales with fall height and enemies are launched.", air | noCancel),
                Wp(314, "Weapon Throw", Delivery.Projectile, aim, melee, 0.25f, 0.05f, 0.3f, 40f, "Hurl your weapon through a line; it hits again on its way back to your hand.", mana: 30),

                Wp(321, "Parry", Delivery.Self, self, melee, 0f, 0.25f, 0.3f, 4f, "A 0.25 s window. Parried melee staggers; parried projectiles fly back.", hand: off),
                Mv(322, "Intercept", Delivery.Self, ally, 14f, "Dash to an ally and take the next hit meant for them."),
                Tg(323, "Iron Stance", 2f, "Toggle: you cannot be staggered or knocked back, but move at walking speed."),
                Ps(324, "Grudge", "The last enemy to damage you is marked; your hits on them win back up to 30% of the health they took from you."),

                Ps(331, "Combo Flow", "Three hits in a row, none more than 2 s apart, give back 10 mana."),
                Wp(332, "Disarm", Delivery.Melee, aim, melee, 0.2f, 0.1f, 0.3f, 20f, "Knock the weapon aside: whatever they were doing breaks off. A player is left with their other weapons, a creature stands there for 1.5 s."),
                Ps(333, "Twin Grip", "With a blade in the right hand and a pistol in the left, the aim button fires the pistol while the blade goes on swinging."),
                Ps(334, "Relentless", "The recovery of any hand skill can be cancelled straight into another skill on the same hand."),

                // ---------------------------------------------------------------- Magic (4xx)
                Mv(401, "Blink", Delivery.Self, aim, 6f, "Teleport up to 10 m in line of sight, keeping your velocity.", charges: 2),
                In(402, "Levitate", Delivery.Self, self, 10f, "Hold to cancel gravity for up to 3 s; cast and shoot while hovering.", hold, holdMax: 3f),
                Wp(403, "Portal", Delivery.Placed, ground, none, 0.3f, 0.05f, 0.3f, 25f, "Place an entry and exit for 8 s. Anyone and any projectile can pass."),
                Wp(404, "Transposition", Delivery.Self, any, none, 0.15f, 0.05f, 0.2f, 20f, "Swap places with any target in sight: ally, enemy, summon or object."),

                Wp(411, "Fireball", Delivery.Projectile, aim, none, 0.3f, 0.05f, 0.25f, 6f, "Explodes and leaves a burning patch for 4 s."),
                Wp(412, "Chain Lightning", Delivery.Hitscan, target, none, 1f, 0.05f, 0.2f, 9f, "Channel, then strike your target. The bolt leaps on to up to three more enemies within 9 m."),
                Wp(413, "Gravity Well", Delivery.Zone, ground, none, 0.35f, 0.05f, 0.3f, 18f, "For 3 s, pulls enemies and projectiles toward a point."),
                Wp(414, "Meteor", Delivery.AreaAtPoint, ground, none, 0.8f, 0.05f, 0.4f, 60f, "A meteor lands 2.5 s later and craters the area.", mana: 50),

                Wp(421, "Ice Wall", Delivery.Placed, ground, none, 0.3f, 0.05f, 0.25f, 16f, "Raise a wall of ice for 12 s that stops shots until it breaks."),
                Wp(422, "Counterspell", Delivery.Cone, aim, none, 0f, 0.1f, 0.3f, 18f, "Interrupt every enemy windup in a cone; each time it stops one you get back 15 mana."),
                In(423, "Rewind", Delivery.Self, self, 30f, "Return to where you were 3 s ago, with the health you had then."),
                Wp(424, "Stasis", Delivery.Self, ally, none, 0.1f, 0.05f, 0.2f, 45f, "Encase yourself or an ally in ice for 2 s: untouchable but unable to act."),

                Wp(431, "Telekinesis", Delivery.Self, any, none, 0.2f, 0.05f, 0.3f, 10f, "Grab an enemy from afar and throw them where you look."),
                Wp(432, "Slow Field", Delivery.Zone, ground, none, 0.3f, 0.05f, 0.3f, 22f, "A zone where everything moves at 40% for 5 s; projectiles crawl through it."),
                Wp(433, "Polymorph", Delivery.Projectile, aim, none, 0.35f, 0.05f, 0.3f, 25f, "Turn a target into a harmless critter for 3 s. Damage breaks it."),
                Ps(434, "Spellblade", "Every spell sets your weapon alight: its next three hits burn as well."),

                // ---------------------------------------------------------------- Healing (5xx)
                Mv(501, "Guardian Leap", Delivery.Self, ally, 12f, "Leap to an ally; landing heals everyone around them."),
                Mv(502, "Spirit Walk", Delivery.Self, self, 16f, "Ethereal for 2 s: pass through enemies, untargetable, leaving a healing trail."),
                Wp(503, "Lifeline", Delivery.Link, ally, none, 0.15f, 0.05f, 0.2f, 20f, "Yank an ally out of trouble, to your side."),
                Wp(504, "Updraft", Delivery.Zone, ground, none, 0.25f, 0.05f, 0.25f, 18f, "A wind column that launches anyone who enters, and heals allies on landing."),

                Wp(511, "Radiant Lance", Delivery.Beam, target, none, 0.2f, 0.05f, 0.2f, 8f, "Hold to channel a beam into your target for up to 3 s, for as long as you can see it.", hold, holdMax: 3f),
                Wp(512, "Penance", Delivery.Zone, target, none, 0.8f, 0.05f, 0.2f, 20f, "Channel, then brand your target: it burns for 8 s. Casting it again starts the burn over."),
                Ps(513, "Overflow", "Overhealing becomes a shield that bursts and damages enemies when it breaks."),
                Wp(514, "Wrath of Dawn", Delivery.Beam, aim, none, 0.5f, 0.3f, 0.4f, 50f, "All the healing you did in the last 10 s becomes one beam of damage.", mana: 40),

                Wp(521, "Mend", Delivery.Projectile, aim, none, 0.2f, 0.05f, 0.2f, 2.5f, "An arcing orb that heals on contact and splashes nearby allies.", charges: 3, hand: off),
                Wp(522, "Barrier Dome", Delivery.Zone, ground, none, 0.3f, 0.05f, 0.3f, 30f, "A dome that stops ranged attacks from outside. Melee can walk in."),
                Wp(523, "Cleanse", Delivery.AreaAtPoint, self, none, 0.1f, 0.05f, 0.2f, 20f, "Strip debuffs and crowd control from allies nearby; immune for 1 s."),
                Wp(524, "Sanctified Ground", Delivery.Zone, ground, none, 0.3f, 0.05f, 0.3f, 60f, "For 4 s, allies in the zone cannot drop below 1 HP."),

                Ps(531, "Triage Sight", "See allies' health, and telegraphs of big attacks on them, through walls."),
                Wp(532, "Transfer", Delivery.Self, any, none, 0.3f, 0.05f, 0.3f, 35f, "Swap your share of health with a target's, ally or enemy. Elites and bosses are too strong for it."),
                Ps(533, "Battle Medic", "Your weapon hits heal the most hurt ally near the target."),
                Wp(534, "Miracle", Delivery.AreaAtPoint, self, none, 1.2f, 0.05f, 0.5f, 120f, "Revive every ally who died within 20 m in the last 10 s.", mana: 50),

                // ---------------------------------------------------------------- Summoner (6xx)
                Mv(601, "Spirit Steed", Delivery.Summon, self, 20f, "Summon a mount for 6 s that you can fight from. Use it again to get off."),
                In(602, "Bone Stair", Delivery.Self, self, 15f, "Your minions stack up under you, higher the more there are. Stand on them for 8 s and jump off.", minion),
                Mv(603, "Carrion Wings", Delivery.Self, self, 18f, "Six crows lift you into a glide for up to 8 s. Look down to go faster. Every hit you take shoots two down; jump to let go."),
                In(604, "Possess", Delivery.Self, any, 30f, "For 8 s you are your nearest minion while your body stays behind, unguarded. If the minion dies you wake; if your body dies, so do you. Use it again to wake.", minion),

                Wp(611, "Raise Hounds", Delivery.Summon, self, none, 0.4f, 0.05f, 0.3f, 12f, "Summon two hounds that chase whatever you hit."),
                In(612, "Sic", Delivery.Self, ground, 4f, "Every minion rushes your aim point and attacks there.", minion),
                In(613, "Detonate", Delivery.AreaAtPoint, any, 6f, "Explode one minion where it stands.", minion, charges: 2),
                Wp(614, "Colossus", Delivery.Summon, self, none, 1f, 0.05f, 0.5f, 90f, "Fuse all your minions into one giant for 12 s.", minion, mana: 50),

                In(621, "Shield Wall", Delivery.Self, aim, 14f, "Minions form a line toward your aim and body-block projectiles.", minion),
                Ps(622, "Soul Link", "When you would take a lethal hit, a minion dies instead."),
                In(623, "Petrify Thrall", Delivery.Self, any, 18f, "Turn one minion into a stone statue for 10 s that blocks paths.", minion),
                Wp(624, "Phylactery", Delivery.Self, any, none, 0.5f, 0.05f, 0.3f, 90f, "Bind your soul to a minion; if you die while it lives, you rise from it.", minion),

                Ps(631, "Harvest", "Enemies that die near you rise as your minions for 10 s."),
                In(632, "Feed", Delivery.Self, any, 20f, "Consume a minion: the last skill you used costs nothing and is ready again.", minion),
                Ps(633, "Armory", "Your minions wield a copy of your other weapon set."),
                Ps(634, "Mirror Thralls", "Minions also cast the last non-Summoner skill you used, at reduced power."),

                // ---------------------------------------------------------------- Tracking (7xx)
                // Added 2026-12-22 from coran's wish for "esp-like abilities of different assortments". Each tells something for
                // mana and a moment, and can be noticed or slipped. Numbers: Senses/Core/SenseRules.cs.
                In(711, "Call Out", Delivery.Hitscan, aim, 0f,
                    "Point out an enemy you can see, up to 120 m away. Your party sees where they are for 6 s, or until all of you lose sight of them. They are told.", mana: 12),
                In(712, "Hark", Delivery.Self, self, 0f,
                    "Listen for 4 s. Running steps and shots within 35 m show roughly where they were made; if you run yourself you hear only 12 m. Whoever walks makes no sound.", stealthy, mana: 40),
                In(713, "Bloodhound", Delivery.Self, self, 0f,
                    "Pick up the freshest trail within 12 m and see where it leads, up to 45 m, for 5 s. Trails last a minute and end at water. Prey within 30 m feels it.", stealthy, mana: 50),
                In(714, "Watching Eye", Delivery.Placed, aim, 0f,
                    "Put an eye on a surface for 20 s. Your party sees every enemy it sees within 14 m. It glows, a shot breaks it, stepping on it crushes it, and smoke blinds it. One at a time.", mana: 60),
                In(721, "Veil", Delivery.Self, self, 0f,
                    "For 10 s you make no sound to senses, leave no trail and cannot be marked; every mark on you is wiped. Attacking ends it.", stealthy, mana: 50),
                Ps(731, "Wary Eyes", "You see enemy traps and Watching Eyes within 10 m, even through walls."),
                In(732, "Glimmer", Delivery.Self, self, 0f,
                    "Send out a ring of light. Everything within 25 m that still holds loot shines for your party for 8 s, in the colour of the best thing in it. Anyone within 30 m sees and hears the ring.", mana: 45),
                In(733, "Dowse", Delivery.Self, self, 0f,
                    "For 4 s, feel which way the nearest key within 60 m lies, and whether it is far, warm or near. If somebody carries it, it hums in their pack.", stealthy, mana: 40),
            };

            _byId = new Dictionary<ushort, SkillInfo>(_all.Count);
            foreach (var s in _all) _byId.Add(s.Id, s);
        }

        // ---------------------------------------------------------------- builders

        static SkillInfo Mv(ushort id, string name, Delivery d, TargetMode t, float cd, string desc,
            AbilityFlags f = 0, float holdMax = 0f, byte charges = 1, float mana = -1f) =>
            Make(id, name, desc, AbilityKind.Active, ActionChannel.Movement, Hand.Main, f, WeaponFamily.None, d, t, 0f, 0f, 0f, holdMax, cd, charges, mana);

        static SkillInfo Wp(ushort id, string name, Delivery d, TargetMode t, WeaponFamily req,
            float windup, float active, float recovery, float cd, string desc,
            AbilityFlags f = 0, float mana = -1f, float holdMax = 0f, byte charges = 1, Hand hand = Hand.Main) =>
            Make(id, name, desc, AbilityKind.Active, ActionChannel.Hand, hand, f, req, d, t, windup, active, recovery, holdMax, cd, charges, mana);

        static SkillInfo In(ushort id, string name, Delivery d, TargetMode t, float cd, string desc,
            AbilityFlags f = 0, float holdMax = 0f, byte charges = 1, float mana = -1f) =>
            Make(id, name, desc, AbilityKind.Active, ActionChannel.Instant, Hand.Main, f, WeaponFamily.None, d, t, 0f, 0f, 0f, holdMax, cd, charges, mana);

        static SkillInfo Tg(ushort id, string name, float cd, string desc) =>
            Make(id, name, desc, AbilityKind.Toggle, ActionChannel.Instant, Hand.Main, 0, WeaponFamily.None, Delivery.Self, TargetMode.Self, 0f, 0f, 0f, 0f, cd, 1, 0f);

        static SkillInfo Ps(ushort id, string name, string desc) =>
            Make(id, name, desc, AbilityKind.Passive, ActionChannel.Instant, Hand.Main, 0, WeaponFamily.None, Delivery.None, TargetMode.Self, 0f, 0f, 0f, 0f, 0f, 1, 0f);

        /// <summary>Default mana by column and tier when a skill doesn't set its own.</summary>
        static float DefaultMana(ushort id, ActionChannel ch)
        {
            if (id < 100) return 0f;
            int tier = id % 10;
            bool movement = ch == ActionChannel.Movement;
            switch (tier)
            {
                case 1: return movement ? 5f : 6f;
                case 2: return movement ? 8f : 10f;
                case 3: return movement ? 12f : 15f;
                default: return movement ? 18f : 25f;
            }
        }

        static SkillInfo Make(ushort id, string name, string desc, AbilityKind kind, ActionChannel ch, Hand hand, AbilityFlags f,
            WeaponFamily req, Delivery d, TargetMode t, float windup, float active, float recovery, float holdMax,
            float cd, byte charges, float mana)
        {
            if (id >= 100 && id % 10 == 4) f |= AbilityFlags.Capstone;
            if (kind != AbilityKind.Active) mana = 0f;
            else if (mana < 0f) mana = DefaultMana(id, ch);
            return new SkillInfo
            {
                Id = id, Name = name, Description = desc, Kind = kind, Channel = ch, Hand = hand, Flags = f, Requires = req,
                Delivery = d, Target = t, WindupSeconds = windup, ActiveSeconds = active, RecoverySeconds = recovery,
                HoldMaxSeconds = holdMax, CooldownSeconds = CooldownsEnabled ? cd : 0f, Charges = CooldownsEnabled ? charges : (byte)1,
                ManaCost = mana,
            };
        }
    }
}

namespace Sapien.Abilities
{
    /// <summary>Ids that code refers to by name (passives and skills with special rules).</summary>
    public static class SkillIds
    {
        public const ushort Dash = SkillCatalog.Dash;
        public const ushort Attack = SkillCatalog.Attack;
        public const ushort VaultShot = 101, GrappleArrow = 102, Zipline = 103, Perch = 104;
        public const ushort PinningShot = 111, RainOfArrows = 112, RicochetArrow = 113, HailstormFlask = 114;
        public const ushort SnareTrap = 121, SmokeArrow = 122, DecoyCloak = 123, DeflectingVolley = 124;
        public const ushort Slide = 201, BlastJump = 202, CombatRoll = 203;
        public const ushort FragGrenade = 211, PowderKeg = 212, PiercingRound = 213, SuppressingFire = 214;
        public const ushort DeployCover = 221, ConcussionShell = 223;
        public const ushort QuickHands = 231, KillConfirm = 234;
        public const ushort ChainLightning = 412, RadiantLance = 511, Penance = 512;
        public const ushort TrackersEye = 131, Retrieval = 132, TrappersKit = 133, LobShot = 134;
        public const ushort SoundMap = 232, ActiveReload = 233, TwinGrip = 333, TriageSight = 531;
        public const ushort CallOut = 711, Hark = 712, Bloodhound = 713, WatchingEye = 714, Veil = 721, WaryEyes = 731, Glimmer = 732, Dowse = 733;
        public const ushort Hounds = 611, Sic = 612, Detonate = 613, Colossus = 614, ShieldWall = 621, SoulLink = 622, PetrifyThrall = 623, Phylactery = 624;
        public const ushort SpiritSteed = 601, BoneStair = 602, CarrionWings = 603, Possess = 604;
        public const ushort Harvest = 631, Feed = 632, Armory = 633, MirrorThralls = 634;
        public const ushort RecoilSurf = 204, Flashbang = 222, LastMag = 224;
        public const ushort Lunge = 301, TetherChain = 302, Momentum = 303, PhaseStep = 304, WhirlingEdge = 311, Execution = 312, WeaponThrow = 314;
        public const ushort Parry = 321, Intercept = 322, IronStance = 323, Grudge = 324, ComboFlow = 331, Disarm = 332;
        public const ushort Levitate = 402, Portal = 403, Transposition = 404, Fireball = 411, GravityWell = 413, Meteor = 414;
        public const ushort IceWall = 421, Counterspell = 422, Rewind = 423, Stasis = 424, Telekinesis = 431, SlowField = 432, Polymorph = 433, Spellblade = 434;
        public const ushort GuardianLeap = 501, SpiritWalk = 502, Lifeline = 503, Updraft = 504, Overflow = 513, WrathOfDawn = 514;
        public const ushort BarrierDome = 522, Cleanse = 523, SanctifiedGround = 524, Transfer = 532, BattleMedic = 533, Miracle = 534;
    }
}
