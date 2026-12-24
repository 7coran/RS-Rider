using Rider.Bike;
using Rider.Rules;
using SDL;
using Pace1 = Rider.Bike.Pack.Level;

namespace Rider.Game;

/// <summary>What somebody pressed last. The quick menu names the buttons of that one.</summary>
public enum Control : byte { Keys, Mouse, Bar, Clicker, Voice, Camera }

public sealed partial class Play
{
    JumpIn? _jump; public JumpIn Jump => _jump ??= new(this);

    /// <summary>
    /// The quick menu: while the game does the steering, one press shows all there is to jump into, one press begins it, and one press goes back to the ride. Games lie beside the ride, which goes on.
    /// Whatever is somewhere else is ridden to by itself, and when it is over the ride that was left goes on by itself. Two buttons are enough, legs never count, and whoever does nothing is left alone.
    /// </summary>
    public sealed class JumpIn(Play p)
    {
        /// <summary>One line of the menu.</summary>
        /// <param name="Away">It leaves the ride for a while.</param>
        public sealed record Row(string Name, string Icon, bool Away, Action Go);
        /// <summary>The ride that was left: with whom, or on which route.</summary>
        sealed record Left1(bool Just, Pace1? Group, string? Route, Func<bool> Goes);
        /// <summary>Seconds without a press after which it goes by itself, and seconds of quiet between the end of something and the way back.</summary>
        public const float Stays = 15, Quiet = 3; const int Most = 9;

        public Row[] Rows { get; private set; } = []; public int At { get; private set; } public bool Shown { get; private set; }
        /// <summary>Seconds until it goes.</summary>
        public float Left { get; private set; }
        public Control By { get; private set; }
        /// <summary>Nothing else lies on the screen, told by whoever draws it.</summary>
        public Func<bool> Clear = () => true;
        Left1? _left; float _since, _quiet, _arm; bool _middle; double _keyed = -9, _armed; string _last = "";

        /// <summary>The game takes the turns: that is when the menu is there.</summary>
        public bool Automatic => p.JustRiding || p.Travels || p.Trips || Away || p.Routes.Outing != null;
        /// <summary>Something that was picked here is under way, and a ride waits for it.</summary>
        public bool Away => _left != null;
        /// <summary>A game picked here, on a ride where none are offered.</summary>
        public bool Plays { get; private set; }
        /// <summary>Somebody talks and the buttons belong to that. What is told beside the ride goes on without them.</summary>
        bool Talked => p.Said != null && !p.Goes;
        /// <summary>Left and right answer a question first. It answers itself after ten seconds, also behind the open menu.</summary>
        bool Asked => p.Choices.Length > 0;
        /// <summary>It can be opened now.</summary>
        public bool Free => Automatic && Clear() && !p.Testing && !p.Paused && !p.Sheet && !p.Reading && !p.Menu.Shown && (p.Choices.Length == 0 || p.Goes) && p.Game.Doing == Doing.Riding;
        /// <summary>One press goes back: out of a game, off the board, or away from what was picked.</summary>
        public bool Returns => p.Side is { Shown: true, Stage: not PastimeStage.Offer } || p.Chess.Wanted && Automatic || Away;

        // ---- the buttons as they are called on whatever is in the hands

        /// <summary>What opens it and goes back.</summary>
        public string Opener => By switch { Control.Clicker => Away || Returns ? "" : "Either button", Control.Bar => p.Company != null && !Returns ? "Left or right" : "Back button", Control.Camera => "Both hands up", _ => "Z" };
        public string NextBy => By switch { Control.Keys => "Down", Control.Clicker => "Back button", Control.Camera => "Left arm", Control.Bar => "Left button", _ => "" };
        public string TakeBy => By switch { Control.Keys => "Enter", Control.Clicker => "Forward button", Control.Camera => "Right arm", Control.Bar => "Right button", _ => "" };

        // ---- opening, choosing, going

        public bool Open()
        {
            if (Shown || !Free) return Shown; if (p.Side is { Shown: true } g) g.Leave(); Rows = [.. List().Take(Most)]; if (Rows.Length == 0) return false;
            // what was picked last stands ready: whoever plays the same game each time presses twice
            (Shown, Left, _since, _middle, p.Card) = (true, Stays, 0, false, null); At = Away ? 0 : Math.Max(0, Array.FindIndex(Rows, r => r.Name == _last)); return true;
        }
        public void Close() => Shown = false;
        public void Take(int row, Control? by = null) { if (by is { } b) By = b; if (!Shown || row < 0 || row >= Rows.Length) return; Close(); var r = Rows[row]; if (r.Name != Homeward) _last = r.Name; r.Go(); }
        void Step1(int by) => (At, Left) = ((At + by + Rows.Length) % Rows.Length, Stays);
        const string Homeward = "Back to the ride";

