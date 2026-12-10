using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;

namespace EllieAppointment.Web.Tests.Site;

/// <summary>
/// The public times page, the busiest page that runs the slot engine, under many requests at once: each loads the
/// schedule and the month's appointments from the database. The limits are loose; the times go to the test output.
/// </summary>
public sealed class TimesPageLoadTests(WebAppFactory app)
{
    private const int Requests = 200;
    private const int AtOnce = 25;

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_hundred_month_pages_25_at_a_time_all_answer_quickly()
    {
        var site = await TestSites.CreateAsync(app, "Busy Salon", _cancellationToken);
        var nextMonth = DateTimeOffset.UtcNow.AddMonths(1);
        var firstDay = new DateTimeOffset(nextMonth.Year, nextMonth.Month, 1, 0, 0, 0, TimeSpan.Zero);
        for (var day = 0; day < 20; day++)
        {
            foreach (var hour in new[] { 1, 4, 7 })
            {
                await TestSites.BookAsync(app, site, site.AnaId, firstDay.AddDays(day).AddHours(hour), "Customer", _cancellationToken);
                await TestSites.BookAsync(app, site, site.BenId, firstDay.AddDays(day).AddHours(hour + 1), "Customer", _cancellationToken);
            }
        }

        using var client = app.CreateClientFor(site.Hostname);
        var path = TestSites.TimesPath(site, staffId: null);
        (await client.GetAsync(path, _cancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        var times = new ConcurrentBag<double>();
        var failures = new ConcurrentBag<HttpStatusCode>();

        var total = Stopwatch.StartNew();
        await Parallel.ForAsync(0, Requests, new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = _cancellationToken }, async (_, cancellationToken) =>
        {
            var timer = Stopwatch.StartNew();
            using var response = await client.GetAsync(path, cancellationToken);
            var page = await response.Content.ReadAsStringAsync(cancellationToken);
            times.Add(timer.Elapsed.TotalMilliseconds);
            if (response.StatusCode != HttpStatusCode.OK || TestSites.DetailsLinks(page).Count == 0)
            {
                failures.Add(response.StatusCode);
            }
        });
        total.Stop();

        var sorted = times.Order().ToList();
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{Requests} times pages, {AtOnce} at a time: {total.ElapsedMilliseconds} ms in all, "
            + $"median {sorted[sorted.Count / 2]:0} ms, 95th percentile {sorted[(int)(sorted.Count * 0.95)]:0} ms, slowest {sorted[^1]:0} ms");
        failures.Should().BeEmpty();
        total.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60));
    }
}
