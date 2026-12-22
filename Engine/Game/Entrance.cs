using System.Numerics;
using Sapien.Abilities;
using Sapien.Accounts;
using Sapien.Engine;
using Sapien.Interface;
using Sapien.Motion;
using Sapien.Player;

namespace Sapien.Game;

/// <summary>
/// Before the game: choosing a character, making one, renaming and deleting. The body stands in the world itself, at the place where a new player
/// arrives, drawn as it will be drawn in the game. The screens show what is here and call what is here; whether something may be is the server's to say (<see cref="Lobby"/>).
/// </summary>
sealed class Entrance
{
    readonly People _people;
    readonly Looks _looks;
    readonly Lobby _lobby;
    readonly ISolids _solids;
    readonly Vector3 _at;
    readonly float _yaw;
    readonly Random _random;
    double _now;
    float _turn, _turned, _zoom, _zoomed, _far = Far;
    int _news;
    string _asked = "", _name = "";
    double _typed = -1;
    bool _playNew;
    byte _made;

    /// <summary>The character being made; null while choosing among those there are.</summary>
    public Draft? New { get; private set; }
    /// <summary>Those who can be played, the last played first, and the deleted ones that can still be brought back.</summary>
    public readonly List<Listed> Here = [], Gone = [];
    /// <summary>Which of <see cref="Here"/>; -1 when there is nobody.</summary>
    public int Chosen { get; private set; } = -1;
    /// <summary>In a full set of armour with a weapon, to see how it sits.</summary>
    public bool Armoured;
    /// <summary>The place of the character to play with, once that is settled.</summary>
    public byte? Play { get; private set; }
    /// <summary>The player wants out of the game.</summary>
    public bool Left { get; private set; }
    /// <summary>The list has come, or it never will (<see cref="Trouble"/>).</summary>
    public bool Ready => _lobby.Ready || _lobby.Trouble != null;
    /// <summary>The server is asked something; buttons wait.</summary>
    public bool Busy => _lobby.Busy;
    /// <summary>A character is on its way to being made.</summary>
    public bool Making => _playNew;
    /// <summary>Goes up when <see cref="Here"/> or <see cref="Gone"/> are others than before.</summary>
    public int Lists => _news;
    /// <summary>What went wrong last, in a sentence; "" for nothing.</summary>
    public string Trouble { get; private set; } = "";
    /// <summary>What is wrong with the name being typed; "" while nothing is known to be. <see cref="NameFree"/>: the server says it can be had.</summary>
    public string NameTrouble { get; private set; } = "";
    public bool NameFree { get; private set; }

    /// <summary>Metres the camera stands off, at most and at least.</summary>
    const float Far = 5.5f, Nearest = 1.6f;
    /// <summary>Seconds after the last letter until the server is asked about a name.</summary>
    const double Pause = 0.35;

    /// <param name="yaw">What the body stands before: see <see cref="Stand"/>.</param>
    public Entrance(People people, Looks looks, Lobby lobby, ISolids solids, Vector3 at, float yaw, int seed)
    {
        (_people, _looks, _lobby, _solids, _at, _yaw, _random) = (people, looks, lobby, solids, at, yaw, new(seed));
        _people.Ground = new Footground(solids);
    }

    /// <summary>
    /// Where the body stands, near where new players arrive: in the sun, with it on the side of the face, room for the camera, and a wide view behind.
    /// </summary>
    /// <param name="sun">The way to the sun.</param>
    public static (Vector3 at, float yaw) Stand(ISolids solids, Vector3 near, float yaw, Vector3 sun)
    {
        float lit = MathF.Atan2(-sun.X, -sun.Z) * Maths.ToDegrees, best = 0f;
        var found = (near, yaw);
        for (int ring = 0; ring <= 4; ring++)
            for (int spot = 0; spot < (ring == 0 ? 1 : 8); spot++)
            {
                var from = near + Maths.Look(spot * 45f, 0f) * ring * 4f + Vector3.UnitY * 2.5f;
                if (!solids.Ray(from, -Vector3.UnitY, 5f, out var ground) || ground.Normal.Y < 0.98f || !Flat(ground.Point)) continue;
                var chest = ground.Point + Vector3.UnitY * 1.3f;
                if (solids.Ray(chest, sun, 300f, out _)) continue;
                foreach (float turn in (ReadOnlySpan<float>)[35f, -35f, 50f, -50f, 20f, -20f])
                {
                    if (solids.Ray(chest, -Maths.Look(lit + turn, 0f), Far + 0.6f, out _)) continue;
                    float open = 0f;
                    foreach (float off in (ReadOnlySpan<float>)[-16f, -8f, 0f, 8f, 16f]) open += solids.Ray(chest, Maths.Look(lit + turn + off, 0f), 70f, out var wall) ? wall.Far : 70f;
                    open -= ring * 12f;
                    if (open > best) (best, found) = (open, (ground.Point, lit + turn));
                }
            }
        return found;

        // no step or kerb under a foot, and none that hides them from the camera
        bool Flat(Vector3 at)
        {
            for (int i = 0; i < 16; i++)
                if (!solids.Ray(at + Maths.Look(i * 45f, 0f) * (i < 8 ? 0.45f : 1.1f) + Vector3.UnitY, -Vector3.UnitY, 1.3f, out var g) || MathF.Abs(g.Point.Y - at.Y) > 0.06f) return false;
            return true;
        }
    }

