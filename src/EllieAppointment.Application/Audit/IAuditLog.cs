using EllieAppointment.Application.Accounts;

namespace EllieAppointment.Application.Audit;

/// <summary>
/// Records admin actions. The actor is the signed-in admin (or "System" for background jobs), found by the
/// implementation, so handlers only say what happened. Call it after the change succeeded.
/// </summary>
public interface IAuditLog
{
    /// <param name="clientId">The client concerned, or null for product-wide actions.</param>
    /// <param name="action">A stable code from <see cref="AuditActions"/>.</param>
    /// <param name="summary">One sentence for people; no customer personal data.</param>
    /// <param name="targetId">The thing acted on, if any.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <param name="actor">Who acted, when the request is not signed in yet (the sign-in itself); otherwise found.</param>
    Task RecordAsync(Guid? clientId, string action, string summary, Guid? targetId, CancellationToken cancellationToken, CurrentAdminInfo? actor = null);

    Task<IReadOnlyList<AuditEntryInfo>> ListAsync(Guid? clientId, int limit, CancellationToken cancellationToken);
}

public sealed record AuditEntryInfo(DateTimeOffset OccurredUtc, string ActorName, Guid? ClientId, string? ClientName, string Action, string Summary);

/// <summary>The current admin, for audit entries and "recorded by" fields.</summary>
public interface ICurrentAdmin
{
    /// <returns>The signed-in admin, or null outside a signed-in request (background jobs).</returns>
    Task<CurrentAdminInfo?> GetAsync();
}

public sealed record CurrentAdminInfo(Guid UserId, string FullName, AccountKind Kind);

public static class AuditActions
{
    public const string SignedIn = "account.signed_in";
    public const string ClientCreated = "client.created";
    public const string ClientUpdated = "client.updated";
    public const string ClientStatusChanged = "client.status_changed";
    public const string ClientDataErased = "client.data_erased";
    public const string ClientDesignChanged = "client.design_changed";
    public const string ClientModulesChanged = "client.modules_changed";
    public const string ClientFlaggedOverdue = "client.flagged_overdue";
    public const string DomainAdded = "domain.added";
    public const string DomainVerified = "domain.verified";
    public const string DomainMadePrimary = "domain.made_primary";
    public const string DomainRemoved = "domain.removed";
    public const string AccountInvited = "account.invited";
    public const string InviteResent = "account.invite_resent";
    public const string AuthenticatorReset = "account.authenticator_reset";
    public const string AccountRemoved = "account.removed";
    public const string ManagerBranchesChanged = "account.branches_changed";
    public const string PaymentRecorded = "payment.recorded";
    public const string PaymentCorrected = "payment.corrected";
    public const string PaymentVoided = "payment.voided";
    public const string ReceiptAttached = "payment.receipt_attached";
    public const string BranchAdded = "branch.added";
    public const string BranchUpdated = "branch.updated";
    public const string BranchDeactivated = "branch.deactivated";
    public const string BranchReactivated = "branch.reactivated";
    public const string ServiceAdded = "service.added";
    public const string ServiceUpdated = "service.updated";
    public const string ServiceDeactivated = "service.deactivated";
    public const string ServiceReactivated = "service.reactivated";
    public const string StaffAdded = "staff.added";
    public const string StaffUpdated = "staff.updated";
    public const string StaffDeactivated = "staff.deactivated";
    public const string StaffReactivated = "staff.reactivated";
    public const string StaffPhotoChanged = "staff.photo_changed";
    public const string StaffHoursChanged = "staff.hours_changed";
    public const string TimeOffAdded = "staff.time_off_added";
    public const string TimeOffRemoved = "staff.time_off_removed";
    public const string OpeningHoursChanged = "schedule.hours_changed";
    public const string AppointmentRulesChanged = "schedule.rules_changed";
    public const string SpecialHoursChanged = "schedule.special_hours_changed";
    public const string ClosureAdded = "schedule.closure_added";
    public const string ClosureRemoved = "schedule.closure_removed";
    public const string TimeBlocked = "schedule.time_blocked";
    public const string BlockedTimeRemoved = "schedule.blocked_time_removed";
    public const string AppointmentBooked = "appointment.booked";
    public const string AppointmentMoved = "appointment.moved";
    public const string AppointmentCancelled = "appointment.cancelled";
    public const string AppointmentCompleted = "appointment.completed";
    public const string AppointmentNoShow = "appointment.no_show";
    public const string FollowUpRecorded = "follow_up.recorded";
    public const string FollowUpsExported = "follow_up.exported";
    public const string ClientDataExported = "client.data_exported";
    public const string CustomerDataExported = "customer.data_exported";
    public const string CustomerErased = "customer.erased";
    public const string PostCreated = "post.created";
    public const string PostUpdated = "post.updated";
    public const string PostPublished = "post.published";
    public const string PostUnpublished = "post.unpublished";
    public const string PostDeleted = "post.deleted";
    public const string PostPicturesChanged = "post.pictures_changed";
}
