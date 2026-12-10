using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;

namespace EllieAppointment.Application.Tests.Appointments;

/// <summary>A clock tests move forward.</summary>
internal sealed class ManualClock(DateTimeOffset utcNow) : TimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;

    public override DateTimeOffset GetUtcNow() => UtcNow;
}

/// <summary>
/// One client's appointments in memory. Like the database's exclusion constraint, a new or moved appointment whose
/// taken time overlaps another of the same staff member that still keeps its time is refused. <see cref="RaceLostFor"/>
/// simulates someone else taking a person's time between the check and the save.
/// </summary>
internal sealed class FakeAppointmentStore(TimeProvider clock) : IAppointmentStore, IAppointmentQueries, ICustomerDataStore
{
    public List<Appointment> Appointments { get; } = [];

    public List<Customer> Customers { get; } = [];

    public List<Inquiry> Inquiries { get; } = [];

    public HashSet<Guid> RaceLostFor { get; } = [];

    public Task<IReadOnlyList<StaffBooking>> ListBookingsAsync(IReadOnlyCollection<Guid> staffIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StaffBooking>>(Appointments
            .Where(appointment => staffIds.Contains(appointment.StaffId) && appointment.HoldsTime(clock.GetUtcNow()))
            .Where(appointment => appointment.BlockedStartUtc < to && appointment.BlockedEndUtc > from)
            .Select(appointment => new StaffBooking(appointment.Id, appointment.StaffId, appointment.StartUtc, appointment.BlockedTime))
            .ToList());

    public Task<HoldOutcome> AddHoldAsync(Appointment hold, CancellationToken cancellationToken)
    {
        if (IsTaken(hold))
        {
            return Task.FromResult(HoldOutcome.SlotTaken);
        }

        Appointments.Add(hold);
        return Task.FromResult(HoldOutcome.Held);
    }

    public Task<HoldOutcome> AddBookedAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        if (IsTaken(appointment))
        {
            return Task.FromResult(HoldOutcome.SlotTaken);
        }

        var customer = Customers.SingleOrDefault(existing => existing.NormalizedEmail == Customer.NormalizeEmail(appointment.CustomerEmail));
        if (customer is null)
        {
            customer = new Customer(appointment.CustomerName, appointment.CustomerEmail, appointment.CustomerMobile, clock.GetUtcNow());
            Customers.Add(customer);
        }

        appointment.LinkCustomer(customer);
        Appointments.Add(appointment);
        return Task.FromResult(HoldOutcome.Held);
    }

    public Task<Result> ChangeTimeAsync(Guid appointmentId, Guid staffId, Func<Appointment, Result> change, CancellationToken cancellationToken)
    {
        if (Appointments.SingleOrDefault(appointment => appointment.Id == appointmentId) is not { } appointment)
        {
            return Task.FromResult(Result.Failure(IAppointmentStore.NotFound));
        }

        var (staff, start, end, blockedStart, blockedEnd) = (appointment.StaffId, appointment.StartUtc, appointment.EndUtc, appointment.BlockedStartUtc, appointment.BlockedEndUtc);
        var result = change(appointment);
        if (result.Succeeded && IsTaken(appointment))
        {
            // Like a rolled-back transaction: the appointment keeps its old time.
            Restore(appointment, staff, start, end, blockedStart, blockedEnd);
            return Task.FromResult(Result.Failure(IAppointmentStore.TimeTaken));
        }

        return Task.FromResult(result);
    }

    public Task<int> CountRequestsAsync(string email, DateTimeOffset since, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.Count(appointment =>
            appointment.CreatedUtc >= since && Customer.NormalizeEmail(appointment.CustomerEmail) == Customer.NormalizeEmail(email)));

