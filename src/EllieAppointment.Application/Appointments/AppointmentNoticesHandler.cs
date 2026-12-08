using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.Email;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Email;

namespace EllieAppointment.Application.Appointments;

/// <param name="Reminders">Reminders queued.</param>
/// <param name="ExpiryNotices">"Request not completed" notices queued.</param>
public sealed record NoticesSent(int Reminders, int ExpiryNotices);

/// <summary>
/// One client's automatic customer emails, run by the background upkeep as that client:
/// <list type="bullet">
/// <item>Reminders before the appointment, with a private link to change or cancel it. A suspended client's site is
/// closed, so its reminders have no link; a cancelled client sends none.</item>
/// <item>A notice when a request's hold ran out without the code, with a link to choose a time again. Only for
/// active clients.</item>
/// </list>
/// Each is recorded on the appointment before the email is queued, so a restart never sends one twice (at worst, a
/// crash between the two loses one).
/// </summary>
public sealed class AppointmentNoticesHandler(
    IAppointmentStore store,
    ICatalogStore catalogStore,
    IClientSiteLinks siteLinks,
    IEmailOutbox outbox,
    NoticeSettings settings,
    TimeProvider timeProvider)
{
    public async Task<NoticesSent> SendDueAsync(ClientStatus clientStatus, CancellationToken cancellationToken)
    {
        if (clientStatus == ClientStatus.Cancelled || await catalogStore.LoadAsync(cancellationToken) is not { } loaded)
        {
            return new NoticesSent(0, 0);
        }

        var site = await siteLinks.SiteUrlAsync(cancellationToken);
        var isActive = clientStatus == ClientStatus.Active;
        var reminders = await SendRemindersAsync(loaded, isActive ? site : null, cancellationToken);
        var notices = isActive ? await SendExpiryNoticesAsync(loaded, site, cancellationToken) : 0;
        return new NoticesSent(reminders, notices);
    }

    /// <param name="loaded">The client's catalog.</param>
    /// <param name="site">The site for the private link, or null for reminders without one.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    private async Task<int> SendRemindersAsync(LoadedCatalog loaded, Uri? site, CancellationToken cancellationToken)
    {
        var count = 0;
        var lead = settings.ReminderLead;
        foreach (var appointmentId in await store.ListDueRemindersAsync(timeProvider.GetUtcNow(), lead, cancellationToken))
        {
            var token = site is null ? null : Secrets.NewToken();
            var now = timeProvider.GetUtcNow();
            if (!(await store.UpdateAsync(appointmentId, appointment => appointment.Remind(token, lead, now), cancellationToken)).Succeeded
                || await store.FindAsync(appointmentId, cancellationToken) is not { } appointment
                || AppointmentSummaries.Describe(appointment, loaded) is not { } summary)
            {
                continue;
            }

            var link = site is not null && token is not null ? new Uri(site, $"my-appointment/{token}") : null;
            await outbox.QueueAsync(AppointmentEmails.Reminder(summary, link), EmailKind.Reminder, cancellationToken, appointment.StartUtc);
            count++;
        }

        return count;
    }

    private async Task<int> SendExpiryNoticesAsync(LoadedCatalog loaded, Uri? site, CancellationToken cancellationToken)
    {
        var count = 0;
        var now = timeProvider.GetUtcNow();
        foreach (var appointmentId in await store.ListDueExpiryNoticesAsync(now, now - NoticeSettings.ExpiryNoticeWindow, cancellationToken))
        {
            if (!(await store.UpdateAsync(appointmentId, appointment => appointment.RecordExpiryNotice(now), cancellationToken)).Succeeded
                || await store.FindAsync(appointmentId, cancellationToken) is not { } appointment
                || AppointmentSummaries.Describe(appointment, loaded) is not { } summary)
            {
                continue;
            }

            var link = site is null ? null : BookingLink(site, appointment, summary, loaded);
            await outbox.QueueAsync(AppointmentEmails.RequestExpired(summary, link), EmailKind.RequestExpired, cancellationToken, appointment.StartUtc);
            count++;
        }

        return count;
    }

    /// <summary>The same service at the same branch when it can still be booked there, else the home page.</summary>
    private static Uri BookingLink(Uri site, Appointment appointment, AppointmentSummary summary, LoadedCatalog loaded)
    {
        var serviceId = appointment.Services[0].ServiceId;
        return loaded.Catalog.IsBookable(appointment.BranchId, serviceId)
            ? new Uri(site, $"appointment/{Uri.EscapeDataString(summary.BranchSlug)}/{serviceId}")
            : site;
    }
}
