namespace Rider.Rules;

/// <summary>What levels bring into a fight, besides power. Out of <see cref="Unlocks"/>; as it stands here, nothing special.</summary>
public sealed record Edge
{
    public static readonly Edge None = new();
    /// <summary>Spirit for a blow met, how much more the weak style hurts, and what the first strike takes off the foe at once.</summary>
    public float Spirit = 0.34f, Weak = 0.2f, Opens;
    /// <summary>Seconds of blows in the great hit, and the share of health at which a finisher opens.</summary>
    public float Great = 14, Finish = 0.18f;
    /// <summary>Shares taken off small hits and big blows, and the seconds a grab takes to break.</summary>
    public float Bites, Struck, Grab = 2;
    /// <summary>What is given harder (a contract), what the last breath gives back, and how often an arrow or rune is kept.</summary>
    public float Harder, Breath = 0.1f, Back;
    /// <summary>What prayers do: a share off a sweep, off a blow to ease under and off a grab that hit, and what a blow met takes off the foe's health.</summary>
    public float Sweeps, Over, Grabs, Smites;
    /// <summary>What perks do: spirit to begin with, health for a blow met and for harm done (shares), big blows that do nothing, every how manieth shot hits twice, and a share off everything that hurts.</summary>
    public float Ready, Mends, Leech, Tough; public int Shield, Double;
}

public enum Told : byte { Nothing, Coming, Dodged, Broke, Struck, Ate, Finisher, Won, Lost, Prayed, Shielded }

/// <summary>
/// One fight, a tick at a time and always the same from the same pedalling. Three ways to hurt, each its own kind of riding:
/// melee is force (short pushes), ranged is quick legs, magic is a steady hand. All three are worth the same over a minute when ridden well,
/// so legs that are tired of one can go on with another.
/// </summary>
public sealed class Fight
{
    /// <summary>Skill and gear of somebody just ready for this level.</summary>
    public static float Par(float level) => level + 4 + level * 0.9f;
    public static float Dps(float power) => 0.4f + power * 0.055f;

    /// <summary>Trainers tell what legs do about a second late, so blows are called four seconds ahead and easing counts through the last two.</summary>
    public const float Warned = 4f, Window = 2f, Lane = 0.35f;
    /// <summary>Measured seconds between the legs and us knowing (the bike library's Delay). A blow is judged that much after it lands on the screen.</summary>
    public float Delay = 0.5f;

    public const float GrudgeEach = 0.04f, GrudgeMost = 0.16f;

    public readonly Foe Foe;
    public readonly Style Style;
    public float FoeHealth, Health, MaxHealth;
    /// <summary>The spell or draw being built up, 0 to 1; melee has none.</summary>
    public float Charge; /// <summary>The same as a share of one shot: 0 when the last one left, 1 when the next leaves.</summary>
    public float Drawn => Style == Style.Melee ? 0 : MathF.Min(1, Charge / (_hit * 3));
    /// <summary>Filled by blows met well, spent in one great hit.</summary>
    public float Spirit;
    public double Time;
    /// <summary>Seconds a grab takes to break.</summary>
    public float Grab => _edge.Grab;
    public Blow Next; public float Until; /// <summary>Seconds of a long blow already stood up to, see <see cref="Test"/>.</summary>
    public float Stood;
    public Told News { get; private set; }
    public bool Over { get; private set; }
    public bool Won { get; private set; }
    /// <summary>Big blows that will still do nothing.</summary>
    public int Shields { get; private set; }
    int _shots;
    public int Food; public float Dealt, Taken; public int Met, Missed;
    /// <summary>The foe is nearly down: a sprint ends it at once and doubles what it leaves.</summary>
    public bool CanFinish => !Foe.Boss && FoeHealth < Foe.Health * _edge.Finish;
    public bool Finished { get; private set; }
    /// <summary>Arrows for a bow, runes for a staff: each one makes a shot a little better (<see cref="Sharp"/>), and without any it still flies.</summary>
    public int Ammo; public float Sharp;
    /// <summary>A prayer said with the last breath is heard once a fight. Riders who hardly ever fall never need it.</summary>
    public bool Prayed { get; private set; }
    public const float Breath = 0.12f;