    public Task<Appointment?> FindAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.SingleOrDefault(appointment => appointment.Id == appointmentId));

    public Task<Appointment?> FindByManageTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.SingleOrDefault(appointment => appointment.ManageTokenHash == tokenHash || appointment.ReminderTokenHash == tokenHash));

    public Task<IReadOnlyList<Guid>> ListDueRemindersAsync(DateTimeOffset now, TimeSpan lead, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(Appointments.Where(appointment => appointment.NeedsReminder(lead, now)).Select(appointment => appointment.Id).ToList());

    public Task<IReadOnlyList<Guid>> ListDueExpiryNoticesAsync(DateTimeOffset now, DateTimeOffset expiredSince, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(Appointments
            .Where(appointment => appointment.NeedsExpiryNotice(now) && appointment.HoldExpiresUtc > expiredSince)
            .Where(appointment => !Appointments.Any(newer => newer.CreatedUtc > appointment.CreatedUtc
                && Customer.NormalizeEmail(newer.CustomerEmail) == Customer.NormalizeEmail(appointment.CustomerEmail)))
            .Select(appointment => appointment.Id)
            .ToList());

    public Task<Result> UpdateAsync(Guid appointmentId, Func<Appointment, Result> change, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.SingleOrDefault(appointment => appointment.Id == appointmentId) is { } appointment
            ? change(appointment)
            : Result.Failure("This request could not be found."));

    public Task<CodeOutcome?> EnterCodeAsync(Guid appointmentId, Func<Appointment, Customer, CodeOutcome> enter, CancellationToken cancellationToken)
    {
        if (Appointments.SingleOrDefault(appointment => appointment.Id == appointmentId) is not { } appointment)
        {
            return Task.FromResult<CodeOutcome?>(null);
        }

        var existing = Customers.SingleOrDefault(customer => customer.NormalizedEmail == Customer.NormalizeEmail(appointment.CustomerEmail));
        var customer = existing ?? new Customer(appointment.CustomerName, appointment.CustomerEmail, appointment.CustomerMobile, clock.GetUtcNow());
        var outcome = enter(appointment, customer);
        if (outcome == CodeOutcome.Confirmed && existing is null)
        {
            Customers.Add(customer);
        }

        return Task.FromResult<CodeOutcome?>(outcome);
    }

    public Task AddInquiryAsync(Inquiry inquiry, CancellationToken cancellationToken)
    {
        Inquiries.Add(inquiry);
        return Task.CompletedTask;
    }

    public Task<Result> UpdateInquiryAsync(Guid inquiryId, Func<Inquiry, Result> change, CancellationToken cancellationToken) =>
        Task.FromResult(Inquiries.SingleOrDefault(inquiry => inquiry.Id == inquiryId) is { } inquiry
            ? change(inquiry)
            : Result.Failure("That message no longer exists."));

    public Task<IReadOnlyList<Appointment>> ListAsync(AppointmentFilter filter, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Appointment>>(Appointments
            .Where(appointment => filter.BranchIds.Contains(appointment.BranchId))
            .Where(appointment => filter.StartFrom is not { } from || appointment.StartUtc >= from)
            .Where(appointment => filter.StartTo is not { } to || appointment.StartUtc < to)
            .Where(appointment => filter.CreatedFrom is not { } from || appointment.CreatedUtc >= from)
            .Where(appointment => filter.CreatedTo is not { } to || appointment.CreatedUtc < to)
            .Where(appointment => filter.StaffId is not { } staffId || appointment.StaffId == staffId)
            .Where(appointment => filter.Statuses is not { } statuses || statuses.Contains(appointment.Status))
            .Where(appointment => filter.CustomerId is not { } customerId || appointment.CustomerId == customerId)
            .Where(appointment => string.IsNullOrWhiteSpace(filter.Search)
                || $"{appointment.CustomerName} {appointment.CustomerEmail} {appointment.CustomerMobile}".Contains(filter.Search.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(appointment => appointment.StartUtc)
            .Take(filter.Limit)
            .ToList());

    public Task<IReadOnlyList<CustomerRow>> ListCustomersAsync(IReadOnlyCollection<Guid> branchIds, string? search, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CustomerRow>>(Customers
            .Select(customer => (customer, visits: Appointments.Where(appointment => appointment.CustomerId == customer.Id && branchIds.Contains(appointment.BranchId)).ToList()))
            .Where(row => row.visits.Count > 0)
            .Where(row => string.IsNullOrWhiteSpace(search)
                || $"{row.customer.Name} {row.customer.Email} {row.customer.Mobile}".Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(row => row.visits.Max(appointment => appointment.StartUtc))
            .Take(limit)
            .Select(row => new CustomerRow(row.customer.Id, row.customer.Name, row.customer.Email, row.customer.Mobile, row.visits.Count, row.visits.Max(appointment => appointment.StartUtc)))
            .ToList());

    public Task<Customer?> FindCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        Task.FromResult(Customers.SingleOrDefault(customer => customer.Id == customerId));

    public Task<IReadOnlyList<Inquiry>> ListInquiriesAsync(IReadOnlyCollection<Guid> branchIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Inquiry>>(Inquiries
            .Where(inquiry => branchIds.Contains(inquiry.BranchId) && inquiry.CreatedUtc >= from && inquiry.CreatedUtc < to)
            .OrderByDescending(inquiry => inquiry.CreatedUtc)
            .ToList());

    public Task<CustomerData?> LoadAsync(Guid customerId, CancellationToken cancellationToken) => Task.FromResult(DataOf(customerId));

    public Task<Result?> EraseAsync(Guid customerId, Func<CustomerData, Result> erase, CancellationToken cancellationToken)
    {
        if (DataOf(customerId) is not { } data)
        {
            return Task.FromResult<Result?>(null);
        }

        var outcome = erase(data);
        if (outcome.Succeeded)
        {
            Inquiries.RemoveAll(data.Inquiries.Contains);
            Customers.Remove(data.Customer);
        }

        return Task.FromResult<Result?>(outcome);
    }

    private CustomerData? DataOf(Guid customerId) =>
        Customers.SingleOrDefault(customer => customer.Id == customerId) is { } customer
            ? new CustomerData(
                customer,
                Appointments.Where(appointment => appointment.CustomerId == customerId || Customer.NormalizeEmail(appointment.CustomerEmail) == customer.NormalizedEmail)
                    .OrderBy(appointment => appointment.StartUtc).ToList(),
                Inquiries.Where(inquiry => Customer.NormalizeEmail(inquiry.Email) == customer.NormalizedEmail).OrderBy(inquiry => inquiry.CreatedUtc).ToList())
            : null;

    private bool IsTaken(Appointment appointment) =>
        RaceLostFor.Contains(appointment.StaffId) || Appointments.Any(existing =>
            existing.Id != appointment.Id
            && existing.StaffId == appointment.StaffId
            && existing.HoldsTime(clock.GetUtcNow())
            && existing.BlockedTime.Overlaps(appointment.BlockedTime));

    private static void Restore(Appointment appointment, Guid staffId, DateTimeOffset start, DateTimeOffset end, DateTimeOffset blockedStart, DateTimeOffset blockedEnd)
    {
        foreach (var (name, value) in new (string, object)[]
        {
            (nameof(Appointment.StaffId), staffId), (nameof(Appointment.StartUtc), start), (nameof(Appointment.EndUtc), end),
            (nameof(Appointment.BlockedStartUtc), blockedStart), (nameof(Appointment.BlockedEndUtc), blockedEnd),
        })
        {
            typeof(Appointment).GetProperty(name)!.SetValue(appointment, value);
        }
    }
}

internal sealed class FakeSiteLinks : IClientSiteLinks
{
    public Uri? SiteUrl { get; set; } = new("https://bella.example/");

    public Task<Uri?> SiteUrlAsync(CancellationToken cancellationToken) => Task.FromResult(SiteUrl);
}

internal sealed class FakeAlertRecipients : IAlertRecipients
{
    public const string Owner = "owner@bella.example";

    public Dictionary<Guid, string[]> Managers { get; } = [];

    public Task<IReadOnlyList<string>> ForBranchAsync(Guid branchId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(Managers.TryGetValue(branchId, out var managers) ? managers : [Owner]);
}
