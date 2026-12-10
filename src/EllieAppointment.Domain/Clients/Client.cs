namespace EllieAppointment.Domain.Clients;

/// <summary>
/// A paying business. The client itself is the isolation boundary: its <see cref="Id"/> is the
/// <c>ClientId</c> on every client-owned row.
/// </summary>
public sealed class Client
{
    public const string DefaultTimeZone = "Asia/Manila";
    public const string DefaultCurrency = "PHP";
    public const int MaxNameLength = 200;
    public const int MaxBranchLimit = 1000;
    public const int MaxStaffLimit = 10_000;
    public const int TrialDays = 14;
    public const int DefaultGraceDays = 7;
    public const int MaxGraceDays = 90;
    public const int MaxPostStorageMegabytes = 10_000;

    /// <summary>
    /// How long a cancelled client's data is kept, so they can come back or ask for a copy, before the super-admin
    /// may erase it. The privacy policy and client contract state the same period.
    /// </summary>
    public const int DataKeptAfterCancelledDays = 90;

    /// <summary>How many days before <see cref="PaidUntil"/> a client counts as due soon.</summary>
    public const int DueSoonDays = 7;

    public Client(string name, string slug, DateTimeOffset createdUtc, string timeZone = DefaultTimeZone, string currency = DefaultCurrency, int branchLimit = 1)
    {
        Id = Guid.CreateVersion7(createdUtc);
        Slug = Slugs.EnsureValid(slug, nameof(slug));
        Rename(name);
        ChangeRegion(timeZone, currency);
        SetBranchLimit(branchLimit);
        Status = ClientStatus.Active;
        CreatedUtc = createdUtc.ToUniversalTime();

        // The free trial ends 14 days after the start; monthly billing counts from that day.
        BillingAnchor = LocalDate(createdUtc).AddDays(TrialDays);
        PaidUntil = BillingAnchor;
        GraceDays = DefaultGraceDays;
    }

    private Client()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>Unique across clients; the default subdomain is built from it.</summary>
    public string Slug { get; private set; } = null!;

    /// <summary>IANA time zone ID. Appointment rules use it; storage stays in UTC.</summary>
    public string TimeZone { get; private set; } = null!;

    /// <summary>ISO 4217 code, used to display prices.</summary>
    public string Currency { get; private set; } = null!;

    public ClientStatus Status { get; private set; }

    /// <summary>How many active branches the client's plan allows; set by the super-admin.</summary>
    public int BranchLimit { get; private set; }

    /// <summary>How many active staff the client may have, or null for no limit; set by the super-admin as a pricing lever.</summary>
    public int? StaffLimit { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>
    /// The day the trial ended, in the client's time zone. Paid months run from it: the n-th month ends on the same
    /// day n months later, or on the month's last day when that day does not exist.
    /// </summary>
    public DateOnly BillingAnchor { get; private set; }

    /// <summary>The day payment is next due, in the client's time zone. A calendar date, not an instant.</summary>
    public DateOnly PaidUntil { get; private set; }

    /// <summary>Days after <see cref="PaidUntil"/> before the client counts as overdue.</summary>
    public int GraceDays { get; private set; }

    /// <summary>When the daily check found the client overdue and told the super-admin; cleared once paid up.</summary>
    public DateOnly? OverdueFlaggedOn { get; private set; }

    /// <summary>The optional Posts module, switched on by the super-admin. Switching it off hides posts but keeps them.</summary>
    public bool PostsEnabled { get; private set; }

    /// <summary>The space for post pictures, in megabytes, or null for the product's default.</summary>
    public int? PostStorageMegabytes { get; private set; }

    /// <summary>When the client was last marked cancelled; null while active or suspended.</summary>
    public DateTimeOffset? CancelledUtc { get; private set; }

    /// <summary>
    /// When the super-admin erased the client's data after it stayed cancelled for
    /// <see cref="DataKeptAfterCancelledDays"/>. The record, payments, and audit log are kept.
    /// </summary>
    public DateTimeOffset? DataErasedUtc { get; private set; }

    /// <summary>The first moment the data of this cancelled client may be erased, or null when it is not cancelled.</summary>
    public DateTimeOffset? DataErasableFromUtc => CancelledUtc?.AddDays(DataKeptAfterCancelledDays);

    public static bool IsValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxNameLength;

    public static bool IsValidTimeZone(string? timeZone) =>
        timeZone is not null && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone) && zone.HasIanaId;

    public static bool IsValidCurrency(string? currency) => currency is { Length: 3 } && currency.All(char.IsAsciiLetterUpper);

    public static bool IsValidBranchLimit(int branchLimit) => branchLimit is >= 1 and <= MaxBranchLimit;

