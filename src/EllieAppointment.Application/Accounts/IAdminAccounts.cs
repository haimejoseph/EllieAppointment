using EllieAppointment.Domain;

namespace EllieAppointment.Application.Accounts;

/// <summary>
/// Admin user accounts, for the screens that manage them. Accounts are created without a password: the person gets
/// an emailed invite link (valid 7 days) to set one, and sets up their authenticator at the first sign-in.
/// Callers decide who may do what; this only carries it out.
/// </summary>
public interface IAdminAccounts
{
    Task<IReadOnlyList<AdminAccountInfo>> ListForClientAsync(Guid clientId, CancellationToken cancellationToken);

    Task<AdminAccountInfo?> FindAsync(Guid userId, CancellationToken cancellationToken);

    Task<bool> IsEmailTakenAsync(string email, CancellationToken cancellationToken);

    /// <summary>Where notices for the product owner go.</summary>
    Task<IReadOnlyList<string>> ListSuperAdminEmailsAsync(CancellationToken cancellationToken);

    /// <summary>Creates the account and emails the invite.</summary>
    Task<Result<Guid>> InviteAsync(AccountInvitation invitation, CancellationToken cancellationToken);

    /// <summary>Emails a new invite link, for an account whose password is not set yet.</summary>
    Task<Result> ResendInviteAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Deletes the account; the person's open sessions end within a minute. Audit entries keep their name.</summary>
    Task<Result> RemoveAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Turns off two-factor sign-in and removes the authenticator, for a lost phone. The person's sessions end and
    /// they set up a new authenticator at their next sign-in.
    /// </summary>
    Task<Result> ResetAuthenticatorAsync(Guid userId, CancellationToken cancellationToken);
}

/// <param name="ClientId">Null only for a super-admin.</param>
/// <param name="Kind">What the account is for.</param>
/// <param name="Email">Becomes the user name; unique across every client.</param>
/// <param name="FullName">Shown in the admin area and the audit log.</param>
/// <param name="BusinessName">Named in the invite email; null for a super-admin.</param>
public sealed record AccountInvitation(Guid? ClientId, AccountKind Kind, string Email, string FullName, string? BusinessName);

public sealed record AdminAccountInfo(
    Guid Id,
    Guid? ClientId,
    string FullName,
    string Email,
    AccountKind Kind,
    bool HasPassword,
    bool HasAuthenticator,
    bool IsLockedOut);
