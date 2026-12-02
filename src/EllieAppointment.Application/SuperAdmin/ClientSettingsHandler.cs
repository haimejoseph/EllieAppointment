using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.SuperAdmin;

public sealed record UpdateClientRequest(Guid ClientId, string Name, string TimeZone, string Currency, int BranchLimit);

/// <summary>The super-admin's changes to a client: name, region, branch limit, and status.</summary>
public sealed class ClientSettingsHandler(IClientAdministrationStore store)
{
    public async Task<Result> UpdateAsync(UpdateClientRequest request, CancellationToken cancellationToken)
    {
        if (!Client.IsValidName(request.Name))
        {
            return Result.Failure($"Enter the business name, up to {Client.MaxNameLength} characters.");
        }

        if (!Client.IsValidTimeZone(request.TimeZone))
        {
            return Result.Failure("Choose a time zone from the list.");
        }

        var currency = request.Currency.Trim().ToUpperInvariant();
        if (!Client.IsValidCurrency(currency))
        {
            return Result.Failure("The currency is a three-letter code, such as PHP.");
        }

        if (!Client.IsValidBranchLimit(request.BranchLimit))
        {
            return Result.Failure($"The branch limit must be between 1 and {Client.MaxBranchLimit}.");
        }

        return await store.UpdateAsync(request.ClientId, (client, activeBranches) =>
        {
            if (request.BranchLimit < activeBranches)
            {
                return Result.Failure(
                    $"This client has {activeBranches} active branches. Deactivate branches first, or keep the limit at {activeBranches} or more.");
            }

            client.Rename(request.Name);
            client.ChangeRegion(request.TimeZone, currency);
            client.SetBranchLimit(request.BranchLimit);
            return Result.Success;
        }, cancellationToken);
    }

    /// <summary>
    /// Suspending or cancelling stops sign-in for the client's owner and branch managers; open sessions end within a
    /// minute. Nothing is deleted.
    /// </summary>
    public Task<Result> ChangeStatusAsync(Guid clientId, ClientStatus status, CancellationToken cancellationToken) =>
        store.UpdateAsync(clientId, (client, _) => client.ChangeStatus(status), cancellationToken);
}
