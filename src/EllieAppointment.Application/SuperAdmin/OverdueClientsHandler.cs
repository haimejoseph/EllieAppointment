using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Email;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.SuperAdmin;

/// <summary>
/// The daily check: flags clients whose grace period has ended and emails the super-admins a list. It never
/// suspends a client; the super-admin decides. Safe to run often: each client is flagged once until paid up.
/// </summary>
public sealed class OverdueClientsHandler(
    IClientAdministrationStore store,
    IAdminAccounts accounts,
    IEmailOutbox outbox,
    IAuditLog audit,
    TimeProvider timeProvider)
{
    /// <returns>The clients flagged by this run.</returns>
    public async Task<IReadOnlyList<OverdueClient>> FlagAsync(CancellationToken cancellationToken)
    {
        var flagged = await store.FlagOverdueAsync(timeProvider.GetUtcNow(), cancellationToken);
        if (flagged.Count == 0)
        {
            return flagged;
        }

        foreach (var client in flagged)
        {
            await audit.RecordAsync(client.Id, AuditActions.ClientFlaggedOverdue, $"Flagged as overdue (paid until {client.PaidUntil:yyyy-MM-dd}).", client.Id, cancellationToken);
        }

        var content = new EmailContent()
            .Paragraph(flagged.Count == 1
                ? "This client is now overdue (past its paid-until date and grace days):"
                : $"These {flagged.Count} clients are now overdue (past their paid-until date and grace days):")
            .Paragraph(string.Join("\n", flagged.Select(client => $"{client.Name}: paid until {client.PaidUntil:yyyy-MM-dd}")))
            .Paragraph("Nothing was changed: their sites and sign-in keep working until you suspend them in the super-admin area.");

        foreach (var address in await accounts.ListSuperAdminEmailsAsync(cancellationToken))
        {
            await outbox.QueueAsync(content.ToMessage(address, flagged.Count == 1 ? "1 client is overdue" : $"{flagged.Count} clients are overdue"), EmailKind.OverdueClients, cancellationToken);
        }

        return flagged;
    }
}
