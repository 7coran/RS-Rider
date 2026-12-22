namespace Sapien.Loot
{
    /// <summary>What everybody inside is told of the saint's hand. Stable order: it is sent.</summary>
    public enum HandWord : byte
    {
        None,
        /// <summary>It lies in this room, in something that can be searched.</summary>
        Lies,
        Taken,
        /// <summary>Still being carried, and now in this room.</summary>
        Carried,
        Dropped,
        /// <summary>Its bearer has started to leave. The place is an exit.</summary>
        Leaving,
        /// <summary>Out for good. The place is an exit.</summary>
        Gone,
    }

    /// <summary>
    /// The one thing of a run that everybody hears about: worth more than any other find, and whoever carries it is
    /// called out by the bells, room by room, to other players and to whatever listens. It fits no pouch, so it can
    /// always be taken off its bearer. Nobody has to want it: leaving it alone is a choice as well.
    ///
    /// This class only decides what is told and when; the server says where the thing is.
    /// </summary>
    public sealed class SaintsHand
    {
        /// <summary>Seconds into the run at which its room is told. The gate is barred by then.</summary>
        public const float ToldAt = 240f;
        /// <summary>Seconds between two calls while it is carried.</summary>
        public const float CallEvery = 40f;
        /// <summary>How far one call carries to creatures (metres).</summary>
        public const float Carries = 45f;
        /// <summary>No exit lets its bearer out faster than this.</summary>
        public const float ExitSeconds = 15f;
        /// <summary>Rank points and marks for carrying it out.</summary>
        public const int Worth = 700;

        public bool Carrying { get; private set; }
        /// <summary>Out, or taken by the tide.</summary>
        public bool Over { get; private set; }
        bool _told;
        float _next;

        /// <summary>Whether a container may hold it: deep down, and open to all.</summary>
        public static bool May(in RaidSpot spot) => !spot.Locked && spot.Floor >= 2 && spot.Source is RaidSource.Chest or RaidSource.Reliquary or RaidSource.Coffin;

        public void Reset()
        {
            Carrying = Over = _told = false;
            _next = 0f;
        }

        /// <summary>Call often. <paramref name="carried"/>: somebody has it now. Returns what is to be told, with the room it is in.</summary>
        public HandWord Step(float run, bool carried)
        {
            if (Over) return HandWord.None;
            if (carried != Carrying)
            {
                Carrying = carried;
                _told = true;
                _next = run + CallEvery;
                return carried ? HandWord.Taken : HandWord.Dropped;
            }
            if (carried && run >= _next)
            {
                _next = run + CallEvery;
                return HandWord.Carried;
            }
            if (_told || carried || run < ToldAt) return HandWord.None;
            _told = true;
            return HandWord.Lies;
        }

        /// <summary>Its bearer got out.</summary>
        public void Leave() => Over = true;

        public static string Say(HandWord word, string place) => word switch
        {
            HandWord.Lies => place == null ? "The bells speak of a saint's hand, somewhere below." : "The bells speak of a saint's hand. It lies in the " + place + ".",
            HandWord.Taken => place == null ? "Every bell answers. Somebody has taken the saint's hand." : "Every bell answers. Somebody has taken the saint's hand in the " + place + ".",
            HandWord.Carried => place == null ? "The saint's hand is on the move." : "The saint's hand is in the " + place + ".",
            HandWord.Dropped => place == null ? "The saint's hand has been let fall." : "The saint's hand lies on the floor in the " + place + ".",
            HandWord.Leaving => "Somebody is leaving with the saint's hand: " + place + ".",
            HandWord.Gone => "The saint's hand has left the undercroft.",
            _ => null,
        };
    }
}
