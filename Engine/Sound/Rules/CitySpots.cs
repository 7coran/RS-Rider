using System;
using System.Collections.Generic;
using System.Numerics;
using Sapien.City;

namespace Sapien.Sound
{
    /// <summary>
    /// The sounds of people and animals at their places (<see cref="CityData.Spots"/>): a smith is heard where he stands and
    /// hammers, not somewhere in front of a house that looks like a smithy. What a building was thought to sound like gives way.
    /// </summary>
    static class CitySpots
    {
        /// <summary>A sound known from a building this near is the same one, now in its right place.</summary>
        const float Same = 30f;
        /// <summary>Fewer stalls than this are a few people talking.</summary>
        const int Market = 5;

        /// <param name="all">What the buildings and squares gave; the last <paramref name="squares"/> stay whatever comes.</param>
        public static void Add(CityData city, List<CityVoice> all, int squares)
        {
            int before = all.Count;
            var mine = new List<CityVoice>();
            foreach (var g in Groups(city, s => s.Kind == SpotKind.Forge && s.Name == "smith", 8f))
                mine.Add(Make(g, "Forge", "Anvil", 4f, 50f, 0.60f, 3f, 9f));
            foreach (var g in Groups(city, s => s.Kind == SpotKind.Forge && s.Name == "carve", 8f))
                mine.Add(Make(g, null, "Mallet", 0f, 40f, 0.8f, 6f, 16f));
            foreach (var g in Groups(city, s => s.Kind == SpotKind.Guard && s.Name == "train", 15f))
                mine.Add(Make(g, null, "Blades", 0f, 65f, 0.9f, 4f, 13f));
            foreach (var g in Groups(city, s => s.Kind == SpotKind.Perform && s.Name == "watch", 14f))
                if (g.Count >= 3) mine.Add(Make(g, null, "Cheer", 0f, 60f, Math.Min(1f, 0.4f + 0.05f * g.Count), 16f, 45f));
            foreach (var g in Groups(city, s => s.Kind == SpotKind.Stall && s.Name is "sell" or "sit and sell" or "buy bread", 16f))
                if (g.Count >= Market) mine.Add(Make(g, "Market", null, g.Wide + 4f, g.Wide + 45f, Math.Min(0.60f, 0.22f + 0.035f * g.Count), 0f, 0f));
            foreach (var (name, sound) in Beasts)
                foreach (var g in Groups(city, s => s.Kind == SpotKind.Pen && s.Name == name, 10f))
                {
                    float often = 1f / MathF.Sqrt(g.Count);
                    var v = Make(g, null, sound, 0f, name is "dog" or "horse" ? 45f : 32f, 1f, 4f + 5f * often, 9f + 26f * often);
                    v.Hours = CityHours.Day;
                    mine.Add(v);
                    if (name != "hen" || g.Count < 3) continue;
                    // the one who gets everybody up
                    v = Make(g, null, "Rooster", 0f, 100f, 0.9f, 15f, 50f);
                    (v.From, v.To) = (4.5f, 8f);
                    mine.Add(v);
                }

            for (int i = before - squares - 1; i >= 0; i--)
                foreach (var v in mine)
                    if ((all[i].Bed != null && all[i].Bed == v.Bed || all[i].Bed == null && all[i].Single == v.Single) && Vector3.DistanceSquared(all[i].At, v.At) < Same * Same) { all.RemoveAt(i); before--; break; }
            // a square that has a name has its noise already
            foreach (var v in mine)
            {
                bool there = false;
                for (int i = before - squares; i < before && !there; i++)
                    there = (v.Bed != null ? all[i].Bed == v.Bed : all[i].Single == v.Single) && Vector3.Distance(all[i].At, v.At) < Math.Max(all[i].Near, 20f);
                if (!there) all.Add(v);
            }
        }

        static readonly (string, string)[] Beasts = { ("hen", "Hen"), ("horse", "Horse"), ("dove", "Pigeons"), ("sheep", "Sheep"), ("goose", "Goose"), ("dog", "Dog"), ("pig", "Pig") };

        struct Group { public Vector3 At; public int Count; public float Wide, From, To; }

        static CityVoice Make(in Group g, string? bed, string? single, float near, float heard, float loud, float soonest, float latest) =>
            new CityVoice { At = g.At + new Vector3(0f, 1.2f, 0f), Bed = bed, Single = single, Near = near, Heard = heard, Loud = loud, Soonest = soonest, Latest = latest, From = g.From, To = g.To };

        /// <summary>Spots that stand together speak as one.</summary>
        static List<Group> Groups(CityData city, Func<Spot, bool> which, float within)
        {
            var left = new List<Spot>();
            foreach (var s in city.Spots) if (which(s)) left.Add(s);
            var all = new List<Group>();
            while (left.Count > 0)
            {
                var first = left[^1];
                var g = new Group { From = first.From, To = first.To };
                for (int i = left.Count - 1; i >= 0; i--)
                {
                    if (Vector3.DistanceSquared(left[i].At, first.At) > within * within) continue;
                    g.At += left[i].At; g.Count++;
                    (g.From, g.To) = (Math.Min(g.From, left[i].From), Math.Max(g.To, left[i].To));
                    g.Wide = Math.Max(g.Wide, Vector3.Distance(left[i].At, first.At));
                    left.RemoveAt(i);
                }
                g.At /= g.Count;
                all.Add(g);
            }
            return all;
        }
    }

    /// <summary>Carts on the cobbles and oars in the water, each where <see cref="Traffic"/> has it at that tick.</summary>
    sealed class CityTraffic
    {
        const float Near = 70f, Look = 0.5f, Stroke = 2.7f;
        readonly SoundEngine _sound;
        readonly Traffic _traffic;
        readonly Voice[] _said;
        readonly float[] _next;
        readonly List<int> _near = new List<int>(16);
        float _look;

        public CityTraffic(SoundEngine sound, CityData city)
        {
            (_sound, _traffic) = (sound, new Traffic(city));
            _said = new Voice[_traffic.Count];
            _next = new float[_traffic.Count];
        }

        public void Frame(int tick, float loud, float dt)
        {
            if ((_look -= dt) <= 0f)
            {
                _look = Look;
                _near.Clear();
                for (int i = 0; i < _traffic.Count; i++)
                {
                    var r = _traffic.Where(i, tick);
                    if (!r.Away && Vector3.DistanceSquared(r.At, _sound.Ear) < Near * Near) _near.Add(i);
                }
            }
            foreach (int i in _near)
            {
                var r = _traffic.Where(i, tick);
                var at = r.At + new Vector3(0f, 0.6f, 0f);
                bool cart = _traffic.Of(i).Kind == "cart";
                if (cart)
                {
                    // the wheels stop when the cart does
                    if (r.Speed < 0.25f) { if (_sound.Playing(_said[i])) _sound.Stop(_said[i]); }
                    else if (_sound.Playing(_said[i])) _sound.Move(_said[i], at);
                    else _said[i] = _sound.At("Cart", at, loud * Math.Min(1f, 0.4f + r.Speed * 0.4f));
                }
                else if (_traffic.Of(i).Kind != "barge" && r.Speed > 0.3f && (_next[i] -= dt) <= 0f)
                {
                    _next[i] = Stroke * (0.95f + 0.1f * (i * 0.618f % 1f));
                    _sound.At("Oar", at, loud);
                }
            }
        }
    }
}
