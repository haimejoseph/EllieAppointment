using System.Globalization;
using System.IO.Compression;
using System.Text;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Export;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.SuperAdmin;

public sealed record BranchExportRow(
    string Name,
    string Slug,
    string? AddressLine,
    string? City,
    string? Province,
    string? PostalCode,
    string? Phone,
    string? Email,
    bool IsActive,
    DateTimeOffset CreatedUtc);

public sealed record CustomerExportRow(string Name, string Email, string Mobile, DateTimeOffset CreatedUtc);

/// <param name="StartUtc">The start.</param>
/// <param name="EndUtc">The end, buffers not included.</param>
/// <param name="Status">Where it stands.</param>
/// <param name="CancelledBy">Who cancelled it, when cancelled.</param>
/// <param name="BranchName">The branch's current name.</param>
/// <param name="ServiceName">The service's name when booked.</param>
/// <param name="Price">The price when booked.</param>
/// <param name="StaffName">The staff member's current name.</param>
/// <param name="CustomerName">As typed for the appointment.</param>
/// <param name="CustomerEmail">As typed.</param>
/// <param name="CustomerMobile">As typed.</param>
/// <param name="Notes">The customer's notes.</param>
/// <param name="CreatedUtc">When it was made or requested.</param>
/// <param name="FollowUp">The business's follow-up note.</param>
public sealed record AppointmentExportRow(
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    AppointmentStatus Status,
    CancelledBy? CancelledBy,
    string BranchName,
    string ServiceName,
    decimal? Price,
    string StaffName,
    string CustomerName,
    string CustomerEmail,
    string CustomerMobile,
    string? Notes,
    DateTimeOffset CreatedUtc,
    FollowUp FollowUp);

/// <param name="ClientName">The business.</param>
/// <param name="Slug">Its short name, for the file name.</param>
/// <param name="TimeZone">Its IANA time zone; appointment times are written on its clock.</param>
/// <param name="Currency">The currency of its prices.</param>
/// <param name="Branches">Every branch, inactive ones too.</param>
/// <param name="Customers">Every customer record.</param>
/// <param name="Appointments">Every appointment and request, soonest first.</param>
public sealed record ClientExportData(
    string ClientName,
    string Slug,
    string TimeZone,
    string Currency,
    IReadOnlyList<BranchExportRow> Branches,
    IReadOnlyList<CustomerExportRow> Customers,
    IReadOnlyList<AppointmentExportRow> Appointments);

/// <summary>Reads one client's data for the super-admin's export (super-admin work, so across clients).</summary>
public interface IClientDataExportStore
{
    /// <returns>The data, or null when the client does not exist.</returns>
    Task<ClientExportData?> LoadAsync(Guid clientId, CancellationToken cancellationToken);
}

public sealed record ExportFile(string FileName, byte[] Content);

/// <summary>
/// One client's branches, customers, and appointments as a zip of three CSV files, for a departing or suspended
/// client. It holds customers' personal data, so each export is audited.
/// </summary>
public sealed class ClientDataExport(IClientDataExportStore store, IAuditLog audit, TimeProvider timeProvider)
{
    private static readonly string[] _branchHeader = ["Name", "Short name", "Address", "City", "Province", "Postal code", "Phone", "Email", "Active", "Added (UTC)"];
    private static readonly string[] _customerHeader = ["Name", "Email", "Mobile", "First confirmed (UTC)"];

    /// <returns>The zip, or null when the client does not exist.</returns>
    public async Task<ExportFile?> BuildAsync(Guid clientId, CancellationToken cancellationToken)
    {
        if (await store.LoadAsync(clientId, cancellationToken) is not { } data)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "branches.csv", Csv.Build(_branchHeader, data.Branches.Select(branch => new object?[]
            {
                branch.Name, branch.Slug, branch.AddressLine, branch.City, branch.Province, branch.PostalCode, branch.Phone, branch.Email,
                branch.IsActive ? "Yes" : "No", branch.CreatedUtc,
            })));
            Add(zip, "customers.csv", Csv.Build(_customerHeader, data.Customers.Select(customer => new object?[]
            {
                customer.Name, customer.Email, customer.Mobile, customer.CreatedUtc,
            })));
            Add(zip, "appointments.csv", Appointments(data));
        }

        await audit.RecordAsync(
            clientId,
            AuditActions.ClientDataExported,
            $"Exported the client's data: {data.Branches.Count} branches, {data.Customers.Count} customers, {data.Appointments.Count} appointments.",
            clientId,
            cancellationToken);
        return new ExportFile($"{data.Slug}-data-{timeProvider.GetUtcNow():yyyy-MM-dd}.zip", buffer.ToArray());
    }

    private static string Appointments(ClientExportData data)
    {
        var zone = LocalTimes.Zone(data.TimeZone);
        string[] header =
        [
            $"Start ({data.TimeZone})", $"End ({data.TimeZone})", "Status", "Branch", "Service", $"Price ({data.Currency})", "Staff",
            "Customer", "Email", "Mobile", "Notes", "Made (UTC)", "Contacted", "Follow-up outcome", "Follow-up notes",
        ];
        return Csv.Build(header, data.Appointments.Select(appointment => new object?[]
        {
            Local(zone, appointment.StartUtc), Local(zone, appointment.EndUtc),
            AdminAppointmentViews.StatusText(appointment.Status, appointment.CancelledBy, holdsTime: false),
            appointment.BranchName, appointment.ServiceName, appointment.Price, appointment.StaffName, appointment.CustomerName,
            appointment.CustomerEmail, appointment.CustomerMobile, appointment.Notes, appointment.CreatedUtc,
            appointment.FollowUp.Contacted ? "Yes" : "No", FollowUpsHandler.OutcomeText(appointment.FollowUp.Outcome), appointment.FollowUp.Notes,
        }));
    }

    private static string Local(TimeZoneInfo zone, DateTimeOffset utc) => LocalTimes.ToLocal(zone, utc).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static void Add(ZipArchive zip, string name, string csv)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();

        // The byte-order mark makes Excel read the file as UTF-8 (names with ñ, for example).
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
        stream.Write(bytes);
    }
}
