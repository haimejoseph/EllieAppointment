using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Background;
using EllieAppointment.Web.Tests.Accounts;
using EllieAppointment.Web.Tests.Site;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EllieAppointment.Web.Tests.Background;

/// <summary>
/// The background job's run for one client, as the whole app wires it: a scope working as that client, its data
/// through the client's own access, and the reminder through the outbox. (The cross-client part has its own tests
/// on a database of its own; here it would touch other tests' clients.)
/// </summary>
public sealed class AppointmentUpkeepJobTests(WebAppFactory app)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_gets_its_reminders_with_a_link_that_opens_the_appointment()
    {
        var site = await TestSites.CreateAsync(app, "Bella Salon", _cancellationToken);
        var email = await BookedLongAgoAsync(site);

        await Job().SendNoticesAsync(new ClientWithNotices(site.Test.Client.Id, ClientStatus.Active), _cancellationToken);

        var reminder = app.Emails.To(email).Should().ContainSingle().Subject;
        reminder.Subject.Should().StartWith("Reminder: Haircut on");
        reminder.TextBody.Should().Contain("At Main");
        using var browser = new AdminBrowser(app, site.Hostname);
        (await browser.GetPageAsync(app.Emails.LastLinkTo(email))).Should().Contain("Your appointment").And.Contain("Haircut").And.Contain("Confirmed");

        await Job().SendNoticesAsync(new ClientWithNotices(site.Test.Client.Id, ClientStatus.Active), _cancellationToken);
        app.Emails.To(email).Should().ContainSingle("a second run sends no second reminder");
    }

    [Fact]
    public async Task A_suspended_client_reminds_without_a_link()
    {
        var site = await TestSites.CreateAsync(app, "Closed Salon", _cancellationToken);
        var email = await BookedLongAgoAsync(site);

        await Job().SendNoticesAsync(new ClientWithNotices(site.Test.Client.Id, ClientStatus.Suspended), _cancellationToken);

        app.Emails.To(email).Should().ContainSingle().Which.TextBody.Should().NotContain("http").And.Contain("If you cannot come");
    }

    private AppointmentUpkeepJob Job() => app.Services.GetServices<IHostedService>().OfType<AppointmentUpkeepJob>().Single();

    /// <summary>An appointment 20 hours ahead that was booked days ago, so its reminder is due.</summary>
    /// <returns>The customer's email address.</returns>
    private async Task<string> BookedLongAgoAsync(TestSite site)
    {
        var appointmentId = await TestSites.BookAsync(app, site, site.AnaId, DateTimeOffset.UtcNow.AddHours(20), "Juan dela Cruz", _cancellationToken);
        await using var system = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(_cancellationToken);
        var bookedAt = DateTimeOffset.UtcNow.AddDays(-3);
        await system.Database.ExecuteSqlAsync($"UPDATE appointments SET status_changed_utc = {bookedAt} WHERE id = {appointmentId}", _cancellationToken);
        return await system.Appointments.Where(appointment => appointment.Id == appointmentId).Select(appointment => appointment.CustomerEmail).SingleAsync(_cancellationToken);
    }
}