        IEnumerable<Row> List()
        {
            if (Away) yield return new(Homeward, "icon_bike", false, Back);
            if (p.Side is { } side)
            {
                foreach (var g in Enum.GetValues<Pastime>()) { var (name, _, icon, _) = SideGames.About[(int)g]; yield return new(name, icon, false, () => { Plays = true; side.Begin(g); }); }
                foreach (var g in side.Guests) yield return new(g.Name, g.Icon, false, g.Open);
            }
            // nobody leaves a race that counts for a chicken
            if (p.Routes.Race != null && p.Company == null) yield break;
            HashSet<string> had = []; int n = 0;
            foreach (var d in p.QuickDeeds().Where(d => d.Stops.Length > 0)) if (n < (Away ? 2 : 3) && had.Add(d.Icon)) { n++; yield return new(d.Icon == "tab_quests" ? "Quest: " + d.Name : d.Name, d.Icon, true, () => Goes(d.Go, () => p.Tour is { On: true, Quick: true })); }
            _ = p.QuickRides(); if (p.QuickRace is { } race) yield return new("Race: " + race.Name, race.Icon, true, () => Goes(race.Go, () => p.Routes.Race is { Pack: null }));
        }

        /// <summary>Off to something, and the ride is remembered. From one thing to the next it is still the first ride that waits.</summary>
        void Goes(Action go, Func<bool> still)
        {
            var ride = _left ?? new(p.JustRiding, p.Company?.Pack!.Level, p.Routes is { Now: not RouteRide.Stage.None, Track: { } t } && (p.Routes.Race == null || p.Routes.Outing != null) ? t.Route.Id : null, still);
            _left = null; if (p.Routes.Now != RouteRide.Stage.None) p.Routes.Leave(); if (p.Tour is { On: true, Quick: true }) p.Tour.Stop();
            go(); p.Card = null; (_left, _quiet) = (ride with { Goes = still }, 0); if (!still()) Back();
        }
        /// <summary>Back to the ride that was left, at once and from wherever.</summary>
        public void Back()
        {
            if (_left is not { } ride) return; _left = null; Close(); p.Sheet = false;
            if (p.Game.Doing is Doing.Working or Doing.Fighting or Doing.Hunting) { p._left = p.Here; p.Game.Leave(); }
            if (p.Routes.Race != null) p.Routes.Leave(); if (p.Tour is { On: true, Quick: true }) p.Tour.Stop();
            var route = p.Routes.All.Concat(p.Routes.Outings).FirstOrDefault(r => r.Id == ride.Route);
            if (ride.Group is { } level && p.Automatic(level, route)) { p.Card = null; return; }
            if (ride.Just) p.JustRide(); else { p.Adventure(); if (p.Tour is { On: true, Held: true }) p.Tour.GoOn(); }
            if (route != null && p.Routes.Now == RouteRide.Stage.None) { p.Routes.Begin(route, true); if (ride.Just) p.JustRide(); } p.Card = null;
        }

        /// <summary>The one button: opens, shuts, or goes back. False when it has nothing to do with this.</summary>
        public bool Button()
        {
            if (Shown) { Close(); return true; }
            if (p.Chess.Wanted && Automatic) { p.Chess.Shut(); return true; }
            if (p.Side is { Shown: true, Stage: not PastimeStage.Offer } g) { g.Leave(); return true; }
            if (Away) { Back(); return true; }
            return Free && Open();
        }

        // ---- every frame

        public void Step(float dt)
        {
            _since += dt; if (Plays && p.Side is not { Shown: true }) Plays = false;
            if (Shown && ((Left -= dt) <= 0 || !Free)) Close();
            if (_left is not { } ride) return;
            // through the other door by hand, or off with a group: that is the ride now
            if (p.JustRiding && p.Routes.Race is not { Pack: null } && ride.Goes()) { _left = null; return; }
            if (ride.Goes()) { _quiet = 0; return; }
            if (p.JustRiding && p.Routes.Now != RouteRide.Stage.None) { _left = null; return; }
            bool quiet = p.Game.Doing == Doing.Riding && p.Said == null && p._lines.Count == 0 && p.Choices.Length == 0 && !p.Sheet && !p.Reading && !p.Menu.Shown && Clear();
            if (quiet && (_quiet += dt) > Quiet) Back();
        }
        /// <summary>An arm to the left goes on, one to the right begins, also in the games; for as long, the arms steer nothing. Only in front of the camera: there they are the buttons.</summary>
        internal void Arms()
        {
            float dt = (float)Math.Clamp(p.Time - _armed, 0, 0.1); _armed = p.Time;
            if (!p.Now.OnFoot || p.ByKeys || !Shown && p.Side is not { Listens: true, Stage: not PastimeStage.Offer }) return;
            float s = p.Now.Steer; p.Now = p.Now with { Steer = 0 }; if (MathF.Abs(s) < 0.3f) { (_middle, _arm) = (true, 0); return; }
            if (!_middle || MathF.Abs(s) < 0.6f || (_arm += dt) < 0.3f) return; (_middle, _arm, By) = (false, 0, Control.Camera); var press = s < 0 ? Rider.Bike.Press.Left : Rider.Bike.Press.Right; if (Shown) Press(press); else p.Side!.Press(press);
        }

