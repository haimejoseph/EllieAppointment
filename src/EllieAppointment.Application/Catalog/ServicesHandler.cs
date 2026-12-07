using EllieAppointment.Application.Audit;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Clients;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Application.Catalog;

/// <param name="Name">Shown to customers.</param>
/// <param name="Description">Plain text, optional.</param>
/// <param name="DurationMinutes">How long the appointment is, as the customer sees it.</param>
/// <param name="Price">Display only; null hides the price.</param>
/// <param name="BufferBeforeMinutes">Blocked time before the appointment, not shown to customers.</param>
/// <param name="BufferAfterMinutes">Blocked time after the appointment, not shown to customers.</param>
/// <param name="BranchIds">The branches that offer the service; every other branch does not.</param>
public sealed record ServiceInput(
    string Name,
    string? Description,
    int DurationMinutes,
    decimal? Price,
    int BufferBeforeMinutes,
    int BufferAfterMinutes,
    IReadOnlyCollection<Guid> BranchIds);

/// <param name="BranchId">The branch.</param>
/// <param name="BranchName">Its name.</param>
/// <param name="IsOffered">The service is switched on there.</param>
/// <param name="QualifiedStaff">Active staff of the branch who perform it, counted only when it is offered.</param>
/// <param name="IsBookable">Customers can choose it there.</param>
public sealed record ServiceAtBranch(Guid BranchId, string BranchName, bool IsOffered, int QualifiedStaff, bool IsBookable);

public sealed record ServiceOverview(
    Guid Id,
    string Name,
    string? Description,
    int DurationMinutes,
    decimal? Price,
    int BufferBeforeMinutes,
    int BufferAfterMinutes,
    bool IsActive,
    IReadOnlyList<ServiceAtBranch> Branches);

/// <param name="Currency">The client's currency, for prices.</param>
/// <param name="Branches">Every branch, to choose where a service is offered.</param>
/// <param name="Services">Every service, active first.</param>
public sealed record ServiceList(string Currency, IReadOnlyList<BranchDetails> Branches, IReadOnlyList<ServiceOverview> Services);

/// <summary>
/// The owner defines the services, with one price and duration for every branch, and switches each one on or off
/// per branch. Branch managers do not change services.
/// </summary>
public sealed class ServicesHandler(ICatalogStore store, BranchAccess access, IClientContext clientContext, IAuditLog audit, TimeProvider timeProvider)
{
    public async Task<ServiceList> ListAsync(CancellationToken cancellationToken)
    {
        if (await access.RequireOwnerAsync() is not null || await store.LoadAsync(cancellationToken) is not { } loaded)
        {
            return new ServiceList("", [], []);
        }

        var catalog = loaded.Catalog;
        var branches = catalog.Branches.OrderByDescending(branch => branch.IsActive).ThenBy(branch => branch.Name).ToList();
        var services = catalog.Services
            .OrderByDescending(service => service.IsActive).ThenBy(service => service.Name)
            .Select(service =>
            {
                var offeredAt = catalog.BranchesOffering(service.Id);
                return new ServiceOverview(
                    service.Id,
                    service.Name,
                    service.Description,
                    service.DurationMinutes,
                    service.Price,
                    service.BufferBeforeMinutes,
                    service.BufferAfterMinutes,
                    service.IsActive,
                    branches
                        .Select(branch =>
                        {
                            var qualified = catalog.QualifiedStaff(branch.Id, service.Id).Count;
                            return new ServiceAtBranch(branch.Id, branch.Name, offeredAt.Contains(branch.Id), qualified, qualified > 0);
                        })
                        .ToList());
            })
            .ToList();

        var branchDetails = branches
            .Select(branch => new BranchDetails(
                branch.Id, branch.Name, branch.Slug, branch.AddressLine, branch.City, branch.Province, branch.PostalCode, branch.Phone, branch.Email, branch.IsActive))
            .ToList();
        return new ServiceList(loaded.Currency, branchDetails, services);
    }

