using System;

namespace Sapien.Accounts
{
    // A record that goes to a server beside this one with its player, while the game runs on: written down for the neighbour first (Offer), and
    // handed over in the store only when the neighbour has it (Handed). When the line between the two breaks in between, nothing has happened (Keep).
    public sealed partial class Keeper
    {
        /// <summary>
        /// This record as it is now, for the neighbour to <see cref="Arrive"/> with. Until <see cref="Handed"/> or <see cref="Keep"/> nothing of it is
        /// stored and nothing may pass to or from it. False when it can't go now.
        /// </summary>
        public bool Offer(RecordKey key, out Crossing crossing)
        {
            crossing = default;
            if (!_held.TryGetValue(key, out Held h) || !h.Settled || _lost || h.Write == null || _now.Contains(key)) return false;
            crossing = new Crossing { Key = key, Body = Take(h), From = Server, Moves = h.Moves + 1 };
            h.Settled = false;
            return true;
        }

        /// <summary>The neighbour has it: from here on it is that server's, in the state that was offered.</summary>
        public void Handed(in Crossing c, int server)
        {
            if (!_held.TryGetValue(c.Key, out Held h) || h.Moves + 1 != c.Moves) return;
            byte[] body = c.Body;
            h.Write = to => { body.CopyTo(to, 0); return body.Length; };
            Leave(h, Leaving.To, server);
        }

        public bool Holds(RecordKey key) => _held.ContainsKey(key);

        /// <summary>The neighbour never got it: it is ours as before.</summary>
        public void Keep(RecordKey key)
        {
            if (!_held.TryGetValue(key, out Held h)) return;
            h.Settled = true;
            Changed(key);
        }
    }
}
