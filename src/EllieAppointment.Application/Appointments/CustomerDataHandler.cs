using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Clients;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Appointments;

/// <param name="Business">The business that holds the data.</param>
/// <param name="TimeZone">The clock the times are on.</param>
/// <param name="ExportedLocal">When the copy was made.</param>
/// <param name="Customer">Their record.</param>
/// <param name="Appointments">Oldest first.</param>
/// <param name="Inquiries">Oldest first.</param>
public sealed record CustomerDataExport(
    string Business,
    string TimeZone,
    DateTime ExportedLocal,
    CustomerExportRecord Customer,
    IReadOnlyList<CustomerExportAppointment> Appointments,
    IReadOnlyList<CustomerExportInquiry> Inquiries);

/// <param name="Name">Their newest name.</param>
/// <param name="Email">Their email address.</param>
/// <param name="Mobile">Their newest mobile number.</param>
/// <param name="FirstConfirmedLocal">When the record was created: their first proven email or business-made appointment.</param>
public sealed record CustomerExportRecord(string Name, string Email, string Mobile, DateTime FirstConfirmedLocal);

/// <param name="Start">On the business's clock.</param>
/// <param name="End">On the business's clock.</param>
/// <param name="Status">"Confirmed", "Cancelled by the customer", ...</param>
/// <param name="Branch">The branch's name.</param>
/// <param name="Service">The service as booked.</param>
/// <param name="Staff">The staff member's name.</param>
/// <param name="Price">As booked, or null.</param>
/// <param name="NameGiven">As typed for this appointment.</param>
/// <param name="EmailGiven">As typed.</param>
/// <param name="MobileGiven">As typed.</param>
/// <param name="Notes">The customer's notes.</param>
/// <param name="Requested">When it was made or requested.</param>
/// <param name="FollowUp">What the business recorded after contacting them, or null.</param>
public sealed record CustomerExportAppointment(
    DateTime Start,
    DateTime End,
    string Status,
    string Branch,
    string Service,
    string Staff,
    string? Price,
    string NameGiven,
    string EmailGiven,
    string MobileGiven,
    string? Notes,
    DateTime Requested,
    CustomerExportFollowUp? FollowUp);

/// <param name="Kind">"Contact message" or "Appointment request".</param>
/// <param name="Received">On the business's clock.</param>
/// <param name="Branch">The branch it was for.</param>
/// <param name="NameGiven">As typed.</param>
/// <param name="EmailGiven">As typed.</param>
/// <param name="MobileGiven">As typed, or null.</param>
/// <param name="Message">The message or notes.</param>
/// <param name="Service">The service asked for, or null.</param>
/// <param name="RequestedStart">The time asked for, or null.</param>
/// <param name="FollowUp">What the business recorded after contacting them, or null.</param>
public sealed record CustomerExportInquiry(
    string Kind,
    DateTime Received,
    string Branch,
    string NameGiven,
    string EmailGiven,
    string? MobileGiven,
    string? Message,
    string? Service,
    DateTime? RequestedStart,
    CustomerExportFollowUp? FollowUp);

/// <param name="Contacted">Whether the business contacted them.</param>
/// <param name="Outcome">What came of it.</param>
/// <param name="Notes">The business's notes.</param>
public sealed record CustomerExportFollowUp(bool Contacted, string Outcome, string? Notes);

