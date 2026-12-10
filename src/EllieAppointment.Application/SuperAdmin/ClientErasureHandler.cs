using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Domain;

namespace EllieAppointment.Application.SuperAdmin;

/// <summary>
/// Erasing a cancelled client's data once it has been kept for <see cref="Domain.Clients.Client.DataKeptAfterCancelledDays"/>
/// days, as the privacy policy and client contract say. The super-admin decides and confirms by typing the client's
/// name. Deleted: customers, appointments, inquiries, staff, services, branches, hours, posts, branding, domains,
/// accounts, waiting emails, and their files. Kept: the client record, payments with their receipts (business and
/// tax records), and the audit log. Cannot be undone, and the client cannot be reactivated afterwards.
/// </summary>
public sealed class ClientErasureHandler(
    IClientAdministrationStore clients,
    IClientErasureStore store,
    IFileStorage files,
    IAuditLog audit,
    TimeProvider timeProvider)
{
    /// <summary>File folders kept: receipts are the super-admin's own records of payments.</summary>
    public static readonly IReadOnlyCollection<string> KeptFolders = [PaymentsHandler.ReceiptsFolder];

    public Task<IReadOnlyList<ClientDueForErasure>> ListDueAsync(CancellationToken cancellationToken) =>
        store.ListDueAsync(timeProvider.GetUtcNow(), cancellationToken);

    /// <param name="clientId">The client.</param>
    /// <param name="typedName">The client's name as the super-admin typed it to confirm.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public async Task<Result> EraseAsync(Guid clientId, string? typedName, CancellationToken cancellationToken)
    {
        if (await clients.GetAsync(clientId, cancellationToken) is not { } client)
        {
            return Result.Failure("This client was not found.");
        }

        if (!string.Equals(typedName?.Trim(), client.Name.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure("Type the client's name exactly as shown to confirm.");
        }

        var now = timeProvider.GetUtcNow();
        if (await store.EraseAsync(clientId, loaded => loaded.MarkDataErased(now), cancellationToken) is not { } erased)
        {
            return Result.Failure("This client was not found.");
        }

        if (!erased.Succeeded)
        {
            return erased;
        }

        var deleted = erased.Value!;
        await audit.RecordAsync(
            clientId,
            AuditActions.ClientDataErased,
            $"Erased the client's data after cancellation: {deleted.Appointments} appointments, {deleted.Customers} customers, "
            + $"{deleted.Staff} staff, {deleted.Accounts} accounts, {deleted.Posts} posts.",
            clientId,
            cancellationToken);

        // After the rows, so a failed transaction leaves the files with them; the files left by a failure here are
        // reported, and their folder can be removed by hand.
        try
        {
            await files.DeleteClientFilesAsync(clientId, KeptFolders, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Result.Failure($"The data was erased, but some of its files could not be deleted. Remove the folders under {clientId} in the file storage by hand, except receipts.");
        }

        return Result.Success;
    }
}
