using System.Collections.Generic;

namespace Sapien.Abilities
{
    /// <summary>
    /// What a player wants changed on their keys and the server has not granted yet. One rides along with every input, round and round, until the
    /// kit the server sends back shows it: nothing is lost with a packet, and a whole new set takes no longer than its number of ticks and one way there and back.
    /// </summary>
    public sealed class LoadoutWishes
    {
        /// <summary>Two seconds without an answer: the server does not want it.</summary>
        const int GiveUp = 120;
        struct Wish { public byte Index; public ushort Value; public int First; }
        readonly List<Wish> _all = new();
        int _next;

        public int Count => _all.Count;

        /// <summary>The keys as they will be when every wish has been granted.</summary>
        public AbilityLoadout On(in AbilityLoadout server)
        {
            var l = server;
            for (int i = 0; i < _all.Count; i++) LoadoutEdit.Apply(ref l, _all[i].Index, _all[i].Value);
            return l;
        }

        /// <summary>Why it cannot be, or nothing: then it is on its way.</summary>
        public LoadoutError Ask(in AbilityLoadout server, byte index, ushort value)
        {
            var l = On(in server);
            if (LoadoutEdit.Read(in l, index) == value) return LoadoutError.None;
            var wrong = LoadoutEdit.Apply(ref l, index, value);
            if (wrong != LoadoutError.None) return wrong;
            for (int i = _all.Count - 1; i >= 0; i--) if (_all[i].Index == index) _all.RemoveAt(i);
            _all.Add(new Wish { Index = index, Value = value, First = -1 });
            return LoadoutError.None;
        }

        /// <summary>Once for every input.</summary>
        /// <param name="tick">The tick of the input.</param>
        /// <param name="heard">The tick of the server's newest word on this player, which <paramref name="server"/> came with.</param>
        /// <param name="index">The input's edit fields; left alone when they are taken.</param>
        /// <returns>False when the server has left a wish unanswered for too long. It is dropped.</returns>
        public bool Send(in AbilityLoadout server, int tick, int heard, ref byte index, ref uint value)
        {
            if (_all.Count == 0) return true;
            bool well = true;
            for (int i = _all.Count - 1; i >= 0; i--)
            {
                var w = _all[i];
                if (w.First < 0) continue;
                // another server, another count of ticks: asked anew
                if (tick < w.First) { w.First = -1; _all[i] = w; continue; }
                // what the server said before it could have heard the wish proves nothing
                if (heard >= w.First && LoadoutEdit.Read(in server, w.Index) == w.Value) _all.RemoveAt(i);
                else if (tick - w.First > GiveUp) { _all.RemoveAt(i); well = false; }
            }
            if (_all.Count == 0 || index != 0) return well;
            _next = (_next + 1) % _all.Count;
            var next = _all[_next];
            if (next.First < 0) { next.First = tick; _all[_next] = next; }
            (index, value) = (next.Index, next.Value);
            return well;
        }
    }
}