    public void Rename(string name)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException($"A client name is required, up to {MaxNameLength} characters.", nameof(name));
        }

        Name = name.Trim();
    }

    public void ChangeRegion(string timeZone, string currency)
    {
        if (!IsValidTimeZone(timeZone))
        {
            throw new ArgumentException($"'{timeZone}' is not an IANA time zone (for example {DefaultTimeZone}).", nameof(timeZone));
        }

        if (!IsValidCurrency(currency))
        {
            throw new ArgumentException($"'{currency}' is not a three-letter currency code (for example {DefaultCurrency}).", nameof(currency));
        }

        TimeZone = timeZone;
        Currency = currency;
    }

    public void SetBranchLimit(int branchLimit)
    {
        if (!IsValidBranchLimit(branchLimit))
        {
            throw new ArgumentException($"The branch limit must be between 1 and {MaxBranchLimit}.", nameof(branchLimit));
        }

        BranchLimit = branchLimit;
    }

    public static bool IsValidStaffLimit(int? staffLimit) => staffLimit is null or (>= 1 and <= MaxStaffLimit);

    public void SetStaffLimit(int? staffLimit)
    {
        if (!IsValidStaffLimit(staffLimit))
        {
            throw new ArgumentException($"The staff limit is empty (no limit) or between 1 and {MaxStaffLimit}.", nameof(staffLimit));
        }

        StaffLimit = staffLimit;
    }

    public static bool IsValidPostStorageMegabytes(int? megabytes) => megabytes is null or (>= 1 and <= MaxPostStorageMegabytes);

    /// <param name="enabled">Whether the client has the Posts module.</param>
    /// <param name="storageMegabytes">The space for post pictures, or null for the product's default.</param>
    public void SetPostsModule(bool enabled, int? storageMegabytes)
    {
        if (!IsValidPostStorageMegabytes(storageMegabytes))
        {
            throw new ArgumentException($"The space for post pictures is empty (the default) or between 1 and {MaxPostStorageMegabytes} MB.", nameof(storageMegabytes));
        }

        PostsEnabled = enabled;
        PostStorageMegabytes = storageMegabytes;
    }

    public static bool IsValidGraceDays(int graceDays) => graceDays is >= 0 and <= MaxGraceDays;

    public void SetGraceDays(int graceDays)
    {
        if (!IsValidGraceDays(graceDays))
        {
            throw new ArgumentException($"Grace days must be between 0 and {MaxGraceDays}.", nameof(graceDays));
        }

        GraceDays = graceDays;
    }

    /// <summary>The calendar date in the client's time zone at <paramref name="utc"/>.</summary>
    public DateOnly LocalDate(DateTimeOffset utc) => LocalDate(TimeZone, utc);

    public static DateOnly LocalDate(string timeZone, DateTimeOffset utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.FindSystemTimeZoneById(timeZone)).DateTime);

    public SubscriptionState SubscriptionOn(DateOnly today) => SubscriptionOn(PaidUntil, GraceDays, today);

    public static SubscriptionState SubscriptionOn(DateOnly paidUntil, int graceDays, DateOnly today) =>
        today > paidUntil.AddDays(graceDays) ? SubscriptionState.Overdue
        : today > paidUntil ? SubscriptionState.InGrace
        : today >= paidUntil.AddDays(-DueSoonDays) ? SubscriptionState.DueSoon
        : SubscriptionState.Paid;

    /// <summary>
    /// Set by <see cref="Payments.PaymentLedger"/> from the client's payments. Once the client is no longer overdue,
    /// the overdue flag is cleared, so a later lapse is reported again.
    /// </summary>
    internal void SetPaidUntil(DateOnly paidUntil, DateTimeOffset now)
    {
        PaidUntil = paidUntil;
        if (SubscriptionOn(LocalDate(now)) != SubscriptionState.Overdue)
        {
            OverdueFlaggedOn = null;
        }
    }

    /// <summary>
    /// Flags an active client whose grace period has ended, once. Only a flag for the super-admin: access is never
    /// changed automatically.
    /// </summary>
    /// <returns>True when the client was flagged now.</returns>
    public bool FlagIfOverdue(DateTimeOffset now)
    {
        var today = LocalDate(now);
        if (Status != ClientStatus.Active || OverdueFlaggedOn is not null || SubscriptionOn(today) != SubscriptionState.Overdue)
        {
            return false;
        }

        OverdueFlaggedOn = today;
        return true;
    }

    /// <summary>
    /// Active and suspended clients can be cancelled; suspended and cancelled clients can be made active again,
    /// unless their data was erased. Data is never deleted by a status change.
    /// </summary>
    public Result ChangeStatus(ClientStatus newStatus, DateTimeOffset now)
    {
        if (DataErasedUtc is not null)
        {
            return Result.Failure("This client's data was erased, so it cannot be changed. Create a new client instead.");
        }

        var allowed = (Status, newStatus) switch
        {
            (ClientStatus.Active, ClientStatus.Suspended) => true,
            (ClientStatus.Active or ClientStatus.Suspended, ClientStatus.Cancelled) => true,
            (ClientStatus.Suspended or ClientStatus.Cancelled, ClientStatus.Active) => true,
            _ => false,
        };

        if (!allowed)
        {
            return Result.Failure($"A client that is {Status.ToString().ToLowerInvariant()} cannot become {newStatus.ToString().ToLowerInvariant()}.");
        }

        Status = newStatus;
        CancelledUtc = newStatus == ClientStatus.Cancelled ? now.ToUniversalTime() : null;
        return Result.Success;
    }

    /// <summary>Cancelled for at least <see cref="DataKeptAfterCancelledDays"/>, and not erased yet.</summary>
    public bool IsDueForErasure(DateTimeOffset now) =>
        Status == ClientStatus.Cancelled && DataErasedUtc is null && DataErasableFromUtc <= now;

    /// <summary>Records that the client's data was erased; the caller deletes it in the same transaction.</summary>
    public Result MarkDataErased(DateTimeOffset now)
    {
        if (Status != ClientStatus.Cancelled || DataErasedUtc is not null)
        {
            return Result.Failure("Only a cancelled client's data can be erased, once.");
        }

        if (!IsDueForErasure(now))
        {
            return Result.Failure($"A cancelled client's data is kept for {DataKeptAfterCancelledDays} days. It can be erased from {DataErasableFromUtc:yyyy-MM-dd}.");
        }

        DataErasedUtc = now.ToUniversalTime();
        return Result.Success;
    }
}
