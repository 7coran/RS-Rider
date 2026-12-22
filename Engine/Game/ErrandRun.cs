using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Sapien.Engine;
using Sapien.Interface;
using Sapien.Loot;
using Sapien.World;

namespace Sapien.Game;

/// <summary>
/// The running game without a window, by a script of words apart by semicolons (<c>-do "go=Market Hall;use;press=Sell;pic=sell"</c>): walks to places and
/// presses what a player would press, so that a window is tried with the server's answers and not only looked at.
/// <c>go=PLACE</c> or <c>go=x,z</c> runs there in a straight line (at the undercroft also <c>go=Sexton</c> and the other givers, <c>go=Locker</c>), <c>use</c> is E (also for somebody who wants to trade), <c>open=NAME</c> any window (<see cref="Windows.All"/>), <c>press=NAME</c> clicks what
/// the open window calls that, <c>double=NAME</c> twice, <c>right=NAME</c> with the other button, <c>drag=NAME&gt;NAME</c> from one to the other (a name is also any words
/// the window shows, <c>press=Take it on</c>), <c>key=J</c> a key for a place in the skill book that waits for one, <c>read</c> prints all words of the window (of the skill book only its last answer), <c>type=TEXT</c>, <c>enter</c>, <c>escape</c>, <c>wait=SECONDS</c>, <c>pic=NAME</c>, <c>say</c> prints what this player owns.
/// </summary>
static class ErrandRun
{
    const float Dt = 1 / 120f;

