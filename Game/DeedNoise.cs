using System.Numerics;
using Rider.Rules;
using Sapien.Sound;

namespace Rider.Game;

/// <summary>
/// What fights, creatures and work sound like, and the small news of the rules. Every foe has a voice, something it strikes with and something that a blow lands on; every job has a stroke
/// that falls with the legs and a sound of its own when a piece is done. Files: Content/sound/deeds, made by tools/deeds_sound.py; `Rider sounds` checks that nothing is missing.
/// </summary>
sealed class DeedNoise(Play play, SoundEngine sound)
{
    /// <summary>Who a foe sounds like. Families share recordings and differ in size.</summary>
    /// <param name="Voice">Talk, Wind (the big blow is coming), Hurt and Fall belong to this name.</param>
    /// <param name="Strikes">What its blows are; <paramref name="On"/>: what ours land on.</param>
    /// <param name="With">A second sound under the voice: ice that cracks, a breath out of a grave.</param>
    public sealed record Being(string Voice, float Pitch, string Strikes, string On, string? With = null, float WithPitch = 1, int Heads = 1);
    public static readonly Dictionary<string, Being> Beings = new()
    {
        ["rat"] = new("Rat", 1, "FoeBite", "OnFlesh"), ["imp"] = new("Imp", 1, "FoeBite", "OnHide"), ["thug"] = new("Man", 1, "FoeClub", "OnFlesh"), ["guard"] = new("Man", 0.91f, "FoeBlade", "OnPlate"), ["dark_wizard"] = new("Mage", 1, "FoeBolt", "OnFlesh"),
        ["skeleton"] = new("Bones", 1, "FoeBlade", "OnBone"), ["barbarian"] = new("Brute", 1, "FoeBlade", "OnFlesh"), ["bear"] = new("Bear", 1, "FoeBite", "OnHide"), ["unicorn"] = new("Horse", 1.04f, "FoeHoof", "OnHide"), ["zombie"] = new("Dead", 1, "FoeClub", "OnFlesh"),
        ["ghost"] = new("Ghost", 1, "FoeGust", "OnGhost"), ["black_knight"] = new("Knight", 0.9f, "FoeBlade", "OnPlate"), ["moss_giant"] = new("Giant", 0.95f, "FoeClub", "OnHide", "BushRustles", 0.7f), ["black_unicorn"] = new("Horse", 0.86f, "FoeHoof", "OnHide"),
        ["ice_giant"] = new("Giant", 1, "FoeClub", "OnStone", "IceCracks"), ["hill_giant"] = new("Giant", 1.08f, "FoeClub", "OnHide"), ["lesser_demon"] = new("Demon", 1.1f, "FoeFire", "OnScale"), ["dark_mage"] = new("Mage", 0.84f, "FoeBolt", "OnFlesh"),
        ["ankou"] = new("Bones", 0.84f, "FoeBlade", "OnBone", "GhostTalk", 0.8f), ["champion"] = new("Bones", 0.91f, "FoeBlade", "OnBone"), ["green_dragon"] = new("Dragon", 1.08f, "FoeFire", "OnScale"), ["foreman"] = new("Giant", 0.84f, "FoeClub", "OnHide"),
        ["hellhound"] = new("Hound", 0.88f, "FoeBite", "OnHide"), ["greater_demon"] = new("Demon", 0.9f, "FoeFire", "OnScale"), ["black_dragon"] = new("Dragon", 0.9f, "FoeFire", "OnScale"),
        ["gate1"] = new("Toll", 1, "FoeClub", "OnFlesh"), ["gate2"] = new("Knight", 1.05f, "FoeBlade", "OnPlate"), ["gate3"] = new("Brute", 0.84f, "FoeClub", "OnHide"), ["gate4"] = new("Curator", 1, "FoeClub", "OnFlesh"), ["gate5"] = new("Lady", 1, "FoeClub", "OnFlesh"),
        ["gate6"] = new("Bear", 0.8f, "FoeBite", "OnHide"), ["gate7"] = new("Bones", 1, "FoeBlade", "OnBone", Heads: 3), ["gate8"] = new("Wind", 1, "FoeGust", "OnGhost"),
    };
    /// <summary>Elements by the tier of the staff.</summary>
    public static readonly string[] Spells = ["Air", "Earth", "Fire", "Chaos", "Nature", "Death", "Blood", "Wrath"];

