using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Sapien.Interface;

/// <summary>
/// Finished screens as pages (pages.zip): every box with its classes, words and set values, and where a browser put it with the same sheets.
/// Tests build them here to check layout and cost; the picture mode draws them.
/// </summary>
public sealed class Pages(string file)
{
    public sealed record Page(List<Screen> Screens, Dictionary<int, Element> Boxes, Dictionary<int, Area> Expected);

    public string[] Names { get { using var z = ZipFile.OpenRead(file); return z.Entries.Select(e => Path.GetFileNameWithoutExtension(e.Name)).Order(StringComparer.Ordinal).ToArray(); } }

    public Page Build(string name, Stage on)
    {
        using var z = ZipFile.OpenRead(file);
        using var s = z.GetEntry(name + ".json")!.Open();
        using var doc = JsonDocument.Parse(s);
        var page = new Page([], [], []);
        foreach (var p in doc.RootElement.GetProperty("places").EnumerateArray()) page.Expected[p[0].GetInt32()] = new(p[1].GetSingle(), p[2].GetSingle(), p[3].GetSingle(), p[4].GetSingle());

        // the browser had one page with the sheets of all screens on it, so do the same here
        string[] sheets = doc.RootElement.GetProperty("sheets").EnumerateArray().Select(n => n.GetString()!).Except(["Skin", "Kit"]).ToArray();
        string h = doc.RootElement.GetProperty("html").GetString()!;
        var open = new Stack<Element>();
        var words = new StringBuilder();
        for (int i = 0; i < h.Length;)
        {
            if (h[i] != '<') { int to = h.IndexOf('<', i); if (to < 0) to = h.Length; if (open.TryPeek(out var on2) && on2 is Label) words.Append(System.Net.WebUtility.HtmlDecode(h[i..to])); i = to; continue; }
            int end = h.IndexOf('>', i);
            string tag = h[(i + 1)..end];
            i = end + 1;
            switch (tag)
            {
                case "/div": var done = open.Pop(); if (done is Label l) { l.Text = words.ToString().TrimEnd('\n'); words.Clear(); } break;
                case "br": words.Append('\n'); break;
                case "b" or "/b": words.Append('<' + tag + '>'); break;
                case "/span": words.Append("</color>"); break;
                default:
                    if (tag.StartsWith("span")) { int c = tag.IndexOf('#'); words.Append("<color=" + tag[c..tag.LastIndexOf('\'')] + ">"); break; }
                    string classes = Value(tag, "class");
                    Element e;
                    if (open.Count == 0) { var made = on.Screen(page.Screens.Count, sheets); page.Screens.Add(made); e = made; e.Dress(classes); }
                    else { e = classes.StartsWith("unity-label") ? new Label(classes[11..].Trim()) : new Element(classes); open.Peek().Add(e); }
                    Set(e, Value(tag, "style"), on);
                    page.Boxes[int.Parse(tag.AsSpan(tag.IndexOf("id=e") + 4, tag.IndexOf(' ', tag.IndexOf("id=e")) - tag.IndexOf("id=e") - 4))] = e;
                    open.Push(e);
                    break;
            }
        }
        return page;
    }

    static string Value(string tag, string name)
    {
        int at = tag.IndexOf(name + "=\"");
        return at < 0 ? "" : tag[(at + name.Length + 2)..tag.IndexOf('"', at + name.Length + 2)];
    }

    static float F(string s) => float.Parse(s.Replace("px", "").Replace("deg", "").Replace("%", ""), CultureInfo.InvariantCulture);

    static void Set(Element e, string style, Stage on)
    {
        string? sheet = null; string[] size = [], at = [];
        foreach (string line in Look.Split(style, ';'))
        {
            int c = line.IndexOf(':'); string v = line[(c + 1)..].Trim();
            var two = v.Split(' ');
            switch (line[..c])
            {
                case "width": if (v.EndsWith('%')) e.WidthPart = F(v) / 100; else e.Width = F(v); break;
                case "height": e.Height = F(v); break;
                case "left": e.Left = F(v); break;
                case "top": e.Top = F(v); break;
                case "opacity": e.Fade = F(v); break;
                case "color": e.Ink = new Colour(Look.Colours(v)); break;
                case "background-color": e.Back = new Colour(Look.Colours(v)); break;
                case "rotate": e.Turn = F(v); break;
                case "scale": e.Scale = new(F(two[0]), F(two[1])); break;
                case "translate": if (v.Contains('%')) e.ShiftPart = new(F(two[0]) / 100, F(two[1]) / 100); else e.Shift = new(F(two[0]), F(two[1])); break;
                case "background-image": sheet = v[(v.IndexOf('\'') + 5)..v.LastIndexOf(".png")]; break;
                case "background-size": size = two; break;
                case "background-position": at = two; break;
            }
        }
        if (sheet is null or "figure") return;
        var p = on.Pictures.Find(sheet);
        if (size.Length == 2)
        {
            float w = p.Size.X / F(size[0]) * 100, h = p.Size.Y / F(size[1]) * 100;
            p = p.Part(MathF.Round(F(at[0]) / 100 * (p.Size.X - w)), MathF.Round(F(at[1]) / 100 * (p.Size.Y - h)), MathF.Round(w), MathF.Round(h));
        }
        e.Image = p;
    }
}
