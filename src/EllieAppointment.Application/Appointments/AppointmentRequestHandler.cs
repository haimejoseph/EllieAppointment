using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.Email;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Appointments;

/// <summary>
/// A customer's appointment on the public site, from the details form to the confirmed appointment:
/// <list type="number">
/// <item><see cref="HoldAsync"/> checks the chosen time again on the server (never trusting the branch, service,
/// staff member, or time the browser sent), holds it, and emails a code. For "Any available" it tries the free
/// people in assignment order, so a person taken a moment earlier is skipped instead of failing the request.</item>
/// <item><see cref="EnterCodeAsync"/> confirms the appointment with the right code, emails the customer a private
/// link, and alerts the branch's managers (the owner when it has none).</item>
/// </list>
/// A time taken before it could be held is kept as an appointment-request inquiry, for follow-up.
/// The current client comes from the site's address.
/// </summary>
public sealed class AppointmentRequestHandler(
    SlotFinder slotFinder,
    IAppointmentStore store,
    ICatalogStore catalogStore,
    IAlertRecipients alertRecipients,
    IEmailSender emailSender,
    AppointmentSettings settings,
    TimeProvider timeProvider)
{
    public const string SlotTaken = "Sorry, that time was just taken. Please choose another time.";

    private const string NotFound = "This request could not be found. Please choose a time again.";

    public async Task<Result<HeldRequest>> HoldAsync(AppointmentRequest request, CancellationToken cancellationToken)
    {
        if (ContactInput.IsSpam(request.Honeypot))
        {
            return Result.Failure<HeldRequest>(ContactInput.SpamRefused);
        }

        if (ContactInput.Problem(request.Name, request.Email, request.Mobile, mobileRequired: true, request.AcceptedPrivacyNotice, out var email) is { } problem)
        {
            return Result.Failure<HeldRequest>(problem);
        }

        if (request.Notes?.Trim().Length > Appointment.MaxNotesLength)
        {
            return Result.Failure<HeldRequest>($"Notes can be up to {Appointment.MaxNotesLength} characters.");
        }

        var now = timeProvider.GetUtcNow();
        if (await store.CountRequestsAsync(email, now.AddHours(-1), cancellationToken) >= settings.MaxRequestsPerEmailPerHour)
        {
            return Result.Failure<HeldRequest>("We have sent several codes to this email address in the last hour. Please try again later.");
        }

        var chosen = await slotFinder.ChooseAsync(request.BranchId, request.ServiceId, request.StaffId, request.Start, cancellationToken);
        if (!chosen.Succeeded)
        {
            return Result.Failure<HeldRequest>(chosen.Error!);
        }

        var choice = chosen.Value!;
        var contact = new ContactDetails(request.Name!, email, request.Mobile!, request.Notes);
        var code = Secrets.NewCode();
        foreach (var member in choice.Staff)
        {
            var hold = Appointment.Hold(choice.Branch.Id, member.Id, choice.Service, request.Start, contact, code, TimeSpan.FromMinutes(settings.HoldMinutes), now);
            if (await store.AddHoldAsync(hold, cancellationToken) == HoldOutcome.Held)
            {
                var sent = await SendCodeAsync(hold, code, cancellationToken);
                return Result.Of(new HeldRequest(hold.Id, sent));
            }
        }

        await store.AddInquiryAsync(Inquiry.ForAppointmentRequest(choice.Branch.Id, choice.Service.Id, request.StaffId, request.Start, contact, now), cancellationToken);
        return Result.Failure<HeldRequest>(SlotTaken);
    }

    /// <summary>A new code for a request still waiting for one; the old code stops working.</summary>
    public async Task<Result> ResendCodeAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        var code = Secrets.NewCode();
        var now = timeProvider.GetUtcNow();
        var replaced = await store.UpdateAsync(appointmentId, appointment => appointment.ReplaceCode(code, now), cancellationToken);
        if (!replaced.Succeeded)
        {
            return replaced;
        }

        return await store.FindAsync(appointmentId, cancellationToken) is { } appointment && await SendCodeAsync(appointment, code, cancellationToken)
            ? Result.Success
            : Result.Failure("We could not send the email just now. Please try again in a minute.");
    }

    public async Task<Result<ConfirmedRequest>> EnterCodeAsync(Guid appointmentId, string? code, Uri siteUrl, CancellationToken cancellationToken)
    {
        var digits = code?.Replace(" ", "", StringComparison.Ordinal) ?? "";
        if (digits.Length != Secrets.CodeLength || !digits.All(char.IsAsciiDigit))
        {
            return Result.Failure<ConfirmedRequest>($"Enter the {Secrets.CodeLength}-digit code from the email.");
        }

        var token = Secrets.NewToken();
        var now = timeProvider.GetUtcNow();
        var attemptsLeft = 0;
        var outcome = await store.EnterCodeAsync(
            appointmentId,
            (appointment, customer) =>
            {
                var result = appointment.EnterCode(digits, customer, token, now);
                attemptsLeft = appointment.CodeAttemptsLeft;
                return result;
            },
            cancellationToken);

        return outcome switch
        {
            CodeOutcome.Confirmed => Result.Of(new ConfirmedRequest(token, await SendConfirmationAsync(appointmentId, ManageLink(siteUrl, token), cancellationToken))),
            CodeOutcome.WrongCode => Result.Failure<ConfirmedRequest>(
                $"That code is not right. You can try {(attemptsLeft == 1 ? "once more" : $"{attemptsLeft} more times")}."),
            CodeOutcome.TooManyAttempts => Result.Failure<ConfirmedRequest>(
                "That code was wrong too many times, so we released the time. Please choose a time again."),
            CodeOutcome.AlreadyConfirmed => Result.Failure<ConfirmedRequest>(
                "This appointment is already confirmed. The confirmation email has a link to see it."),
            CodeOutcome.Expired => Result.Failure<ConfirmedRequest>("This request has expired. Please choose a time again."),
            _ => Result.Failure<ConfirmedRequest>(NotFound),
        };
    }

    /// <returns>What the code page may show, or null when there is no such request.</returns>
    public async Task<PendingRequest?> FindPendingAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(appointmentId, cancellationToken) is not { } appointment
            || await catalogStore.LoadAsync(cancellationToken) is not { } loaded
            || Describe(appointment, loaded) is not { } summary)
        {
            return null;
        }

        return new PendingRequest(
            appointment.Id,
            appointment.Status,
            summary.ServiceName,
            summary.StaffName,
            summary.BranchName,
            summary.BranchSlug,
            summary.LocalStart,
            AppointmentText.MaskEmail(appointment.CustomerEmail),
            appointment.HoldExpiresUtc is { } expires ? LocalTimes.ToLocal(LocalTimes.Zone(loaded.TimeZone), expires) : null,
            appointment.HoldsTime(timeProvider.GetUtcNow()));
    }

    /// <returns>The appointment behind a private link, or null when the token is unknown, expired, or not this client's.</returns>
    public async Task<AppointmentSummary?> FindByManageTokenAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 100)
        {
            return null;
        }

        return await store.FindByManageTokenHashAsync(Secrets.Hash(token), cancellationToken) is { } appointment
            && appointment.ManageTokenExpiresUtc > timeProvider.GetUtcNow()
                ? await DescribeAsync(appointment, cancellationToken)
                : null;
    }

    private static Uri ManageLink(Uri siteUrl, string token) => new(siteUrl, $"my-appointment/{token}");

    private async Task<bool> SendCodeAsync(Appointment appointment, string code, CancellationToken cancellationToken) =>
        await DescribeAsync(appointment, cancellationToken) is { } summary
        && (await emailSender.SendAsync(AppointmentEmails.Code(summary, code, settings.HoldMinutes), cancellationToken)).Succeeded;

    private async Task<bool> SendConfirmationAsync(Guid appointmentId, Uri manageLink, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(appointmentId, cancellationToken) is not { } appointment || await DescribeAsync(appointment, cancellationToken) is not { } summary)
        {
            return false;
        }

        var sent = await emailSender.SendAsync(AppointmentEmails.Confirmation(summary, manageLink), cancellationToken);
        foreach (var recipient in await alertRecipients.ForBranchAsync(appointment.BranchId, cancellationToken))
        {
            await emailSender.SendAsync(AppointmentEmails.NewAppointmentAlert(summary, recipient), cancellationToken);
        }

        return sent.Succeeded;
    }

    private async Task<AppointmentSummary?> DescribeAsync(Appointment appointment, CancellationToken cancellationToken) =>
        await catalogStore.LoadAsync(cancellationToken) is { } loaded ? Describe(appointment, loaded) : null;

    private static AppointmentSummary? Describe(Appointment appointment, LoadedCatalog loaded)
    {
        if (loaded.Catalog.Branches.SingleOrDefault(branch => branch.Id == appointment.BranchId) is not { } branch
            || loaded.Catalog.FindStaff(appointment.StaffId) is not { } member
            || appointment.Services.FirstOrDefault() is not { } line)
        {
            return null;
        }

        var zone = LocalTimes.Zone(loaded.TimeZone);
        var address = string.Join(", ", new[] { branch.AddressLine, branch.City, branch.Province }.Where(part => !string.IsNullOrWhiteSpace(part)));
        return new AppointmentSummary(
            appointment.Id,
            appointment.Status,
            loaded.BusinessName,
            branch.Name,
            branch.Slug,
            address.Length > 0 ? address : null,
            branch.Phone,
            branch.Email,
            member.Name,
            line.ServiceName,
            line.DurationMinutes,
            line.Price is { } price ? AppointmentText.Price(price, loaded.Currency) : null,
            LocalTimes.ToLocal(zone, appointment.StartUtc),
            LocalTimes.ToLocal(zone, appointment.EndUtc),
            appointment.CustomerName,
            appointment.CustomerEmail,
            appointment.CustomerMobile,
            appointment.Notes);
    }
}
