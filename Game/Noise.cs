using System.Numerics;
using Rider.Rules;
using Sapien.Sound;

namespace Rider.Game;

/// <summary>
/// What a ride sounds like. The rules' news comes in through <see cref="Hear"/>, all that goes on is read off the game every frame. Warnings have a tone each
/// (falling: ease off; rising: push; low twice: left; high twice: right), so that nobody has to look at the screen to dodge.
/// </summary>
sealed class Noise : IDisposable
{
    readonly Play _play; readonly SoundEngine _sound; readonly StepSound _steps; readonly Vector3? _church; float _until, _work, _warned; bool _sheet; int _coins; double _bell = 600; Offer _offer; Blow _blow;
    enum Offer : byte { None, Something }

    public Noise(Play play, string content)
    {
        _play = play; _sound = new(content); _coins = play.Hero.Has("coins"); play.Heard = Hear; _steps = new(play, (name, loud, pitch) => Own(name, loud, pitch));
        int church = Array.IndexOf(play.Roads.Nodes, "church"); if (church >= 0) _church = play.Roads.At[church] + Vector3.UnitY * 18;
        _sound.Load([.. StepSound.Names, "ChainRun", "FreeWheel", "TyresRoll", "AirTown", "AirPeople", "AirGarden", "AirHigh", "Forge", "Market", "River", "LevelUp", "LevelBig", "QuestDone", "SealWon", "RareFound", "Coin", "Gain", "WarnEase", "WarnPush", "WarnLeft", "WarnRight", "BikeBell",
            "HitBlade", "HitFlesh", "HitBone", "HitStone", "Swing", "Struck", "Stab", "SpellShot", "SpellHit", "SpellCast", "Heal", "ArrowHit", "BowTake", "LandMud", "BreakStone", "BreakWood", "Anvil", "Mallet", "Sawing", "Cheer", "Blades", "BellParish", "Open", "Close", "Pick", "Place", "Refused", "Wear", "Upgrade", "Found", "Rare", "Tick"]);
    }
    /// <summary>The feet that are seen, so that they are heard when they land.</summary>
    public Func<Strides?>? Feet;
    /// <summary>False when there is no sound device: the game goes on in silence.</summary>
    public bool Open() => _sound.Open();
    /// <summary>For tests: everything runs, nothing is heard.</summary>
    public void OpenSilent() => _sound.OpenSilent();
    public Action<string>? Started { set => _sound.Started = value; }
    /// <summary>How loud everything is, and each kind of sound within it.</summary>
    public void Volume(Old.Wants wants) { _wants = wants; _sound.Volume(wants.Volume); }
    Old.Wants _wants = new();
    float Kind(string name) => name.StartsWith("Warn") ? _wants.WarnLoud : name.StartsWith("Air") ? _wants.CityLoud : name.StartsWith("Step") || name is "ChainRun" or "FreeWheel" or "TyresRoll" ? _wants.BikeLoud : _wants.DeedsLoud;
    void Own(string name, float loud = 1, float pitch = 1, float after = 0) { float kind = Kind(name); if (kind > 0) _sound.Own(name, loud * kind, pitch, after); }
    /// <summary>A heavy board hits stone and breaks.</summary>
    public void Slam() { Own("LandMud", 1, 0.55f); Own("HitStone", 0.8f, 0.6f); Own("BreakWood", 1, 0.8f); Own("BreakWood", 0.35f, 1.3f, 0.45f); }
    void Bed(string name, float loud) => _sound.Bed(name, loud * Kind(name));

    void Hear(Event e)
    {
        switch (e.What)
        {
            case What.Level: Own(e.Count % 10 == 0 ? "LevelBig" : "LevelUp", 0.9f); if (e.Count % 10 == 0) Own("Cheer", 0.35f, 1, 0.8f); break;
            case What.QuestDone: Own("QuestDone", 0.9f); break;
            case What.Seal: Own("SealWon"); Own("Cheer", 0.5f, 1, 1.2f); break;
            case What.Made or What.Passed: Own(e.Who == "coins" ? "Coin" : "Pick", 0.55f); break;
            case What.Drop: Own(e.Who == "coins" ? "Coin" : Items.All.ContainsKey(e.Who) ? "Pick" : "RareFound", 0.6f); break;
            case What.Find or What.Pet or What.Rank or What.Casket or What.Page or What.Scroll: Own("RareFound", 0.9f); break;
            case What.Logged or What.Errand or What.Riddle: Own("Found", 0.55f); break;
            case What.Built: Own("Mallet"); Own("Upgrade", 0.7f, 1, 0.3f); break;
            case What.Ran_Out or What.Full or What.Away: Own("Refused", 0.6f); break;
            case What.Won: Own("LandMud", 0.8f, 0.9f); Own("Coin", 0.4f, 1, 0.35f); break;
            case What.Lost or What.Caught: Own("LandMud", 1, 0.8f); Own("Struck", 0.8f); break;
            case What.Hunted: Own("WarnPush"); break;
            case What.Drank: Own("Heal", 0.6f); break;
            case What.Blow:
                if (e.Told == Told.Struck) Own("Struck", 0.9f);
                else if (e.Told is Told.Dodged or Told.Shielded) Own("Swing", 0.9f);
                else if (e.Told is Told.Broke or Told.Finisher) { Own("HitBone"); Own("Swing", 0.6f, 0.9f); }
                else if (e.Told is Told.Ate or Told.Prayed) Own("Heal", 0.5f);
                break;
        }
    }

