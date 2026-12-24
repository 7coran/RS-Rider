using System.Globalization;
using System.Numerics;
using Rider.Bike.Training;
using Rider.Rules;

namespace Rider.Game.Old;

using Way = Rider.Bike.Training.Way;

/// <summary>Whether it all leads somewhere: what went up, this week's goal, the weeks or months side by side, and how legs and habit are doing.</summary>
sealed partial class OldScreen
{
    static readonly string[] s_measures = ["Time", "Distance", "Climb", "Strength", "XP"];
    const int StrengthIs = 3, PointsAre = 4;
    /// <summary>The bar somebody chose, or -1 for the one going on.</summary>
    int _bar = -1;

    /// <summary>What an outing adds to the measure that is shown.</summary>
    double Adds(Outing o, Way way) => _measure switch { 0 => o[way]?.Seconds ?? 0, 1 => o[way]?.Metres ?? 0, 2 => o[way]?.Climbed ?? 0, PointsAre => Statistics.Points(o), _ => 0 };
    string Measured(double v) => _measure switch { 0 => Time(v), 1 => v < 99.5e3 ? Km(v) : $"{v / 1000:N0} km", 2 => $"{v:N0} m", StrengthIs => $"{v:0} W", _ => $"{v:N0} XP" };
    static string Time(double s) => (long)(s / 60) is var min && min >= 60 && min % 60 == 0 ? Many(min / 60, "hour") : Hours(s);
    /// <summary>Too little to be proud of, or lost in rounding.</summary>
    double Notable => _measure switch { 0 => 300, 1 => 1000, 2 => 10, StrengthIs => 1, _ => 50 };

    void ProgressPage(int x, int y, int wide, int high)
    {
        bool foot = Known("foot", () => Every.Any(o => o.Foot != null)), bike = Known("bike", () => Every.Any(o => o.Bike != null)) || !foot, low = high < 500, months = _span == 1; int end = y + high;
        var way = !bike || foot && _onFoot ? Way.Foot : Way.Bike; if (way == Way.Foot && _measure == StrengthIs) _measure = 0;
        var bars = Known("bars", () => Bars(way, months)); var (big, small) = Known("verdict", () => Verdict(way, months, bars));

        string icon = _measure == PointsAre ? "skill_total" : _measure == StrengthIs ? "skill_strength" : WayIcon(way); Giant(Art[icon], x + 30, y + 36, 2); Headline(big, null, x + 72, y - 14, wide - 72); Short(D.Plain, small, x + 72, y + (low ? 42 : 46), wide - 72, Tint.White); y += low ? 80 : 86;
        WeekBar(way, x, y, wide, low ? 46 : 54); y += low ? 52 : 62;

        int kx = x, each = low ? 108 : 116;
        for (int i = 0; i < s_measures.Length; i++) { if (way == Way.Foot && i == StrengthIs) continue; int n = i, w = i is 0 or 2 or PointsAre ? each - 26 : each; Choice(kx, y, w, s_measures[i], _measure == i, () => (_measure, _bar) = (n, -1)); kx += w + 4; }
        int side = low ? 92 : 96; kx = x + wide - (bike && foot && _measure != PointsAre ? 4 * side + 14 : 2 * side); Either(kx, y, side, "Weeks", "Months", months, () => (_span, _bar) = (months ? 0 : 1, -1)); if (bike && foot && _measure != PointsAre) Either(kx + 2 * side + 14, y, side, "By bike", "On foot", way == Way.Foot, () => (_onFoot, _bar) = (way == Way.Bike, -1));
        y += low ? 37 : 40; int plates = low ? 106 : 112; BarChart(bars, way, months, x, y, wide, end - plates - 8 - y); Wellbeing(x, end - plates, wide, plates, bike, foot);
    }

    /// <summary>Two choices of which one always stands: one press goes to the other.</summary>
    void Either(int x, int y, int w, string one, string other, bool second, Action does)
    {
        Knob(x, y, w, 32, !second); Knob(x + w, y, w, 32, second); D.Middle(D.Plain, one, x, y + 2, w, second ? Tint.Orange : Tint.White, true, 2); D.Middle(D.Plain, other, x + w, y + 2, w, second ? Tint.White : Tint.Orange, true, 2); D.Place(x, y, w * 2, 32, new Option("Show", second ? one : other, () => { does(); _known.Clear(); }));
    }

    // ---- the verdict

