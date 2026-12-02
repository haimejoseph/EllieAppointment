using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Payments;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.SuperAdmin;

/// <summary>System access: payments are the super-admin's, across all clients, and the app role cannot read them.</summary>
internal sealed class PaymentStore(ISystemDbContextFactory systemDbContextFactory) : IPaymentStore
{
    public async Task<IReadOnlyList<PaymentInfo>> ListAsync(Guid? clientId, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var payments = context.Payments.AsNoTracking();
        if (clientId is { } id)
        {
            payments = payments.Where(payment => payment.ClientId == id);
        }

        return await payments
            .OrderByDescending(payment => payment.PaidOn).ThenByDescending(payment => payment.RecordedUtc)
            .Select(payment => new PaymentInfo(
                payment.Id,
                payment.ClientId,
                context.Clients.Where(client => client.Id == payment.ClientId).Select(client => client.Name).First(),
                payment.Amount,
                payment.Currency,
                payment.MonthsCovered,
                payment.Method,
                payment.ReferenceNumber,
                payment.PaidOn,
                payment.Notes,
                payment.PeriodStart,
                payment.PeriodEnd,
                context.Users.Where(user => user.Id == payment.RecordedByUserId).Select(user => user.FullName).FirstOrDefault() ?? "(removed user)",
                payment.RecordedUtc,
                payment.CorrectedUtc,
                payment.VoidedUtc,
                payment.VoidReason,
                payment.ReceiptFileName))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result> UpdateLedgerAsync(Guid clientId, Func<Client, PaymentLedger, Result> change, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        var client = await context.Clients.SingleOrDefaultAsync(candidate => candidate.Id == clientId, cancellationToken);
        if (client is null)
        {
            return Result.Failure("That client no longer exists.");
        }

        var ledger = new PaymentLedger(client, await context.Payments.Where(payment => payment.ClientId == clientId).ToListAsync(cancellationToken));
        var result = change(client, ledger);
        if (!result.Succeeded)
        {
            return result;
        }

        context.Payments.AddRange(ledger.Added);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success;
    }

    public async Task<PaymentReceiptInfo?> FindReceiptAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        await using var context = await systemDbContextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Payments
            .Where(payment => payment.Id == paymentId && payment.ReceiptKey != null)
            .Select(payment => new PaymentReceiptInfo(payment.Id, payment.ClientId, payment.ReceiptKey!, payment.ReceiptContentType!, payment.ReceiptFileName!))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
