using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Domain.Payments;

/// <summary>
/// A client's payments and the paid-until date they add up to. Paid months follow each other from the billing day
/// (the end of the trial), whenever the money arrived: <c>PaidUntil = BillingAnchor + all months paid</c>, so a late
/// payment does not shift the billing day and an early one does not lose days. Every change recalculates the
/// periods and <see cref="Client.PaidUntil"/>.
/// </summary>
public sealed class PaymentLedger
{
    private readonly Client _client;
    private readonly List<Payment> _payments;
    private readonly List<Payment> _added = [];

    public PaymentLedger(Client client, IEnumerable<Payment> payments)
    {
        _client = client;
        _payments = payments.ToList();

        if (_payments.Any(payment => payment.ClientId != client.Id))
        {
            throw new ArgumentException("Every payment in the ledger must belong to the client.", nameof(payments));
        }
    }

    public IReadOnlyList<Payment> Payments => _payments;

    /// <summary>New payments, to be saved.</summary>
    public IReadOnlyList<Payment> Added => _added;

    public Payment Record(PaymentDetails details, Guid recordedByUserId, DateTimeOffset now)
    {
        var payment = new Payment(details, recordedByUserId, now);
        payment.AssignToClient(_client.Id);
        _payments.Add(payment);
        _added.Add(payment);
        Recalculate(now);
        return payment;
    }

    public Result Correct(Guid paymentId, PaymentDetails details, Guid correctedByUserId, DateTimeOffset now)
    {
        if (Find(paymentId) is not { } payment)
        {
            return NotFound();
        }

        if (payment.IsVoided)
        {
            return Result.Failure("A voided payment cannot be corrected. Record a new payment instead.");
        }

        payment.Correct(details, correctedByUserId, now);
        Recalculate(now);
        return Result.Success;
    }

    public Result Void(Guid paymentId, string reason, Guid voidedByUserId, DateTimeOffset now)
    {
        if (Find(paymentId) is not { } payment)
        {
            return NotFound();
        }

        if (payment.IsVoided)
        {
            return Result.Failure("This payment is already voided.");
        }

        payment.Void(reason, voidedByUserId, now);
        Recalculate(now);
        return Result.Success;
    }

    private void Recalculate(DateTimeOffset now)
    {
        var monthsSoFar = 0;
        foreach (var payment in _payments.Where(payment => !payment.IsVoided).OrderBy(payment => payment.PaidOn).ThenBy(payment => payment.RecordedUtc))
        {
            // Counted from the anchor each time, never by adding to the previous end, so a short month (the 31st
            // becoming the 28th) does not shift every later period.
            payment.SetPeriod(_client.BillingAnchor.AddMonths(monthsSoFar), _client.BillingAnchor.AddMonths(monthsSoFar + payment.MonthsCovered));
            monthsSoFar += payment.MonthsCovered;
        }

        _client.SetPaidUntil(_client.BillingAnchor.AddMonths(monthsSoFar), now);
    }

    private Payment? Find(Guid paymentId) => _payments.SingleOrDefault(payment => payment.Id == paymentId);

    private static Result NotFound() => Result.Failure("That payment no longer exists. Refresh the page.");
}
