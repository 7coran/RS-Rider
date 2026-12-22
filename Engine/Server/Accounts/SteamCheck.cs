using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace Sapien.Accounts
{
    /// <summary>
    /// Asks Steam whose ticket this is. The player's game gets the ticket from Steam (GetAuthTicketForWebApi with
    /// <see cref="Identity"/>) and sends it to us; we never see a password, a name or an address.
    /// https://partner.steamgames.com/doc/webapi/ISteamUserAuth
    /// </summary>
    public sealed class SteamCheck
    {
        /// <summary>Tickets made for another service, or stolen from one, don't open ours.</summary>
        public const string Identity = "sapien-signin";
        const int LongestTicket = 8192;

        readonly HttpClient _http;
        readonly string _start;

        /// <param name="site">Tests put their own stand-in here.</param>
        public SteamCheck(HttpClient http, string publisherKey, uint app, string site = "https://partner.steam-api.com")
        {
            _http = http;
            _start = $"{site}/ISteamUserAuth/AuthenticateUserTicket/v1/?key={Uri.EscapeDataString(publisherKey)}&appid={app}&identity={Identity}&ticket=";
        }

        /// <summary>The player's Steam number and that of whoever owns the copy, or null when Steam says no. Throws when Steam can't be asked.</summary>
        public async Task<(string player, string owner)?> Who(string ticket)
        {
            if (string.IsNullOrEmpty(ticket) || ticket.Length > LongestTicket) return null;
            foreach (char c in ticket) if (!Uri.IsHexDigit(c)) return null;
            string text;
            // The address holds our key: no error from here may be shown or logged with it.
            try
            {
                using HttpResponseMessage answer = await _http.GetAsync(_start + ticket);
                if ((int)answer.StatusCode is >= 400 and < 500 and not 429 and not 403) return null;
                if (!answer.IsSuccessStatusCode) throw new SteamAwayException("Steam answered " + (int)answer.StatusCode);
                text = await answer.Content.ReadAsStringAsync();
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException) { throw new SteamAwayException("Steam didn't answer"); }
            try
            {
                using JsonDocument d = JsonDocument.Parse(text);
                if (!d.RootElement.GetProperty("response").TryGetProperty("params", out JsonElement p)) return null;
                if (p.GetProperty("result").GetString() != "OK") return null;
                if (p.TryGetProperty("publisherbanned", out JsonElement banned) && banned.GetBoolean()) return null;
                string player = p.GetProperty("steamid").GetString();
                if (!ulong.TryParse(player, out ulong n) || n == 0) return null;
                string owner = p.TryGetProperty("ownersteamid", out JsonElement o) ? o.GetString() : null;
                return (player, ulong.TryParse(owner, out n) && n != 0 ? owner : player);
            }
            catch (Exception e) when (e is JsonException || e is InvalidOperationException || e is System.Collections.Generic.KeyNotFoundException)
            {
                throw new SteamAwayException("Steam's answer can't be read");
            }
        }
    }

    public sealed class SteamAwayException : Exception
    {
        public SteamAwayException(string message) : base(message) { }
    }
}