    /// <summary>What the next bite gives back.</summary>
    public float Heal;

    float _hit, _hurt; readonly float _grudge; readonly int _prayer; Edge _edge;
    float _steady, _sprint, _eased, _eatIn; readonly Grade _grade; readonly float _easy; float _soft;
    /// <summary>The middle of the effort over the last seconds: what a spell wants held.</summary>
    public float Mean { get; private set; }
    bool _pressed;
    ulong _dice;

    /// <param name="attack">Level in the style's skill and the weapon's power, together.</param>
    /// <param name="grudge">What lost fights against this very boss have taught, up to <see cref="GrudgeMost"/>: harder blows given, softer ones taken.</param>
    /// <param name="defence">Level in Defence and the armour's power, together.</param>
    /// <param name="warmth">What a fire has added to health, a share of it.</param>
    /// <param name="prayer">Level in Prayer, 0 for nobody listening.</param>
    public Fight(Foe foe, Style style, float attack, float defence, int hitpoints, int food, float heal, ulong seed, float grudge = 0, float warmth = 0, int prayer = 0, Edge? edge = null, Grade? grade = null)
    {
        _grade = grade ?? Grade.Elite; _easy = Ride.Eased / _grade.Asks;
        (Foe, Style, Food, Heal, _dice, _grudge, _prayer, _edge) = (foe, style, food, heal, seed * 2 + 1, grudge, prayer, edge ?? Edge.None);
        FoeHealth = foe.Health * (1 - _edge.Opens);
        Health = MaxHealth = Hp(hitpoints) * (1 + warmth);
        Arm(attack, defence);
        Until = foe.Every * 0.7f * _grade.Slower; (Spirit, Shields) = (_edge.Ready, _edge.Shield);
        Next = Pick();
    }

    void Arm(float attack, float defence)
    {
        float par = Par(Foe.Level), up = attack / par, down = par / defence;
        // the easier ways are kind to equals only: nobody comes past a boss early by choosing one
        _soft = down > 1.04f ? 1 : _grade.Softer;
        // short of an equal, blows glance off: half the strength does a tenth of the harm. That is what keeps early riders from late bosses,
        // and a boss forgives least, or potion, fire and prayer together would do for a whole tier
        _hit = Dps(attack) * (up < 1 ? MathF.Pow(up, Foe.Boss ? 3.8f : 2.6f) : MathF.Min(1.35f, MathF.Pow(up, 0.4f))) * (Style == Foe.Weak ? 1 + _edge.Weak : 1) * (1 + _grudge) * (1 + _edge.Harder) / (1 + 0.46f * Seasoned);
        _hurt = Hp(Foe.Level) * (down > 1 ? MathF.Pow(down, Foe.Boss ? 3.2f : 2.4f) : MathF.Pow(down, 0.8f)) * (1 - _grudge) * (1 - _edge.Tough) * (1 + 0.3f * Seasoned);
    }
    /// <summary>Whoever comes to a late boss brings perks (<see cref="Perks"/>), and the boss has heard of them: 0 for the first, 1 for the last. A better sword still decides it.</summary>
    float Seasoned => Foe.Boss ? Math.Clamp((Foe.Level - 15) / 75f, 0, 1) : 0;
    /// <summary>A potion in the middle of it: the new strength, and a little health at once.</summary>
    public void Sip(float attack, float defence) { Arm(attack, defence); Health = MathF.Min(MaxHealth, Health + MaxHealth * 0.12f); }

    /// <summary>A prayer begun or ended in the middle of it.</summary>
    public void Change(float attack, float defence, Edge edge) { _edge = edge; Arm(attack, defence); }

    public static float Hp(float level) => 20 + level * 1.6f;

    float Roll() { _dice ^= _dice << 13; _dice ^= _dice >> 7; _dice ^= _dice << 17; return (_dice >> 40) / (float)(1 << 24); }
    /// <summary>A boss with its back to the wall falls back on what it does best, but never twice in a row.</summary>
    Blow Pick() => Foe.Own is { } own && Next != own && FoeHealth < Foe.Health * 0.5f && Roll() < 0.5f ? own : Foe.Blows[(int)(Roll() * Foe.Blows.Length) % Foe.Blows.Length];

