using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Domain.Branches;

/// <summary>
/// A location of a client, with its own address, hours, and staff. Every client has at least one; the use case
/// that creates a client creates its first branch.
/// </summary>
public sealed class Branch : ClientOwnedEntity
{
    public const int MaxNameLength = 200;

    public const int MaxAddressLineLength = 300;
    public const int MaxPlaceLength = 100;
    public const int MaxPostalCodeLength = 20;
    public const int MaxPhoneLength = 40;
    public const int MaxEmailLength = 254;

    public Branch(string name, string slug, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        Rename(name);
        Slug = Slugs.EnsureValid(slug, nameof(slug));
        IsActive = true;
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private Branch()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>Unique within the client; used in the direct link that preselects this branch.</summary>
    public string Slug { get; private set; } = null!;

    public string? AddressLine { get; private set; }

    public string? City { get; private set; }

    public string? Province { get; private set; }

    public string? PostalCode { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public bool IsActive { get; private set; }

    public AppointmentRules Rules { get; private set; } = AppointmentRules.Default;

    public DateTimeOffset CreatedUtc { get; private set; }

    public static bool IsValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxNameLength;

    public void Rename(string name)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException($"A branch name is required, up to {MaxNameLength} characters.", nameof(name));
        }

        Name = name.Trim();
    }

    /// <summary>Only <see cref="ClientBranches"/> changes it, so slugs stay unique within the client.</summary>
    internal void ChangeSlug(string slug) => Slug = Slugs.EnsureValid(slug, nameof(slug));

    /// <summary>Only <see cref="ClientBranches"/> changes it, so the branch limit and "at least one active" hold.</summary>
    internal void SetActive(bool isActive) => IsActive = isActive;

    public void SetAddress(string? addressLine, string? city, string? province, string? postalCode)
    {
        AddressLine = Clean(addressLine);
        City = Clean(city);
        Province = Clean(province);
        PostalCode = Clean(postalCode);
    }

    public void SetRules(AppointmentRules rules)
    {
        if (rules.Problem() is { } problem)
        {
            throw new ArgumentException(problem, nameof(rules));
        }

        Rules = rules;
    }

    public void SetContact(string? phone, string? email)
    {
        Phone = Clean(phone);
        Email = Clean(email);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
