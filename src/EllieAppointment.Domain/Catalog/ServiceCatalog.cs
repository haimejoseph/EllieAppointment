using EllieAppointment.Domain.Branches;

namespace EllieAppointment.Domain.Catalog;

/// <summary>
/// One client's branches, services, and staff, changed together so the rules hold: links point only at the
/// client's own branches, services, and staff; active staff never exceed the client's staff limit; and a service is
/// bookable at a branch only when the service and the branch are active, the service is switched on there, and at
/// least one active staff member of that branch performs it. A staff member with upcoming appointments cannot be
/// deactivated or moved to another branch until those appointments are reassigned or cancelled.
/// </summary>
public sealed class ServiceCatalog
{
    private readonly List<Branch> _branches;
    private readonly List<Service> _services;
    private readonly List<BranchService> _branchServices;
    private readonly List<Staff> _staff;
    private readonly List<StaffService> _staffServices;
    private readonly List<ClientOwnedEntity> _added = [];

    /// <summary>Each staff member's appointments that have not ended; a missing staff member has none.</summary>
    private readonly IReadOnlyDictionary<Guid, int> _upcomingAppointments;
    private readonly List<ClientOwnedEntity> _removed = [];

    public ServiceCatalog(
        Guid clientId,
        int? staffLimit,
        IEnumerable<Branch> branches,
        IEnumerable<Service> services,
        IEnumerable<BranchService> branchServices,
        IEnumerable<Staff> staff,
        IEnumerable<StaffService> staffServices,
        IReadOnlyDictionary<Guid, int>? upcomingAppointments = null)
    {
        ClientId = clientId;
        StaffLimit = staffLimit;
        _branches = branches.ToList();
        _services = services.ToList();
        _branchServices = branchServices.ToList();
        _staff = staff.ToList();
        _staffServices = staffServices.ToList();
        _upcomingAppointments = upcomingAppointments ?? new Dictionary<Guid, int>();

        IEnumerable<ClientOwnedEntity> all = [.. _branches, .. _services, .. _branchServices, .. _staff, .. _staffServices];
        if (all.Any(entity => entity.ClientId != clientId))
        {
            throw new ArgumentException("Everything in the catalog must belong to the client.", nameof(clientId));
        }
    }

    public Guid ClientId { get; }

    /// <summary>How many active staff the client's plan allows, or null for no limit.</summary>
    public int? StaffLimit { get; }

    public IReadOnlyList<Branch> Branches => _branches;

    public IReadOnlyList<Service> Services => _services;

    public IReadOnlyList<Staff> StaffMembers => _staff;

    /// <summary>New rows, to be saved.</summary>
    public IReadOnlyList<ClientOwnedEntity> Added => _added;

    /// <summary>Rows to delete (links that were switched off).</summary>
    public IReadOnlyList<ClientOwnedEntity> Removed => _removed;

    public int ActiveStaffCount => _staff.Count(member => member.IsActive);

    public Service? FindService(Guid serviceId) => _services.SingleOrDefault(service => service.Id == serviceId);

    public Staff? FindStaff(Guid staffId) => _staff.SingleOrDefault(member => member.Id == staffId);

    public Result<Service> AddService(string name, int durationMinutes, DateTimeOffset now)
    {
        var service = new Service(name, durationMinutes, now);
        Add(_services, service);
        return Result.Of(service);
    }

    public Result DeactivateService(Guid serviceId) => ChangeServiceActive(serviceId, isActive: false);

    public Result ReactivateService(Guid serviceId) => ChangeServiceActive(serviceId, isActive: true);

    /// <summary>The branches that offer the service, active or not.</summary>
    public IReadOnlyList<Guid> BranchesOffering(Guid serviceId) =>
        _branchServices.Where(link => link.ServiceId == serviceId).Select(link => link.BranchId).ToList();

    /// <summary>Switches the service on at exactly <paramref name="branchIds"/> and off everywhere else.</summary>
    public Result OfferAt(Guid serviceId, IReadOnlyCollection<Guid> branchIds, DateTimeOffset now)
    {
        if (FindService(serviceId) is null)
        {
            return Result.Failure(ServiceNotFound);
        }

        if (!branchIds.All(branchId => FindBranch(branchId) is not null))
        {
            return Result.Failure(BranchNotFound);
        }

        var wanted = branchIds.ToHashSet();
        foreach (var link in _branchServices.Where(link => link.ServiceId == serviceId && !wanted.Contains(link.BranchId)).ToList())
        {
            Remove(_branchServices, link);
        }

        foreach (var branchId in wanted.Where(branchId => !_branchServices.Any(link => link.ServiceId == serviceId && link.BranchId == branchId)))
        {
            Add(_branchServices, new BranchService(branchId, serviceId, now));
        }

        return Result.Success;
    }

    public Result<Staff> AddStaff(Guid branchId, string name, DateTimeOffset now)
    {
        if (FindBranch(branchId) is null)
        {
            return Result.Failure<Staff>(BranchNotFound);
        }

        if (!HasRoomForActiveStaff)
        {
            return Result.Failure<Staff>(StaffLimitReached());
        }

        var member = new Staff(branchId, name, now);
        Add(_staff, member);
        return Result.Of(member);
    }

