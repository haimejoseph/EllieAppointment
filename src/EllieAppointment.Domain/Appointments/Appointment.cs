using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Appointments;

/// <summary>
/// A reserved time with one staff member at one branch, for one service in v1.
/// <para>
/// A customer's request starts as an <see cref="AppointmentStatus.Unverified"/> hold that keeps the time for a few
/// minutes while they enter the code emailed to them; the right code confirms it at once, with no approval step.
/// A hold whose time ran out, or whose code was wrong too often, becomes <see cref="AppointmentStatus.Expired"/>.
/// </para>
/// <para>
/// The staff member is taken from <see cref="BlockedStartUtc"/> to <see cref="BlockedEndUtc"/>: the appointment plus
/// its service's buffers. The database refuses two appointments of one staff member whose taken times overlap while
/// both have a status in <see cref="TimeHoldingStatuses"/>, so racing requests can never double-book. That check
/// cannot see the clock, so expired holds must be marked <see cref="AppointmentStatus.Expired"/> before a new insert.
/// </para>
/// <para>
/// The contact details typed in stay on the appointment as given. The <see cref="Customer"/> is linked only when the
/// code proves the email address belongs to the person.
/// </para>
/// </summary>
public sealed class Appointment : ClientOwnedEntity
{
    public const int MaxNotesLength = 1000;
    public const int MaxCodeAttempts = 5;
    public const int MaxCodesSent = 3;

    public static readonly TimeSpan ResendWait = TimeSpan.FromMinutes(1);

    /// <summary>How long the private manage link keeps working after the appointment ends.</summary>
    public static readonly TimeSpan ManageLinkAfterEnd = TimeSpan.FromDays(7);

    private readonly List<AppointmentService> _services = [];

    private Appointment()
    {
    }

    /// <summary>Matches the condition of the database's double-booking constraint.</summary>
    public static IReadOnlyList<AppointmentStatus> TimeHoldingStatuses { get; } =
        [AppointmentStatus.Unverified, AppointmentStatus.Confirmed, AppointmentStatus.Completed, AppointmentStatus.NoShow];

