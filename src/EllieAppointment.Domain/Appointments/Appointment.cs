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
/// code proves the email address belongs to the person, or when the business enters the appointment itself
/// (<see cref="Book"/>).
/// </para>
/// <para>
/// A confirmed appointment can be cancelled, moved to another time or staff member, and, once it has started, marked
/// completed or missed. Customers may cancel or move it through their private link until the branch's cancellation
/// cutoff. Moving keeps the service as it was booked (length, buffers, price).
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

    /// <summary>A confirmed appointment counts as completed this long after it ends, unless staff mark it otherwise.</summary>
    public static readonly TimeSpan CompletedAfterEnd = TimeSpan.FromDays(1);

    /// <summary>Shown in place of the name once the customer's details are erased.</summary>
    public const string ErasedCustomerName = "Erased customer";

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

    /// <summary>
    /// The private link in the reminder: a second link to the same page, because the confirmation's token is stored
    /// only as a hash and cannot be sent again. Expires with <see cref="ManageTokenExpiresUtc"/>.
    /// </summary>
    public string? ReminderTokenHash { get; private set; }

    /// <summary>When the reminder for the current time was sent; cleared when the appointment moves.</summary>
    public DateTimeOffset? ReminderSentUtc { get; private set; }

    /// <summary>When the customer was told their request ran out without a code.</summary>
    public DateTimeOffset? ExpiryNoticeSentUtc { get; private set; }

    public DateTimeOffset? ManageTokenExpiresUtc { get; private set; }

    public DateTimeOffset CreatedUtc { get; private set; }

    public DateTimeOffset? ConfirmedUtc { get; private set; }

    public DateTimeOffset StatusChangedUtc { get; private set; }

    /// <summary>Set when <see cref="Status"/> is <see cref="AppointmentStatus.Cancelled"/>.</summary>
    public CancelledBy? CancelledBy { get; private set; }

    /// <summary>The business's notes when the appointment is on the follow-up list.</summary>
    public FollowUp FollowUp { get; private set; } = FollowUp.None;

    /// <summary>
    /// When the customer's personal details were erased at their request (<see cref="EraseCustomer"/>). The
    /// appointment stays, without them, so calendars and counts stay right.
    /// </summary>
    public DateTimeOffset? CustomerErasedUtc { get; private set; }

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

    /// <summary>
    /// An appointment the business enters itself, for a walk-in or a phone call: confirmed at once, without a code. The
    /// caller has checked the time for this staff member, and links the customer with <see cref="LinkCustomer"/>
    /// before saving. <paramref name="manageToken"/> becomes the customer's private link.
    /// </summary>
    public static Appointment Book(Guid branchId, Guid staffId, Service service, DateTimeOffset start, ContactDetails contact, string manageToken, DateTimeOffset now)
    {
        contact.EnsureValid();
        var appointment = new Appointment
        {
            Id = Guid.CreateVersion7(now),
            BranchId = branchId,
            StaffId = staffId,
            Status = AppointmentStatus.Confirmed,
            CustomerName = contact.Name.Trim(),
            CustomerEmail = contact.Email.Trim(),
            CustomerMobile = contact.Mobile.Trim(),
            Notes = ContactDetails.CleanNotes(contact.Notes),
            CreatedUtc = now.ToUniversalTime(),
            ConfirmedUtc = now.ToUniversalTime(),
            StatusChangedUtc = now.ToUniversalTime(),
            ManageTokenHash = Secrets.Hash(manageToken),
        };
        appointment._services.Add(new AppointmentService(appointment.Id, service, now));
        appointment.SetTimes(start);
        return appointment;
    }

    /// <summary>Statuses that put an appointment on the follow-up list, with holds whose time ran out.</summary>
    public static IReadOnlyList<AppointmentStatus> FollowUpStatuses { get; } =
        [AppointmentStatus.Unverified, AppointmentStatus.Expired, AppointmentStatus.Cancelled, AppointmentStatus.NoShow];

    /// <summary>Whether the business may want to contact the person: they did not get or keep an appointment.</summary>
    public bool NeedsFollowUp(DateTimeOffset now) =>
        CustomerErasedUtc is null
        && (Status == AppointmentStatus.Unverified ? HoldExpiresUtc <= now : FollowUpStatuses.Contains(Status));

    /// <summary>Until when the customer may cancel or move it themselves: the start minus the branch's cutoff.</summary>
    public DateTimeOffset CustomerChangeDeadline(int cancellationCutoffHours) => StartUtc.AddHours(-cancellationCutoffHours);

    public bool CustomerCanChange(int cancellationCutoffHours, DateTimeOffset now) =>
        Status == AppointmentStatus.Confirmed && now <= CustomerChangeDeadline(cancellationCutoffHours);

    /// <summary>Confirmed and not yet ended, or a request still waiting for its code.</summary>
    public bool IsUpcoming(DateTimeOffset now) =>
        EndUtc > now && (Status == AppointmentStatus.Confirmed || (Status == AppointmentStatus.Unverified && HoldExpiresUtc > now));

    /// <summary>
    /// Removes the customer's personal details at their request (Data Privacy Act): name, email, mobile, notes, the
    /// business's follow-up notes, and the private links, and unlinks the customer record. The time, service, staff,
    /// and status stay. No reminder or notice is sent afterwards. Refused while the appointment is upcoming: the
    /// business cancels it first, so the customer is told.
    /// </summary>
    public Result EraseCustomer(DateTimeOffset now)
    {
        if (IsUpcoming(now))
        {
            return Result.Failure("This customer has an upcoming appointment. Cancel it first, so they are told, then erase their details.");
        }

        CustomerId = null;
        CustomerName = ErasedCustomerName;
        CustomerEmail = "";
        CustomerMobile = "";
        Notes = null;
        CodeHash = null;
        ManageTokenHash = null;
        ReminderTokenHash = null;
        ManageTokenExpiresUtc = null;
        FollowUp = FollowUp.None;
        ReminderSentUtc ??= now.ToUniversalTime();
        ExpiryNoticeSentUtc ??= now.ToUniversalTime();
        CustomerErasedUtc ??= now.ToUniversalTime();
        return Result.Success;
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

    /// <summary>
    /// The customer of a booked appointment: the existing record with its email address, or a new one. A retried save
    /// links again, to the record another request created meanwhile.
    /// </summary>
    public void LinkCustomer(Customer customer)
    {
        if (customer.NormalizedEmail != Customer.NormalizeEmail(CustomerEmail))
        {
            throw new ArgumentException("The customer must have the appointment's email address.", nameof(customer));
        }

        customer.UpdateContact(CustomerName, CustomerMobile);
        CustomerId = customer.Id;
    }

    public Result Cancel(CancelledBy by, DateTimeOffset now)
    {
        if (Status != AppointmentStatus.Confirmed)
        {
            return Result.Failure(OnlyConfirmed("cancelled"));
        }

        CancelledBy = by;
        ChangeStatus(AppointmentStatus.Cancelled, now);
        return Result.Success;
    }

    /// <summary>Cancels through the private link, until the branch's cutoff.</summary>
    public Result CancelByCustomer(int cancellationCutoffHours, DateTimeOffset now) =>
        CustomerChangeProblem(cancellationCutoffHours, now) is { } problem ? Result.Failure(problem) : Cancel(Appointments.CancelledBy.Customer, now);

    /// <summary>
    /// Gives the appointment a new start, a new staff member, or both, keeping the booked service's length and
    /// buffers. The caller has checked that the time is free for that person and that they perform the service at
    /// the branch; the database still refuses an overlap.
    /// </summary>
    public Result MoveTo(Guid staffId, DateTimeOffset start, DateTimeOffset now)
    {
        if (Status != AppointmentStatus.Confirmed)
        {
            return Result.Failure(OnlyConfirmed("changed"));
        }

        if (staffId == StaffId && start == StartUtc)
        {
            return Result.Failure("That is the time and person it already has. Choose another time or person.");
        }

        StaffId = staffId;
        SetTimes(start);
        StatusChangedUtc = now.ToUniversalTime();
        ReminderSentUtc = null;
        return Result.Success;
    }

    /// <summary>Moves the appointment through the private link, until the branch's cutoff; the staff member stays.</summary>
    public Result MoveByCustomer(DateTimeOffset start, int cancellationCutoffHours, DateTimeOffset now) =>
        CustomerChangeProblem(cancellationCutoffHours, now) is { } problem ? Result.Failure(problem)
        : start <= now ? Result.Failure("Choose a time in the future.")
        : MoveTo(StaffId, start, now);

    /// <summary>The customer came. Also corrects a no-show. Only once the appointment has started.</summary>
    public Result MarkCompleted(DateTimeOffset now) => MarkAttendance(AppointmentStatus.Completed, now);

    /// <summary>The customer did not come. Also corrects a completed one. Only once the appointment has started.</summary>
    public Result MarkNoShow(DateTimeOffset now) => MarkAttendance(AppointmentStatus.NoShow, now);

    /// <summary>
    /// Whether the customer should get a reminder now: the appointment is confirmed, starts within
    /// <paramref name="lead"/>, and has had no reminder for this time. One confirmed or moved within that period
    /// gets none: the confirmation or change email just told them. (<see cref="StatusChangedUtc"/> is also set by a
    /// move, so it is when the appointment last got its time.)
    /// </summary>
    public bool NeedsReminder(TimeSpan lead, DateTimeOffset now) =>
        Status == AppointmentStatus.Confirmed
        && ReminderSentUtc is null
        && now < StartUtc
        && now >= StartUtc - lead
        && StatusChangedUtc <= StartUtc - lead;

    /// <summary>
    /// Records the reminder, once per appointment time. <paramref name="reminderToken"/> becomes the private link in
    /// it; null sends none (a suspended business's site is closed).
    /// </summary>
    public Result Remind(string? reminderToken, TimeSpan lead, DateTimeOffset now)
    {
        if (!NeedsReminder(lead, now))
        {
            return Result.Failure("No reminder is due for this appointment.");
        }

        ReminderSentUtc = now.ToUniversalTime();
        if (reminderToken is not null)
        {
            ReminderTokenHash = Secrets.Hash(reminderToken);
            ManageTokenExpiresUtc ??= EndUtc + ManageLinkAfterEnd;
        }

        return Result.Success;
    }

    /// <summary>
    /// Whether to tell the customer their request was not completed: its hold ran out without the right code (not
    /// after too many wrong codes, which the page already told them), the time asked for is still ahead, and they
    /// have not been told.
    /// </summary>
    public bool NeedsExpiryNotice(DateTimeOffset now) =>
        Status is AppointmentStatus.Unverified or AppointmentStatus.Expired
        && HoldExpiresUtc <= now
        && CodeAttempts < MaxCodeAttempts
        && ExpiryNoticeSentUtc is null
        && now < StartUtc;

    /// <summary>Records the notice, and expires the request if it was still waiting.</summary>
    public Result RecordExpiryNotice(DateTimeOffset now)
    {
        if (!NeedsExpiryNotice(now))
        {
            return Result.Failure("No notice is due for this request.");
        }

        if (Status == AppointmentStatus.Unverified)
        {
            ChangeStatus(AppointmentStatus.Expired, now);
        }

        ExpiryNoticeSentUtc = now.ToUniversalTime();
        return Result.Success;
    }

    public Result RecordFollowUp(FollowUp followUp, DateTimeOffset now)
    {
        if (!NeedsFollowUp(now))
        {
            return Result.Failure("This appointment is not on the follow-up list.");
        }

        FollowUp = followUp;
        return Result.Success;
    }

    private const string RequestExpired = "This request has expired. Please choose a time again.";

    private static string OnlyConfirmed(string done) => $"Only a confirmed appointment can be {done}. Refresh the page.";

    private string? CustomerChangeProblem(int cancellationCutoffHours, DateTimeOffset now) =>
        Status != AppointmentStatus.Confirmed ? "This appointment can no longer be changed."
        : now > CustomerChangeDeadline(cancellationCutoffHours)
            ? $"Appointments can be changed online until {Wording.Count(cancellationCutoffHours, "hour")} before they start. Please contact us instead."
        : null;

    private Result MarkAttendance(AppointmentStatus status, DateTimeOffset now)
    {
        if (Status is not (AppointmentStatus.Confirmed or AppointmentStatus.Completed or AppointmentStatus.NoShow))
        {
            return Result.Failure(OnlyConfirmed("marked completed or missed"));
        }

        if (StartUtc > now)
        {
            return Result.Failure("An appointment can be marked completed or missed once it has started.");
        }

        if (Status != status)
        {
            ChangeStatus(status, now);
        }

        return Result.Success;
    }

    /// <summary>Times from the booked service; the private link keeps working until a week after the new end.</summary>
    private void SetTimes(DateTimeOffset start)
    {
        var line = _services.Count == 1
            ? _services[0]
            : throw new InvalidOperationException("Load the appointment with its service before changing its time.");
        StartUtc = start.ToUniversalTime();
        EndUtc = start.AddMinutes(line.DurationMinutes).ToUniversalTime();
        BlockedStartUtc = start.AddMinutes(-line.BufferBeforeMinutes).ToUniversalTime();
        BlockedEndUtc = start.AddMinutes(line.DurationMinutes + line.BufferAfterMinutes).ToUniversalTime();
        if (ManageTokenHash is not null)
        {
            ManageTokenExpiresUtc = EndUtc + ManageLinkAfterEnd;
        }
    }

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
