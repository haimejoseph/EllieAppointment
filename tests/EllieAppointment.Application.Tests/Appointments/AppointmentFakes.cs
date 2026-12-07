using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Email;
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
/// One client's appointments in memory. Like the database's exclusion constraint, a hold whose taken time overlaps
/// another of the same staff member that still keeps its time is refused. <see cref="RaceLostFor"/> simulates
/// someone else holding a person's time between the check and the insert.
/// </summary>
internal sealed class FakeAppointmentStore(TimeProvider clock) : IAppointmentStore
{
    public List<Appointment> Appointments { get; } = [];

    public List<Customer> Customers { get; } = [];

    public List<Inquiry> Inquiries { get; } = [];

    public HashSet<Guid> RaceLostFor { get; } = [];

    public Task<IReadOnlyList<StaffBooking>> ListBookingsAsync(IReadOnlyCollection<Guid> staffIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StaffBooking>>(Appointments
            .Where(appointment => staffIds.Contains(appointment.StaffId) && appointment.HoldsTime(clock.GetUtcNow()))
            .Where(appointment => appointment.BlockedStartUtc < to && appointment.BlockedEndUtc > from)
            .Select(appointment => new StaffBooking(appointment.StaffId, appointment.StartUtc, appointment.BlockedTime))
            .ToList());

    public Task<HoldOutcome> AddHoldAsync(Appointment hold, CancellationToken cancellationToken)
    {
        var taken = RaceLostFor.Contains(hold.StaffId) || Appointments.Any(existing =>
            existing.StaffId == hold.StaffId && existing.HoldsTime(clock.GetUtcNow()) && existing.BlockedTime.Overlaps(hold.BlockedTime));
        if (taken)
        {
            return Task.FromResult(HoldOutcome.SlotTaken);
        }

        Appointments.Add(hold);
        return Task.FromResult(HoldOutcome.Held);
    }

    public Task<int> CountRequestsAsync(string email, DateTimeOffset since, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.Count(appointment =>
            appointment.CreatedUtc >= since && Customer.NormalizeEmail(appointment.CustomerEmail) == Customer.NormalizeEmail(email)));

    public Task<Appointment?> FindAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.SingleOrDefault(appointment => appointment.Id == appointmentId));

    public Task<Appointment?> FindByManageTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.SingleOrDefault(appointment => appointment.ManageTokenHash == tokenHash));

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
}

internal sealed class FakeAlertRecipients : IAlertRecipients
{
    public const string Owner = "owner@bella.example";

    public Dictionary<Guid, string[]> Managers { get; } = [];

    public Task<IReadOnlyList<string>> ForBranchAsync(Guid branchId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(Managers.TryGetValue(branchId, out var managers) ? managers : [Owner]);
}

internal sealed partial class RecordingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public bool Fail { get; set; }

    public IReadOnlyList<EmailMessage> Sent => [.. _sent];

    public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (Fail)
        {
            return Task.FromResult(EmailSendResult.Failed("The provider is down.", isTransient: true));
        }

        _sent.Enqueue(message);
        return Task.FromResult(EmailSendResult.Sent(Guid.NewGuid().ToString()));
    }

    public IReadOnlyList<EmailMessage> To(string address) => Sent.Where(message => message.To == address).ToList();

    /// <summary>The code in the newest code email to <paramref name="address"/>.</summary>
    public string LastCodeTo(string address) => CodeLine().Match(To(address).Last(message => message.Subject.Contains("is your code")).TextBody).Value;

    [GeneratedRegex(@"(?m)^[0-9]{6}$")]
    private static partial Regex CodeLine();
}
