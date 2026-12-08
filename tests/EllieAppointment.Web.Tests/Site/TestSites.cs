using System.Text.RegularExpressions;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Tests.Clients;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Site;

/// <param name="Test">The client, its hostname, and its main branch.</param>
/// <param name="ServiceId">A 60-minute haircut, offered at the main branch.</param>
/// <param name="AnaId">Performs the haircut.</param>
/// <param name="BenId">Performs the haircut.</param>
/// <param name="CarlId">At the main branch, but does not perform the haircut.</param>
internal sealed record TestSite(TestClient Test, Guid ServiceId, Guid AnaId, Guid BenId, Guid CarlId)
{
    public string Hostname => Test.Hostname;
}

/// <summary>Clients whose public site takes appointments: the main branch is open all day, every day.</summary>
internal static partial class TestSites
{
    public static async Task<TestSite> CreateAsync(WebAppFactory app, string name, CancellationToken cancellationToken)
    {
        var test = await TestClients.CreateAsync(app, name, verified: true, cancellationToken);
        Guid serviceId = default, anaId = default, benId = default, carlId = default;
        await ChangeAsync<ICatalogStore>(app, test.Client.Id, store => store.UpdateAsync(catalog =>
        {
            var now = DateTimeOffset.UtcNow;
            var service = catalog.AddService("Haircut", 60, now).Value!;
            service.SetPrice(350m);
            serviceId = service.Id;
            catalog.OfferAt(serviceId, [test.MainBranchId], now);
            anaId = AddStaff(catalog, test.MainBranchId, "Ana Santos", [serviceId], now);
            benId = AddStaff(catalog, test.MainBranchId, "Ben Cruz", [serviceId], now);
            carlId = AddStaff(catalog, test.MainBranchId, "Carl Reyes", [], now);
            return Result.Success;
        }, cancellationToken));
        await OpenAllDayAsync(app, test.Client.Id, test.MainBranchId, cancellationToken);

        return new TestSite(test, serviceId, anaId, benId, carlId);
    }

    /// <returns>The new branch, open all day and offering the haircut, with one staff member who performs it.</returns>
    public static async Task<Guid> AddBranchAsync(WebAppFactory app, TestSite site, string name, string slug, CancellationToken cancellationToken)
    {
        var branch = new Branch(name, slug, DateTimeOffset.UtcNow);
        branch.AssignToClient(site.Test.Client.Id);
        await using (var context = await app.Services.GetRequiredService<ISystemDbContextFactory>().CreateDbContextAsync(cancellationToken))
        {
            context.Branches.Add(branch);
            await context.SaveChangesAsync(cancellationToken);
        }

        await ChangeAsync<ICatalogStore>(app, site.Test.Client.Id, store => store.UpdateAsync(catalog =>
        {
            var now = DateTimeOffset.UtcNow;
            catalog.OfferAt(site.ServiceId, [site.Test.MainBranchId, branch.Id], now);
            AddStaff(catalog, branch.Id, "Dina Lopez", [site.ServiceId], now);
            return Result.Success;
        }, cancellationToken));
        await OpenAllDayAsync(app, site.Test.Client.Id, branch.Id, cancellationToken);
        return branch.Id;
    }

    /// <summary>Adds a confirmed appointment for the haircut, as the business would.</summary>
    public static async Task<Guid> BookAsync(WebAppFactory app, TestSite site, Guid staffId, DateTimeOffset start, string customerName, CancellationToken cancellationToken, Guid? branchId = null)
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(site.Test.Client.Id), SignedIn.Anonymous);
        var loaded = (await scope.ServiceProvider.GetRequiredService<ICatalogStore>().LoadAsync(cancellationToken))!;
        var contact = new ContactDetails(customerName, $"{Guid.NewGuid():N}@example.com", "0917 123 4567", null);
        var appointment = Appointment.Book(branchId ?? site.Test.MainBranchId, staffId, loaded.Catalog.FindService(site.ServiceId)!, start, contact, Secrets.NewToken(), DateTimeOffset.UtcNow);
        (await scope.ServiceProvider.GetRequiredService<IAppointmentStore>().AddBookedAsync(appointment, cancellationToken)).Should().Be(HoldOutcome.Held);
        return appointment.Id;
    }

    /// <summary>The site's path of the times page for a month that always has free times: next month.</summary>
    public static string TimesPath(TestSite site, Guid? staffId, string branchSlug = "main")
    {
        var nextMonth = DateTimeOffset.UtcNow.AddMonths(1);
        return $"/appointment/{branchSlug}/{site.ServiceId}/{(staffId is { } id ? id.ToString() : "any")}?month={nextMonth:yyyy-MM}";
    }

    /// <summary>The links of a times page to the details form, in order: one per free start time.</summary>
    public static IReadOnlyList<string> DetailsLinks(string timesPage) =>
        DetailsLink().Matches(timesPage).Select(match => System.Net.WebUtility.HtmlDecode(match.Groups[1].Value)).ToList();

    /// <summary>The 6-digit code from the subject of the newest code email to <paramref name="email"/>.</summary>
    public static string CodeFor(FakeEmailSender emails, string email) =>
        CodeSubject().Match(emails.To(email).Last(message => CodeSubject().IsMatch(message.Subject)).Subject).Groups[1].Value;

    public static Dictionary<string, string> Details(string email, string name = "Juan dela Cruz") => new()
    {
        ["Input.Name"] = name,
        ["Input.Email"] = email,
        ["Input.Mobile"] = "0917 123 4567",
        ["Input.Notes"] = "First visit",
        ["Input.AcceptPrivacy"] = "true",
    };

    private static Guid AddStaff(ServiceCatalog catalog, Guid branchId, string name, Guid[] serviceIds, DateTimeOffset now)
    {
        var member = catalog.AddStaff(branchId, name, now).Value!;
        catalog.SetStaffServices(member.Id, serviceIds, now);
        return member.Id;
    }

    private static Task OpenAllDayAsync(WebAppFactory app, Guid clientId, Guid branchId, CancellationToken cancellationToken) =>
        ChangeAsync<IScheduleStore>(app, clientId, store => store.UpdateAsync(schedule => schedule.SetOpeningHours(
            branchId,
            WeeklyHours.From(Enum.GetValues<DayOfWeek>().Select(day => new WeeklyRange(day, TimeOfDayRange.Parse("08:00", "20:00")))),
            DateTimeOffset.UtcNow), cancellationToken));

    private static async Task ChangeAsync<TStore>(WebAppFactory app, Guid clientId, Func<TStore, Task<Result>> change)
        where TStore : notnull
    {
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ClientContext>().Initialize(HostResolution.ForClient(clientId), SignedIn.Anonymous);
        var result = await change(scope.ServiceProvider.GetRequiredService<TStore>());
        result.Succeeded.Should().BeTrue(result.Error);
    }

    [GeneratedRegex("href=\"(/appointment/[^\"]+/details\\?time=[^\"]+)\"")]
    private static partial Regex DetailsLink();

    [GeneratedRegex(@"^(\d{6}) is your code")]
    private static partial Regex CodeSubject();
}
