using System.Net;
using Sapien.Net;
using Sapien.Online;
using Sapien.Player;

namespace Sapien.Game;

/// <summary>
/// The line to a server far away (<see cref="Link"/>, Engine/Server/Net), as the game wants it. The line runs this player along with the
/// game, so that a correction arrives as the state of the newest tick, already played on from the server's word.
/// </summary>
/// <param name="clock">Seconds that never stand still, whatever the game does.</param>
/// <param name="on">Makes the line to the next server when this one sends the player on; null = stay out.</param>
/// <param name="again">Makes a new line after this one broke, signing in anew where that is needed. It may wait: it runs beside the game. Null = stay out.</param>
sealed class NetLink(Link link, Func<double> clock, Func<Link, Link>? on = null, Func<Link>? again = null) : ILink
{
    Task<Link>? _next;
    double _tryAt, _pause;
    bool _broken;

    public string? Trouble { get; private set; }

    /// <summary>After a server broke down or the way there did: knocks until somebody opens, or says that this player is not to come back.</summary>
    void Mend()
    {
        if (link.State == LinkState.Playing) { if (_broken) (_broken, Trouble) = (false, null); return; }
        if (again == null || link.State is not (LinkState.Lost or LinkState.Refused)) return;
        if (link.State == LinkState.Refused && link.Refusal is not (Refusal.Full or Refusal.BadTicket or Refusal.Elsewhere))
        {
            Trouble = link.Refusal switch
            {
                Refusal.OtherVersion => "The server runs a newer version of the game now. Start the game again.", Refusal.TakenOver => "Somebody plays this account somewhere else now.",
                _ => "The server does not let you back in.",
            };
            return;
        }
        if (!_broken) (_broken, _pause, _tryAt) = (true, 1, _now);
        Trouble = link.State == LinkState.Refused && link.Refusal == Refusal.Full ? "The server is full. Trying again until there is room." : "The server does not answer. Your character is saved. Trying to get back in.";
        if (_next == null)
        {
            if (_now >= _tryAt) _next = Task.Run(again);
            return;
        }
        if (!_next.IsCompleted) return;
        // everybody of a server that broke down comes at once: each waits a little longer than the last time, and no two alike
        _tryAt = _now + _pause * (0.75 + 0.5 * Random.Shared.NextDouble());
        _pause = Math.Min(_pause * 1.6, 15);
        if (_next.IsCompletedSuccessfully)
        {
            link.Dispose();
            link = _next.Result;
            (_anew, _news) = (true, false);
        }
        else _ = _next.Exception;
        _next = null;
    }

    bool _anew;
    double _now;
    bool _news;

    public int Me => link.Me;
    public Figure Figure => Figure.From(link.Private.Kind, link.Private.Mine);
    public int StartTick => link.Tick;
    public double Pace => link.Pace;
    public void Dispose() { link.Dispose(); _next?.ContinueWith(t => t.Result.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion); }

    /// <summary>Knocks and waits until the server lets this player in.</summary>
    /// <param name="meanwhile">Lets time go by.</param>
    public OwnNews Join(Action meanwhile)
    {
        while (link.State == LinkState.Joining || link.State == LinkState.SentOn && on != null) { Frame(); meanwhile(); }
        _anew = false;
        if (link.State != LinkState.Playing) throw new IOException(link.State == LinkState.Refused ? $"The server said no: {link.Refusal}" : "The server does not answer");
        return News;
    }

    public void Frame()
    {
        _now = clock();
        link.Poll(_now);
        if (link.State == LinkState.SentOn && on != null)
        {
            var last = link;
            link = on(last);
            last.Dispose();
            (_anew, _news) = (true, false);
        }
        Mend();
        if (link.State == LinkState.Playing) link.Show(_now);
    }

    public bool Anew(out OwnNews news)
    {
        bool now = _anew && link.State == LinkState.Playing;
        news = now ? News : default;
        if (now) _anew = false;
        return now;
    }

    public void Send(int tick, in PlayerInput input)
    {
        // out of step: the game asks for StartTick before its next one
        if (tick != link.Tick || link.State != LinkState.Playing || _anew) return;
        var ev = default(PlayerEvents);
        link.Step(_now, input, null, ref ev);
    }

    public void Poll() { link.Poll(_now); _news = link.State == LinkState.Playing && !_anew; }

    OwnNews News => new() { Tick = link.Tick - 1, State = link.Mine, Kit = link.Kit, Race = (byte)link.Private.Kind, Woman = link.Private.Kind >> 8 != 0, Health = link.Private.Health, MaxHealth = link.Private.MaxHealth, Lost = link.Private.Lost, LostEnd = link.Private.LostEnd, DownEnd = link.Private.DownEnd };

    public bool Own(out OwnNews news)
    {
        news = _news ? News : default;
        (bool had, _news) = (_news, false);
        return had;
    }

    public double Shown(double ownTick) => link.View;
    public void Beside(in PlayerInput input, System.Numerics.Vector3 at, ref Bystanders near) => link.Beside(in input, at, ref near);

