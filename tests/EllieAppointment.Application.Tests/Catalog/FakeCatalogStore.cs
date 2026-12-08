using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Files;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Application.Tests.Catalog;

/// <summary>
/// One client's catalog in memory, also serving the branches and manager assignments that <see cref="BranchAccess"/>
/// reads. Like the real store, a change is kept only when it succeeds.
/// </summary>
internal sealed class FakeCatalogStore(Guid clientId) : ICatalogStore, IBranchStore
{
    public int? StaffLimit { get; set; }

    public List<Branch> Branches { get; } = [];

    public List<Service> Services { get; } = [];

    public List<BranchService> BranchServices { get; } = [];

    public List<Staff> Staff { get; } = [];

    public List<StaffService> StaffServices { get; } = [];

    public List<ManagerAssignment> Assignments { get; } = [];

    public Branch AddBranch(string name)
    {
        var branch = new Branch(name, Slugs.FromName(name), DateTimeOffset.UtcNow);
        branch.AssignToClient(clientId);
        Branches.Add(branch);
        return branch;
    }

    public Task<LoadedCatalog?> LoadAsync(CancellationToken cancellationToken) =>
        Task.FromResult<LoadedCatalog?>(new LoadedCatalog(Catalog(), "PHP", "Bella Salon", "Asia/Manila"));

    public Task<Result> UpdateAsync(Func<ServiceCatalog, Result> change, CancellationToken cancellationToken)
    {
        var catalog = Catalog();
        var result = change(catalog);
        if (result.Succeeded)
        {
            Services.AddRange(catalog.Added.OfType<Service>());
            BranchServices.AddRange(catalog.Added.OfType<BranchService>());
            Staff.AddRange(catalog.Added.OfType<Staff>());
            StaffServices.AddRange(catalog.Added.OfType<StaffService>());
            BranchServices.RemoveAll(catalog.Removed.Contains);
            StaffServices.RemoveAll(catalog.Removed.Contains);
        }

        return Task.FromResult(result);
    }

    public Task<string?> FindPhotoKeyAsync(Guid staffId, CancellationToken cancellationToken) =>
        Task.FromResult(Staff.SingleOrDefault(member => member.Id == staffId)?.PhotoKey);

    public Task<IReadOnlyList<BranchDetails>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BranchDetails>>(Branches
            .Select(branch => new BranchDetails(branch.Id, branch.Name, branch.Slug, null, null, null, null, null, null, branch.IsActive))
            .ToList());

    public Task<string> ClientNameAsync(CancellationToken cancellationToken) => Task.FromResult("Bella Salon");

    Task<Result> IBranchStore.UpdateAsync(Func<ClientBranches, Result> change, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<ManagerAssignment>> ListAssignmentsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ManagerAssignment>>(Assignments.ToList());

    public Task SetManagerBranchesAsync(Guid userId, IReadOnlyCollection<Guid> branchIds, CancellationToken cancellationToken) => throw new NotSupportedException();

    private ServiceCatalog Catalog() => new(clientId, StaffLimit, Branches, Services, BranchServices, Staff, StaffServices);
}

/// <summary>Accepts anything that starts like an image and answers a fixed JPEG, or refuses everything.</summary>
internal sealed class FakeImageProcessor : IImageProcessor
{
    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xDB, 1, 2, 3];

    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    public bool CanRead { get; set; } = true;

    public List<(int MaxWidth, int MaxHeight, ImageFormat Format)> Fitted { get; } = [];

    public byte[]? ToSquareJpeg(byte[] content, int size) => CanRead ? Jpeg : null;

    public byte[]? FitWithin(byte[] content, int maxWidth, int maxHeight, ImageFormat format)
    {
        Fitted.Add((maxWidth, maxHeight, format));
        return !CanRead ? null : format == ImageFormat.Png ? Png : Jpeg;
    }
}
