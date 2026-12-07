using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace EllieAppointment.Domain.Appointments;

/// <summary>
/// One-time codes and private link tokens, and the hashes stored in their place, so the database never holds a code
/// or token that works. Codes are short and live minutes, so their hash includes the appointment ID: the same code
/// on two appointments hashes differently. Tokens are 256 random bits, so a plain hash is enough.
/// </summary>
public static class Secrets
{
    public const int CodeLength = 6;

    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>URL-safe, 43 characters.</summary>
    public static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string HashCode(Guid appointmentId, string code) => Hash($"{appointmentId:N}:{code}");

    /// <summary>Compares in constant time, so the time taken tells nothing about how much of a hash matched.</summary>
    public static bool HashesMatch(string expected, string actual) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(actual));
}