        // ---- presses

        /// <summary>A button of the bike or a key that stands for one. True when it was meant for this.</summary>
        public bool Press(Press press)
        {
            if (p.Time - _keyed > 0.25) By = p.Now.OnFoot && !p.ByKeys ? Control.Camera : Control.Bar;
            if (Shown)
            {
                if (p.Side?.Levers == true && press is Rider.Bike.Press.ShiftDown or Rider.Bike.Press.ShiftUp && p.Side?.Levers == true) press = press == Rider.Bike.Press.ShiftUp ? Rider.Bike.Press.Right : Rider.Bike.Press.Left;
                switch (press)
                {
                    case Rider.Bike.Press.Left or Rider.Bike.Press.Down or Rider.Bike.Press.UTurn: Step1(1); return true;
                    case Rider.Bike.Press.Up: Step1(-1); return true;
                    // the second half of a double press doesn't begin what nobody has read yet
                    case Rider.Bike.Press.Right or Rider.Bike.Press.Ok: if (_since > 0.35f) Take(At); return true;
                    case Rider.Bike.Press.ShiftUp or Rider.Bike.Press.ShiftDown: return false;
                    default: Close(); return true;
                }
            }
            if (press == Rider.Bike.Press.Back) return (Away && !p.Sheet && !p.Menu.Shown && Clear() || p.Side is { Shown: true, Stage: not PastimeStage.Offer } || Free && !Talked && !p.Side_()) && Button();
            // two buttons that steer nothing just now have nothing better to do
            return press is Rider.Bike.Press.Left or Rider.Bike.Press.Right && !Talked && !Asked && !p.Side_() && MathF.Abs(p.Now.Steer) < 0.05f && Free && Open();
        }

        static readonly SDL_Scancode[] s_numbers = [.. Enumerable.Range(0, Most).Select(i => SDL_Scancode.SDL_SCANCODE_1 + i)];
        static readonly SDL_Scancode[] s_keys = [SDL_Scancode.SDL_SCANCODE_E, SDL_Scancode.SDL_SCANCODE_RETURN, SDL_Scancode.SDL_SCANCODE_BACKSPACE, SDL_Scancode.SDL_SCANCODE_UP, SDL_Scancode.SDL_SCANCODE_DOWN, SDL_Scancode.SDL_SCANCODE_LEFT, SDL_Scancode.SDL_SCANCODE_RIGHT, .. s_numbers];
        /// <summary>The keys that aren't buttons of a bike: numbers, arrows, and the two of a presentation clicker. True when one was meant for this.</summary>
        internal bool Keyed(Func<SDL_Scancode, bool> hit)
        {
            const SDL_Scancode L1 = SDL_Scancode.SDL_SCANCODE_LEFT, L2 = SDL_Scancode.SDL_SCANCODE_PAGEUP, R1 = SDL_Scancode.SDL_SCANCODE_RIGHT, R2 = SDL_Scancode.SDL_SCANCODE_PAGEDOWN;
            bool clicks = hit(L2) || hit(R2); if (clicks) (By, _keyed) = (Control.Clicker, p.Time); else if (s_keys.Any(hit)) (By, _keyed) = (Control.Keys, p.Time);
            if (!Shown) return clicks && p.Side is not { Listens: true } && !Talked && !Asked && Free && Open();
            if (Array.FindIndex(s_numbers, k => hit(k)) is >= 0 and var row) { Take(row); return true; }
            return (hit(L1) || hit(L2)) && Press(Rider.Bike.Press.Left) || (hit(R1) || hit(R2)) && Press(Rider.Bike.Press.Right);
        }
        /// <summary>The key Z.</summary>
        public void Key() { Hears(Control.Keys); Button(); }
        /// <summary>The mouse was used, or something was said.</summary>
        public void Hears(Control by) => (By, _keyed) = (by, p.Time);
    }
    /// <summary>A short game or its offer has the two buttons.</summary>
    bool Side_() => Side is { Shown: true };
}

/// <summary>Keeps the time of the quick menu.</summary>
sealed class JumpExtra : Extra
{
    public override IEnumerable<Shortcut> Keys => [new(SDL_Scancode.SDL_SCANCODE_Z, "Z", "jump in, go back", () => S.Play.Jump.Key())];
    protected override void Opened() => S.Play.Jump.Clear = () => S.Rides && S.Screen.Pane == Old.Pane.None && !S.Foot.Asks;
    public override void Frame(float dt) { if (S.Rides) S.Play.Jump.Step(dt); }
}