/// <summary>
/// A customer's requests under the Data Privacy Act, which they make to the business: a copy of everything held
/// about them, and erasure. Owner only, like accounts: these cover every branch. Erasing keeps the appointments
/// without the personal details (so calendars and counts stay right), and deletes the inquiries and the record.
/// Both are audited, without the customer's details.
/// </summary>
public sealed class CustomerDataHandler(
    ICustomerDataStore store,
    ICatalogStore catalogStore,
    BranchAccess access,
    IClientContext clientContext,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    public const string NotFound = "This customer was not found. They may have been erased already.";

    public async Task<Result<CustomerDataExport>> ExportAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (await access.RequireOwnerAsync() is { } refused)
        {
            return Result.Failure<CustomerDataExport>(refused);
        }

        if (await store.LoadAsync(customerId, cancellationToken) is not { } data || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return Result.Failure<CustomerDataExport>(NotFound);
        }

        var now = timeProvider.GetUtcNow();
        var zone = LocalTimes.Zone(loaded.TimeZone);
        DateTime Local(DateTimeOffset utc) => LocalTimes.ToLocal(zone, utc);

        var export = new CustomerDataExport(
            loaded.BusinessName,
            loaded.TimeZone,
            Local(now),
            new CustomerExportRecord(data.Customer.Name, data.Customer.Email, data.Customer.Mobile, Local(data.Customer.CreatedUtc)),
            data.Appointments.Select(appointment => AppointmentRow(appointment, loaded, now, Local)).ToList(),
            data.Inquiries.Select(inquiry => InquiryRow(inquiry, loaded, Local)).ToList());

        await auditLog.RecordAsync(
            clientContext.ClientId,
            AuditActions.CustomerDataExported,
            $"Customer data downloaded: {Count(export.Appointments.Count, "appointment", "appointments")}, {Count(export.Inquiries.Count, "inquiry", "inquiries")}.",
            customerId,
            cancellationToken);
        return Result.Of(export);
    }

    public async Task<Result> EraseAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (await access.RequireOwnerAsync() is { } refused)
        {
            return Result.Failure(refused);
        }

        var now = timeProvider.GetUtcNow();
        var (appointments, inquiries) = (0, 0);
        var outcome = await store.EraseAsync(customerId, data =>
        {
            // Checked for all first, so a refusal leaves every appointment as it was.
            if (data.Appointments.FirstOrDefault(appointment => appointment.IsUpcoming(now)) is { } upcoming)
            {
                return upcoming.EraseCustomer(now);
            }

            foreach (var appointment in data.Appointments)
            {
                appointment.EraseCustomer(now);
            }

            (appointments, inquiries) = (data.Appointments.Count, data.Inquiries.Count);
            return Result.Success;
        }, cancellationToken);

        if (outcome is null)
        {
            return Result.Failure(NotFound);
        }

        if (outcome.Succeeded)
        {
            await auditLog.RecordAsync(
                clientContext.ClientId,
                AuditActions.CustomerErased,
                $"Customer details erased: {Count(appointments, "appointment", "appointments")} kept without them, {Count(inquiries, "inquiry", "inquiries")} deleted.",
                customerId,
                cancellationToken);
        }

        return outcome;
    }

    private static CustomerExportAppointment AppointmentRow(Appointment appointment, LoadedCatalog loaded, DateTimeOffset now, Func<DateTimeOffset, DateTime> local)
    {
        var view = AdminAppointmentViews.View(appointment, loaded, now);
        return new CustomerExportAppointment(
            view.LocalStart,
            view.LocalEnd,
            view.StatusText,
            view.BranchName,
            view.ServiceName,
            view.StaffName,
            view.Price,
            appointment.CustomerName,
            appointment.CustomerEmail,
            appointment.CustomerMobile,
            appointment.Notes,
            local(appointment.CreatedUtc),
            FollowUpRow(appointment.FollowUp));
    }

    private static CustomerExportInquiry InquiryRow(Inquiry inquiry, LoadedCatalog loaded, Func<DateTimeOffset, DateTime> local) =>
        new(
            inquiry.Kind == InquiryKind.ContactMessage ? "Contact message" : "Appointment request",
            local(inquiry.CreatedUtc),
            loaded.Catalog.Branches.SingleOrDefault(branch => branch.Id == inquiry.BranchId)?.Name ?? "",
            inquiry.Name,
            inquiry.Email,
            inquiry.Mobile,
            inquiry.Message,
            inquiry.ServiceId is { } serviceId ? loaded.Catalog.Services.SingleOrDefault(service => service.Id == serviceId)?.Name : null,
            inquiry.RequestedStartUtc is { } start ? local(start) : null,
            FollowUpRow(inquiry.FollowUp));

    private static string Count(int count, string one, string many) => count == 1 ? $"1 {one}" : $"{count} {many}";

    private static CustomerExportFollowUp? FollowUpRow(FollowUp followUp) =>
        followUp.UpdatedUtc is null ? null : new CustomerExportFollowUp(followUp.Contacted, followUp.Outcome.ToString(), followUp.Notes);
}
