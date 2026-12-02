namespace EllieAppointment.Application.Accounts;

/// <summary>
/// What an admin user account is for. Each account has exactly one kind; an email belongs to one business.
/// The kind is also the user's role claim, so <c>[Authorize(Roles = ...)]</c> uses these names.
/// </summary>
public enum AccountKind
{
    /// <summary>The client's main admin: every branch, plus services, prices, branches, and accounts.</summary>
    Owner,

    /// <summary>A client admin limited to the branches assigned to them.</summary>
    BranchManager,

    /// <summary>The product owner. Belongs to no client.</summary>
    SuperAdmin,
}