    /// <summary>What went up in the measure that is shown, or else what comes next in it. True, and never a reproach.</summary>
    (string Big, string Small) Verdict(Way way, bool months, Bar[] bars)
    {
        if (_measure == StrengthIs)
        {
            if (bars.Length == 0) return ("How strong are you?", "Ride a hard 20 minutes with a trainer or power meter, and this will know."); var last = bars[^1]; var then = bars[Math.Max(0, bars.Length - (months ? 4 : 7))]; double up = Math.Round(last.Much) - Math.Round(then.Much);
            return up >= Notable ? ($"Stronger: {Many((long)up, "watt")} more for an hour", $"Estimated hour power {last.Much:0} W. It was {then.Much:0} W in {(months ? When(then.From, "MMMM") : "the week of " + When(then.From, "d MMMM"))}.") : ($"{last.Much:0} watts for an hour", $"Estimated hour power. A hard 20 minutes shows whether there is more in you.");
        }
        double Of(Outing o) => Adds(o, way); var now = Statistics.Ahead(Every, Of, DateTime.Today, months); string it = months ? "month" : "week", other = months ? "week" : "month"; double usual = Usually(way, bars); string done = _measure switch { 0 => "", 1 => way == Way.Bike ? " ridden" : " run", 2 => " climbed", _ => " earned" };
        string Than(double b, string what) => $"{(_measure == 1 && b >= 9950 ? $"{b / 1000:0} km" : Measured(b))}{(_measure is 0 or 1 ? " ahead of" : _measure == 2 ? " higher than" : " more than")} last {what}";
        if (now.Fair && now.Before > 0 && now.Now - now.Before >= Notable) return (Than(now.Now - now.Before, it), $"{Measured(now.Now)}{done} this {it}. Last {it} it was {Measured(now.Before)} by this day.");
        if (usual > 0 && now.Now > usual) return ($"More than a usual {it} already!", $"{Measured(now.Now)}{done}. A usual {it} has {Measured(usual)}.");
        var far = Statistics.Ahead(Every, Of, DateTime.Today, !months); if (far.Fair && far.Before > 0 && far.Now - far.Before >= Notable) return (Than(far.Now - far.Before, other), $"{Measured(far.Now)}{done} this {other}. Last {other} it was {Measured(far.Before)} by this day.");
        if (usual > 0) return now.Now > 0 && now.Now < usual / 2 ? ($"{Measured(now.Now)}{done} this {it}", $"{Measured(usual - now.Now)} more make it a usual {it}.") : now.Now > 0 ? ($"{Measured(usual - now.Now)} to a usual {it}", $"{Measured(now.Now)}{done} so far. A usual {it} has {Measured(usual)}.") : ($"A usual {it}: {Measured(usual)}", $"Nothing yet this {it}. Any {(_measure == PointsAre ? "outing" : way == Way.Bike ? "ride" : "run")} is a start, however short.");
        return now.Now > 0 ? ($"{Measured(now.Now)}{done} this {it}", $"A good start. Next {it} there is something to beat.") : _measure == PointsAre ? ("Every ride earns XP", "Take a job, a fight or a quest along, and your weeks grow here.") : (way == Way.Bike ? "Your first ride starts it all" : "Your next run starts it all", "Move for a few minutes, and your first week stands here.");
    }

    // ---- this week's goal

    void WeekBar(Way way, int x, int y, int w, int h)
    {
        var (done, goal) = Week(way); int usual = Known("usual" + way, () => Statistics.Usual(Every, way, DateTime.Today)), day = (DateTime.Today - Statistics.Monday(DateTime.Today)).Days + 1, mark = (int)Math.Ceiling(goal * day / 7.0 / 60) * 60; bool tired = Known("tired", () => Rested().Is == "Tired"); D.Sunk(x, y, w, h); int b = h - 10, right = x + w - 2 * b - 14;
        void Step(int bx, int d) { D.Raised(bx, y + 5, b, b, D.Over(bx, y + 5, b, b)); int mx = bx + b / 2, my = y + 5 + b / 2; C.Fill(mx - 8, my - 2, 16, 4, Tint.White); if (d > 0) C.Fill(mx - 2, my - 8, 4, 16, Tint.White); D.Place(bx, y + 5, b, b, new Option(d > 0 ? "More" : "Less", "time a week", () => { int m = Math.Clamp((int)Math.Round(goal / 900.0) * 15 + d * 15, 15, 2400); _wants.WeekGoal = m * 60 == usual ? 0 : m; _known.Clear(); Changed?.Invoke(); })); }
        Step(right + 5, -1); Step(right + 9 + b, 1);
        int ty = y; D.Text(D.Plain, "This week's goal", x + 12, ty, Tint.Orange, true, 2); int at = x + 24 + D.Plain.Wide("This week's goal") * 2; string has = $"{Hours(done)} of {Time(goal)}"; D.Text(D.Bold, has, at, ty, Tint.White, true, 2); at += D.Bold.Wide(has) * 2 + 16;
        string say = Every.Count == 0 ? "Set what suits you" : done >= goal ? "Reached!" : done >= mark ? "On course" : tired ? "Rest counts too" : $"{Hours(mark - done)} to today's mark"; D.Right(D.Plain, say, right - 6, ty, done >= goal ? Tint.Green : Tint.Yellow, true, 2);
        int bx = x + 12, bw = right - 6 - bx, by = y + (low(h) ? 31 : 34), bh = low(h) ? 11 : 14; D.Bar(bx, by, bw, bh, done / (float)goal, 0x22A52A, 0x23201B); if (day < 7) { int mx = bx + (int)(bw * day / 7.0); C.Fill(mx - 2, by - 3, 5, bh + 6, 0); C.Fill(mx - 1, by - 2, 3, bh + 4, 0xFFD040); }
        static bool low(int h) => h < 50;
    }

