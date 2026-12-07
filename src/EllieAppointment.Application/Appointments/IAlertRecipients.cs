namespace EllieAppointment.Application.Appointments;

/// <summary>Who hears about a branch's new appointments and messages: its branch managers, or the owner when it has none.</summary>
public interface IAlertRecipients
{
    /// <returns>Email addresses of the current client's admins; empty when there are none.</returns>
    Task<IReadOnlyList<string>> ForBranchAsync(Guid branchId, CancellationToken cancellationToken);
}
