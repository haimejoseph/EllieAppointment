using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Payments;

namespace EllieAppointment.Application.SuperAdmin.Payments;

/// <summary>Reads and saves subscription payments, for the super-admin only. Uses system data access.</summary>
public interface IPaymentStore
{
    /// <param name="clientId">One client's payments, or every client's when null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<IReadOnlyList<PaymentInfo>> ListAsync(Guid? clientId, CancellationToken cancellationToken);

    /// <summary>
    /// Loads the client and all its payments, applies <paramref name="change"/>, and saves only if it succeeded:
    /// new payments, corrections, voids, and the recalculated paid-until date, together.
    /// </summary>
    Task<Result> UpdateLedgerAsync(Guid clientId, Func<Client, PaymentLedger, Result> change, CancellationToken cancellationToken);

    Task<PaymentReceiptInfo?> FindReceiptAsync(Guid paymentId, CancellationToken cancellationToken);
}

public sealed record PaymentInfo(
    Guid Id,
    Guid ClientId,
    string ClientName,
    decimal Amount,
    string Currency,
    int MonthsCovered,
    PaymentMethod Method,
    string? ReferenceNumber,
    DateOnly PaidOn,
    string? Notes,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    string RecordedBy,
    DateTimeOffset RecordedUtc,
    DateTimeOffset? CorrectedUtc,
    DateTimeOffset? VoidedUtc,
    string? VoidReason,
    string? ReceiptFileName)
{
    public bool IsVoided => VoidedUtc is not null;
}

public sealed record PaymentReceiptInfo(Guid PaymentId, Guid ClientId, string Key, string ContentType, string FileName);
