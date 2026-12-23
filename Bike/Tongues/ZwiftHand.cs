using System.Security.Cryptography;
using Rider.Bike.Signals;

namespace Rider.Bike.Tongues;

/// <summary>
/// What Zwift's clickers and hand controllers need beyond the buttons themselves, which <see cref="Buttons.Clicker"/> reads; <c>Device</c> has already greeted them.
/// The first hand controllers stay silent until a secret key is agreed on, and hide everything behind it afterwards: ours and theirs on the curve P-256, stretched with HKDF, then AES-CCM with a tag of four bytes.
/// The right half of the second clicker falls asleep a minute after its last press and then ignores buttons for half a minute; started anew in time it doesn't.
/// The left half wants a permit that only Zwift gives out, once a day. That is Zwift's to decide: we only say so.
/// </summary>
public sealed class ZwiftHand : Tongue
{
    public override Guid Sign => Ids.ClickerHeard;
    const byte RightHalf = 0x0A, Restart = 0x18;
    byte kind; bool spoke, shut, resting = true; double since = -1, askedAt = -99, heardAt;
    ECDiffieHellman? ours; byte[] mine = []; AesCcm? secret; readonly byte[] nonce = new byte[8]; int asks;

    public override async Task<(Parts Can, Reach Reach)> Greet(ILink link)
    {
        // its number begins with what it is: 02 and 03 the hand controllers, 07 and 08 the ride bar, 09 the clicker, 0A and 0B the halves of the second
        if (link.Has(Ids.Serial)) try { var n = await link.Read(Ids.Serial).ConfigureAwait(false); if (n.Length > 3 && n[2] == '-') byte.TryParse(System.Text.Encoding.ASCII.GetString(n, 0, 2), System.Globalization.NumberStyles.HexNumber, null, out kind); } catch { }
        return (kind is 2 or 3 or 7 or 8 or 0x0E ? Parts.Buttons | Parts.Steering : Parts.Buttons, new());
    }

    public override bool Hear(in Heard heard, double at, ref Said said, Buttons buttons, Action<Press> press)
    {
        if (heard.From != Ids.ClickerHeard && heard.From != Ids.ClickerAnswer) return false;
        ReadOnlySpan<byte> d = heard.Data; if (d.Length == 0) return true;
        if (heard.From == Ids.ClickerHeard) heardAt = at;
        if (d.StartsWith(Buttons.Hello)) { if (asks == 0) spoke = true; else if (secret == null && d.Length >= 72) Agree(d[8..72]); return true; }
        if (secret != null)
        {
            if (d.Length < 10) return true;
            d[..4].CopyTo(nonce.AsSpan(4)); var clear = new byte[d.Length - 8]; // four bytes that count, the message, four bytes that prove it
            try { secret.Decrypt(nonce, d[4..^4], d[^4..], clear); } catch (CryptographicException) { return true; }
            d = clear;
        }
        else if (d[0] is 0x07 or 0x15 or 0x19 or 0x23 or 0x37) spoke = true;
        if (d is [0xFF, 5, 0, 0xEA or 0xFA, 5, ..]) shut = true;
        buttons.Clicker(d, press); if (buttons.Held) shut = false;
        resting = !buttons.Held;
        return true;
    }

    void Agree(ReadOnlySpan<byte> theirs)
    {
        try
        {
            using var other = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = theirs[..32].ToArray(), Y = theirs[32..].ToArray() } });
            var made = HKDF.DeriveKey(HashAlgorithmName.SHA256, ours!.DeriveRawSecretAgreement(other.PublicKey), 36, [.. theirs, .. mine]);
            secret = new(made.AsSpan(0, 32)); made.AsSpan(32).CopyTo(nonce);
        }
        catch (CryptographicException) { } // not a point on the curve: garbled on the way, asked again
    }

    public override Letter? Follow(in Around around, double now)
    {
        if (since < 0) since = heardAt = now;
        if (!spoke && secret == null && now - since > 2 && now - askedAt > 4 && asks < 20)
        {
            askedAt = now; asks++;
            if (ours == null) { ours = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256); var q = ours.ExportParameters(false).Q; mine = [.. q.X!, .. q.Y!]; }
            return new(Ids.ClickerTold, [.. Buttons.Hello, 1, 2, .. mine]);
        }
        if (kind == RightHalf && resting && now - heardAt > 50) { heardAt = now; return new(Ids.ClickerTold, [Restart]); }
        return null;
    }

    public override string? Words => shut ? "Connected, but Zwift keeps this half of the clicker locked. Connect it once in the Zwift app today, or use the right half, which needs nothing."
        : asks > 2 && !spoke && secret == null ? "Connected, but it says nothing. Press a button on it, and close other apps that may hold it, such as Zwift." : null;
}
