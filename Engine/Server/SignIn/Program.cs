using System;
using System.Net.Http;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sapien.Accounts;

// The sign-in service. POST /signin {"provider": "steam", "proof": "<ticket in hex>"} answers with a ticket for one game server
// and that server's address. It keeps nothing itself, so several can run side by side. Settings come from the environment:
//   SAPIEN_DB            the database
//   SAPIEN_TICKET_SECRET 32 random bytes or more in base64, the same on every game server
//   STEAM_KEY, STEAM_APP the publisher key and the game's number (without them Steam sign-in is off)
//   SAPIEN_DEV_SIGNIN=1  lets anybody in under any name; for tests on one's own machine only
//   SAPIEN_PROXY         address of the HTTPS proxy in front, which says who is really calling
// Run it behind something that speaks HTTPS. Addresses are used for the limit below and never written down.

static string Setting(string name) => Environment.GetEnvironmentVariable(name);

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Room for a household or a student house signing in after a restart.
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c => RateLimitPartition.GetTokenBucketLimiter(
        c.Connection.RemoteIpAddress?.ToString() ?? "",
        _ => new TokenBucketRateLimiterOptions { TokenLimit = 30, TokensPerPeriod = 1, ReplenishmentPeriod = TimeSpan.FromSeconds(2) }));
});
var app = builder.Build();
if (Setting("SAPIEN_PROXY") is string proxy)
{
    // Without this everybody would share the proxy's one limit. Nobody but the proxy is believed.
    var o = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor };
    o.KnownProxies.Clear();
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Add(System.Net.IPAddress.Parse(proxy));
    app.UseForwardedHeaders(o);
}
app.UseRateLimiter();

string db = Setting("SAPIEN_DB") ?? throw new Exception("SAPIEN_DB is missing");
string secret = Setting("SAPIEN_TICKET_SECRET") ?? throw new Exception("SAPIEN_TICKET_SECRET is missing");
var store = new PostgresStore(db);
var seal = new TicketSeal(Convert.FromBase64String(secret));
var steam = Setting("STEAM_KEY") is string key && uint.TryParse(Setting("STEAM_APP"), out uint number)
    ? new SteamCheck(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }, key, number) : null;
bool dev = Setting("SAPIEN_DEV_SIGNIN") == "1";
if (dev) app.Logger.LogWarning("Anybody can sign in as anybody (SAPIEN_DEV_SIGNIN=1). Never do this on a public server.");

app.MapPost("/signin", async (SignInRequest r) =>
{
    (string player, string owner)? who = null;
    try
    {
        if (r.Provider == "steam" && steam != null) who = await steam.Who(r.Proof);
        else if (r.Provider == "dev" && dev && r.Proof is { Length: > 0 and <= 64 }) who = (r.Proof, r.Proof);
    }
    catch (SteamAwayException e)
    {
        app.Logger.LogWarning("{Trouble}", e.Message);
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
    if (who == null) return Results.Unauthorized();
    Account a = store.SignIn(r.Provider, who.Value.player, who.Value.owner);
    var (server, address) = store.ServerFor(a.Id);
    if (server == 0) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    byte[] ticket;
    lock (seal) ticket = seal.Issue(a, server, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    return Results.Ok(new { ticket = Convert.ToBase64String(ticket), server, address });
});
app.Run();

sealed record SignInRequest(string Provider, string Proof);
