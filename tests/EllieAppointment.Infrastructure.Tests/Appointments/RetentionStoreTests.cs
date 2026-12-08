using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Infrastructure.Appointments;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Infrastructure.Tests.Appointments;

/// <summary>The retention purge on the real database: only old unfinished requests and inquiries go, of every client.</summary>
public sealed class RetentionStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Old_unfinished_requests_and_inquiries_are_deleted_and_history_is_kept()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var other = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var old = DateTimeOffset.UtcNow.AddMonths(-13);

        var oldHold = await AppointmentTestData.AddHoldAsync(data, client.Id, saved);
        var oldExpired = await AppointmentTestData.AddHoldAsync(data, client.Id, saved, AppointmentTestData.Start.AddHours(2));
        var (oldCancelled, _) = await AppointmentTestData.AddConfirmedAsync(data, client.Id, saved, AppointmentTestData.Start.AddHours(4));
        var recentHold = await AppointmentTestData.AddHoldAsync(data, client.Id, saved, AppointmentTestData.Start.AddHours(6));
        await using (var system = await data.SystemAsync(_cancellationToken))
        {
            await system.Database.ExecuteSqlAsync($"UPDATE appointments SET created_utc = {old} WHERE id IN ({oldHold.Id}, {oldExpired.Id}, {oldCancelled.Id})", _cancellationToken);
            await system.Database.ExecuteSqlAsync($"UPDATE appointments SET status = 'Expired' WHERE id = {oldExpired.Id}", _cancellationToken);
            await system.Database.ExecuteSqlAsync($"UPDATE appointments SET status = 'Cancelled', cancelled_by = 'Business' WHERE id = {oldCancelled.Id}", _cancellationToken);
            system.Inquiries.AddRange(
                Message(client.Id, saved.BranchId, "Old", old),
                Message(client.Id, saved.BranchId, "Recent", DateTimeOffset.UtcNow),
                Message(other.Id, await OtherBranchAsync(system, other.Id), "Other old", old));
            await system.SaveChangesAsync(_cancellationToken);
        }

        var purged = await new RetentionStore(data.SystemFactory).PurgeUnfinishedAsync(DateTimeOffset.UtcNow.AddMonths(-12), _cancellationToken);

        purged.Should().Be(new PurgedRequests(2, 2));
        await using var check = await data.SystemAsync(_cancellationToken);
        (await check.Appointments.Where(appointment => appointment.ClientId == client.Id).Select(appointment => appointment.Id).ToListAsync(_cancellationToken))
            .Should().BeEquivalentTo([oldCancelled.Id, recentHold.Id]);
        (await check.Inquiries.Where(inquiry => inquiry.ClientId == client.Id || inquiry.ClientId == other.Id).Select(inquiry => inquiry.Name).ToListAsync(_cancellationToken))
            .Should().Equal("Recent");
        (await check.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM appointment_services WHERE appointment_id = {oldHold.Id}").SingleAsync(_cancellationToken))
            .Should().Be(0, "the service lines go with the appointment");
    }

    private static Inquiry Message(Guid clientId, Guid branchId, string name, DateTimeOffset createdUtc)
    {
        var inquiry = Inquiry.ForMessage(branchId, name, "person@example.com", null, "Hello", createdUtc);
        inquiry.AssignToClient(clientId);
        return inquiry;
    }

    private static Task<Guid> OtherBranchAsync(SystemDbContext system, Guid clientId) =>
        system.Branches.Where(branch => branch.ClientId == clientId).Select(branch => branch.Id).FirstAsync(TestContext.Current.CancellationToken);
}
