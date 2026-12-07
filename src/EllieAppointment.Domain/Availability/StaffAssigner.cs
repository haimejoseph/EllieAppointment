namespace EllieAppointment.Domain.Availability;

/// <summary>Chooses the staff member for an "Any available" appointment.</summary>
public interface IStaffAssigner
{
    /// <param name="freeStaff">The qualified staff free for the slot; at least one.</param>
    /// <param name="appointmentsThatDay">Each person's appointments on the slot's date; a missing person has none.</param>
    Guid Pick(IReadOnlyCollection<Guid> freeStaff, IReadOnlyDictionary<Guid, int> appointmentsThatDay);
}

/// <summary>
/// Spreads the work: the free person with the fewest appointments that day, and a random one of them on a tie.
/// The random source is passed in, so tests can fix it.
/// </summary>
public sealed class FewestAppointmentsAssigner(Random random) : IStaffAssigner
{
    public Guid Pick(IReadOnlyCollection<Guid> freeStaff, IReadOnlyDictionary<Guid, int> appointmentsThatDay)
    {
        if (freeStaff.Count == 0)
        {
            throw new ArgumentException("There must be at least one free staff member to pick from.", nameof(freeStaff));
        }

        var fewest = freeStaff.Min(Count);

        // Sorted first, so the same random number picks the same person whatever order the caller used.
        var tied = freeStaff.Where(staffId => Count(staffId) == fewest).Order().ToList();
        return tied[random.Next(tied.Count)];

        int Count(Guid staffId) => appointmentsThatDay.GetValueOrDefault(staffId);
    }
}
