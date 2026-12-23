namespace Rider.Body.Gait;

/// <summary>
/// How hard somebody works on the spot, in watts a kilogram that leave the body: legs lifted, the body pushed up, and the legs swung to and fro. A camera can see all three.
/// Published measurements fit it: an easy jog on the spot comes to about 20 ml of oxygen a kilogram a minute, and the most that people reached running on the spot, 34.9 ml, to fast high knees (Kruel and others 2013).
/// It is a guess in absolute terms (loose clothes, a low camera); it only ever gets compared with the same person's own easy jog.
/// </summary>
public static class Work
{
    const float Trunk = .5f, Gravity = 9.81f;
    /// <param name="rate">Steps a minute.</param>
    /// <param name="lift">0 to 1, see <see cref="Step"/>.</param>
    /// <param name="bounce">Up and down with each step, in trunk lengths.</param>
    public static float Of(float rate, float lift, float bounce)
    {
        if (!(rate > 0)) return 0;
        var beat = Math.Clamp(rate, 0, 320) / 60;
        // a leg is a sixth of the body and its middle rises by a quarter of a metre when the thigh is level; tendons give back nearly half of the bounce
        var step = .16f * Gravity * .25f * Math.Clamp(lift, 0, 1) + .55f * Gravity * Trunk * Math.Clamp(bounce - .01f, 0, .25f) + .03f + .035f * beat;
        return step * beat;
    }
}

/// <summary>One way of going, measured: see the same names in <see cref="JogProfile"/>.</summary>
public sealed record Marks(float Chat, float Sprint, float Rate, float Lift, float Pulse, bool Guessed);

/// <summary>What is kept of a player between days. Numbers only, never a picture.</summary>
public sealed record JogProfile
{
    /// <summary>The work of a jog at which this player can still chat. By definition an effort of 0.65, for everybody.</summary>
    public float Chat { get; init; }
    /// <summary>The work of this player's own short sprint, by definition an effort of 1.6. 0: never tried, so a usual one is assumed.</summary>
    public float Sprint { get; init; }
    /// <summary>Walking or marching instead of jogging, with one foot always on the floor: the most is measured with brisk steps, not a sprint.</summary>
    public bool Gentle { get; init; }
    /// <summary>Steps a minute at <see cref="Chat"/>, and how high the legs come there. 0: not measured, then the game's own marks for quick feet and high knees count as they are.</summary>
    public float Rate { get; init; }
    public float Lift { get; init; }
    /// <summary>The other way of going, if it was ever measured: a jogger's walk, a walker's jog.</summary>
    public Marks? Other { get; init; }
    /// <summary>These marks are worked out from the other way of going. The first quarter minute that nothing is asked for makes them this player's own.</summary>
    public bool Guessed { get; init; }
    /// <summary>The pulse at <see cref="Chat"/>, once a strap was worn. 0: not known.</summary>
    public float ChatPulse { get; init; }
    /// <summary>The camera shows a mirror image.</summary>
    public bool Mirrored { get; init; }
    /// <summary>The name of the camera that the player chose, empty for the first one.</summary>
    public string Camera { get; init; } = "";
    /// <summary>What the player set, for walking and jogging alike.</summary>
    public Feel Feel { get => feel; init => feel = (value ?? new()).Clean(); }
    readonly Feel feel = new();
    /// <summary>The player has been through the setup and said yes to the camera.</summary>
    public bool Ready { get; init; }

    /// <summary>The rider has said yes to the camera for steering by leaning on the bike.</summary>
    public bool Leans { get; init; }

    /// <summary>Walking instead of jogging, or back. An easy walk is then as good as an easy jog was.</summary>
    public JogProfile Swapped()
    {
        var kept = new Marks(Chat, Sprint, Rate, Lift, ChatPulse, Guessed); var to = !Gentle;
        // easy walking costs about two fifths of easy jogging on the spot, by the made-up and the recorded people alike
        var m = Other ?? (to ? new(Chat > 0 ? Math.Clamp(Chat * .42f, .2f, .9f) : 0, 0, 104, Lift > 0 ? Math.Clamp(Lift, .12f, .35f) : 0, 0, true) : new(Chat > 0 ? Math.Clamp(Chat / .42f, .8f, 2) : 0, 0, 152, Lift > 0 ? Math.Clamp(Lift, .2f, .35f) : 0, 0, true));
        return this with { Gentle = to, Chat = m.Chat, Sprint = m.Sprint, Rate = m.Rate, Lift = m.Lift, ChatPulse = m.Pulse, Guessed = m.Guessed, Other = kept };
    }

    /// <summary>Until the setup has measured it: a jog of 150 steps with low knees, or a march of 110.</summary>
    public float ChatInUse => Chat > 0 && float.IsFinite(Chat) ? Math.Clamp(Chat, .1f, 4) : Gentle ? .62f : 1.35f;
    public float SprintInUse
    {
        get { var usual = ChatInUse * (Gentle ? 1.45f : 1.9f); return Sprint > 0 && float.IsFinite(Sprint) ? Math.Clamp(Sprint, ChatInUse * 1.3f, ChatInUse * 3) : usual; }
    }
}