    public void Frame(Vector3 ear, Vector3 ahead, float dt, bool hushed)
    {
        var p = _play; var g = p.Game; ahead = Vector3.Normalize(ahead with { Y = 0 }); var right = new Vector3(ahead.Z, 0, -ahead.X); var at = p.Riding.At;
        _sound.Frame(ear, ahead, right, dt);
        // the city hums less the fewer pedal: when the legs stop, its people hold their breath
        bool wild = p.Roads.Wild(at); float alive = p.Now.Cadence > 1 || p.Speed > 0.5f || g.Doing != Doing.Riding ? 1 : 0.25f;
        Bed(wild ? "AirHigh" : "AirTown", (wild ? 0.5f : 0.4f) * (hushed ? 0.5f : 1)); if (!wild) Bed("AirPeople", 0.4f * alive * (hushed ? 0.4f : 1));
        if (hushed) return;
        if (!p.Now.OnFoot)
        {
            float turn = Math.Clamp(p.Now.Cadence / 90, 0, 1.3f), roll = Math.Clamp(p.Speed / 10, 0, 1);
            if (turn > 0.15f) Bed("ChainRun", 0.10f + 0.16f * turn); else if (p.Speed > 1.5f) Bed("FreeWheel", 0.16f + 0.2f * roll);
            if (p.Speed > 0.5f && g.Work == null) Bed("TyresRoll", 0.45f * roll);
        }
        else
        {
            _steps.Frame(Feet?.Invoke(), p.Routes is { Now: RouteRide.Stage.On, Track: { } track } && track.On(Lies.Mud, p.Routes.Metres) != null ? Bike.Surface.Mud : Track.Under(p.Roads, at));
        }

        _until -= dt; _work -= dt;
        if (g.Fight is { } f)
        {
            if (f.Until < Fight.Warned && (_warned >= Fight.Warned || _blow != f.Next)) Own(f.Next switch { Blow.Ease => "WarnEase", Blow.Break or Blow.Grind or Blow.Gust or Blow.Spin => "WarnPush", Blow.Brace => "WarnEase", Blow.SweepLeft => "WarnRight", _ => "WarnLeft" }, 0.8f);
            (_warned, _blow) = (f.Until, f.Next);
            if (_until <= 0 && p.Now.Effort > 0.25f && p.FoeAt < 9)
            {
                _until = Math.Clamp(1.25f - 0.45f * p.Now.Effort, 0.55f, 1.2f); float loud = 0.35f + 0.35f * MathF.Min(1, p.Now.Effort);
                if (f.Style == Style.Melee) { Own("Swing", loud * 0.6f); Own(f.Foe.Id is "skeleton" or "champion" or "gate7" ? "HitBone" : f.Foe.Id is "guard" or "black_knight" or "gate2" ? "HitBlade" : "HitFlesh", loud, 1, 0.12f); }
                else if (f.Style == Style.Ranged) { Own("BowTake", loud); Own("ArrowHit", loud, 1, 0.22f); }
                else { Own("SpellShot", loud * 0.8f); Own("SpellHit", loud * 0.8f, 1, 0.3f); }
            }
        }
        else _warned = 99;
        if (g.Work is { } w && p.Now.Cadence > 5)
        {
            (string sound, float every, float loud) = w.Job.Skill switch
            {
                Skill.Mining => ("HitStone", 1.1f, 0.6f), Skill.Smithing or Skill.Construction => ("Anvil", 1.3f, 0.45f), Skill.Woodcutting => ("BreakWood", 1.4f, 0.4f), Skill.Fletching => ("Sawing", 2.6f, 0.4f),
                Skill.Crafting => ("Blades", 2.2f, 0.35f), Skill.Runecraft or Skill.Prayer => ("SpellCast", 3.5f, 0.3f), _ => ("", 1, 0),
            };
            if (sound != "" && _work <= 0) { _work = every * Math.Clamp(75 / MathF.Max(40, p.Now.Cadence), 0.6f, 1.6f); Own(sound, loud); }
            if (w.Job.Skill is Skill.Smithing or Skill.Cooking or Skill.Firemaking) Bed("Forge", 0.5f); else if (w.Job.Skill == Skill.Fishing) Bed("River", 0.6f);
        }
        int coins = p.Hero.Has("coins"); if (coins != _coins && g.Work == null && g.Fight == null && Math.Abs(coins - _coins) > 9) Own("Coin", 0.5f); _coins = coins;
        if (p.Sheet != _sheet) Own((_sheet = p.Sheet) ? "Open" : "Close", 0.5f);
        var offer = p.Offer != null ? Offer.Something : Offer.None; if (offer != _offer && offer != Offer.None) Own("Tick", 0.35f); _offer = offer;
        // every ten minutes of riding the church says so
        if (p.Time > _bell) { _bell = (Math.Floor(p.Time / 600) + 1) * 600; if (_church is { } church) _sound.At("BellParish", church, 1.4f * _wants.CityLoud); }
    }
    public void Dispose() => _sound.Dispose();
}
