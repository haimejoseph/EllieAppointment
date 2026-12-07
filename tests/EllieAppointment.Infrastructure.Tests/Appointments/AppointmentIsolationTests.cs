using EllieAppointment.Domain.Appointments;
using EllieAppointment.Infrastructure.Tests.Catalog;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Appointments;

/// <summary>
/// Isolation tests for <see cref="Appointment"/>, <see cref="AppointmentService"/>, <see cref="Customer"/>, and
/// <see cref="Inquiry"/>: the query filters, row-level security, the client-carrying foreign keys, and the checks.
/// </summary>
public sealed class AppointmentIsolationTests(PostgresFixture postgres)
{
    private static readonly string[] _tables = ["appointments", "appointment_services", "customers", "inquiries"];

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_sees_only_its_own_appointments_customers_and_inquiries()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await AddEverythingAsync(data, clientA.Id);
        await AddEverythingAsync(data, clientB.Id);

        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await context.Appointments.Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.AppointmentServices.Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.Customers.Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.Inquiries.Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.Appointments.IgnoreQueryFilters().Select(row => row.ClientId).Distinct().ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        foreach (var table in _tables)
        {
            (await DataAccess.QueryAsync<Guid>(context, $"SELECT DISTINCT client_id FROM {table}", _cancellationToken)).Should().Equal([clientA.Id], table);
        }
    }

    [Fact]
    public async Task Without_a_client_nothing_is_visible()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await AddEverythingAsync(data, client.Id);

        await using var context = await data.ForClientAsync(null, _cancellationToken);

        (await context.Appointments.AnyAsync(_cancellationToken)).Should().BeFalse();
        (await context.Customers.AnyAsync(_cancellationToken)).Should().BeFalse();
        foreach (var table in _tables)
        {
            (await DataAccess.QueryAsync<long>(context, $"SELECT count(*) FROM {table}", _cancellationToken)).Should().Equal([0L], table);
        }
    }

    [Fact]
    public async Task Rows_for_another_client_are_rejected_by_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await AddEverythingAsync(data, clientB.Id);
        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        var insert = () => context.Database.ExecuteSqlAsync(
            $"INSERT INTO customers (id, client_id, name, email, normalized_email, mobile, created_utc) VALUES ({Guid.CreateVersion7()}, {clientB.Id}, 'Eve', 'eve@example.com', 'eve@example.com', '09171234567', {DataAccess.Now})",
            _cancellationToken);

        (await insert.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
        (await context.Database.ExecuteSqlAsync($"UPDATE appointments SET status = 'Cancelled' WHERE client_id = {clientB.Id}", _cancellationToken)).Should().Be(0);
        (await context.Database.ExecuteSqlAsync($"DELETE FROM inquiries WHERE client_id = {clientB.Id}", _cancellationToken)).Should().Be(0);
        (await context.Database.ExecuteSqlAsync($"DELETE FROM customers WHERE client_id = {clientB.Id}", _cancellationToken)).Should().Be(0);
    }

    [Fact]
    public async Task A_row_pointing_at_another_clients_data_is_refused_even_by_the_system_role()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        var a = await CatalogIsolationTests.AddCatalogAsync(data, clientA.Id);
        var b = await CatalogIsolationTests.AddCatalogAsync(data, clientB.Id);
        var (appointmentA, _) = await AppointmentTestData.AddConfirmedAsync(data, clientA.Id, a);
        var (appointmentB, _) = await AppointmentTestData.AddConfirmedAsync(data, clientB.Id, b);
        var start = AppointmentTestData.Start.AddDays(1);
        var end = start.AddHours(1);

        // Each row belongs to client A but points at something of client B.
        FormattableString[] crossRows =
        [
            $"INSERT INTO appointments (id, client_id, branch_id, staff_id, status, start_utc, end_utc, blocked_start_utc, blocked_end_utc, customer_name, customer_email, customer_mobile, code_attempts, codes_sent, created_utc, status_changed_utc) VALUES ({Guid.CreateVersion7()}, {clientA.Id}, {a.BranchId}, {b.StaffId}, 'Confirmed', {start}, {end}, {start}, {end}, 'X', 'x@example.com', '09171234567', 0, 0, {start}, {start})",
            $"INSERT INTO appointments (id, client_id, branch_id, staff_id, status, start_utc, end_utc, blocked_start_utc, blocked_end_utc, customer_name, customer_email, customer_mobile, code_attempts, codes_sent, created_utc, status_changed_utc) VALUES ({Guid.CreateVersion7()}, {clientA.Id}, {b.BranchId}, {a.StaffId}, 'Confirmed', {start}, {end}, {start}, {end}, 'X', 'x@example.com', '09171234567', 0, 0, {start}, {start})",
            $"INSERT INTO appointments (id, client_id, branch_id, staff_id, customer_id, status, start_utc, end_utc, blocked_start_utc, blocked_end_utc, customer_name, customer_email, customer_mobile, code_attempts, codes_sent, created_utc, status_changed_utc) VALUES ({Guid.CreateVersion7()}, {clientA.Id}, {a.BranchId}, {a.StaffId}, {appointmentB.CustomerId ?? Guid.Empty}, 'Confirmed', {start}, {end}, {start}, {end}, 'X', 'x@example.com', '09171234567', 0, 0, {start}, {start})",
            $"INSERT INTO appointment_services (id, client_id, appointment_id, service_id, service_name, duration_minutes, buffer_before_minutes, buffer_after_minutes) VALUES ({Guid.CreateVersion7()}, {clientA.Id}, {appointmentA.Id}, {b.ServiceId}, 'X', 45, 0, 0)",
            $"INSERT INTO appointment_services (id, client_id, appointment_id, service_id, service_name, duration_minutes, buffer_before_minutes, buffer_after_minutes) VALUES ({Guid.CreateVersion7()}, {clientA.Id}, {appointmentB.Id}, {a.ServiceId}, 'X', 45, 0, 0)",
            $"INSERT INTO inquiries (id, client_id, branch_id, kind, name, email, created_utc) VALUES ({Guid.CreateVersion7()}, {clientA.Id}, {b.BranchId}, 'ContactMessage', 'X', 'x@example.com', {start})",
            $"INSERT INTO inquiries (id, client_id, branch_id, kind, name, email, service_id, created_utc) VALUES ({Guid.CreateVersion7()}, {clientA.Id}, {a.BranchId}, 'AppointmentRequest', 'X', 'x@example.com', {b.ServiceId}, {start})",
        ];

        appointmentB.CustomerId.Should().NotBeNull();
        foreach (var sql in crossRows)
        {
            await using var system = await data.SystemAsync(_cancellationToken);
            var insert = () => system.Database.ExecuteSqlAsync(sql, _cancellationToken);
            (await insert.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation, sql.Format);
        }
    }

    [Fact]
    public async Task Impossible_values_are_refused_by_the_database()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, client.Id);
        var hold = await AppointmentTestData.AddHoldAsync(data, client.Id, saved);

        FormattableString[] badChanges =
        [
            $"UPDATE appointments SET status = 'Booked' WHERE id = {hold.Id}",
            $"UPDATE appointments SET end_utc = start_utc WHERE id = {hold.Id}",
            $"UPDATE appointments SET blocked_end_utc = end_utc - interval '1 minute' WHERE id = {hold.Id}",
            $"UPDATE appointment_services SET duration_minutes = 0 WHERE appointment_id = {hold.Id}",
            $"INSERT INTO inquiries (id, client_id, branch_id, kind, name, email, created_utc) VALUES ({Guid.CreateVersion7()}, {client.Id}, {saved.BranchId}, 'Spam', 'X', 'x@example.com', {DataAccess.Now})",
        ];

        foreach (var sql in badChanges)
        {
            await using var system = await data.SystemAsync(_cancellationToken);
            var change = () => system.Database.ExecuteSqlAsync(sql, _cancellationToken);
            (await change.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.CheckViolation, sql.Format);
        }
    }

    /// <summary>A confirmed appointment (with its service line and customer) and a contact message.</summary>
    private static async Task AddEverythingAsync(DataAccess data, Guid clientId)
    {
        var saved = await CatalogIsolationTests.AddCatalogAsync(data, clientId);
        await AppointmentTestData.AddConfirmedAsync(data, clientId, saved);
        await data.ForClient<Application.Appointments.IAppointmentStore>(clientId).AddInquiryAsync(
            Inquiry.ForMessage(saved.BranchId, "Ana", "ana@example.com", null, "Are you open on Sundays?", DataAccess.Now),
            TestContext.Current.CancellationToken);
    }
}
