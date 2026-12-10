using System.Text.RegularExpressions;
using EllieAppointment.Domain.Appointments;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Persistence;

/// <summary>
/// The busiest and growing queries can use their indexes: the SQL EF Core writes is explained with sequential scans
/// off, which shows whether an index matches it (on a small test database the planner would otherwise scan anyway).
/// </summary>
public sealed partial class IndexUseTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Counting_a_customers_recent_requests_uses_the_email_index()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);
        var normalized = Customer.NormalizeEmail("Ana@Example.com");
        var since = DateTimeOffset.UtcNow.AddHours(-1);

        // The same filter as AppointmentStore.CountRequestsAsync.
        var query = context.Appointments.Where(appointment => appointment.CreatedUtc >= since && appointment.CustomerEmail.ToLower() == normalized);

        (await PlanAsync(context, query.ToQueryString())).Should().Contain("ix_appointments_client_id_email_created");
    }

    [Fact]
    public async Task The_background_jobs_searches_use_their_indexes()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        await using var system = await data.SystemAsync(_cancellationToken);
        var now = DateTimeOffset.UtcNow;

        // AppointmentUpkeepStore.ExpireHoldsAsync, CompletePastAsync, and RetentionStore.
        var holds = system.Appointments.Where(appointment => appointment.Status == AppointmentStatus.Unverified && appointment.HoldExpiresUtc <= now);
        var past = system.Appointments.Where(appointment => appointment.Status == AppointmentStatus.Confirmed && appointment.EndUtc <= now);
        var unfinished = system.Appointments.Where(appointment =>
            (appointment.Status == AppointmentStatus.Unverified || appointment.Status == AppointmentStatus.Expired) && appointment.CreatedUtc < now);
        var inquiries = system.Inquiries.Where(inquiry => inquiry.CreatedUtc < now);

        (await PlanAsync(system, holds.ToQueryString())).Should().Contain("ix_appointments_hold_running");
        (await PlanAsync(system, past.ToQueryString())).Should().Contain("ix_appointments_to_complete");
        (await PlanAsync(system, unfinished.ToQueryString())).Should().Contain("ix_appointments_unfinished_created");
        (await PlanAsync(system, inquiries.ToQueryString())).Should().Contain("ix_inquiries_created_utc");
    }

    [Fact]
    public async Task Follow_ups_by_date_received_use_an_index()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);
        var branchId = Guid.CreateVersion7();
        var from = DateTimeOffset.UtcNow.AddDays(-7);

        var query = context.Appointments.Where(appointment => appointment.BranchId == branchId && appointment.CreatedUtc >= from);

        // On an empty table the planner may pick another index that also fits; it must not scan the table.
        (await PlanAsync(context, query.ToQueryString())).Should().NotContain("Seq Scan");
    }

    /// <summary>
    /// The plan of EF Core's SQL with its parameters written in as literals (EXPLAIN takes no parameters), on the
    /// context's own connection so row-level security applies as in the app.
    /// </summary>
    private async Task<string> PlanAsync(DbContext context, string queryString)
    {
        var lines = queryString.Split('\n');
        var parameters = lines.Select(line => ParameterLine().Match(line.TrimEnd('\r'))).Where(match => match.Success)
            .Select(match => (Name: match.Groups["name"].Value, Literal: match.Groups["value"].Value == "NULL" ? "NULL" : $"'{match.Groups["value"].Value}'"))
            .OrderByDescending(parameter => parameter.Name.Length);
        var sql = string.Join('\n', lines.Where(line => !line.StartsWith("--", StringComparison.Ordinal)));
        foreach (var (name, literal) in parameters)
        {
            sql = sql.Replace(name, literal, StringComparison.Ordinal);
        }

        await context.Database.OpenConnectionAsync(_cancellationToken);
        try
        {
            var connection = context.Database.GetDbConnection();
            await using (var off = connection.CreateCommand())
            {
                off.CommandText = "SET enable_seqscan = off";
                await off.ExecuteNonQueryAsync(_cancellationToken);
            }

            await using var explain = connection.CreateCommand();
            explain.CommandText = $"EXPLAIN {sql}";
            await using var reader = await explain.ExecuteReaderAsync(_cancellationToken);
            var plan = new List<string>();
            while (await reader.ReadAsync(_cancellationToken))
            {
                plan.Add(reader.GetString(0));
            }

            await reader.DisposeAsync();
            await using var reset = connection.CreateCommand();
            reset.CommandText = "RESET enable_seqscan";
            await reset.ExecuteNonQueryAsync(_cancellationToken);
            return string.Join('\n', plan);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    [GeneratedRegex(@"^-- (?<name>@\w+)='?(?<value>.*?)'?( \(.*\))?$")]
    private static partial Regex ParameterLine();
}