    public static int Play(Renderer renderer, GameView view, Level level, Func<Eye, Way> way, string script, Action<string, byte[]> save, Action<double>? meanwhile, bool real)
    {
        var windows = view.Screens.Windows;
        var watch = Stopwatch.StartNew();
        double now = 0;
        int failed = 0;
        Eye eye = default;

        void Step(Wish wish = default)
        {
            now += Dt;
            meanwhile?.Invoke(Dt);
            if (real) while (watch.Elapsed.TotalSeconds < now) Thread.Sleep(1);
            view.Controls.Take(wish);
            renderer.Quads.Clear();
            eye = view.Frame(Dt, renderer.Quads);
        }
        void Wait(double seconds) { for (int i = 0; i < seconds / Dt; i++) Step(); }
        void Hand(Hands hands) { windows.Take(in hands); Step(); }
        void Click(Vector2 at) { Hand(new() { At = at }); Hand(new() { At = at, Down = true }); Hand(new() { At = at, Up = true }); }
        void Wrong(string word, string why) { failed++; Console.WriteLine($"WRONG {word}: {why}"); }

        Wait(1);
        foreach (string word in script.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = word.Split('=', 2);
            string on = parts.Length > 1 ? parts[1] : "";
            switch (parts[0].Trim())
            {
                case "go":
                    if (Where(level, view, on) is not { } goal) { Wrong(word, "no such place"); break; }
                    float far = 0f;
                    for (double end = now + 40; now < end; )
                    {
                        var d = goal - view.Me.Feet;
                        far = new Vector2(d.X, d.Z).Length();
                        if (far < 1.5f) break;
                        float off = Maths.AngleBetween(view.Camera.Yaw, MathF.Atan2(d.X, d.Z) * Maths.ToDegrees);
                        Step(new() { Right = Math.Clamp(off * 0.2f, -6f, 6f), Down = (5f - view.Camera.Pitch) * 0.2f, Move = new(0f, MathF.Abs(off) < 30f ? 1f : 0f), Jump = now % 1.4 < 0.1 });
                    }
                    Wait(0.5);
                    if (far >= 1.5f) Wrong(word, $"still {far:0.0} m away");
                    Console.WriteLine($"{word}: at {view.Me.Feet.X:0.0} {view.Me.Feet.Y:0.0} {view.Me.Feet.Z:0.0}, E here: {view.Items.Prompt(view.Me.State.Position) ?? "nothing"}");
                    break;
                case "use": 
                    if (windows.Cover || !windows.UseHere()) { if (windows.Bags.TradePrompt == null && !windows.Cover) Wrong(word, "nothing here to use"); Hand(new() { Use = true }); }
                    Wait(0.7);
                    break;
                case "open": windows.Open(on); Wait(0.7); break;
                case "press" or "double":
                    if (!windows.TryFind(on, out var at)) { Wrong(word, "not in the window"); break; }
                    Click(at);
                    if (parts[0] == "double") Click(at);
                    Wait(0.7);
                    break;
                case "right":
                    if (!windows.TryFind(on, out at)) { Wrong(word, "not in the window"); break; }
                    Hand(new() { At = at });
                    Hand(new() { At = at, Right = true });
                    Wait(0.7);
                    break;
                case "drag":
                    if (on.Split('>') is not [var from, var to] || !windows.TryFind(from, out at) || !windows.TryFind(to, out var goalAt)) { Wrong(word, "not in the window"); break; }
                    Hand(new() { At = at });
                    Hand(new() { At = at, Down = true });
                    for (int i = 1; i <= 10; i++) Hand(new() { At = Vector2.Lerp(at, goalAt, i / 10f) });
                    Hand(new() { At = goalAt, Up = true });
                    Wait(0.7);
                    break;
                case "key": windows.Book.Press(Enum.Parse<SDL.SDL_Scancode>("SDL_SCANCODE_" + on.ToUpperInvariant())); Wait(0.7); break;
                case "read": Console.WriteLine(windows.Book.IsOpen ? "The book says: " + windows.Book.Said : windows.Words); break;
                case "type": Hand(new() { Typed = on }); Wait(0.3); break;
                case "enter": Hand(new() { Enter = true }); Wait(0.7); break;
                case "escape": Hand(new() { Escape = true }); Wait(0.3); break;
                case "wait": Wait(double.Parse(on, CultureInfo.InvariantCulture)); break;
                case "say": Say(view); break;
                case "pic": Picture(on); break;
                default: throw new ArgumentException("-do does not know " + word);
            }
        }
        Console.WriteLine(failed == 0 ? "All done" : failed + " went wrong");
        return failed == 0 ? 0 : 1;

        void Picture(string name)
        {
            // a server far away gives up on whoever says nothing for long: a word between any two slow things
            void Word() { now = watch.Elapsed.TotalSeconds; Step(); }
            Word();
            bool there = false;
            for (int i = 0; i < 200 && !there; i++) { there = renderer.Load(eye, way(eye), real ? 3 : 600); Word(); }
            if (!there) Console.WriteLine("Not all of the level is there");
            renderer.Cut();
            for (int k = 0; k < 2 || view.Dressing; k++) { Word(); renderer.Draw(eye, way(eye)); }
            renderer.Finish();
            save(name + ".png", renderer.Read());
            // a server far away had no player to talk to meanwhile: the clock goes on from here
            now = watch.Elapsed.TotalSeconds;
        }
    }

    static Vector3? Where(Level level, GameView view, string name) =>
        view.Deep is { } deep && Enum.TryParse(name, out Giver giver) && !char.IsDigit(name[0]) && name[0] != '-' ? deep.Layout.Givers[(int)giver] : view.Deep != null && name == "Locker" ? view.Deep.Layout.Locker :
        name.Split(',') is [var x, var z] && float.TryParse(x, CultureInfo.InvariantCulture, out float east) && float.TryParse(z, CultureInfo.InvariantCulture, out float north) ? new(east, 0f, north) : level.Place(name)?.At;

    static void Say(GameView view)
    {
        ref readonly var goods = ref view.Items.Goods;
        ref readonly var bank = ref view.Bank.Ledger;
        ref readonly var post = ref view.Market.Ledger;
        int kept = 0;
        for (int i = 0; i < BankSlots.Size; i++) if (!bank.Things[i].IsEmpty) kept++;
        Console.WriteLine($"{Inventory.Used(in goods.Bag)} things in the bag, {goods.Wallet.Cores} cores; {kept} in the bank, {bank.Drawers} drawers, {bank.Cores} cores there; {post.Letters} letters; {view.Deep?.Goods.Marks ?? 0} marks; {view.Bank.Waiting + view.Market.Waiting} requests on the way{(view.Trouble is { } trouble ? "; " + trouble : "")}");
    }
}
