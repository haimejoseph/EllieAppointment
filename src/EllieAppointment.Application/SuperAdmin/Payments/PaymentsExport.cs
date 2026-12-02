using EllieAppointment.Application.Export;

namespace EllieAppointment.Application.SuperAdmin.Payments;

/// <summary>The payments CSV for the super-admin's bookkeeping: one row per payment, voided ones included and marked.</summary>
public sealed class PaymentsExport(IPaymentStore store)
{
    private static readonly string[] _header =
    [
        "Client", "Paid on", "Amount", "Currency", "Months", "Period start", "Period end", "Method", "Reference",
        "Notes", "Recorded by", "Recorded at (UTC)", "Corrected at (UTC)", "Voided at (UTC)", "Void reason", "Receipt",
    ];

    /// <param name="clientId">One client's payments, or every client's when null.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    public async Task<string> BuildAsync(Guid? clientId, CancellationToken cancellationToken)
    {
        var payments = await store.ListAsync(clientId, cancellationToken);
        return Csv.Build(_header, payments
            .OrderBy(payment => payment.ClientName).ThenBy(payment => payment.PaidOn).ThenBy(payment => payment.RecordedUtc)
            .Select(payment => new object?[]
            {
                payment.ClientName, payment.PaidOn, payment.Amount, payment.Currency, payment.MonthsCovered, payment.PeriodStart,
                payment.PeriodEnd, payment.Method, payment.ReferenceNumber, payment.Notes, payment.RecordedBy, payment.RecordedUtc,
                payment.CorrectedUtc, payment.VoidedUtc, payment.VoidReason, payment.ReceiptFileName is null ? "No" : "Yes",
            }));
    }
}