    /// <summary>
    /// What this pedalling does for a style, 1 for doing it as asked at an hour's best. On foot a blow is force or knees that come up,
    /// a bow wants quick strides, and a spell the same steady pace.
    /// </summary>
    public static float Quality(Style style, in Pedal p, float steady) => style switch
    {
        Style.Melee => p.Effort >= 0.9f || p.OnFoot && p.Knees >= Ride.HighKnees ? 1.12f : 0.8f + 0.2f * Math.Clamp(p.Effort / 0.9f, 0, 1),
        Style.Ranged => 0.75f + 0.62f * Math.Clamp(p.OnFoot ? (p.Cadence - 74) / 15 : (p.Cadence - 75) / 25, 0, 1),
        _ => 0.75f + 0.8f * steady,
    };
    /// <summary>
    /// The blows that are stood up to for a while rather than dodged at once: what the legs have to do, for how many seconds, and how long there is for it from the call on.
    /// The others give null.
    /// </summary>
    public static (Stretch Do, float Within)? Test(Blow b) => b switch
    {
        Blow.Break => (new(2, 1.05f, 9, 0, 0, "Push! Break free", "Run! Break free"), 6),
        Blow.Brace => (new(4, 0.74f, 1.00f, 0, 0, "Hold it there"), 9),
        Blow.Grind => (new(4, 0.70f, 9, 35, 70, "Big gear! Grind", "Knees up!"), 9),
        Blow.Spin => (new(4, 0.40f, 9, 96, 140, "Spin! Fast legs", "Quick feet!"), 9),
        Blow.Gust => (new(7, 0.92f, 9, 0, 0, "Into the wind!"), 13),
        _ => null,
    };
    /// <summary>What the full spirit does with each style, in one line.</summary>
    public static string Special(Style s) => s switch { Style.Melee => "Cleave: one great hit", Style.Ranged => "Pin down: a hard hit, and its next blow comes later", _ => "Drain: a hard hit that heals you" };
    /// <summary>In words, for the screen.</summary>
    public static string How(Style s, bool onFoot) => (s, onFoot) switch { (Style.Melee, false) => "push hard", (Style.Melee, true) => "knees up", (Style.Ranged, false) => "spin fast", (Style.Ranged, true) => "quick feet", _ => "hold steady" };
    public static string Call(Blow b, bool onFoot) => b switch { Blow.Ease => onFoot ? "Stand still" : "Stop pedalling", Blow.SweepLeft => onFoot ? "Step right" : "Swerve right", Blow.SweepRight => onFoot ? "Step left" : "Swerve left", _ => onFoot ? Test(b)!.Value.Do.CallOnFoot : Test(b)!.Value.Do.Call };

    public Told Step(in Pedal p, float worth)
    {
        News = Told.Nothing;
        if (Over) return Told.Nothing;
        const float dt = Ride.Dt;
        Time += dt;

        // steadiness: how close effort stays to its own middle over the last seconds
        Mean += (p.Effort - Mean) * dt / 4;
        float off = MathF.Abs(p.Effort - Mean) / MathF.Max(Mean, 0.3f);
        float near = p.OnFoot ? 0.1f : 0.07f;       // a camera's guess wavers more than the runner does
        _steady += ((off < near ? 1 : off < near * 2 ? 0.4f : 0) - _steady) * dt / 1.5f;

        float now = _hit * worth * Quality(Style, p, _steady) * dt;
        if (Style == Style.Melee) Hurt(now);
        else { Charge += now; if (Charge >= _hit * 3) { Hurt(Charge * (Ammo > 0 ? 1 + Sharp : 1) * (_edge.Double > 0 && ++_shots % _edge.Double == 0 ? 2 : 1)); Charge = 0; if (Ammo > 0 && !(_edge.Back > 0 && Roll() < _edge.Back)) Ammo--; } }

        // small hits; pray for less of them
        Bleed(_hurt * Foe.Bite / Foe.Seconds * dt * (1 - _edge.Bites));
        Blows(p);
        _eatIn -= dt;
        if (p.Eat && Food > 0 && _eatIn <= 0 && Health < MaxHealth) { Food--; Health = MathF.Min(MaxHealth, Health + Heal); _eatIn = 6; Say(Told.Ate); }
        if (p.Special && Spirit >= 1)
        {
            Spirit = 0; Hurt(_hit * _edge.Great * Style switch { Style.Melee => 1, Style.Ranged => 0.85f, _ => 0.8f });
            if (Style == Style.Ranged && Until > Warned) Until += 6; else if (Style == Style.Magic) Health = MathF.Min(MaxHealth, Health + MaxHealth * (Foe.Boss ? 0.08f : 0.16f));
        }
        if (CanFinish)
        {
            _sprint = p.Effort >= 1.3f ? _sprint + dt : MathF.Max(0, _sprint - dt);
            if (_sprint > 2.5f) { Finished = true; FoeHealth = 0; Say(Told.Finisher); }
        }
        if (Health < MaxHealth * Breath && _prayer > 0 && !Prayed && FoeHealth > 0) { Prayed = true; Health = MathF.Max(Health, 0) + MaxHealth * _edge.Breath * (Foe.Boss ? 0.6f : 1); Say(Told.Prayed); }
        if (FoeHealth <= 0) { FoeHealth = 0; (Over, Won) = (true, true); if (!Finished) Say(Told.Won); }
        else if (Health <= 0) { Health = 0; Over = true; Say(Told.Lost); }
        return News;
    }

