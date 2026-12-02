namespace EllieAppointment.Domain.Audit;

/// <summary>
/// One admin or super-admin action, kept for accountability: who did what to which client, and when. Append-only:
/// the database lets no role change or delete an entry. The summary names admin users and businesses, never a
/// customer's personal data.
/// </summary>
public sealed class AuditEntry
{
    public const int MaxActionLength = 64;
    public const int MaxSummaryLength = 500;
    public const int MaxActorNameLength = 200;

    public AuditEntry(DateTimeOffset occurredUtc, Guid? actorUserId, string actorName, Guid? clientId, string action, string summary, Guid? targetId)
    {
        if (string.IsNullOrWhiteSpace(action) || action.Length > MaxActionLength)
        {
            throw new ArgumentException("An audit action is a short code such as client.created.", nameof(action));
        }

        Id = Guid.CreateVersion7(occurredUtc);
        OccurredUtc = occurredUtc.ToUniversalTime();
        ActorUserId = actorUserId;
        ActorName = Truncate(actorName, MaxActorNameLength);
        ClientId = clientId;
        Action = action;
        Summary = Truncate(summary, MaxSummaryLength);
        TargetId = targetId;
    }

    private AuditEntry()
    {
    }

    public Guid Id { get; private set; }

    public DateTimeOffset OccurredUtc { get; private set; }

    /// <summary>Null for the system itself (background jobs).</summary>
    public Guid? ActorUserId { get; private set; }

    /// <summary>The name at the time, so the entry still reads correctly after the account changes or goes.</summary>
    public string ActorName { get; private set; } = null!;

    /// <summary>The client the action concerned, or null for product-wide actions.</summary>
    public Guid? ClientId { get; private set; }

    /// <summary>A stable code, such as <c>payment.voided</c>, for filtering.</summary>
    public string Action { get; private set; } = null!;

    /// <summary>One sentence for people to read.</summary>
    public string Summary { get; private set; } = null!;

    /// <summary>The thing acted on (a payment, a hostname, a user), when there is one.</summary>
    public Guid? TargetId { get; private set; }

    private static string Truncate(string text, int maxLength)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..(maxLength - 1)] + "…";
    }
}