    // ---- weeks or months side by side

    /// <summary>A week or a month of the chart.</summary>
    readonly record struct Bar(DateTime From, double Much, int Outings);
    /// <summary>The last twelve, from the first one that had anything: a gap in the middle stays.</summary>
    Bar[] Bars(Way way, bool months)
    {
        var all = Statistics.Spans(Every, way, DateTime.Today, months, 12).Select(s => { var to = months ? s.From.AddMonths(1) : s.From.AddDays(7); var its = Every.Where(o => o.Day >= s.From && o.Day < to && Adds(o, way) > 0).ToArray(); return new Bar(s.From, _measure == StrengthIs ? s.Ftp : its.Sum(o => Adds(o, way)), _measure == StrengthIs ? s.Sum.Count : its.Length); });
        return [.. all.SkipWhile(b => b.Much <= 0)];
    }
    /// <summary>What a week or month usually comes to; the first one there ever was may have begun in its middle, and doesn't count.</summary>
    double Usually(Way way, Bar[] bars) => _measure == StrengthIs || bars.Length < 2 ? 0 : _measure == 0 && _span == 0 ? bars.Length > 2 ? Statistics.Usual(Every, way, DateTime.Today) : 0 : Statistics.Common(bars.Skip(bars.Length < 12 ? 1 : 0).SkipLast(1).Select(b => b.Much));