    public Result MoveStaff(Guid staffId, Guid branchId)
    {
        if (FindStaff(staffId) is not { } member)
        {
            return Result.Failure(StaffNotFound);
        }

        if (FindBranch(branchId) is null)
        {
            return Result.Failure(BranchNotFound);
        }

        if (member.BranchId != branchId && UpcomingAppointmentsError(member, "moving them to another branch") is { } error)
        {
            return Result.Failure(error);
        }

        member.MoveTo(branchId);
        return Result.Success;
    }

    public IReadOnlyList<Guid> ServicesOf(Guid staffId) =>
        _staffServices.Where(link => link.StaffId == staffId).Select(link => link.ServiceId).ToList();

    /// <summary>Replaces the services the staff member performs.</summary>
    public Result SetStaffServices(Guid staffId, IReadOnlyCollection<Guid> serviceIds, DateTimeOffset now)
    {
        if (FindStaff(staffId) is null)
        {
            return Result.Failure(StaffNotFound);
        }

        if (!serviceIds.All(serviceId => FindService(serviceId) is not null))
        {
            return Result.Failure(ServiceNotFound);
        }

        var wanted = serviceIds.ToHashSet();
        foreach (var link in _staffServices.Where(link => link.StaffId == staffId && !wanted.Contains(link.ServiceId)).ToList())
        {
            Remove(_staffServices, link);
        }

        foreach (var serviceId in wanted.Where(serviceId => !_staffServices.Any(link => link.StaffId == staffId && link.ServiceId == serviceId)))
        {
            Add(_staffServices, new StaffService(staffId, serviceId, now));
        }

        return Result.Success;
    }

    public Result DeactivateStaff(Guid staffId)
    {
        if (FindStaff(staffId) is not { } member)
        {
            return Result.Failure(StaffNotFound);
        }

        if (!member.IsActive)
        {
            return Result.Failure($"{member.Name} is already inactive.");
        }

        if (UpcomingAppointmentsError(member, "deactivating them") is { } error)
        {
            return Result.Failure(error);
        }

        member.SetActive(false);
        return Result.Success;
    }

    public Result ReactivateStaff(Guid staffId)
    {
        if (FindStaff(staffId) is not { } member)
        {
            return Result.Failure(StaffNotFound);
        }

        if (member.IsActive)
        {
            return Result.Failure($"{member.Name} is already active.");
        }

        if (!HasRoomForActiveStaff)
        {
            return Result.Failure(StaffLimitReached());
        }

        member.SetActive(true);
        return Result.Success;
    }

    /// <summary>The active staff of the branch who can take an appointment for the service there; empty when it is not bookable.</summary>
    public IReadOnlyList<Staff> QualifiedStaff(Guid branchId, Guid serviceId)
    {
        var isOffered = FindBranch(branchId) is { IsActive: true }
            && FindService(serviceId) is { IsActive: true }
            && _branchServices.Any(link => link.BranchId == branchId && link.ServiceId == serviceId);
        if (!isOffered)
        {
            return [];
        }

        return _staff
            .Where(member => member.IsActive && member.BranchId == branchId)
            .Where(member => _staffServices.Any(link => link.StaffId == member.Id && link.ServiceId == serviceId))
            .ToList();
    }

    public bool IsBookable(Guid branchId, Guid serviceId) => QualifiedStaff(branchId, serviceId).Count > 0;

    /// <summary>The services customers can choose at the branch.</summary>
    public IReadOnlyList<Service> BookableServices(Guid branchId) =>
        _services.Where(service => IsBookable(branchId, service.Id)).ToList();

    private const string BranchNotFound = "That branch no longer exists. Refresh the page.";
    private const string ServiceNotFound = "That service no longer exists. Refresh the page.";
    private const string StaffNotFound = "That staff member no longer exists. Refresh the page.";

    private string? UpcomingAppointmentsError(Staff member, string action) =>
        _upcomingAppointments.GetValueOrDefault(member.Id) is var count and > 0
            ? $"{member.Name} has {Wording.Count(count, "upcoming appointment")}. Reassign or cancel {Wording.ItOrThem(count)} before {action}."
            : null;

    private bool HasRoomForActiveStaff => StaffLimit is not { } limit || ActiveStaffCount < limit;

    private Branch? FindBranch(Guid branchId) => _branches.SingleOrDefault(branch => branch.Id == branchId);

    private Result ChangeServiceActive(Guid serviceId, bool isActive)
    {
        if (FindService(serviceId) is not { } service)
        {
            return Result.Failure(ServiceNotFound);
        }

        if (service.IsActive == isActive)
        {
            return Result.Failure($"{service.Name} is already {(isActive ? "active" : "inactive")}.");
        }

        service.SetActive(isActive);
        return Result.Success;
    }

    private string StaffLimitReached() => $"Your plan allows {StaffLimit} active staff. Contact us to add more.";

    private void Add<T>(List<T> list, T entity)
        where T : ClientOwnedEntity
    {
        entity.AssignToClient(ClientId);
        list.Add(entity);
        _added.Add(entity);
    }

    private void Remove<T>(List<T> list, T entity)
        where T : ClientOwnedEntity
    {
        list.Remove(entity);

        // A link added and removed in the same change was never saved.
        if (!_added.Remove(entity))
        {
            _removed.Add(entity);
        }
    }
}