    public void See(double shown, List<BodyNews> into)
    {
        into.Clear();
        foreach (int id in link.InSight)
        {
            if (!link.Get(id, shown, out var o)) continue;
            FoeWire.Read(in o, out var foe);
            bool husk = GameServer.IsHusk(in o, out ushort person);
            var raider = !o.Player && o.Kind == 0 && foe.Id == 0 ? Sparrer.Read(o.Dress[1]) : default;
            into.Add(new()
            {
                Id = id, Kind = o.Player && o.Mode == MotorMode.Beast ? (Sapien.Combat.BodyKind)o.Pose : GameServer.Beast(in o), Foe = foe, Side = o.Side, Race = husk ? (byte)person : o.Race, Woman = husk ? person >> 8 != 0 : o.Woman, Wears = husk ? Outfit.Read(in o.Dress) : Outfit.Read(in o), Figure = husk ? Figure.From(person, o.Shape) : o.Player ? Figure.From(o.Kind, o.Shape) : default, Party = o.Party, Feet = o.Feet, Velocity = o.Velocity, Yaw = o.Facing, Health = o.Is(Seen.Dead) ? 0 : o.Health, MaxHealth = o.MaxHealth, Level = o.Side == Sapien.Combat.Side.Monsters ? o.Dress[0] : 0,
                Grounded = o.Is(Seen.Grounded), OnWall = o.Is(Seen.OnWall), Sliding = o.Is(Seen.Sliding), Dashing = o.Is(Seen.Dashing), Aiming = o.Is(Seen.Aiming), Reloading = o.Is(Seen.Reloading), WideOpen = o.Is(Seen.WideOpen), Down = o.Is(Seen.Down), WindingUp = o.Is(Seen.WindingUp), Primed = o.Is(Seen.Primed), Raider = raider.look, Coils = raider.coils, Flies = raider.flies, Mode = o.Mode, Pose = o.Mode == MotorMode.Beast ? 0 : o.Pose,
                Jumps = o.Jumps, Rounds = o.Rounds, Pitch = o.Pitch, Weapon = o.Weapon, OffWeapon = o.OffWeapon, Main = o.Main, Off = o.Off, Move = o.Move, MainStart = o.MainStart, OffStart = o.OffStart, MoveStart = o.MoveStart,
            });
        }
    }

    public bool Read([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out byte[]? letter)
    {
        bool any = link.Read(out var came);
        letter = any ? came : null;
        return any;
    }

    public bool Heard(ref Sapien.Courses.Doings doings) => link.Heard(ref doings);
    public bool Write(ReadOnlySpan<byte> letter) => link.Write(letter);
    public bool Owned(ref Sapien.Loot.Goods goods) => link.Owned(ref goods);
    public bool Traded(ref Sapien.Loot.TradeNews news) => link.Traded(ref news);
    public bool Marketed(ref Sapien.Market.MarketNews news) => link.Marketed(ref news);
    public bool Sensed(ref Sapien.Senses.SenseSlots news) => link.Sensed(ref news);
    public bool Banked(ref Sapien.Loot.BankNews news) => link.Banked(ref news);
    public bool Raided(ref Sapien.Loot.RaidGoods goods, ref Sapien.Loot.RaidScene scene) => link.Raided(ref goods, ref scene);

    public bool Next(out Note note)
    {
        if (link.NextThing(out int slot))
        {
            var t = link.Things[slot];
            note = new() { Kind = NoteKind.Placed, Tick = link.Tick, By = t.By, Number = slot, Thing = t.Kind, At = t.A, B = t.B, Start = t.Start, End = t.End, Skill = t.Skill };
            return true;
        }
        if (link.NextAlarm(out var alarm))
        {
            note = new() { Kind = NoteKind.Alarm, Tick = alarm.Tick, At = alarm.At, Amount = alarm.Reach };
            return true;
        }
        while (link.Next(out var h))
        {
            note = new() { Tick = h.Tick, By = h.By, Who = h.Who, Number = h.Number, Amount = h.Amount, How = h.How, At = h.At, Way = h.Way, Marks = h.Marks, Skill = h.Skill, End = h.Until, Periodic = h.Periodic };
            switch (h.What)
            {
                case What.Game: (note.Kind, note.Foe) = (NoteKind.Foe, FoeWire.Read(in h, link.Me)); break;
                case What.ShotLeft:
                    note.Kind = NoteKind.ShotLeft;
                    note.Shot = new() { Who = h.By, Skill = h.Skill, Weapon = h.Weapon, Style = h.Style, From = h.At, Velocity = h.Way, Gravity = h.Gravity, Seconds = h.Seconds, RopeFrom = h.End };
                    break;
                case What.ShotEnded: note.Kind = NoteKind.ShotEnded; break;
                case What.Round: note.Kind = NoteKind.Round; break;
                case What.Hurt: note.Kind = NoteKind.Hurt; break;
                case What.Healed: note.Kind = NoteKind.Healed; break;
                case What.Channelled: (note.Kind, note.By) = (NoteKind.Channelled, h.From); break;
                case What.Twisted: (note.Kind, note.Twists) = (NoteKind.Twisted, h.Twists); break;
                default: continue; // nothing the game shows yet
            }
            return true;
        }
        note = default;
        return false;
    }
}
