using EllieAppointment.Application.Audit;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Files;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Application.Catalog;

/// <param name="BranchId">The one branch the person works at.</param>
/// <param name="Name">Shown to customers.</param>
/// <param name="Bio">Plain text, optional.</param>
/// <param name="ServiceIds">The services the person performs.</param>
public sealed record StaffInput(Guid BranchId, string Name, string? Bio, IReadOnlyCollection<Guid> ServiceIds);

/// <param name="Id">The staff member.</param>
/// <param name="BranchId">Their branch.</param>
/// <param name="BranchName">Its name.</param>
/// <param name="Name">Their name.</param>
/// <param name="Bio">Their bio.</param>
/// <param name="IsActive">Active staff can take appointments.</param>
/// <param name="PhotoVersion">Changes with every new photo, for the photo address; null without a photo.</param>
/// <param name="ServiceIds">The services they perform.</param>
public sealed record StaffDetails(Guid Id, Guid BranchId, string BranchName, string Name, string? Bio, bool IsActive, string? PhotoVersion, IReadOnlyList<Guid> ServiceIds);

/// <param name="Id">The service.</param>
/// <param name="Name">Its name.</param>
/// <param name="IsActive">Inactive services are offered nowhere.</param>
/// <param name="BranchIds">The branches that offer it.</param>
public sealed record ServiceChoice(Guid Id, string Name, bool IsActive, IReadOnlyList<Guid> BranchIds);

/// <param name="Branches">The branches the signed-in admin may work with.</param>
/// <param name="Services">Every service of the client, to choose what each person performs.</param>
/// <param name="Staff">The staff of those branches.</param>
/// <param name="StaffLimit">The client's limit on active staff, or null.</param>
/// <param name="ActiveStaff">Active staff across all branches, counted against the limit.</param>
public sealed record StaffList(
    IReadOnlyList<BranchDetails> Branches,
    IReadOnlyList<ServiceChoice> Services,
    IReadOnlyList<StaffDetails> Staff,
    int? StaffLimit,
    int ActiveStaff);

