using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Validation;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;

namespace EllieAppointment.Application.ClientAdmin;

/// <param name="Name">Shown to customers, who choose a branch first.</param>
/// <param name="Slug">Used in the branch's direct link; filled from the name when empty.</param>
/// <param name="AddressLine">Street and number.</param>
/// <param name="City">City or municipality.</param>
/// <param name="Province">Province or region.</param>
/// <param name="PostalCode">Postal code.</param>
/// <param name="Phone">Shown on the home page.</param>
/// <param name="Email">Shown on the home page.</param>
public sealed record BranchInput(
    string Name,
    string? Slug,
    string? AddressLine,
    string? City,
    string? Province,
    string? PostalCode,
    string? Phone,
    string? Email);

/// <summary>
/// The owner adds, edits, deactivates, and reactivates branches. The plan's branch limit counts active branches.
/// </summary>
public sealed class BranchesHandler(IBranchStore store, BranchAccess access, IClientContext clientContext, IAuditLog audit, TimeProvider timeProvider)
{
    public async Task<Result<Guid>> AddAsync(BranchInput input, CancellationToken cancellationToken)
    {
        if (await access.RequireOwnerAsync() is { } refused)
        {
            return Result.Failure<Guid>(refused);
        }

        if (Validate(input) is { } invalid)
        {
            return Result.Failure<Guid>(invalid);
        }

        var slug = SlugFor(input);
        var now = timeProvider.GetUtcNow();
        Guid branchId = default;
        var result = await store.UpdateAsync(branches =>
        {
            var added = branches.Add(input.Name, slug, now);
            if (!added.Succeeded)
            {
                return added;
            }

            Apply(added.Value!, input);
            branchId = added.Value!.Id;
            return Result.Success;
        }, cancellationToken);

        if (!result.Succeeded)
        {
            return Result.Failure<Guid>(result.Error!);
        }

        await audit.RecordAsync(clientContext.ClientId, AuditActions.BranchAdded, $"Added the branch {input.Name.Trim()}.", branchId, cancellationToken);
        return Result.Of(branchId);
    }

    public async Task<Result> UpdateAsync(Guid branchId, BranchInput input, CancellationToken cancellationToken)
    {
        if (await access.RequireOwnerAsync() is { } refused)
        {
            return Result.Failure(refused);
        }

        if (Validate(input) is { } invalid)
        {
            return Result.Failure(invalid);
        }

        var result = await store.UpdateAsync(branches =>
        {
            var slugChanged = branches.ChangeSlug(branchId, SlugFor(input));
            if (!slugChanged.Succeeded)
            {
                return slugChanged;
            }

            var branch = branches.Find(branchId)!;
            branch.Rename(input.Name);
            Apply(branch, input);
            return Result.Success;
        }, cancellationToken);

        return await AuditedAsync(result, AuditActions.BranchUpdated, $"Saved the branch {input.Name.Trim()}.", branchId, cancellationToken);
    }

    public Task<Result> DeactivateAsync(Guid branchId, CancellationToken cancellationToken) =>
        ChangeActiveAsync(branchId, (branches, id) => branches.Deactivate(id), AuditActions.BranchDeactivated, "Deactivated the branch {0}.", cancellationToken);

    public Task<Result> ReactivateAsync(Guid branchId, CancellationToken cancellationToken) =>
        ChangeActiveAsync(branchId, (branches, id) => branches.Reactivate(id), AuditActions.BranchReactivated, "Reactivated the branch {0}.", cancellationToken);

    private async Task<Result> ChangeActiveAsync(
        Guid branchId,
        Func<ClientBranches, Guid, Result> change,
        string action,
        string summaryFormat,
        CancellationToken cancellationToken)
    {
        if (await access.RequireOwnerAsync() is { } refused)
        {
            return Result.Failure(refused);
        }

        string? name = null;
        var result = await store.UpdateAsync(branches =>
        {
            name = branches.Find(branchId)?.Name;
            return change(branches, branchId);
        }, cancellationToken);

        return await AuditedAsync(result, action, string.Format(System.Globalization.CultureInfo.InvariantCulture, summaryFormat, name), branchId, cancellationToken);
    }

    private async Task<Result> AuditedAsync(Result result, string action, string summary, Guid branchId, CancellationToken cancellationToken)
    {
        if (result.Succeeded)
        {
            await audit.RecordAsync(clientContext.ClientId, action, summary, branchId, cancellationToken);
        }

        return result;
    }

    private static string SlugFor(BranchInput input) =>
        string.IsNullOrWhiteSpace(input.Slug)
            ? Slugs.FromName(input.Name) is { Length: > 0 } fromName ? fromName : "branch"
            : input.Slug.Trim().ToLowerInvariant();

    private static void Apply(Branch branch, BranchInput input)
    {
        branch.SetAddress(input.AddressLine, input.City, input.Province, input.PostalCode);
        branch.SetContact(input.Phone, string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim());
    }

    private static string? Validate(BranchInput input) =>
        !Branch.IsValidName(input.Name) ? $"Enter the branch name, up to {Branch.MaxNameLength} characters."
        : TooLong(input.AddressLine, Branch.MaxAddressLineLength) ? $"The address is at most {Branch.MaxAddressLineLength} characters."
        : TooLong(input.City, Branch.MaxPlaceLength) || TooLong(input.Province, Branch.MaxPlaceLength) ? $"City and province are at most {Branch.MaxPlaceLength} characters."
        : TooLong(input.PostalCode, Branch.MaxPostalCodeLength) ? "Check the postal code."
        : TooLong(input.Phone, Branch.MaxPhoneLength) ? "Check the phone number."
        : !string.IsNullOrWhiteSpace(input.Email) && !EmailAddresses.TryNormalize(input.Email, out _) ? "Check the email address."
        : null;

    private static bool TooLong(string? value, int maxLength) => value?.Trim().Length > maxLength;
}
