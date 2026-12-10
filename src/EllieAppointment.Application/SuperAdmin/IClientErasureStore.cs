using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.SuperAdmin;

/// <param name="Id">The client.</param>
/// <param name="Name">The business name.</param>
/// <param name="CancelledUtc">When it was cancelled.</param>
public sealed record ClientDueForErasure(Guid Id, string Name, DateTimeOffset CancelledUtc);

/// <summary>What erasing deleted, for the audit log.</summary>
public sealed record ErasedClientData(int Appointments, int Customers, int Staff, int Accounts, int Posts);

/// <summary>Erases a cancelled client's data, across clients through system access (super-admin only).</summary>
public interface IClientErasureStore
{
    /// <returns>Cancelled clients past their kept period whose data was not erased yet, longest cancelled first.</returns>
    Task<IReadOnlyList<ClientDueForErasure>> ListDueAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// In one transaction: locks the client and applies <paramref name="mark"/> (<see cref="Client.MarkDataErased"/>).
    /// Only if it succeeded, deletes every row of the client's data except the client record, its payments, and the
    /// audit log, and saves the client.
    /// </summary>
    /// <returns>What was deleted, a failure, or null when there is no such client.</returns>
    Task<Result<ErasedClientData>?> EraseAsync(Guid clientId, Func<Client, Result> mark, CancellationToken cancellationToken);
}