/// <summary>
/// Owners manage the staff of every branch, branch managers the staff of their own branches. Every change checks
/// the staff member's current branch, and a move checks the new one too, inside the same load as the change.
/// </summary>
public sealed class StaffHandler(
    ICatalogStore store,
    BranchAccess access,
    IClientContext clientContext,
    IAuditLog audit,
    IFileStorage files,
    IImageProcessor images,
    TimeProvider timeProvider)
{
    public const int MaxPhotoBytes = 8 * 1024 * 1024;
    public const int PhotoSize = 512;
    public const string PhotosFolder = "staff";
    public const string PhotoRule = "A photo must be a JPG, PNG, or WebP image of at most 8 MB.";

    private static readonly DetectedFileType[] _photoTypes = [FileTypes.Jpeg, FileTypes.Png, FileTypes.WebP];

    private const string NoAccess = "That staff member no longer exists or is not at one of your branches. Refresh the page.";

    public async Task<StaffList> ListAsync(CancellationToken cancellationToken)
    {
        var branches = await access.VisibleBranchesAsync(cancellationToken);
        if (branches.Count == 0 || await store.LoadAsync(cancellationToken) is not { } loaded)
        {
            return new StaffList([], [], [], null, 0);
        }

        var catalog = loaded.Catalog;
        var names = branches.ToDictionary(branch => branch.Id, branch => branch.Name);
        var staff = catalog.StaffMembers
            .Where(member => names.ContainsKey(member.BranchId))
            .OrderByDescending(member => member.IsActive).ThenBy(member => names[member.BranchId]).ThenBy(member => member.Name)
            .Select(member => new StaffDetails(
                member.Id,
                member.BranchId,
                names[member.BranchId],
                member.Name,
                member.Bio,
                member.IsActive,
                member.PhotoUpdatedUtc?.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
                catalog.ServicesOf(member.Id)))
            .ToList();
        var services = catalog.Services
            .OrderByDescending(service => service.IsActive).ThenBy(service => service.Name)
            .Select(service => new ServiceChoice(service.Id, service.Name, service.IsActive, catalog.BranchesOffering(service.Id)))
            .ToList();

        return new StaffList(branches, services, staff, catalog.StaffLimit, catalog.ActiveStaffCount);
    }

    public async Task<Result<Guid>> AddAsync(StaffInput input, CancellationToken cancellationToken)
    {
        if (Validate(input) is { } invalid)
        {
            return Result.Failure<Guid>(invalid);
        }

        var allowed = await AllowedBranchesAsync(cancellationToken);
        if (!allowed.Contains(input.BranchId))
        {
            return Result.Failure<Guid>("You cannot add staff to that branch.");
        }

        var now = timeProvider.GetUtcNow();
        Guid staffId = default;
        var result = await store.UpdateAsync(catalog =>
        {
            var added = catalog.AddStaff(input.BranchId, input.Name, now);
            if (!added.Succeeded)
            {
                return added;
            }

            added.Value!.SetBio(input.Bio);
            staffId = added.Value.Id;
            return catalog.SetStaffServices(staffId, input.ServiceIds, now);
        }, cancellationToken);

        if (!result.Succeeded)
        {
            return Result.Failure<Guid>(result.Error!);
        }

        await audit.RecordAsync(clientContext.ClientId, AuditActions.StaffAdded, $"Added the staff member {input.Name.Trim()}.", staffId, cancellationToken);
        return Result.Of(staffId);
    }

    /// <summary>Changes the details and services; a different branch moves the person, which needs access to both branches.</summary>
    public async Task<Result> UpdateAsync(Guid staffId, StaffInput input, CancellationToken cancellationToken)
    {
        if (Validate(input) is { } invalid)
        {
            return Result.Failure(invalid);
        }

        var allowed = await AllowedBranchesAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var result = await store.UpdateAsync(catalog =>
        {
            if (catalog.FindStaff(staffId) is not { } member || !allowed.Contains(member.BranchId))
            {
                return Result.Failure(NoAccess);
            }

            if (!allowed.Contains(input.BranchId))
            {
                return Result.Failure("You cannot move staff to that branch.");
            }

            member.Rename(input.Name);
            member.SetBio(input.Bio);
            var moved = catalog.MoveStaff(staffId, input.BranchId);
            return moved.Succeeded ? catalog.SetStaffServices(staffId, input.ServiceIds, now) : moved;
        }, cancellationToken);

        return await AuditedAsync(result, AuditActions.StaffUpdated, $"Saved the staff member {input.Name.Trim()}.", staffId, cancellationToken);
    }

    public Task<Result> DeactivateAsync(Guid staffId, CancellationToken cancellationToken) =>
        ChangeActiveAsync(staffId, isActive: false, cancellationToken);

    public Task<Result> ReactivateAsync(Guid staffId, CancellationToken cancellationToken) =>
        ChangeActiveAsync(staffId, isActive: true, cancellationToken);

    /// <summary>Checks the upload by its content, stores a resized square JPEG, and deletes the photo it replaces.</summary>
    public async Task<Result> SetPhotoAsync(Guid staffId, UploadedFile photo, CancellationToken cancellationToken)
    {
        var isAllowedType = photo.Content.Length is > 0 and <= MaxPhotoBytes && FileTypes.Detect(photo.Content) is { } type && _photoTypes.Contains(type);
        if (!isAllowedType || images.ToSquareJpeg(photo.Content, PhotoSize) is not { } jpeg)
        {
            return Result.Failure(PhotoRule);
        }

        // Checked before writing a file, and again inside the change.
        var allowed = await AllowedBranchesAsync(cancellationToken);
        if (await store.LoadAsync(cancellationToken) is not { } loaded || loaded.Catalog.FindStaff(staffId) is not { } member || !allowed.Contains(member.BranchId))
        {
            return Result.Failure(NoAccess);
        }

        string key;
        using (var content = new MemoryStream(jpeg, writable: false))
        {
            key = await files.SaveAsync(loaded.Catalog.ClientId, PhotosFolder, FileTypes.Jpeg.Extension, content, cancellationToken);
        }

        var result = await ChangePhotoAsync(staffId, key, allowed, AuditActions.StaffPhotoChanged, "Changed the photo of {0}.", cancellationToken);
        if (!result.Succeeded)
        {
            await files.DeleteAsync(key, cancellationToken);
        }

        return result;
    }

    public async Task<Result> RemovePhotoAsync(Guid staffId, CancellationToken cancellationToken) =>
        await ChangePhotoAsync(staffId, null, await AllowedBranchesAsync(cancellationToken), AuditActions.StaffPhotoChanged, "Removed the photo of {0}.", cancellationToken);

    /// <summary>
    /// The photo of a staff member of the current client, for the admin pages and, later, the client's public site:
    /// staff photos are not private, but another client's staff are never found.
    /// </summary>
    public async Task<Stream?> OpenPhotoAsync(Guid staffId, CancellationToken cancellationToken) =>
        await store.FindPhotoKeyAsync(staffId, cancellationToken) is { } key ? await files.OpenReadAsync(key, cancellationToken) : null;

    private async Task<Result> ChangePhotoAsync(Guid staffId, string? key, IReadOnlySet<Guid> allowed, string action, string summaryFormat, CancellationToken cancellationToken)
    {
        string? replaced = null;
        string? name = null;
        var now = timeProvider.GetUtcNow();
        var result = await store.UpdateAsync(catalog =>
        {
            if (catalog.FindStaff(staffId) is not { } member || !allowed.Contains(member.BranchId))
            {
                return Result.Failure(NoAccess);
            }

            name = member.Name;
            replaced = member.ReplacePhoto(key, now);
            return Result.Success;
        }, cancellationToken);

        if (result.Succeeded && replaced is not null)
        {
            await files.DeleteAsync(replaced, cancellationToken);
        }

        return await AuditedAsync(result, action, string.Format(System.Globalization.CultureInfo.InvariantCulture, summaryFormat, name), staffId, cancellationToken);
    }

    private async Task<Result> ChangeActiveAsync(Guid staffId, bool isActive, CancellationToken cancellationToken)
    {
        var allowed = await AllowedBranchesAsync(cancellationToken);
        string? name = null;
        var result = await store.UpdateAsync(catalog =>
        {
            if (catalog.FindStaff(staffId) is not { } member || !allowed.Contains(member.BranchId))
            {
                return Result.Failure(NoAccess);
            }

            name = member.Name;
            return isActive ? catalog.ReactivateStaff(staffId) : catalog.DeactivateStaff(staffId);
        }, cancellationToken);

        return isActive
            ? await AuditedAsync(result, AuditActions.StaffReactivated, $"Reactivated the staff member {name}.", staffId, cancellationToken)
            : await AuditedAsync(result, AuditActions.StaffDeactivated, $"Deactivated the staff member {name}.", staffId, cancellationToken);
    }

    private async Task<IReadOnlySet<Guid>> AllowedBranchesAsync(CancellationToken cancellationToken) =>
        (await access.VisibleBranchesAsync(cancellationToken)).Select(branch => branch.Id).ToHashSet();

    private async Task<Result> AuditedAsync(Result result, string action, string summary, Guid staffId, CancellationToken cancellationToken)
    {
        if (result.Succeeded)
        {
            await audit.RecordAsync(clientContext.ClientId, action, summary, staffId, cancellationToken);
        }

        return result;
    }

    private static string? Validate(StaffInput input) =>
        !Staff.IsValidName(input.Name) ? $"Enter the name, up to {Staff.MaxNameLength} characters."
        : !Staff.IsValidBio(input.Bio) ? $"The bio is at most {Staff.MaxBioLength} characters."
        : null;
}
