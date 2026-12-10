using EllieAppointment.Application.Audit;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Application.SuperAdmin;

/// <param name="ClientId">The client.</param>
/// <param name="Name">The business name.</param>
/// <param name="TimeZone">An IANA time zone.</param>
/// <param name="Currency">A three-letter currency code.</param>
/// <param name="BranchLimit">How many active branches the plan allows.</param>
/// <param name="GraceDays">Days after the paid-until date before the client counts as overdue.</param>
/// <param name="StaffLimit">How many active staff the plan allows, or null for no limit.</param>
public sealed record UpdateClientRequest(Guid ClientId, string Name, string TimeZone, string Currency, int BranchLimit, int GraceDays, int? StaffLimit);

/// <summary>
/// The super-admin's changes to a client: name, region, branch and staff limits, grace days, status, and optional
/// modules.
/// </summary>
public sealed class ClientSettingsHandler(IClientAdministrationStore store, IAuditLog audit, TimeProvider timeProvider)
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

        if (!Client.IsValidGraceDays(request.GraceDays))
        {
            return Result.Failure($"Grace days must be between 0 and {Client.MaxGraceDays}.");
        }

        if (!Client.IsValidStaffLimit(request.StaffLimit))
        {
            return Result.Failure($"The staff limit is empty (no limit) or between 1 and {Client.MaxStaffLimit}.");
        }

        var result = await store.UpdateAsync(request.ClientId, (client, usage) =>
        {
            if (request.BranchLimit < usage.ActiveBranches)
            {
                return Result.Failure(
                    $"This client has {usage.ActiveBranches} active branches. Deactivate branches first, or keep the limit at {usage.ActiveBranches} or more.");
            }

            if (request.StaffLimit < usage.ActiveStaff)
            {
                return Result.Failure(
                    $"This client has {usage.ActiveStaff} active staff. Keep the limit at {usage.ActiveStaff} or more, or ask the client to deactivate staff first.");
            }

            client.Rename(request.Name);
            client.ChangeRegion(request.TimeZone, currency);
            client.SetBranchLimit(request.BranchLimit);
            client.SetGraceDays(request.GraceDays);
            client.SetStaffLimit(request.StaffLimit);
            return Result.Success;
        }, cancellationToken);

        if (result.Succeeded)
        {
            await audit.RecordAsync(
                request.ClientId,
                AuditActions.ClientUpdated,
                $"Saved settings: name {request.Name.Trim()}, {request.TimeZone}, {currency}, branch limit {request.BranchLimit}, staff limit {request.StaffLimit?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}, {request.GraceDays} grace days.",
                request.ClientId,
                cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Switches the Posts module on or off. Off hides the posts from the client's site and admin area; nothing is
    /// deleted. A lower picture space than already used only stops new pictures.
    /// </summary>
    /// <param name="clientId">The client.</param>
    /// <param name="enabled">Whether the client has the module.</param>
    /// <param name="storageMegabytes">The client's picture space, or null for the product's default.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    public async Task<Result> UpdatePostsModuleAsync(Guid clientId, bool enabled, int? storageMegabytes, CancellationToken cancellationToken)
    {
        if (!Client.IsValidPostStorageMegabytes(storageMegabytes))
        {
            return Result.Failure($"The space for post pictures is empty (the default) or between 1 and {Client.MaxPostStorageMegabytes} MB.");
        }

        var result = await store.UpdateAsync(clientId, (client, _) =>
        {
            client.SetPostsModule(enabled, storageMegabytes);
            return Result.Success;
        }, cancellationToken);

        if (result.Succeeded)
        {
            var space = storageMegabytes is { } megabytes ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{megabytes} MB") : "the default";
            await audit.RecordAsync(clientId, AuditActions.ClientModulesChanged, $"Posts {(enabled ? "on" : "off")}, picture space {space}.", clientId, cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Suspending or cancelling stops sign-in for the client's owner and branch managers; open sessions end within a
    /// minute. Nothing is deleted.
    /// </summary>
    public async Task<Result> ChangeStatusAsync(Guid clientId, ClientStatus status, CancellationToken cancellationToken)
    {
        var result = await store.UpdateAsync(clientId, (client, _) => client.ChangeStatus(status, timeProvider.GetUtcNow()), cancellationToken);
        if (result.Succeeded)
        {
            await audit.RecordAsync(clientId, AuditActions.ClientStatusChanged, $"Changed the status to {status}.", clientId, cancellationToken);
        }

        return result;
    }
}