    public Guid Id { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid StaffId { get; private set; }

    /// <summary>Set once the code is verified.</summary>
    public Guid? CustomerId { get; private set; }

    public AppointmentStatus Status { get; private set; }

    public DateTimeOffset StartUtc { get; private set; }

    /// <summary>Buffers not included.</summary>
    public DateTimeOffset EndUtc { get; private set; }

    /// <summary>When the staff member's time is taken from: the start minus the buffer before.</summary>
    public DateTimeOffset BlockedStartUtc { get; private set; }

    /// <summary>When the staff member's time is free again: the end plus the buffer after.</summary>
    public DateTimeOffset BlockedEndUtc { get; private set; }

    public string CustomerName { get; private set; } = null!;

    public string CustomerEmail { get; private set; } = null!;

    public string CustomerMobile { get; private set; } = null!;

    /// <summary>Plain text from the customer; never rendered as markup.</summary>
    public string? Notes { get; private set; }

    /// <summary>Until when an unverified request keeps the time; the code expires with it.</summary>
    public DateTimeOffset? HoldExpiresUtc { get; private set; }

    public string? CodeHash { get; private set; }

    /// <summary>Wrong codes entered since the last code was sent.</summary>
    public int CodeAttempts { get; private set; }

    public int CodesSent { get; private set; }

    public DateTimeOffset? CodeSentUtc { get; private set; }

    public string? ManageTokenHash { get; private set; }

    public DateTimeOffset? ManageTokenExpiresUtc { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public DateTimeOffset? ConfirmedUtc { get; private set; }

    public DateTimeOffset StatusChangedUtc { get; private set; }

    public IReadOnlyList<AppointmentService> Services => _services;

    public InstantRange BlockedTime => new(BlockedStartUtc, BlockedEndUtc);

    public int CodeAttemptsLeft => Math.Max(0, MaxCodeAttempts - CodeAttempts);

    /// <summary>
    /// A customer's request: keeps the time for <paramref name="holdFor"/> while they enter <paramref name="code"/>,
    /// which they are sent by email. The caller has checked that the time is free for this staff member.
    /// </summary>
    public static Appointment Hold(
        Guid branchId,
        Guid staffId,
        Service service,
        DateTimeOffset start,
        ContactDetails contact,
        string code,
        TimeSpan holdFor,
        DateTimeOffset now)
    {
        contact.EnsureValid();
        if (start <= now)
        {
            throw new ArgumentException("An appointment cannot start in the past.", nameof(start));
        }

        if (holdFor <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(holdFor), "A hold must last some time.");
        }

        var appointment = new Appointment
        {
            Id = Guid.CreateVersion7(now),
            BranchId = branchId,
            StaffId = staffId,
            Status = AppointmentStatus.Unverified,
            StartUtc = start.ToUniversalTime(),
            EndUtc = start.AddMinutes(service.DurationMinutes).ToUniversalTime(),
            BlockedStartUtc = start.AddMinutes(-service.BufferBeforeMinutes).ToUniversalTime(),
            BlockedEndUtc = start.AddMinutes(service.DurationMinutes + service.BufferAfterMinutes).ToUniversalTime(),
            CustomerName = contact.Name.Trim(),
            CustomerEmail = contact.Email.Trim(),
            CustomerMobile = contact.Mobile.Trim(),
            Notes = ContactDetails.CleanNotes(contact.Notes),
            HoldExpiresUtc = now.Add(holdFor).ToUniversalTime(),
            CreatedUtc = now.ToUniversalTime(),
            StatusChangedUtc = now.ToUniversalTime(),
        };
        appointment.SetCode(code, now);
        appointment._services.Add(new AppointmentService(appointment.Id, service, now));
        return appointment;
    }

    /// <summary>Whether the staff member's time is taken by this appointment at <paramref name="now"/>.</summary>
    public bool HoldsTime(DateTimeOffset now) =>
        Status == AppointmentStatus.Unverified ? HoldExpiresUtc > now : TimeHoldingStatuses.Contains(Status);

    /// <summary>A new code in place of the old one, for "send it again". Limited in number and spacing.</summary>
    public Result ReplaceCode(string code, DateTimeOffset now)
    {
        if (Status != AppointmentStatus.Unverified || HoldExpiresUtc <= now)
        {
            return Result.Failure(RequestExpired);
        }

        if (CodesSent >= MaxCodesSent)
        {
            return Result.Failure("We cannot send more codes for this request. Check your spam folder, or choose a time again later.");
        }

        if (CodeSentUtc is { } sent && now < sent + ResendWait)
        {
            return Result.Failure("We just sent a code. Please wait a minute before asking for another.");
        }

        SetCode(code, now);
        return Result.Success;
    }

    /// <summary>
    /// Checks a code the customer entered. The right one, in time, confirms the appointment for
    /// <paramref name="customer"/> (an existing record with the same email, or a new one the caller then saves) and
    /// sets the private link to <paramref name="manageToken"/>. The last allowed wrong code releases the time.
    /// </summary>
    public CodeOutcome EnterCode(string code, Customer customer, string manageToken, DateTimeOffset now)
    {
        if (Status == AppointmentStatus.Confirmed)
        {
            return CodeOutcome.AlreadyConfirmed;
        }

        if (Status != AppointmentStatus.Unverified)
        {
            return CodeOutcome.Expired;
        }

        if (HoldExpiresUtc <= now)
        {
            ChangeStatus(AppointmentStatus.Expired, now);
            return CodeOutcome.Expired;
        }

        if (CodeHash is null || !Secrets.HashesMatch(CodeHash, Secrets.HashCode(Id, code.Trim())))
        {
            CodeAttempts++;
            if (CodeAttempts < MaxCodeAttempts)
            {
                return CodeOutcome.WrongCode;
            }

            ChangeStatus(AppointmentStatus.Expired, now);
            return CodeOutcome.TooManyAttempts;
        }

        if (customer.NormalizedEmail != Customer.NormalizeEmail(CustomerEmail))
        {
            throw new ArgumentException("The customer must have the email address the code was sent to.", nameof(customer));
        }

        customer.UpdateContact(CustomerName, CustomerMobile);
        CustomerId = customer.Id;
        CodeHash = null;
        ConfirmedUtc = now.ToUniversalTime();
        ManageTokenHash = Secrets.Hash(manageToken);
        ManageTokenExpiresUtc = EndUtc + ManageLinkAfterEnd;
        ChangeStatus(AppointmentStatus.Confirmed, now);
        return CodeOutcome.Confirmed;
    }

    private const string RequestExpired = "This request has expired. Please choose a time again.";

    private void SetCode(string code, DateTimeOffset now)
    {
        if (code.Length != Secrets.CodeLength || !code.All(char.IsAsciiDigit))
        {
            throw new ArgumentException($"A code is {Secrets.CodeLength} digits.", nameof(code));
        }

        CodeHash = Secrets.HashCode(Id, code);
        CodeAttempts = 0;
        CodesSent++;
        CodeSentUtc = now.ToUniversalTime();
    }

    private void ChangeStatus(AppointmentStatus status, DateTimeOffset now)
    {
        Status = status;
        StatusChangedUtc = now.ToUniversalTime();
    }
}

public enum CodeOutcome
{
    Confirmed,

    /// <summary>Confirmed earlier, for example by a second click.</summary>
    AlreadyConfirmed,

    WrongCode,

    /// <summary>The last allowed wrong code: the request is expired and the time released.</summary>
    TooManyAttempts,

    /// <summary>The hold ran out (or the request is no longer waiting for a code).</summary>
    Expired,
}
