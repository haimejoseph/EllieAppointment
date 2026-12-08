using System.Globalization;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Export;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Appointments;

public enum FollowUpKind
{
    /// <summary>A request whose code was never entered.</summary>
    NotVerified,

    Cancelled,

    NoShow,

    /// <summary>Someone filled in the details, but the time was taken before it could be held.</summary>
    TimeTaken,

    ContactMessage,
}

/// <param name="Id">The appointment or inquiry.</param>
/// <param name="IsInquiry">Whether it is an inquiry (a taken time or a contact message) rather than an appointment.</param>
/// <param name="Kind">Why the person is on the list.</param>
/// <param name="KindText">"Not verified", "Cancelled by the customer", ...</param>
/// <param name="BranchId">The branch.</param>
/// <param name="BranchName">Its name.</param>
/// <param name="LocalReceived">When the request or message came in, on the client's clock.</param>
/// <param name="Name">The person's name.</param>
/// <param name="Email">Their email address.</param>
/// <param name="Mobile">Their mobile number, if given.</param>
/// <param name="ServiceName">The service asked for, if any.</param>
/// <param name="StaffName">The staff member asked for, if any.</param>
/// <param name="LocalStart">The appointment time asked for, if any.</param>
/// <param name="Message">Their notes or message, plain text.</param>
/// <param name="FollowUp">What the business recorded.</param>
public sealed record FollowUpRow(
    Guid Id,
    bool IsInquiry,
    FollowUpKind Kind,
    string KindText,
    Guid BranchId,
    string BranchName,
    DateTime LocalReceived,
    string Name,
    string Email,
    string? Mobile,
    string? ServiceName,
    string? StaffName,
    DateTime? LocalStart,
    string? Message,
    FollowUp FollowUp);

/// <param name="BranchId">One branch, or null for every branch the admin may see.</param>
/// <param name="From">The first day received, on the client's clock.</param>
/// <param name="To">The last day received.</param>
/// <param name="Kind">One kind.</param>
/// <param name="Contacted">Only those contacted (true) or not yet (false).</param>
public sealed record FollowUpQuery(Guid? BranchId, DateOnly From, DateOnly To, FollowUpKind? Kind = null, bool? Contacted = null);

/// <param name="Rows">Newest first.</param>
/// <param name="IsTruncated">More appointments matched than are shown; narrow the dates.</param>
public sealed record FollowUpReport(IReadOnlyList<FollowUpRow> Rows, bool IsTruncated);

/// <param name="Id">The appointment or inquiry.</param>
/// <param name="IsInquiry">Which of the two.</param>
/// <param name="Contacted">Whether someone contacted the person.</param>
/// <param name="Outcome">What came of it.</param>
/// <param name="Notes">Plain text.</param>
public sealed record FollowUpInput(Guid Id, bool IsInquiry, bool Contacted, FollowUpOutcome Outcome, string? Notes);

