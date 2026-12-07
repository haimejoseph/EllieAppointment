namespace EllieAppointment.Domain.Appointments;

/// <summary>
/// A person who has made an appointment with the client. Customers never sign in. One record per email address
/// within a client, created when a code first proves the address is theirs; later appointments update the name and
/// mobile number to the newest ones given.
/// </summary>
public sealed class Customer : ClientOwnedEntity
{
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 254;
    public const int MaxMobileLength = 40;
    public const int MinMobileDigits = 7;
    public const int MaxMobileDigits = 15;

    public Customer(string name, string email, string mobile, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        Email = EnsureEmail(email);
        NormalizedEmail = NormalizeEmail(Email);
        CreatedUtc = createdUtc.ToUniversalTime();
        UpdateContact(name, mobile);
    }

    private Customer()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = null!;

    public string Email { get; private set; } = null!;

    /// <summary>Lower case, so the same person is found whatever letter case they type.</summary>
    public string NormalizedEmail { get; private set; } = null!;

    /// <summary>As typed. Required, but never checked by SMS in v1.</summary>
    public string Mobile { get; private set; } = null!;

    public DateTimeOffset CreatedUtc { get; private set; }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static bool IsValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxNameLength;

    /// <summary>7 to 15 digits, with an optional leading + and spaces, dots, hyphens, or brackets between them.</summary>
    public static bool IsValidMobile(string? mobile)
    {
        if (string.IsNullOrWhiteSpace(mobile) || mobile.Trim().Length > MaxMobileLength)
        {
            return false;
        }

        var trimmed = mobile.Trim();
        var body = trimmed.StartsWith('+') ? trimmed[1..] : trimmed;
        var digits = body.Count(char.IsAsciiDigit);
        return body.All(character => char.IsAsciiDigit(character) || character is ' ' or '-' or '.' or '(' or ')')
            && digits is >= MinMobileDigits and <= MaxMobileDigits;
    }

    public void UpdateContact(string name, string mobile)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException($"A customer name is required, up to {MaxNameLength} characters.", nameof(name));
        }

        if (!IsValidMobile(mobile))
        {
            throw new ArgumentException("A customer needs a valid mobile number.", nameof(mobile));
        }

        Name = name.Trim();
        Mobile = mobile.Trim();
    }

    internal static string EnsureEmail(string email) =>
        string.IsNullOrWhiteSpace(email) || email.Trim().Length > MaxEmailLength || !email.Contains('@')
            ? throw new ArgumentException("A customer needs an email address.", nameof(email))
            : email.Trim();
}
