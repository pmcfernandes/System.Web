using System.Security.Cryptography;
using System.Text;

namespace System.Web.UI;

/// <summary>
/// Signs and verifies the __VIEWSTATE and __EVENTVALIDATION payloads with
/// HMAC-SHA256 (the equivalent of ASP.NET's machine key view state MAC).
/// The key comes from web.config &lt;machineKey validationKey="..." /&gt; or is
/// generated randomly per application instance.
/// </summary>
internal static class ViewStateProtector
{
    private static readonly object Sync = new();
    private static byte[] _key;

    private static byte[] Key
    {
        get
        {
            lock (Sync)
            {
                if (_key == null)
                {
                    var configured = Configuration.WebConfigurationManager.MachineKey?.ValidationKey;
                    _key = !string.IsNullOrEmpty(configured)
                        ? SHA256.HashData(Encoding.UTF8.GetBytes(configured))
                        : RandomNumberGenerator.GetBytes(32);
                }

                return _key;
            }
        }
    }

    public static string Protect(string payload)
    {
        var bytes = Encoding.UTF8.GetBytes(payload ?? "");
        var mac = HMACSHA256.HashData(Key, bytes);
        return Convert.ToBase64String(bytes) + ":" + Convert.ToBase64String(mac);
    }

    public static string Unprotect(string protectedValue, string purpose)
    {
        if (string.IsNullOrEmpty(protectedValue))
            throw new HttpException($"The {purpose} is empty.");

        var parts = protectedValue.Split(':');
        if (parts.Length != 2)
            throw new HttpException($"The {purpose} is invalid and could not be decoded.");

        byte[] bytes, mac;
        try
        {
            bytes = Convert.FromBase64String(parts[0]);
            mac = Convert.FromBase64String(parts[1]);
        }
        catch (FormatException ex)
        {
            throw new HttpException($"The {purpose} is invalid and could not be decoded.", ex);
        }

        var expected = HMACSHA256.HashData(Key, bytes);
        if (!CryptographicOperations.FixedTimeEquals(mac, expected))
            throw new HttpException(
                $"The {purpose} MAC check failed. The value may have been tampered with.");

        return Encoding.UTF8.GetString(bytes);
    }
}
