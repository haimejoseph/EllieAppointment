namespace EllieAppointment.Domain.Branches;

/// <summary>
/// All branches of one client, changed together so the rules hold: active branches never exceed the client's
/// branch limit, there is always at least one active branch, slugs are unique within the client, and a branch with
/// upcoming appointments stays active until those appointments are moved or cancelled.
/// </summary>
public sealed class ClientBranches
{
    private readonly List<Branch> _branches;
    private readonly List<Branch> _added = [];
    private readonly IReadOnlyDictionary<Guid, int> _upcomingAppointments;

    /// <param name="clientId">The client.</param>
    /// <param name="branchLimit">How many active branches the client's plan allows.</param>
    /// <param name="branches">All of the client's branches.</param>
    /// <param name="upcomingAppointments">Each branch's appointments that have not ended; a missing branch has none.</param>
    public ClientBranches(Guid clientId, int branchLimit, IEnumerable<Branch> branches, IReadOnlyDictionary<Guid, int>? upcomingAppointments = null)
    {
        ClientId = clientId;
        BranchLimit = branchLimit;
        _branches = branches.ToList();
        _upcomingAppointments = upcomingAppointments ?? new Dictionary<Guid, int>();

        if (_branches.Any(branch => branch.ClientId != clientId))
        {
            throw new ArgumentException("Every branch in the set must belong to the client.", nameof(branches));
        }
    }

    public Guid ClientId { get; }

    public int BranchLimit { get; }

    public IReadOnlyList<Branch> Branches => _branches;

    /// <summary>New branches, to be saved.</summary>
    public IReadOnlyList<Branch> Added => _added;

    public int ActiveCount => _branches.Count(branch => branch.IsActive);

    public Result<Branch> Add(string name, string slug, DateTimeOffset now)
    {
        if (ActiveCount >= BranchLimit)
        {
            return Result.Failure<Branch>(LimitReached());
        }

        if (SlugError(slug, exceptBranchId: null) is { } error)
        {
            return Result.Failure<Branch>(error);
        }

        var branch = new Branch(name, slug, now);
        branch.AssignToClient(ClientId);
        _branches.Add(branch);
        _added.Add(branch);
        return Result.Of(branch);
    }

    public Result ChangeSlug(Guid branchId, string slug)
    {
        if (Find(branchId) is not { } branch)
        {
            return NotFound();
        }

        if (SlugError(slug, branchId) is { } error)
        {
            return Result.Failure(error);
        }

        branch.ChangeSlug(slug);
        return Result.Success;
    }

    public Result Deactivate(Guid branchId)
    {
        if (Find(branchId) is not { } branch)
        {
            return NotFound();
        }

        if (!branch.IsActive)
        {
            return Result.Failure($"{branch.Name} is already inactive.");
        }

        if (ActiveCount == 1)
        {
            return Result.Failure("A business needs at least one active branch.");
        }

        if (_upcomingAppointments.GetValueOrDefault(branchId) is var count and > 0)
        {
            return Result.Failure($"{branch.Name} has {Wording.Count(count, "upcoming appointment")}. Move or cancel {Wording.ItOrThem(count)} before deactivating the branch.");
        }

        branch.SetActive(false);
        return Result.Success;
    }

    public Result Reactivate(Guid branchId)
    {
        if (Find(branchId) is not { } branch)
        {
            return NotFound();
        }

        if (branch.IsActive)
        {
            return Result.Failure($"{branch.Name} is already active.");
        }

        if (ActiveCount >= BranchLimit)
        {
            return Result.Failure(LimitReached());
        }

        branch.SetActive(true);
        return Result.Success;
    }

    public Branch? Find(Guid branchId) => _branches.SingleOrDefault(branch => branch.Id == branchId);

    private string? SlugError(string slug, Guid? exceptBranchId) =>
        !Slugs.IsValid(slug) ? "The web address part may use lowercase letters, digits, and hyphens (not at either end)."
        : _branches.Any(branch => branch.Slug == slug && branch.Id != exceptBranchId) ? $"Another branch already uses '{slug}'."
        : null;

    private string LimitReached() =>
        $"Your plan allows {BranchLimit} active branch{(BranchLimit == 1 ? "" : "es")}. Contact us to add more.";

    private static Result NotFound() => Result.Failure("That branch no longer exists. Refresh the page.");
}