    // ---------------------------------------------------------------- what the buttons do

    public void Choose(int i) { if ((uint)i < (uint)Here.Count) (Chosen, _turn, Trouble) = (i, 0f, ""); }
    public void Enter() { if (New == null && Chosen >= 0 && !Busy) Play = Here[Chosen].Place; }
    public void Rename(int i, string name) { if ((uint)i < (uint)Here.Count) _lobby.Rename(Here[i].Number, name); }
    public void Delete(int i, string typed) { if ((uint)i < (uint)Here.Count) _lobby.Delete(Here[i].Number, typed); }
    public void BringBack(int i) { if ((uint)i < (uint)Gone.Count) _lobby.BringBack(Gone[i].Number); }

    public void Begin()
    {
        New = new Draft((f, kind, n) => _looks.Has(in f, kind, n));
        // the first body differs from time to time, so that nobody takes one race for the usual one
        var all = Enumerable.Range(1, (int)PlayRace.Count - 1).Where(r => Playable((PlayRace)r)).ToArray();
        if (all.Length > 0) New.Choose((PlayRace)all[_random.Next(all.Length)], _random.Next(2) == 1);
        (_turn, _zoom, Trouble) = (0f, 0f, "");
        Typed("");
    }

    /// <summary>A race can be made as soon as there is a body for it.</summary>
    public bool Playable(PlayRace race) => _looks.Has(race);

    /// <summary>The name as it is being typed, for somebody new or for the chosen one.</summary>
    public void Typed(string name)
    {
        _name = name;
        if (New != null) (New.Name, Trouble) = (name, "");
        (NameFree, NameTrouble, _typed) = (false, "", name.Length > 0 ? _now + Pause : -1);
    }

    public void Create()
    {
        if (New == null || _playNew) return;
        Trouble = "";
        _playNew = true;
        _lobby.Make(new() { Name = New.Name, Class = New.Class, Figure = New.Figure });
    }

    public void Randomize() => New?.Random(_random);

    /// <summary>From making to choosing, and from there out of the game.</summary>
    public void Back()
    {
        if (New != null && Here.Count > 0) (New, _turn, _zoom, Trouble) = (null, 0f, 0f, ""); else Left = true;
    }

    public void Turned(float degrees) => _turn += degrees;
    public void Straight() => _turn = 0f;
    /// <summary>In steps of the mouse wheel: from the whole body to the face.</summary>
    public void Zoomed(float steps) => _zoom = Math.Clamp(_zoom + steps * 0.2f, 0f, 1f);

    // ---------------------------------------------------------------- each picture

