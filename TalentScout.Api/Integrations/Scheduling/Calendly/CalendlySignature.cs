using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TalentScout.Api.Integrations.Scheduling.Calendly;

public sealed class CalendlySignature(IOptions<SchedulingOptions> options)
{
    public bool IsValid(byte[] body, string header)
    {
        var key = options.Value.WebhookSigningKey;

        if (string.IsNullOrWhiteSpace(key))
            return false;

        var fields = header.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().Split('=', 2)).Where(x => x.Length == 2).ToArray();
        var timestamps = fields.Where(x => x[0] == "t").ToArray();

        if (timestamps.Length != 1 || !long.TryParse(timestamps[0][1], NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp) ||
            Math.Abs((decimal)DateTimeOffset.UtcNow.ToUnixTimeSeconds() - timestamp) > 180)
            return false;

        var prefix = Encoding.UTF8.GetBytes(timestamps[0][1] + ".");
        var signed = new byte[prefix.Length + body.Length];
        prefix.CopyTo(signed, 0);
        body.CopyTo(signed, prefix.Length);
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), signed);
        foreach (var field in fields.Where(x => x[0] == "v1"))
        {
            try
            {
                var signature = Convert.FromHexString(field[1]);

                if (CryptographicOperations.FixedTimeEquals(signature, expected))
                    return true;
            }
            catch (FormatException)
            {
            }
        }

        return false;
    }
}