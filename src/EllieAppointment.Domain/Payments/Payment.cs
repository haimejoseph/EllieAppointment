namespace EllieAppointment.Domain.Payments;

public enum PaymentMethod
{
    BankTransfer,
    GCash,
    Maya,
    Cash,
    Other,
}

/// <summary>What the super-admin types in for a payment; validated by the Application layer first.</summary>
public sealed record PaymentDetails(
    decimal Amount,
    string Currency,
    int MonthsCovered,
    PaymentMethod Method,
    string? ReferenceNumber,
    DateOnly PaidOn,
    string? Notes);

/// <summary>
/// A subscription payment a client made to the product owner, recorded by the super-admin. It covers a number of
/// months; which months is worked out by <see cref="PaymentLedger"/> from all the client's payments, so voiding or
/// correcting one moves the periods after it. Never deleted: a mistake is voided, with a reason.
/// </summary>
public sealed class Payment : ClientOwnedEntity
{
    public const int MaxMonths = 24;
    public const decimal MaxAmount = 10_000_000m;
    public const int MaxReferenceLength = 100;
    public const int MaxNotesLength = 1000;
    public const int MaxVoidReasonLength = 500;

    internal Payment(PaymentDetails details, Guid recordedByUserId, DateTimeOffset recordedUtc)
    {
        Id = Guid.CreateVersion7(recordedUtc);
        Apply(details);
        RecordedByUserId = recordedByUserId;
        RecordedUtc = recordedUtc.ToUniversalTime();
    }

    private Payment()
    {
    }

    public Guid Id { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = null!;

    public int MonthsCovered { get; private set; }

    public PaymentMethod Method { get; private set; }

    public string? ReferenceNumber { get; private set; }

    /// <summary>The day the money arrived, as the super-admin entered it.</summary>
    public DateOnly PaidOn { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>First day of the months this payment covers; worked out by <see cref="PaymentLedger"/>.</summary>
    public DateOnly PeriodStart { get; private set; }

    /// <summary>The day after the covered months, which is the next due day.</summary>
    public DateOnly PeriodEnd { get; private set; }

    public Guid RecordedByUserId { get; private set; }

    public DateTimeOffset RecordedUtc { get; private set; }

    public DateTimeOffset? CorrectedUtc { get; private set; }

    public Guid? CorrectedByUserId { get; private set; }

    public DateTimeOffset? VoidedUtc { get; private set; }

    public Guid? VoidedByUserId { get; private set; }

    public string? VoidReason { get; private set; }

    public bool IsVoided => VoidedUtc is not null;

    /// <summary>Where the receipt is stored (<c>{clientId}/receipts/{random name}</c>), or null.</summary>
    public string? ReceiptKey { get; private set; }

    /// <summary>Detected from the file's content, not taken from the upload.</summary>
    public string? ReceiptContentType { get; private set; }

    /// <summary>The uploaded file's name, cleaned, for downloads only; the stored file has a random name.</summary>
    public string? ReceiptFileName { get; private set; }

    public long? ReceiptSize { get; private set; }

    public void AttachReceipt(string key, string contentType, string fileName, long size)
    {
        if (!key.StartsWith($"{ClientId}/", StringComparison.Ordinal))
        {
            throw new ArgumentException("A receipt is stored under its client's folder.", nameof(key));
        }

        ReceiptKey = key;
        ReceiptContentType = contentType;
        ReceiptFileName = fileName;
        ReceiptSize = size;
    }

    internal void Correct(PaymentDetails details, Guid correctedByUserId, DateTimeOffset correctedUtc)
    {
        Apply(details);
        CorrectedByUserId = correctedByUserId;
        CorrectedUtc = correctedUtc.ToUniversalTime();
    }

    internal void Void(string reason, Guid voidedByUserId, DateTimeOffset voidedUtc)
    {
        VoidReason = reason.Trim();
        VoidedByUserId = voidedByUserId;
        VoidedUtc = voidedUtc.ToUniversalTime();
    }

    internal void SetPeriod(DateOnly start, DateOnly end)
    {
        PeriodStart = start;
        PeriodEnd = end;
    }

    private void Apply(PaymentDetails details)
    {
        if (details.Amount <= 0 || details.Amount > MaxAmount || details.MonthsCovered is < 1 or > MaxMonths)
        {
            throw new ArgumentException("A payment needs a positive amount and 1 to 24 months.", nameof(details));
        }

        Amount = details.Amount;
        Currency = details.Currency;
        MonthsCovered = details.MonthsCovered;
        Method = details.Method;
        ReferenceNumber = Clean(details.ReferenceNumber);
        PaidOn = details.PaidOn;
        Notes = Clean(details.Notes);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