    void Blows(in Pedal p)
    {
        const float dt = Ride.Dt;
        float before = Until;
        Until -= dt;
        if (before > Warned && Until <= Warned) { Stood = _eased = 0; _pressed = false; Say(Told.Coming); }
        if (Until > Warned) return;
        // what has to be stood up to counts from the moment it is called; everything else lands at zero
        bool met;
        if (Test(Next) is var (ask, within))
        {
            if (ask.Fits(p)) Stood += dt;
            met = Stood >= (Next == Blow.Break ? _edge.Grab : ask.Seconds);
            if (!met && Until > Warned - within - Delay) return;
        }
        else
        {
            if (Until < Window && p.Effort < _easy) _eased += dt;
            _pressed |= p.Ok;       // from the call on: whoever presses early has understood
            if (Until > (Next == Blow.Ease ? -Delay : 0)) return;
            met = Next switch { Blow.SweepLeft => p.Steer > Lane, Blow.SweepRight => p.Steer < -Lane, _ => _eased >= 0.4f } || _pressed;
        }
        // the button saves the skin, but only legs and steering earn spirit
        if (met) { Met++; if (!_pressed) Spirit = MathF.Min(1, Spirit + _edge.Spirit); Say(Test(Next) != null ? Told.Broke : Told.Dodged); Health = MathF.Min(MaxHealth, Health + MaxHealth * _edge.Mends * (Foe.Boss ? 0.5f : 1)); if (_edge.Smites > 0) Hurt(Foe.Health * _edge.Smites * (Foe.Boss ? 0.5f : 1)); }
        else if (Shields > 0) { Shields--; Say(Told.Shielded); }
        else { Missed++; Bleed(_hurt * (Foe.Boss ? 0.34f : 0.22f) * _soft * (1 - _edge.Struck) * (1 - (Next switch { Blow.Ease => _edge.Over, Blow.SweepLeft or Blow.SweepRight => _edge.Sweeps, _ => _edge.Grabs }))); Say(Told.Struck); }
        Next = Pick();
        // a boss gets angrier, but there is always time to breathe
        Until = MathF.Max(9, Foe.Every * _grade.Slower * (0.85f + 0.3f * Roll()) * (Foe.Boss && FoeHealth < Foe.Health * 0.35f ? 0.85f : 1));
    }

    void Hurt(float by) { by = MathF.Min(by, FoeHealth); FoeHealth -= by; Dealt += by; if (_edge.Leech > 0) Health = MathF.Min(MaxHealth, Health + by / Foe.Health * MaxHealth * _edge.Leech * (Foe.Boss ? 0.5f : 1)); }
    void Bleed(float by) { Health -= by; Taken += by; }
    void Say(Told t) { if (News == Told.Nothing || t is Told.Won or Told.Lost or Told.Finisher or Told.Prayed) News = t; }
}