    void BarChart(Bar[] bars, Way way, bool months, int x, int y, int w, int h)
    {
        D.Sunk(x, y, w, h); bool strong = _measure == StrengthIs, low = h < 200; if (bars.Length == 0)
        {
            // what will stand here, drawn as faintly as a plan
            string to = strong ? "Your strength will climb here, with every hard ride." : _measure == PointsAre ? "Your XP will pile up here, from the first job or fight on." : $"Your {(months ? "months" : "weeks")} will stand here. Even ten minutes make the first."; D.Middle(D.Plain, to, x, y + 10, w, Tint.White, true, 2);
            int each = (w - 60) / 8, foot = y + h - 16, up = h - 70; for (int i = 0; i < 8; i++) { int bh = up * (i + 2) / 9, bx = x + 30 + i * each + 8; C.Fill(bx, foot - bh, each - 16, bh, 0xE08A20, 14 + i * 3); C.Edge(bx, foot - bh, each - 16, bh, 0xC89048, 70 + i * 8); } C.Fill(x + 30, foot, w - 60, 1, 0x9A8C74); return;
        }
        // few bars stand at the left, with room for those that come
        int n = Math.Max(bars.Length, months ? 6 : 8), last = bars.Length - 1, left = x + 104, slot = (x + w - 12 - left) / n, bottom = y + h - 32, top = y + (low ? 42 : 48), tall = bottom - top; var had = bars.Where(b => b.Much > 0).ToArray(); double usual = Usually(way, bars), floor = 0, most = Math.Max(bars.Max(b => b.Much), usual), unit = _measure switch { 0 => 3600, 1 => 1000, _ => 1 };
        double step; if (strong) { double least = had.Min(b => b.Much); step = Math.Max(2, Statistics.Tick(Math.Max(8, most - least), 3)); floor = Math.Max(0, Math.Floor((least - step * 0.4) / step) * step); most = Math.Max(most + step * 0.3, floor + step * 2); } else { step = most < 3600 && _measure == 0 ? 900 : Statistics.Tick(most / unit, low ? 3 : 4) * unit; if (_measure == 0 && step > 3600 && step < 7200) step = 7200; most *= 1.04; }
        int Up(double v) => bottom - (int)Math.Round((v - floor) / (most - floor) * tall);
        int lines = (int)((most - floor) / step), skip = tall * step / (most - floor) < 32 ? 2 : 1; for (int i = 1; i <= lines; i++) { double v = floor + i * step; int ly = Up(v); C.Fill(left, ly, x + w - 12 - left, 1, 0x7D705C, 90); if ((lines - i) % skip == 0) D.Right(D.Plain, Axis(v), left - 10, ly - 13, Soft, true, 2); }
        string Axis(double v) => _measure switch { 0 => v < 3600 ? $"{v / 60:0} min" : $"{v / 3600:0.#} h", 1 => $"{v / 1000:0.#} km", 2 => $"{v:N0} m", StrengthIs => $"{v:0} W", _ => most >= 10000 ? $"{v / 1000:0.#}k" : $"{v:N0}" };

        // the places first: whoever walks or points sees at once what a bar stands for, and a press keeps it
        int pick = _bar >= 0 && _bar <= last ? _bar : last; for (int i = 0; i <= last; i++) { int k = i; if (D.Place(left + i * slot, y + 34, slot, h - 38, new Option("Look at", Named(bars[i].From, months), () => _bar = k))) pick = i; }
        C.Fill(left + pick * slot, y + 34, slot, h - 38, Tint.White, 18);
        if (strong) for (int i = 0; i <= last; i++)
        {
            int sx = left + i * slot, at = Up(bars[i].Much); int ink = i == last ? 0xFFB040 : i == pick ? 0xE8A048 : 0xC08038; C.Fade(sx, at, slot, bottom - at, 0xE08A20, i == last ? 90 : 45, 0); C.Fill(sx, at - 2, slot, 5, 0); C.Fill(sx, at - 1, slot, 3, ink); if (i > 0 && Up(bars[i - 1].Much) is var old && old != at) { C.Fill(sx - 2, Math.Min(old, at) - 2, 5, Math.Abs(old - at) + 5, 0); C.Fill(sx - 1, Math.Min(old, at) - 1, 3, Math.Abs(old - at) + 3, ink); }
        }
        else for (int i = 0; i <= last; i++)
        {
            int bw = Math.Min(slot - 14, 96), bx = left + i * slot + (slot - bw) / 2, up = bars[i].Much > 0 ? Math.Max(3, bottom - Up(bars[i].Much)) : 0; if (up == 0) continue; bool now = i == last; C.Fill(bx - 1, bottom - up - 1, bw + 2, up + 1, 0x0E0E0C); C.Fill(bx, bottom - up, bw, up, now ? 0xE08A20 : i == pick ? 0xB07C34 : 0x8A6028); C.Fill(bx, bottom - up, bw, 2, now ? 0xFFC060 : 0xC89048); C.Fill(bx, bottom - up, 2, up, now ? 0xF0A038 : 0xA87838);
        }
        for (int i = 0; i < n; i++) { var from = months ? bars[0].From.AddMonths(i) : bars[0].From.AddDays(7 * i); if (!months && slot < 96 && (last - i) % 2 != 0) continue; D.Middle(D.Plain, months ? When(from, "MMM") : i == last ? "Now" : When(from, "d MMM"), left + i * slot - 20, bottom + 2, slot + 40, i == last ? Tint.Yellow : i > last ? 0x7D705C : Soft, true, 2); }
        C.Fill(left, bottom, x + w - 12 - left, 1, 0x9A8C74); if (usual > 0) { int uy = Up(usual); for (int dx = left; dx < x + w - 18; dx += 14) { C.Fill(dx, uy, 8, 2, 0xFFFFFF); C.Fill(dx, uy + 2, 8, 1, 0); } }

        var b = bars[pick]; string name = Named(b.From, months); string key = strong ? $"The scale starts at {floor:0} W" : usual > 0 ? $"Usual {(months ? "month" : "week")} {Measured(usual)}" : ""; int kw = key == "" ? 0 : D.Plain.Wide(key) * 2 + (strong ? 0 : 38);
        if (kw > 0) { D.Right(D.Plain, key, x + w - 12, y + 5, Soft, true, 2); if (!strong) for (int i = 0; i < 2; i++) C.Fill(x + w - 12 - kw + i * 14, y + 19, 8, 2, Tint.White); }
        D.Text(D.Plain, name, x + 12, y + 5, Tint.Orange, true, 2); int tx = x + 26 + D.Plain.Wide(name) * 2; string kind = _measure == PointsAre ? "outing" : way == Way.Bike ? "ride" : "run";
        Short(D.Plain, strong ? $"estimated {b.Much:0} W for an hour" : b.Much <= 0 ? pick == last ? "nothing yet" : "a rest" : $"{Measured(b.Much)}{(_measure == 2 ? " up" : "")} in {Many(b.Outings, kind)}", tx, y + 5, x + w - 24 - kw - tx, Tint.White);
    }
    string Named(DateTime from, bool months) => months ? from == Statistics.First(DateTime.Today) ? "This month" : When(from, "MMMM") : from == Statistics.Monday(DateTime.Today) ? "This week" : $"Week of {When(from, "d MMM")}";

