using EllieAppointment.Application.Accounts;
using Microsoft.AspNetCore.Identity;

namespace EllieAppointment.Infrastructure.Accounts;

/// <summary>
/// An admin user account (ASP.NET Core Identity). Owners and branch managers belong to exactly one client, and the
/// super-admin to none; the client never changes. The user name is the email, which is unique across all clients.
/// </summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public const int MaxFullNameLength = 200;

    public AppUser(string email, string fullName, AccountKind kind, Guid? clientId, DateTimeOffset createdUtc)
    {
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length > MaxFullNameLength)
        {
            throw new ArgumentException($"A name is required, up to {MaxFullNameLength} characters.", nameof(fullName));
        }

        if ((kind == AccountKind.SuperAdmin) != (clientId is null) || clientId == Guid.Empty)
        {
            throw new ArgumentException("Owners and branch managers belong to a client; the super-admin belongs to none.", nameof(clientId));
        }

        Id = Guid.CreateVersion7(createdUtc);
        Email = email.Trim();
        UserName = Email;
        FullName = fullName.Trim();
        Kind = kind;
        ClientId = clientId;
        CreatedUtc = createdUtc.ToUniversalTime();
        SecurityStamp = Guid.NewGuid().ToString("N");
    }

    private AppUser()
    {
    }

    public string FullName { get; private set; } = null!;

    public AccountKind Kind { get; private set; }

    /// <summary>Null only for the super-admin.</summary>
    public Guid? ClientId { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public void Rename(string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length > MaxFullNameLength)
        {
            throw new ArgumentException($"A name is required, up to {MaxFullNameLength} characters.", nameof(fullName));
        }

        FullName = fullName.Trim();
    }
}