    public async Task<Result<Guid>> AddAsync(ServiceInput input, CancellationToken cancellationToken)
    {
        if (await access.RequireOwnerAsync() is { } refused)
        {
            return Result.Failure<Guid>(refused);
        }

        if (Validate(input) is { } invalid)
        {
            return Result.Failure<Guid>(invalid);
        }

        var now = timeProvider.GetUtcNow();
        Guid serviceId = default;
        var result = await store.UpdateAsync(catalog =>
        {
            var service = catalog.AddService(input.Name, input.DurationMinutes, now).Value!;
            Apply(service, input);
            serviceId = service.Id;
            return catalog.OfferAt(service.Id, input.BranchIds, now);
        }, cancellationToken);

        if (!result.Succeeded)
        {
            return Result.Failure<Guid>(result.Error!);
        }

        await audit.RecordAsync(clientContext.ClientId, AuditActions.ServiceAdded, $"Added the service {input.Name.Trim()}.", serviceId, cancellationToken);
        return Result.Of(serviceId);
    }

    public async Task<Result> UpdateAsync(Guid serviceId, ServiceInput input, CancellationToken cancellationToken)
    {
        if (await access.RequireOwnerAsync() is { } refused)
        {
            return Result.Failure(refused);
        }

        if (Validate(input) is { } invalid)
        {
            return Result.Failure(invalid);
        }

        var now = timeProvider.GetUtcNow();
        var result = await store.UpdateAsync(catalog =>
        {
            if (catalog.FindService(serviceId) is not { } service)
            {
                return Result.Failure("That service no longer exists. Refresh the page.");
            }

            service.Rename(input.Name);
            Apply(service, input);
            return catalog.OfferAt(serviceId, input.BranchIds, now);
        }, cancellationToken);

        return await AuditedAsync(result, AuditActions.ServiceUpdated, $"Saved the service {input.Name.Trim()}.", serviceId, cancellationToken);
    }

    public Task<Result> DeactivateAsync(Guid serviceId, CancellationToken cancellationToken) =>
        ChangeActiveAsync(serviceId, isActive: false, cancellationToken);

    public Task<Result> ReactivateAsync(Guid serviceId, CancellationToken cancellationToken) =>
        ChangeActiveAsync(serviceId, isActive: true, cancellationToken);

    private async Task<Result> ChangeActiveAsync(Guid serviceId, bool isActive, CancellationToken cancellationToken)
    {
        if (await access.RequireOwnerAsync() is { } refused)
        {
            return Result.Failure(refused);
        }

        string? name = null;
        var result = await store.UpdateAsync(catalog =>
        {
            name = catalog.FindService(serviceId)?.Name;
            return isActive ? catalog.ReactivateService(serviceId) : catalog.DeactivateService(serviceId);
        }, cancellationToken);

        return isActive
            ? await AuditedAsync(result, AuditActions.ServiceReactivated, $"Reactivated the service {name}.", serviceId, cancellationToken)
            : await AuditedAsync(result, AuditActions.ServiceDeactivated, $"Deactivated the service {name}.", serviceId, cancellationToken);
    }

    private async Task<Result> AuditedAsync(Result result, string action, string summary, Guid serviceId, CancellationToken cancellationToken)
    {
        if (result.Succeeded)
        {
            await audit.RecordAsync(clientContext.ClientId, action, summary, serviceId, cancellationToken);
        }

        return result;
    }

    private static void Apply(Service service, ServiceInput input)
    {
        service.Describe(input.Description);
        service.SetDuration(input.DurationMinutes);
        service.SetPrice(input.Price);
        service.SetBuffers(input.BufferBeforeMinutes, input.BufferAfterMinutes);
    }

    private static string? Validate(ServiceInput input) =>
        !Service.IsValidName(input.Name) ? $"Enter the service name, up to {Service.MaxNameLength} characters."
        : !Service.IsValidDescription(input.Description) ? $"The description is at most {Service.MaxDescriptionLength} characters."
        : !Service.IsValidDuration(input.DurationMinutes) ? $"The duration is 1 to {Service.MaxDurationMinutes} minutes."
        : !Service.IsValidPrice(input.Price) ? "The price cannot be negative. Leave it empty to hide the price."
        : !Service.IsValidBuffer(input.BufferBeforeMinutes) || !Service.IsValidBuffer(input.BufferAfterMinutes)
            ? $"Buffers are 0 to {Service.MaxBufferMinutes} minutes."
        : null;
}