    /// <summary>One sound of a work: every so many half turns of the legs, so that a stroke always falls with a foot.</summary>
    public readonly record struct Beat(string Sound, int Every, float Loud = 0.65f, float Pitch = 1, int Off = 0);
    /// <param name="Goes">A loop that lasts as long as the work.</param>
    /// <param name="Beats">What is done, by what the rider is told to do; "" for everything else.</param>
    /// <param name="Piece">When one is done.</param>
    /// <param name="Turns">When a new stretch of the pattern begins.</param>
    public sealed record Craft(string? Goes, float Bed, Dictionary<string, Beat[]> Beats, string Piece, float Loud = 0.8f, Dictionary<string, string>? Turns = null);
    static Dictionary<string, Beat[]> B(params (string Call, Beat[] Beats)[] all) => all.ToDictionary(a => a.Call, a => a.Beats);
    /// <summary>By a job's id without its number.</summary>
    public static readonly Dictionary<string, Craft> Crafts = new()
    {
        ["mine"] = new(null, 0, B(("", [new("PickRock", 3)]), ("Shift your grip", [new("PickRock", 6, 0.35f, 1.1f)]), ("Pry it loose", [new("PickRock", 2, 0.75f, 0.94f)]), ("Rest your legs", [new("PickRock", 7, 0.3f, 1.12f)])), "OreLoose"),
        ["mine_essence"] = new(null, 0, B(("", [new("PickRock", 3, 0.55f, 1.28f), new("StoneAnswers", 9, 0.22f, 2)])), "OreLoose", 0.6f),
        ["chop"] = new(null, 0, B(("Swing", [new("AxeChop", 3)]), ("Lift", [new("AxeChop", 6, 0.4f, 0.95f)])), "LogSplit"),
        ["smelt"] = new("FurnaceRoars", 0.8f, B(("Hammer", [new("SmithHammer", 3, 0.55f)]), ("Quench", [new("BellowsBlow", 6, 0.55f)])), "BarPours", 0.8f, new() { ["Quench"] = "QuenchHiss" }),
        ["cook"] = new("PanSizzles", 0.7f, B(("", [new("PanStirs", 7, 0.5f)]), ("Turn it up", [new("PanStirs", 5, 0.55f, 1.05f)])), "DishDone", 0.7f, new() { ["Turn it up"] = "FoodGoesIn" }),
        ["runes"] = new("AltarHums", 0.9f, B(("", [new("StoneAnswers", 9, 0.6f)]), ("Put it down", [new("StoneAnswers", 14, 0.5f, 0.75f)])), "RunesBound"),
        ["steal"] = new(null, 0, B(("", [new("PocketRustles", 8, 0.6f)]), ("LEG IT", [new("FeetPatter", 1, 0.55f)])), "PurseTaken"),
        ["craft"] = new(null, 0, B(("", [new("NeedlePulls", 4, 0.8f)]), ("Thread it", [new("SnipLeather", 5, 0.6f)])), "CraftReady"),
        ["craftpot"] = new("WheelTurns", 0.8f, B(("", [new("ClayTurns", 4, 0.55f)]), ("Thread it", [new("ClayTurns", 7, 0.45f, 0.85f)])), "CraftReady"),
        ["fish"] = new("River", 0.6f, B(("", [new("FloatBobs", 9, 0.4f)]), ("Reel it in", [new("ReelTurns", 2, 0.55f), new("FishFights", 7, 0.6f, 1, 3)])), "FishLands", 0.85f, new() { ["Wait for it"] = "LineCast" }),
        ["fire"] = new("FireCrackles", 0.9f, B(("Tinder", [new("FlintStrikes", 3, 0.6f)]), ("Kindling", [new("TwigsLaid", 4, 0.6f)]), ("Make it roar", [new("BellowsBlow", 4, 0.65f, 1.1f)]), ("", [])), "FireCatches", 0.9f, new() { ["Make it roar"] = "FireCatches" }),
        ["fletch"] = new(null, 0, B(("Long cuts", [new("ShaveLong", 3)]), ("Fine cuts", [new("ShaveFine", 2, 0.6f)]), ("", [])), "ArrowsTied", 0.8f, new() { ["Blow it clean"] = "BlowClean" }),
        ["brew"] = new("PotBubbles", 0.9f, B(("", [new("StirPot", 4, 0.55f)]), ("Pinch", [new("PestleGrinds", 2, 0.65f)]), ("Let it settle", [new("StirPot", 9, 0.4f, 0.9f)])), "PotionCorked"),
        ["herbpick"] = new(null, 0, B(("", [new("HerbPicked", 5, 0.6f)]), ("Pinch", [new("HerbPicked", 3, 0.7f)])), "DropsSoft", 0.8f),
        ["sow"] = new(null, 0, B(("Dig in", [new("SpadeDigs", 4, 0.8f)]), ("Rake it", [new("RakePulls", 4, 0.6f)]), ("Stamp it down", [new("EarthStamped", 2, 0.75f)])), "SeedsFall"),
        ["reap"] = new(null, 0, B(("Pick, pick, pick", [new("CropPulled", 3, 0.65f)]), ("Carry it over", [new("FeetPatter", 2, 0.4f, 0.9f)]), ("", [])), "CropDropped", 0.85f),
        ["build"] = new(null, 0, B(("Lift", [new("BeamHauled", 9, 0.6f), new("SawStroke", 3, 0.5f, 1, 1)]), ("Nail it", [new("HammerNail", 2, 0.7f)]), ("", [])), "BoardLaid"),
        ["bury"] = new(null, 0, B(("", [new("SpadeDigs", 6, 0.55f, 1.08f)])), "BonesRest", 0.9f),
        ["bury_none"] = new("AltarHums", 0.6f, B(("", [new("PrayerBowl", 16, 0.45f)])), "PrayerHeard", 0.8f),
        // nobody stands at it: the hunt goes over the road (Stalk below)
        ["hunt"] = new(null, 0, B(("Close", [new("BushRustles", 7, 0.5f)]), ("Shadow", [new("TwigSnaps", 11, 0.4f), new("PreyChirps", 17, 0.45f, 1, 5)]), ("Sprint", [new("BushRustles", 2, 0.65f, 1.15f)]), ("", [])), "TrapSnaps"),
    };
    /// <summary>The same work under another name.</summary>
    public static Craft Of(string job) { string stem = job.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'); return Crafts[stem is "cookcrop" or "cookfish" ? "cook" : stem]; }

    static readonly string[] s_fight = ["SwordSwing", "BowPull", "BowLoose", "ArrowStick", "DodgeBy", "BreakFree", "ShieldRing", "GreatCleave", "GreatPin", "GreatDrain", "FinishBlow", "SpiritFull", "PrayerOn", "PrayerOff", "PrayerGone", "PrayerSaves", "EatBite", "DrinkDown", "Struck", "LandMud"];
    static readonly string[] s_news = ["PieceDone", "CoinsFew", "CoinsSome", "CoinsHeap", "DropsSoft", "DropsHard", "DropsWood", "DropsGlass", "DropsBone", "DropsRune", "DropsSeed", "ScrollOpens", "RiddleSolved", "CasketOpens", "FindTurnsUp", "PetFound", "LogEntry", "ErrandDone", "PageDone", "RankUp",
        "ContractTaken", "ContractDone", "PointsCome", "RipeNow", "Superior", "EnoughNow", "GotAway", "FellHere", "TeleportGo", "AlchemyTurns", "GiftOfBananas", "MetalMelts", "TreeFalls", "PanBurns", "TrapSnaps", "PreyAway", "BonesRest", "SeedsFall", "RareFound", "Mallet", "Upgrade", "Refused", "Heal", "Coin"];
    static IEnumerable<string> Of(Being b) { foreach (string k in new[] { "Talk", "Wind", "Hurt", "Fall" }) yield return b.Voice + k; yield return b.Strikes; yield return b.On; if (b.With != null) yield return b.With; }
    static IEnumerable<string> Of(Craft c) => c.Beats.Values.SelectMany(b => b).Select(b => b.Sound).Concat(c.Turns?.Values.ToArray() ?? []).Append(c.Piece).Concat(c.Goes != null ? [c.Goes] : []);
    static IEnumerable<string> Spell(int t) => new[] { "Cast", "Fly", "Hit" }.Select(k => "Spell" + Spells[t] + k);
    /// <summary>Every name this class can play.</summary>
    public static IEnumerable<string> Names => s_fight.Concat(s_news).Concat(Beings.Values.SelectMany(Of)).Concat(Crafts.Values.SelectMany(Of)).Concat(Enumerable.Range(0, 8).SelectMany(Spell)).Distinct();

    /// <summary>What was asked for and isn't there: `Rider sounds` wants none.</summary>
    public readonly HashSet<string> Missing = [];
    /// <summary>Which loops have been asked for, for the same test.</summary>
    public readonly HashSet<string> Looping = [];
    public void Load() => sound.Load(s_fight.Concat(s_news));
    float _loud; bool _hold, _heard; Vector3 _at, _ahead, _right, _foeAt; Being _being = Beings["rat"]; float _size = 1; readonly Random _dice = new(5);
    /// <summary>For a moment after a warning everything here steps back, so that the tone stands alone.</summary>
    float _hush;
    float Now => _loud * (_hush > 0 ? 0.55f : 1);
    float Chance => _dice.NextSingle();

    void Own(string name, float loud = 1, float pitch = 1, float after = 0) { if (_loud <= 0) return; if (!sound.Has(name)) Missing.Add(name); sound.Own(name, loud * Now, pitch, after); }
    void Bed(string name, float loud, float beds) { if (_loud <= 0) return; if (!sound.Has(name)) Missing.Add(name); Looping.Add(name); sound.Bed(name, loud * _loud * beds); }
    /// <summary>From where the foe stands.</summary>
    void There(string name, float loud = 1, float pitch = 1, float after = 0, float beside = 0) { if (_loud <= 0) return; if (!sound.Has(name)) Missing.Add(name); sound.At(name, _foeAt + _right * beside, loud * Now, pitch, after); }

    /// <summary>What it says, which is never a word. Whoever really speaks has the floor: then only its end is heard, softly.</summary>
    void Voice(string kind, float loud = 1, float pitch = 1, float after = 0)
    {
        if (_hold && kind != "Fall") return; if (_hold) loud *= 0.35f; pitch *= _being.Pitch * _size;
        for (int i = 0; i < _being.Heads; i++) There(_being.Voice + kind, _being.Heads > 1 ? loud * 0.7f : loud, _being.Heads > 1 ? pitch * (1.14f - 0.13f * i) : pitch, after + 0.16f * i, _being.Heads > 1 ? (i - 1) * 1.3f : 0);
        if (_being.With is { } with && kind != "Hurt") There(with, loud * 0.45f, _being.WithPitch, after + 0.1f);
    }

    // ---- news

    int _drops; float _piled;
    /// <summary>Several things at once fall one after the other, and the tenth of them is not heard any more.</summary>
    void Falls(string name, float loud, float pitch = 1) { if (_drops > 5) return; Own(name, loud, pitch, 0.13f * _drops++); _piled = 0.4f; }
    void Coins(int n, float loud) => Falls(n < 25 ? "CoinsFew" : n < 600 ? "CoinsSome" : "CoinsHeap", loud);
    static string Lands(string item) => item.StartsWith("arrow") || item.StartsWith("log") || item.StartsWith("load") ? "DropsWood" : item.Contains("bones") ? "DropsBone" : item.StartsWith("ore") || item.StartsWith("bar") || item.StartsWith("relic") ? "DropsHard" : item.StartsWith("rune") || item == "essence" ? "DropsRune"
        : item.StartsWith("potion") ? "DropsGlass" : item.StartsWith("seed") ? "DropsSeed" : item.StartsWith("scroll") ? "ScrollOpens" : "DropsSoft";

    /// <summary>What needs no sound here, and why: these are told by <see cref="Noise"/>, seen in <see cref="Frame"/>, or said by another sound at the same moment.</summary>
    public static readonly What[] Elsewhere = [What.Level, What.QuestDone, What.Seal, What.Hunted, What.Made, What.Learned];

    What _told; float _again;
    public void Hear(Event e, float loud, bool speaking)
    {
        (_loud, _hold) = (loud, speaking);
        // three errands done by one deed are told once
        if (e.What is What.Errand or What.Logged or What.Points or What.QuestStep or What.Rank) { if (_told == e.What && _again > 0) return; (_told, _again) = (e.What, 0.9f); }
        switch (e.What)
        {
            case What.Blow: Blow(e); break;
            case What.Drop:
                if (e.Who == "coins") Coins(e.Count, 0.8f);
                else { if (e.Worth && !e.Who.StartsWith("scroll")) Falls("RareFound", 0.7f); Falls(Lands(e.Who), 0.75f); }
                break;
            case What.Passed: if (e.Skill == Skill.Prayer) Own("BonesRest", 0.35f); else if (e.Who == "coins") Coins(e.Count, 0.6f); else Falls(Lands(e.Who), 0.6f); break;
            case What.Superior: Own("Superior", 0.9f); _size = 0.88f; break;
            case What.Won:
                if (_fight == null) _foeAt = _at + _ahead * play.FoeAt;
                _being = Beings[e.Who]; Voice("Fall", 1, 1, 0.05f); if (Foes.Of(e.Who).Boss) { There("LandMud", 0.8f, 0.7f, 0.5f); Own("CasketOpens", 0.7f, 1, 1.4f); }
                break;
            case What.Lost or What.Caught: Own("LandMud", 1, 0.8f); Own("Struck", 0.8f); if (e.What == What.Lost) Voice("Talk", 0.9f, 0.94f, 0.9f); break;
            case What.Fell: Own("FellHere", 0.8f, 1, 0.4f); break;
            case What.Escaped: Own("GotAway", 0.8f); break;
            case What.Bagged: Own("TrapSnaps", 0.9f); Own("PieceDone", 0.6f, Note(Skill.Hunter), 0.35f); break;
            case What.Away: Own("PreyAway", 0.8f); break;
            case What.Ran_Out or What.Full: Own("Refused", 0.6f); break;
            case What.Drank: Own("DrinkDown", 0.8f); break;
            case What.Drained: Own("PrayerGone", 0.7f); break;
            case What.Find: case What.Sent: Own("FindTurnsUp", 0.85f); break;
            case What.Pet: Own("PetFound", 0.95f); break;
            case What.Scroll: Own("ScrollOpens", 0.85f); break;
            case What.Riddle: Own("RiddleSolved", 0.85f); break;
            case What.Casket: Own("CasketOpens"); break;
            case What.Logged: Own("LogEntry", 0.65f); break;
            case What.Rank: Own("RankUp"); break;
            case What.Errand: Own("ErrandDone", 0.8f); break;
            case What.Page: Own("PageDone", 0.9f); break;
            case What.QuestStep: Own("LogEntry", 0.6f, 0.94f); break;
            case What.Contract: Own(e.Count > 0 ? "ContractTaken" : "ContractDone", 0.85f); break;
            case What.Points: Own("PointsCome", 0.6f, 1, 0.8f); break;
            case What.Ripe: Own("RipeNow", 0.7f); break;
            case What.Built: Own("Mallet"); Own("Upgrade", 0.7f, 1, 0.3f); Own("PageDone", 0.6f, 0.9f, 0.7f); break;
            case What.Enough: Own("EnoughNow", 0.8f); break;
            case What.Feat: Own(e.Who.StartsWith("chess ") ? "LogEntry" : "RankUp", 0.8f); break;
            case What.Titled: Own("PageDone", 0.9f); break;
            case What.Daily: Coins(e.Count, 0.8f); break;
        }
    }

    void Blow(Event e)
    {
        string strikes = _being.Strikes;
        switch (e.Told)
        {
            case Told.Struck: There(strikes, 1, _size); Own("Struck", 0.8f, 1, 0.03f); break;
            case Told.Dodged: Own("DodgeBy", 0.9f); There(strikes, 0.3f, _size * 0.95f, 0.08f); break;
            case Told.Broke: Own("BreakFree", 0.95f); Voice("Hurt", 0.8f, 1, 0.15f); break;
            case Told.Shielded: Own("ShieldRing", 0.95f); There(strikes, 0.45f, _size); break;
            case Told.Finisher: Own("FinishBlow"); break;
            case Told.Ate: Own("EatBite", 0.75f); break;
            // by hand it is a prayer that was switched, and Frame sees that
            case Told.Prayed: if (e.Who != "") Own("PrayerSaves", 0.95f); break;
        }
    }

    /// <summary>Steps of one scale, so that whatever is made after whatever else still sounds like one game.</summary>
    static float Note(Skill s) => MathF.Pow(2, new[] { 0, 2, 4, 7, 9, 12, -3, -5 }[(int)s % 8] / 12f);

    // ---- every frame

    /// <param name="beds">How far loops step back under a voice.</param>
    /// <param name="warned">A warning has just sounded.</param>
    public void Frame(Vector3 at, Vector3 ahead, Vector3 right, float loud, float beds, bool speaking, bool warned, float dt)
    {
        (_loud, _hold, _at, _ahead, _right) = (loud, speaking, at, ahead, right); if (warned) _hush = 0.8f; _hush -= dt; _again -= dt; if ((_piled -= dt) < 0) _drops = 0;
        if (!_heard) { _heard = true; Load(); _coins = play.Hero.Has("coins"); _said = play.Hero.Praying.ToArray(); _handled = play.ByHand.When; }
        Fighting(dt); Working(beds, dt); Hands();
    }

    Fight? _fight; float _stroke, _drawn, _talk, _bites, _hurt, _wait, _spirit, _until; bool _swung, _sent, _pulled, _met, _wound;
    static float Clamp01(float x) => Math.Clamp(x, 0, 1);

    void Fighting(float dt)
    {
        var p = play; var f = p.Game.Fight; if (f == null) { _fight = null; _size = 1; return; }
        _foeAt = _at + _ahead * p.FoeAt - _right * (p.Riding.Across + 0.3f) + Vector3.UnitY * 1.2f;
        if (f != _fight)
        {
            (_fight, _being, _size) = (f, Beings[f.Foe.Id], f.Foe.Superior ? 0.88f : 1); sound.Load(Of(_being)); int tier = Tier(p); if (f.Style == Style.Magic) sound.Load(Spell(tier));
            (_stroke, _drawn, _swung, _sent, _pulled, _met, _wound, _spirit) = (0, f.Drawn, false, false, false, false, false, f.Spirit); (_wait, _talk, _bites, _hurt, _until) = (0.35f, 7, 3, 1, f.Until);
        }
        // its files may still be read when it turns round: it speaks up as soon as they are there, and nobody minds a second
        if (!_met && (_wait -= dt) <= 0) { _met = true; Voice("Talk", 1.1f); if (f.Foe.Boss || f.Foe.Superior) Voice("Wind", 0.6f, 0.95f, 0.9f); }
        if (p.Now.Effort > 0.1f) Strokes(f, dt);
        _hurt -= dt; _talk -= dt; _bites -= dt;
        // the big blow: it draws breath right after the warning, under it and not over it
        if (f.Until < Fight.Warned && _until >= Fight.Warned) _wound = false; _until = f.Until;
        if (f.Until < Fight.Warned - 0.5f && !_wound) { _wound = true; Voice("Wind", 0.85f); _talk = 5; }
        else if (f.Until < -2 && _talk <= 1) { Voice("Wind", 0.5f, 1.08f); _talk = 4; }                                                   // it has hold of somebody, and says so
        else if (_talk <= 0 && f.Until > Fight.Warned + 1.6f) { Voice("Talk", 0.6f); _talk = 7 + 6 * Chance; }
        // the small ones that wear a rider down
        if (_bites <= 0 && p.FoeAt < 9 && f.Until > 0.8f) { There(_being.Strikes, 0.26f, _size * 1.15f); _bites = 3.2f + 2.4f * Chance; }
        if (_spirit >= 1 && f.Spirit < 0.5f) { Own(f.Style switch { Style.Melee => "GreatCleave", Style.Ranged => "GreatPin", _ => "GreatDrain" }); Voice("Hurt", 1, 0.94f, 0.4f); _hurt = 3; }
        else if (_spirit < 1 && f.Spirit >= 1) Own("SpiritFull", 0.7f);
        _spirit = f.Spirit;
    }
    static int Tier(Play p) => Math.Clamp(p.Hero.Worn[(int)(p.Game.Fight?.Style ?? p.Hero.Style), (int)Slot.Weapon]?.Tier ?? 0, 0, 7);

    /// <summary>The rider's own blows, at the moments at which <see cref="Blows"/> shows them: a sword keeps its own time, bow and staff are as far as the rules say.</summary>
    void Strokes(Fight f, float dt)
    {
        var p = play; if (p.FoeAt >= 9) return; float loud = 0.4f + 0.35f * Clamp01(p.Now.Effort); int tier = Tier(p); float heavy = 1.06f - 0.022f * tier;
        if (f.Style == Style.Melee)
        {
            _stroke += dt / Game.Blows.Stroke; if (_stroke >= 1) (_stroke, _swung, _sent) = (_stroke - 1, false, false);
            if (!_swung && _stroke > 0.30f) { _swung = true; Own("SwordSwing", loud, heavy); }
            if (!_sent && _stroke > 0.40f) { _sent = true; Lands(1, 0.12f); }
            return;
        }
        float now = f.Drawn; bool bow = f.Style == Style.Ranged; string spell = "Spell" + Spells[tier];
        if (now < _drawn - 0.3f)
        {
            _pulled = false;
            if (bow) { Own("BowLoose", loud, heavy); There("ArrowStick", loud, 1, Game.Blows.Flight); Lands(0.45f, Game.Blows.Flight); }
            else { Own(spell + "Fly", loud); There(spell + "Hit", loud * 1.1f, 1, Game.Blows.Flight); Lands(0.35f, Game.Blows.Flight); }
        }
        else if (!_pulled && now > (bow ? 0.45f : 0.66f)) { _pulled = true; Own(bow ? "BowPull" : spell + "Cast", loud * (bow ? 0.7f : 0.6f), bow ? heavy : 1); }
        _drawn = now;
        void Lands(float share, float after)
        {
            There(_being.On, loud * share, _being.With == "IceCracks" ? 1.35f : 1, after); if (_being.With == "IceCracks") There("IceCracks", loud * share * 0.6f, 1, after);
            if (_hurt <= 0 && Chance < 0.35f && f.Until is > Fight.Warned + 0.3f or < 0) { Voice("Hurt", 0.75f, 1, after + 0.06f); _hurt = 3.5f; }
        }
    }

    // ---- work

    Work? _work; int _made, _halves, _beats, _done; string _call = ""; float _wrong; Hunt? _hunt;
    void Working(float beds, float dt)
    {
        var p = play; var w = p.Game.Work;
        // the last piece may end the work, so the one before is looked at first
        if (_work is { } old && old.Made > _made) { _made = old.Made; Piece(old.Job); }
        if (w != _work) { (_work, _made, _call, _beats, _wrong) = (w, w?.Made ?? 0, "", 0, 0); if (w != null) sound.Load(Of(Of(w.Job.Id))); }
        int half = (int)MathF.Floor(p.Turned / MathF.PI); bool step = half != _halves && p.Now.Cadence > 5; _halves = half;
        if (p.Game.Hunt is { } hunt) { if (hunt != _hunt) sound.Load(Of(Crafts["hunt"])); if (step) Strike(Crafts["hunt"], hunt.Phase.ToString(), 0); }
        _hunt = p.Game.Hunt; if (w == null) return;
        var craft = Of(w.Job.Id); string call = w.Way.At(w.Time).Call;
        if (craft.Goes is { } goes) Bed(goes, craft.Bed * (w.Job.Skill == Skill.Firemaking ? 0.35f + 0.65f * Clamp01((float)w.Time / 40) : 1), beds);
        if (call != _call) { _call = call; if (craft.Turns?.GetValueOrDefault(call) is { } turn && p.Now.Cadence > 5) Own(turn, 0.6f); }
        // a pan that is ridden too hard, or left alone, says so
        if (w.Job.Skill == Skill.Cooking) { _wrong = w.In ? 0 : _wrong + dt; if (_wrong > 4) { Own("PanBurns", 0.55f); _wrong = -4; } }
        if (step) Strike(craft, call, w.Job.Id[^1] is >= '0' and <= '7' and var t ? t - '0' : 0);
    }
    /// <summary>One foot is down: whatever is due falls with it. What is harder rock is a little deeper.</summary>
    void Strike(Craft craft, string call, int tier)
    {
        _beats++; foreach (var b in craft.Beats.GetValueOrDefault(call) ?? craft.Beats.GetValueOrDefault("") ?? []) if (_beats % b.Every == b.Off) Own(b.Sound, b.Loud * (0.9f + 0.2f * Chance), b.Pitch * (1.03f - 0.012f * tier));
    }
    void Piece(Job job)
    {
        var craft = Of(job.Id); _done++; Own(craft.Piece, craft.Loud); Own("PieceDone", 0.55f, Note(job.Skill), 0.22f);
        if (job.Skill == Skill.Woodcutting && _done % 4 == 0) Own("TreeFalls", 0.75f, 1.02f - 0.02f * (job.Id[^1] - '0'), 0.35f);
        if (job.Id.StartsWith("craft") && job.Out.Item == "coins") Falls("CoinsFew", 0.45f);
    }

    // ---- by hand

    int _coins; string[] _said = []; double _handled;
    void Hands()
    {
        var p = play; int coins = p.Hero.Has("coins"); if (coins != _coins && p.Game.Work == null && p.Game.Fight == null && _drops == 0 && Math.Abs(coins - _coins) > 9) Coins(Math.Abs(coins - _coins), 0.6f); _coins = coins;
        var praying = p.Hero.Praying; if (praying.Count != _said.Length || !praying.SetEquals(_said)) { if (praying.Except(_said).Any()) Own("PrayerOn", 0.75f); else if (p.Hero.PrayerLeft > 0) Own("PrayerOff", 0.6f); _said = [.. praying]; }
        if (p.ByHand is { } hand && hand.When != _handled) { _handled = hand.When; Own(hand.What switch { "Teleport" => "TeleportGo", "Alchemy" => "AlchemyTurns", "Bananas" => "GiftOfBananas", "Superheat" => "MetalMelts", "bury" => "BonesRest", _ => "ErrandDone" }, 0.85f); }
    }
}