/// <summary>
/// Quick feet and high knees as the game counts them. The game has one mark for each, right for somebody who jogs; a walker's feet never get there, however hard they try. So the mark is
/// clearly quicker, or clearly higher, than this player's own easy pace, and never more than the game's. Walking leaves less room above the easy pace than jogging does, so there a smaller step counts. Up to the easy pace nothing is changed, and it gets harder only for who sets it so.
/// </summary>
public static class Own
{
    /// <summary>The game's marks (Ride.QuickStrides and Ride.HighKnees): steps a minute, and lift.</summary>
    public const float Quick = 170, High = .55f;
    /// <summary>The steps a minute that count as quick feet for this player, and the lift that counts as high knees.</summary>
    public static float QuickFor(JogProfile who) => Known(who.Rate) ? Math.Clamp(who.Rate * (1 + (who.Gentle ? .09f : .13f) * Far(who.Feel.Quick)), 88, who.Feel.Quick == 2 ? Quick * 1.1f : Quick) : Quick;
    public static float HighFor(JogProfile who) { var most = who.Feel.High == 2 ? High * 1.2f : High; return Known(who.Lift) ? who.Gentle ? Math.Clamp(who.Lift + Math.Max(who.Lift * .25f, .05f) * Far(who.Feel.High), .14f, most) : Math.Clamp(who.Lift + Math.Max(who.Lift * .4f, .1f) * Far(who.Feel.High), .18f, most) : High; }
    static float Far(int set) => set switch { 0 => .6f, 2 => 1.6f, _ => 1 };
    public static float Steps(float rate, JogProfile who) => Bend(rate, who.Rate * 1.03f, QuickFor(who), Quick, 320);
    public static float Knees(float lift, JogProfile who) => Bend(lift, who.Lift, HighFor(who), High, 1);
    static bool Known(float v) => v > 0 && float.IsFinite(v);
    // the easy pace stays what it is, the player's mark becomes the game's, and what is beyond goes on to the same most
    static float Bend(float v, float easy, float own, float mark, float most) => own == mark || easy >= mark || v <= easy ? v : v < own ? easy + (v - easy) / (own - easy) * (mark - easy) : Math.Min(most, mark + (v - own) / (most - own) * (most - mark));
}

/// <summary>Turns work into effort, so that the same number is equally hard for everybody, on the spot and on a bike.</summary>
public static class Effort
{
    public const float AtChat = .65f, AtSprint = 1.6f;
    /// <summary>
    /// In proportion up to the chatting jog. Above it the scale is stretched so that the own sprint reaches 1.6: legs in the air can't double their work as legs on pedals can, though it feels as hard.
    /// </summary>
    public static float Of(float work, JogProfile who)
    {
        work *= who.Feel.Worth; float chat = who.ChatInUse, sprint = who.SprintInUse;
        if (!(work > 0)) return 0;
        if (work <= chat) return AtChat * work / chat;
        var bend = Math.Clamp(MathF.Log(AtSprint / AtChat) / MathF.Log(sprint / chat), 1, 3);
        return Math.Min(2.2f, AtChat * MathF.Pow(work / chat, bend));
    }
}

/// <summary>
/// Learns slowly that a player got fitter. Somebody who holds an effort for ten minutes that nobody should be able to hold was measured too low. With a heart strap also:
/// the same jog at a clearly lower pulse. It moves by a few percent a day at most, and never after a short burst.
/// </summary>
public sealed class Fitness(JogProfile who)
{
    public JogProfile Who { get; private set; } = who;
    float longMean, longFor, easyPulse, easyFor, moved;
    /// <summary>For one sitting: no more than this share in all.</summary>
    const float Most = .06f;
    public void Feel(Feel f) => Who = Who with { Feel = f };
    public void Set(JogProfile p) { Who = p; longMean = longFor = easyPulse = easyFor = moved = 0; }

    /// <returns>True when the profile has changed and should be kept.</returns>
    public bool Step(float dt, float effort, float pulse)
    {
        if (effort < .2f) { longFor = Math.Max(0, longFor - dt * 4); easyFor = 0; return false; }
        longFor += dt; longMean += (effort - longMean) * Math.Min(1, dt / Math.Min(longFor, 600));
        if (longFor > 600 && longMean > .92f) { longFor = 300; return Raise(Math.Min(.03f, (longMean - .9f) * .3f)); }
        if (pulse > 60 && effort is > .55f and < .75f)
        {
            easyFor += dt; easyPulse += (pulse - easyPulse) * Math.Min(1, dt / Math.Min(easyFor, 60));
            if (easyFor > 300)
            {
                easyFor = 0;
                if (Who.ChatPulse <= 0) { Who = Who with { ChatPulse = easyPulse }; return true; }
                if (easyPulse < Who.ChatPulse - 7) return Raise(.02f);
                if (easyPulse > Who.ChatPulse + 12) return Raise(-.02f); // a bad night, or a cold coming: ask for less
            }
        }
        else easyFor = 0;
        return false;
    }
    bool Raise(float by)
    {
        by = Math.Clamp(moved + by, -Most, Most) - moved; if (MathF.Abs(by) < .001f) return false;
        moved += by; Who = Who with { Chat = Who.ChatInUse * (1 + by), Sprint = Who.Sprint > 0 ? Who.Sprint * (1 + by) : 0 }; return true;
    }
}

/// <summary>Keeps the profile beside the game's save, as a few numbers in words that anybody can read and delete.</summary>
public static class JogStore
{
    static readonly System.Text.Json.JsonSerializerOptions Nice = new() { WriteIndented = true };
    public static JogProfile Load(string file) { try { return File.Exists(file) ? System.Text.Json.JsonSerializer.Deserialize<JogProfile>(File.ReadAllText(file)) ?? new() : new(); } catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { return new(); } }
    public static void Save(string file, JogProfile who) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); using (var f = File.Create(file + ".new")) { f.Write(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(who, Nice)); f.Flush(true); } File.Move(file + ".new", file, true); }
}
