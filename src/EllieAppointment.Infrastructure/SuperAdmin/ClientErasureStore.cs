using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.SuperAdmin;

/// <summary>
/// Erases a cancelled client's data through system access. Every table with a client column is either in
/// <see cref="ErasedTables"/> or <see cref="KeptTables"/>; a test fails when a new table is in neither.
/// </summary>
internal sealed class ClientErasureStore(ISystemDbContextFactory contextFactory) : IClientErasureStore
{
    /// <summary>
    /// Deleted in this order, children before the rows they point to. Table names are fixed here, never input.
    /// The email outbox keeps finished rows: they hold no content, only the daily count.
    /// </summary>
    internal static readonly IReadOnlyList<(string Table, string Condition)> ErasedTables =
    [
        ("appointment_services", ""),
        ("appointments", ""),
        ("inquiries", ""),
        ("customers", ""),
        ("post_images", ""),
        ("posts", ""),
        ("staff_time_off", ""),
        ("staff_hours", ""),
        ("staff_services", ""),
        ("staff", ""),
        ("branch_services", ""),
        ("branch_blocked_times", ""),
        ("branch_closures", ""),
        ("branch_hours", ""),
        ("special_hours", ""),
        ("branch_managers", ""),
        ("branches", ""),
        ("services", ""),
        ("users", ""),
        ("client_themes", ""),
        ("client_domains", ""),
        ("email_outbox", " AND status = 'Pending'"),
    ];

    /// <summary>The super-admin's business and tax records, and the record of who did what.</summary>
    internal static readonly IReadOnlyList<string> KeptTables = ["payments", "audit_log"];

    public async Task<IReadOnlyList<ClientDueForErasure>> ListDueAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var cancelledBefore = now.AddDays(-Client.DataKeptAfterCancelledDays);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Clients
            .Where(client => client.Status == ClientStatus.Cancelled && client.DataErasedUtc == null && client.CancelledUtc <= cancelledBefore)
            .OrderBy(client => client.CancelledUtc)
            .Select(client => new ClientDueForErasure(client.Id, client.Name, client.CancelledUtc!.Value))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<ErasedClientData>?> EraseAsync(Guid clientId, Func<Client, Result> mark, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Database.ExecuteSqlAsync($"SELECT 1 FROM clients WHERE id = {clientId} FOR UPDATE", cancellationToken);
        if (await context.Clients.SingleOrDefaultAsync(client => client.Id == clientId, cancellationToken) is not { } client)
        {
            return null;
        }

        var marked = mark(client);
        if (!marked.Succeeded)
        {
            return Result.Failure<ErasedClientData>(marked.Error!);
        }

        var deleted = new Dictionary<string, int>();
        foreach (var (table, condition) in ErasedTables)
        {
#pragma warning disable EF1002 // The table name and condition are constants of this class; the client is a parameter.
            deleted[table] = await context.Database.ExecuteSqlRawAsync($"DELETE FROM {table} WHERE client_id = {{0}}{condition}", [clientId], cancellationToken);
#pragma warning restore EF1002
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Of(new ErasedClientData(deleted["appointments"], deleted["customers"], deleted["staff"], deleted["users"], deleted["posts"]));
    }
}
