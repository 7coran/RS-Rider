using Rider.Rules;

namespace Rider.Game;

/// <summary>Who speaks besides the quests: passers-by, and what anybody may know about this rider and their earlier rides.</summary>
public sealed class Voices
{
    readonly Hearsay _told; readonly Hero _hero; readonly Passers _passers; readonly Random _dice = new(1); float _second;

    public Voices(Hero hero)
    {
        (_hero, _told) = (hero, new(hero, DateTime.Now));
        _passers = new(File.ReadAllText(Path.Combine(Start.Content, "lines", "passers.txt")));
        RideLog.Begin(hero, DateTime.Now);
    }

    public IEnumerable<Line> Say(IEnumerable<Line> lines) => _told.Say(lines);

    /// <summary>Once a frame; what somebody calls out now, or nothing.</summary>
    public Line? Step(Play p, float dt)
    {
        _told.OnFoot = p.Now.OnFoot;
        bool moving = p.Now.Pedalling;
        if (moving && (_second += dt) >= 1) { _second -= 1; RideLog.Second(_hero, DateTime.Now); }
        bool quiet = p.Said == null && p.Choices.Length == 0 && !p.Sheet && p.Game.Doing is Doing.Riding or Doing.Working;
        return _passers.Step(dt, moving, quiet, p.Game.Here, p.Roads.Wild(p.Riding.At), _told, _dice.NextSingle);
    }
}
