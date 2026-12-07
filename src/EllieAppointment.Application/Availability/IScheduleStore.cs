using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Availability;

/// <summary>
/// The current client's working times, through the client's own data access (query filters and row-level security),
/// so nothing of another client can be read or pointed at.
/// </summary>
public interface IScheduleStore
{
    /// <returns>A read-only snapshot of what has not ended yet, or null without a current client.</returns>
    Task<ClientSchedule?> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Loads the schedule, applies <paramref name="change"/>, and saves only if it succeeded.</summary>
    Task<Result> UpdateAsync(Func<ClientSchedule, Result> change, CancellationToken cancellationToken);
}