    // ---- how legs and habit are doing

    (string Is, string So) Rested() => Statistics.Words(P.Training.Records.FormOn(DateTime.Today), Every.Count(o => o.Power != null));

    void Wellbeing(int x, int y, int w, int h, bool bike, bool foot)
    {
        var (row, most) = Known("row", () => Statistics.Row(Every, DateTime.Today)); bool has = Known("rowhas", () => Every.Any(o => o.Day >= Statistics.Monday(DateTime.Today) && (o.Bike?.Seconds ?? 0) + (o.Foot?.Seconds ?? 0) >= 1200)); int one = (w - 16) / 3, x2 = x + one + 8, x3 = x2 + one + 8, last = x + w - x3;
        string go = w < 1000 ? "One outing of 20 minutes" : !foot ? "A ride of 20 minutes" : !bike ? "A run of 20 minutes" : "A ride or run of 20 minutes"; void Row(int px, int pw) => Mood(px, y, pw, h, "tab_workouts", "Weeks in a row", row == 0 ? most == 0 ? "Start your first" : "Start a new one" : Many(row, "week"), row == 0 ? $"{go} is enough." : !has ? $"{(row >= most && row > 1 && w >= 1000 ? "Your longest! " : "")}{go} makes it {row + 1}." : row >= most && row > 1 ? "Your longest ever!" : $"Your longest: {Many(most, "week")}.", row > 1 && row >= most ? Tint.Green : Tint.White);
        if (!bike || _measure == PointsAre) { Row(x, one); var near = Nexts(2); for (int i = 0; i < near.Length; i++) Nearly(near[i], x2, y + i * (h / 2 + 2), x + w - x2, h / 2 - 2); return; }
        // named for what it measures: hard efforts, not the strength in the chart, so the two can't say opposite things
        float? fit = Known("fit", () => Statistics.Fitter(Every, DateTime.Today)); var (legs, so) = Known("legs", Rested); bool tired = legs == "Tired";
        var (value, why, ink) = fit is not { } f ? ("Soon known", "Push hard for 5 and 20 minutes now and then.", Tint.White) : MathF.Round(f * 100) is var p && p >= 1 ? ($"{p:0}% higher", "than in the six weeks before.", Tint.Green) : p > -1 ? ("Holding steady", "Level with the six weeks before.", Tint.White) : ($"{-p:0}% to win back", tired ? "Rest first. Then one hard 20 minutes." : "One hard 20 minutes can do it.", Tint.White);
        Mood(x, y, one, h, "medal_gold", foot ? "Bike: 5 and 20 min" : "Best 5 and 20 min", value, why, ink); int cut = so.IndexOf(". "); Mood(x2, y, one, h, "orb_heart", "Your legs today", legs, cut > 0 ? so[(cut + 2)..] : so, Tint.White); Row(x3, last);
    }
    /// <summary>A plate that says in words how something is, and what follows from it.</summary>
    void Mood(int x, int y, int w, int h, string icon, string name, string value, string so, int ink)
    {
        D.Sunk(x, y, w, h); Giant(Art[icon], x + 28, y + 32, 2); D.Text(D.Plain, name, x + 56, y + (h < 110 ? 0 : 3), Tint.Orange, true, 2); D.Text(D.Bold, value, x + 56, y + (h < 110 ? 23 : 27), ink, true, 2); var lines = D.Plain.Break(so, (w - 24) / 2); int ly = y + h - (h < 110 ? 53 : 55); foreach (string l in lines.Take(2)) { D.Text(D.Plain, l, x + 12, ly, Soft, true, 2); ly += 23; }
    }
}
