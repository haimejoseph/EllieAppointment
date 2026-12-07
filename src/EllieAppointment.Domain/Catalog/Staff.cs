namespace EllieAppointment.Domain.Catalog;

/// <summary>
/// A person who performs services at exactly one branch and has their own calendar. Not a user account in v1.
/// Someone who works at two branches is entered twice, once per branch.
/// </summary>
public sealed class Staff : ClientOwnedEntity
{
    public const int MaxNameLength = 200;
    public const int MaxBioLength = 1000;

    public Staff(Guid branchId, string name, DateTimeOffset createdUtc)
    {
        Id = Guid.CreateVersion7(createdUtc);
        BranchId = branchId;
        Rename(name);
        IsActive = true;
        CreatedUtc = createdUtc.ToUniversalTime();
    }

    private Staff()
    {
    }

    public Guid Id { get; private set; }

    public Guid BranchId { get; private set; }

    public string Name { get; private set; } = null!;

    /// <summary>Plain text shown to customers.</summary>
    public string? Bio { get; private set; }

    /// <summary>The <c>IFileStorage</c> key of the resized photo, or null.</summary>
    public string? PhotoKey { get; private set; }

    /// <summary>When the photo last changed, so pages can ask for the new one instead of a cached copy.</summary>
    public DateTimeOffset? PhotoUpdatedUtc { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>
    /// False: available whenever the branch is open. True: only during their own weekly hours, and then only while
    /// the branch is open too.
    /// </summary>
    public bool HasOwnHours { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public static bool IsValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxNameLength;

    public static bool IsValidBio(string? bio) => bio is null || bio.Trim().Length <= MaxBioLength;

    public void Rename(string name)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException($"A staff name is required, up to {MaxNameLength} characters.", nameof(name));
        }

        Name = name.Trim();
    }

    public void SetBio(string? bio)
    {
        if (!IsValidBio(bio))
        {
            throw new ArgumentException($"A bio is at most {MaxBioLength} characters.", nameof(bio));
        }

        Bio = string.IsNullOrWhiteSpace(bio) ? null : bio.Trim();
    }

    /// <returns>The key of the photo it replaces, to delete once the change is saved.</returns>
    public string? ReplacePhoto(string? photoKey, DateTimeOffset now)
    {
        var previous = PhotoKey;
        PhotoKey = photoKey;
        PhotoUpdatedUtc = photoKey is null ? null : now.ToUniversalTime();
        return previous;
    }

    /// <summary>Only <see cref="ServiceCatalog"/> changes it, so the branch exists in the same client.</summary>
    internal void MoveTo(Guid branchId) => BranchId = branchId;

    /// <summary>Only <see cref="Availability.ClientSchedule"/> changes it, together with the hours themselves.</summary>
    internal void UseOwnHours(bool hasOwnHours) => HasOwnHours = hasOwnHours;

    /// <summary>Only <see cref="ServiceCatalog"/> changes it, so the staff limit holds.</summary>
    internal void SetActive(bool isActive) => IsActive = isActive;
}