    /// <summary>Moves everything on and says where the camera is.</summary>
    /// <param name="figure">Where on the screen the body should stand, in panel units; nothing = in the middle of the whole picture.</param>
    public Eye Frame(float dt, Area figure, Vector2 screen)
    {
        _now += dt;
        _lobby.Poll(_now);
        if (_lobby.News != _news) List();
        if (_lobby.Told(out var wish, out var verdict, out byte number))
        {
            Trouble = Lobby.Say(verdict);
            if (wish == DeskWish.Make) { if (verdict == Verdict.Ok) _made = number; else _playNew = false; }
        }
        if (_lobby.Trouble is { } over) Trouble = over;
        if (_typed >= 0 && _now >= _typed) { (_typed, _asked) = (-1, _name); _lobby.Check(_asked); }
        if (_lobby.Name is { } known && known.name == _name && _asked == _name) (NameTrouble, NameFree) = (Lobby.Say(known.verdict), known.verdict == Verdict.Ok);

        var (body, sliders, has) = Shape();
        _turned += (_turn - _turned) * Math.Min(1f, dt * 14f);
        _zoomed += (_zoom - _zoomed) * Math.Min(1f, dt * 9f);
        float head = 1.7f;
        if (has)
        {
            _people.Dress(0, body!, sliders);
            var picks = (New?.Figure ?? Here[Chosen].Who.Figure).Picks;
            _people.Wear(0, _looks.Trying(Armoured, in picks));
            var s = new State { At = _at, Yaw = _yaw + 180f + _turned, Is = Is.Grounded, Health = 1f, RunSpeed = 6.2f, SprintSpeed = 9.5f, Wall = Vector3.UnitX };
            if (Armoured) s.Main = InHand(New?.Class ?? Here[Chosen].Who.Class);
            _people.Show(0, s);
            head = body!.Body(sliders).Rest[Bone.Head].Y;
        }
        else _people.Hide(0);
        var eye = Camera(figure, screen, head, dt);
        _people.Update(eye.At, dt);
        return eye;
    }

    static Held InHand(SkillClass c) => c switch
    {
        SkillClass.Archer => Held.Bow, SkillClass.Gunner => Held.Rifle, SkillClass.Melee => Held.Blade, _ => Held.Staff,
    };

    (PersonModel? model, Sliders sliders, bool has) Shape()
    {
        if (New == null && Chosen < 0) return default;
        var f = New?.Figure ?? Here[Chosen].Who.Figure;
        return (_looks.Of(0, (byte)f.Race, f.Female), GameView.Shape(in f), true);
    }

    void List()
    {
        _news = _lobby.News;
        byte before = Chosen >= 0 && Chosen < Here.Count ? Here[Chosen].Number : (byte)0;
        bool had = Chosen >= 0;
        Here.Clear(); Gone.Clear();
        foreach (var c in _lobby.All) (c.Deleted ? Gone : Here).Add(c);
        int same = had ? Here.FindIndex(c => c.Number == before) : -1;
        Chosen = same >= 0 ? same : Here.Count > 0 ? 0 : -1;
        if (_playNew && Here.FindIndex(c => c.Number == _made) is >= 0 and var made)
        {
            // whoever was just made is the one to play
            (_playNew, New, Chosen) = (false, null, made);
            Play = Here[made].Place;
        }
        else if (Here.Count == 0 && New == null) Begin();
    }

    /// <summary>In front of the body, which stands in the middle of its room on the screen. Closer up the head comes to the middle.</summary>
    Eye Camera(Area figure, Vector2 screen, float head, float dt)
    {
        if (figure.W <= 0f) figure = new(0f, 0f, screen.X, screen.Y);
        float near = _zoomed * _zoomed * (3f - 2f * _zoomed), crown = head * 1.16f;
        // metres from the top of the body's room to its bottom, and what is in its middle. A dwarf stays smaller than an orc, though not by all of it
        float whole = (crown + 2.15f) * 0.5f, seen = Maths.Lerp(whole * 1.22f, 0.42f * head, near), middle = Maths.Lerp(whole * 0.5f, head * 1.015f, near);
        var ahead = Maths.Look(_yaw, 0f);
        var right = Vector3.Cross(Vector3.UnitY, ahead);
        float unit = seen / figure.H, side = (figure.Middle.X - screen.X / 2f) * unit, up = (figure.Middle.Y - screen.Y / 2f) * unit;
        var to = _at + Vector3.UnitY * middle;
        float want = Maths.Lerp(Far, 2.6f, near), room = _solids.Ray(to, -ahead, want + 0.3f, out var wall) ? Math.Clamp(wall.Far - 0.3f, Nearest, want) : want;
        _far += (room - _far) * Math.Min(1f, dt * 10f);
        return Renderer.Camera(to - ahead * _far - right * side + Vector3.UnitY * up, ahead, 2f * MathF.Atan(unit * screen.Y / 2f / _far) / Maths.ToRadians, 0.1f, (float)_now);
    }
}
