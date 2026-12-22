namespace Sapien.Loot
{
    /// <summary>
    /// The owner's side of item requests: they wait in line, and the oldest is repeated in every input until
    /// the server's acknowledgement carries its sequence number. Gear and raid kit each have their own line.
    /// </summary>
    public sealed class ItemRequests
    {
        struct Request { public byte Index; public ushort A, B; }

        readonly Request[] _line = new Request[32];
        int _head;
        byte _sequence;
        bool _sent;

        /// <summary>Requests still on their way.</summary>
        public int Count { get; private set; }

        /// <summary>False when too many are waiting already.</summary>
        public bool Ask(byte index, int a, int b)
        {
            if (Count >= _line.Length) return false;
            _line[(_head + Count++) % _line.Length] = new Request { Index = index, A = (ushort)a, B = (ushort)b };
            return true;
        }

        /// <summary>The edit index of the request the server has just answered, or 0. Call once per input, before <see cref="Send"/>.</summary>
        public byte Answered(byte ack)
        {
            if (Count == 0 || !_sent || ack != _sequence) return 0;
            byte index = _line[_head].Index;
            _sent = false;
            _head = (_head + 1) % _line.Length;
            Count--;
            return index;
        }

        /// <summary>Put the oldest request into the input's edit fields, unless something else is using them.</summary>
        public void Send(byte ack, ref byte editIndex, ref uint editValue)
        {
            if (Count == 0 || editIndex != 0) return;
            if (!_sent)
            {
                _sent = true;
                _sequence = LootEdit.Next(ack);
            }
            Request r = _line[_head];
            editIndex = r.Index;
            editValue = LootEdit.Value(r.A, r.B, _sequence);
        }
    }
}
