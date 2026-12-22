using System;

namespace Sapien.Social
{
    // Guilds: what they are is GuildHall's.
    public sealed partial class Crowd
    {
        GuildHall _guilds;
        /// <summary>The guilds of the people here. One that keeps nothing until another is given (<see cref="GuildHall.Books"/>).</summary>
        public GuildHall Guilds
        {
            get => _guilds;
            set { _guilds?.Close(); _guilds = value; foreach (var p in _all) value.Enter(p); }
        }
        /// <summary>Seconds since 1970, for guilds that keep nothing.</summary>
        public Func<long> Clock = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        internal byte[] Paper => _page;

        public Crowd() => _guilds = new GuildHall(this);
    }
}