/// <summary>
/// The follow-up list: people who did not get or keep an appointment (codes never entered, cancellations, no-shows),
/// times taken before they could be held, and contact messages, with what the business recorded after contacting
/// them. Follow-up is manual: nothing here sends a message. A branch manager sees only their branches.
/// </summary>
public sealed class FollowUpsHandler(
    IAppointmentStore store,
    IAppointmentQueries queries,
    ICatalogStore catalogStore,
    BranchAccess access,
    IClientContext clientContext,
    IAuditLog audit,
    TimeProvider timeProvider)
{
    public const int MaxDays = 366;
    public const int AppointmentLimit = 2000;

    private const string NoAccess = "That entry no longer exists or is not at one of your branches. Refresh the page.";

    private static readonly string[] _header =
    [
        "Received", "Kind", "Branch", "Name", "Email", "Mobile", "Service", "Staff", "Appointment time", "Their notes or message",
        "Contacted", "Outcome", "Follow-up notes",
    ];

    public static string OutcomeText(FollowUpOutcome outcome) => outcome switch
    {
        FollowUpOutcome.Booked => "Made an appointment",
        FollowUpOutcome.NotInterested => "Not interested",
        FollowUpOutcome.NoReply => "No reply",
        FollowUpOutcome.Other => "Other",
        _ => "",
    };

    public static string KindName(FollowUpKind kind) => kind switch
    {
        FollowUpKind.NotVerified => "Not verified",
        FollowUpKind.Cancelled => "Cancelled",
        FollowUpKind.NoShow => "No-show",
        FollowUpKind.TimeTaken => "Time was taken",
        _ => "Contact message",
    };

    public Task<IReadOnlyList<BranchDetails>> BranchesAsync(CancellationToken cancellationToken) => access.VisibleBranchesAsync(cancellationToken);

    public async Task<FollowUpReport> ListAsync(FollowUpQuery query, CancellationToken cancellationToken)
    {
        var allowed = await AllowedBranchesAsync(cancellationToken);
        var branchIds = query.BranchId is { } branchId ? allowed.Where(id => id == branchId).ToList() : allowed.ToList();
        if (branchIds.Count == 0 || query.To < query.From || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return new FollowUpReport([], false);
        }

        var now = timeProvider.GetUtcNow();
        var zone = LocalTimes.Zone(loaded.TimeZone);
        var to = query.To.DayNumber - query.From.DayNumber >= MaxDays ? query.From.AddDays(MaxDays - 1) : query.To;
        var (from, until) = (LocalTimes.ToUtc(zone, query.From, 0), LocalTimes.ToUtc(zone, to.AddDays(1), 0));

        var appointments = await queries.ListAsync(
            new AppointmentFilter(branchIds, CreatedFrom: from, CreatedTo: until, Statuses: Appointment.FollowUpStatuses, Limit: AppointmentLimit + 1),
            cancellationToken);
        var inquiries = await queries.ListInquiriesAsync(branchIds, from, until, cancellationToken);
        var rows = appointments.Take(AppointmentLimit)
            .Where(appointment => appointment.NeedsFollowUp(now))
            .Select(appointment => Row(appointment, loaded, zone, now))
            .Concat(inquiries.Select(inquiry => Row(inquiry, loaded, zone)))
            .Where(row => query.Kind is not { } kind || row.Kind == kind)
            .Where(row => query.Contacted is not { } contacted || row.FollowUp.Contacted == contacted)
            .OrderByDescending(row => row.LocalReceived)
            .ToList();
        return new FollowUpReport(rows, appointments.Count > AppointmentLimit);
    }

    public async Task<Result> RecordAsync(FollowUpInput input, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var followUp = FollowUp.Create(input.Contacted, input.Outcome, input.Notes, now);
        if (!followUp.Succeeded)
        {
            return followUp;
        }

        var allowed = await AllowedBranchesAsync(cancellationToken);
        var result = input.IsInquiry
            ? await store.UpdateInquiryAsync(
                input.Id,
                inquiry =>
                {
                    if (!allowed.Contains(inquiry.BranchId))
                    {
                        return Result.Failure(NoAccess);
                    }

                    inquiry.RecordFollowUp(followUp.Value!);
                    return Result.Success;
                },
                cancellationToken)
            : await store.UpdateAsync(
                input.Id,
                appointment => allowed.Contains(appointment.BranchId) ? appointment.RecordFollowUp(followUp.Value!, now) : Result.Failure(NoAccess),
                cancellationToken);
        if (result.Succeeded)
        {
            var outcome = input.Outcome == FollowUpOutcome.None ? "" : $", {OutcomeText(input.Outcome).ToLowerInvariant()}";
            await audit.RecordAsync(
                clientContext.ClientId,
                AuditActions.FollowUpRecorded,
                $"Recorded a follow-up: {(input.Contacted ? "contacted" : "not contacted yet")}{outcome}.",
                input.Id,
                cancellationToken);
        }

        return result;
    }

    /// <summary>The list as CSV for a spreadsheet, with the same filters as on screen.</summary>
    public async Task<string> ExportAsync(FollowUpQuery query, CancellationToken cancellationToken)
    {
        var report = await ListAsync(query, cancellationToken);
        await audit.RecordAsync(
            clientContext.ClientId,
            AuditActions.FollowUpsExported,
            $"Exported {report.Rows.Count} follow-up entries received {query.From:yyyy-MM-dd} to {query.To:yyyy-MM-dd}.",
            null,
            cancellationToken);
        return Csv.Build(_header, report.Rows.Select(row => new object?[]
        {
            Local(row.LocalReceived), row.KindText, row.BranchName, row.Name, row.Email, row.Mobile, row.ServiceName, row.StaffName,
            row.LocalStart is { } start ? Local(start) : null, row.Message, row.FollowUp.Contacted ? "Yes" : "No",
            OutcomeText(row.FollowUp.Outcome), row.FollowUp.Notes,
        }));
    }

    private static string Local(DateTime local) => local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static FollowUpRow Row(Appointment appointment, LoadedCatalog loaded, TimeZoneInfo zone, DateTimeOffset now)
    {
        var view = AdminAppointmentViews.View(appointment, loaded, now);
        var kind = appointment.Status switch
        {
            AppointmentStatus.Cancelled => FollowUpKind.Cancelled,
            AppointmentStatus.NoShow => FollowUpKind.NoShow,
            _ => FollowUpKind.NotVerified,
        };
        return new FollowUpRow(
            appointment.Id,
            false,
            kind,
            view.StatusText,
            appointment.BranchId,
            view.BranchName,
            LocalTimes.ToLocal(zone, appointment.CreatedUtc),
            appointment.CustomerName,
            appointment.CustomerEmail,
            appointment.CustomerMobile,
            view.ServiceName,
            view.StaffName,
            view.LocalStart,
            appointment.Notes,
            appointment.FollowUp);
    }

    private static FollowUpRow Row(Inquiry inquiry, LoadedCatalog loaded, TimeZoneInfo zone)
    {
        var catalog = loaded.Catalog;
        var kind = inquiry.Kind == InquiryKind.AppointmentRequest ? FollowUpKind.TimeTaken : FollowUpKind.ContactMessage;
        return new FollowUpRow(
            inquiry.Id,
            true,
            kind,
            KindName(kind),
            inquiry.BranchId,
            catalog.Branches.SingleOrDefault(branch => branch.Id == inquiry.BranchId)?.Name ?? "",
            LocalTimes.ToLocal(zone, inquiry.CreatedUtc),
            inquiry.Name,
            inquiry.Email,
            inquiry.Mobile,
            inquiry.ServiceId is { } serviceId ? catalog.FindService(serviceId)?.Name : null,
            inquiry.StaffId is { } staffId ? catalog.FindStaff(staffId)?.Name : inquiry.ServiceId is null ? null : "Any available",
            inquiry.RequestedStartUtc is { } start ? LocalTimes.ToLocal(zone, start) : null,
            inquiry.Message,
            inquiry.FollowUp);
    }

    private async Task<IReadOnlySet<Guid>> AllowedBranchesAsync(CancellationToken cancellationToken) =>
        (await access.VisibleBranchesAsync(cancellationToken)).Select(branch => branch.Id).ToHashSet();
}
