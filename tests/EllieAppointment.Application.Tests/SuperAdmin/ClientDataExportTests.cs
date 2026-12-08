using System.IO.Compression;
using System.Text;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain.Appointments;

namespace EllieAppointment.Application.Tests.SuperAdmin;

public sealed class ClientDataExportTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 7, 2, 0, 0, TimeSpan.Zero);
    private readonly FakeAuditLog _audit = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_zip_has_the_branches_customers_and_appointments_with_times_on_the_clients_clock()
    {
        var clientId = Guid.NewGuid();
        var data = new ClientExportData(
            "Bella Salon",
            "bella",
            "Asia/Manila",
            "PHP",
            [new BranchExportRow("Makati", "makati", "1 Ayala Ave", "Makati", null, null, null, null, true, _now)],
            [new CustomerExportRow("=Juan", "juan@example.com", "0917 123 4567", _now)],
            [new AppointmentExportRow(_now, _now.AddHours(1), AppointmentStatus.Cancelled, CancelledBy.Customer, "Makati", "Haircut", 350m, "Ana", "=Juan", "juan@example.com", "0917 123 4567", null, _now, FollowUp.None)]);

        var file = (await Export(data).BuildAsync(clientId, _cancellationToken))!;

        file.FileName.Should().Be("bella-data-2026-12-07.zip");
        using var zip = new ZipArchive(new MemoryStream(file.Content), ZipArchiveMode.Read);
        zip.Entries.Select(entry => entry.FullName).Should().Equal("branches.csv", "customers.csv", "appointments.csv");
        Lines(zip, "branches.csv")[1].Should().Be("Makati,makati,1 Ayala Ave,Makati,,,,,Yes,2026-12-07 02:00:00Z");
        Lines(zip, "customers.csv")[1].Should().StartWith("'=Juan,juan@example.com");
        var appointments = Lines(zip, "appointments.csv");
        appointments[0].Should().StartWith("Start (Asia/Manila),End (Asia/Manila),Status,Branch,Service,Price (PHP)");
        appointments[1].Should().StartWith("2026-12-07 10:00,2026-12-07 11:00,Cancelled by the customer,Makati,Haircut,350.00,Ana,'=Juan");
        _audit.Entries.Should().ContainSingle().Which.Should().Be((clientId, AuditActions.ClientDataExported, "Exported the client's data: 1 branches, 1 customers, 1 appointments.", clientId));
    }

    [Fact]
    public async Task An_unknown_client_has_no_export()
    {
        (await Export(null).BuildAsync(Guid.NewGuid(), _cancellationToken)).Should().BeNull();
        _audit.Entries.Should().BeEmpty();
    }

    private ClientDataExport Export(ClientExportData? data) => new(new FixedStore(data), _audit, new FixedTimeProvider(_now));

    private static string[] Lines(ZipArchive zip, string name)
    {
        using var reader = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    private sealed class FixedStore(ClientExportData? data) : IClientDataExportStore
    {
        public Task<ClientExportData?> LoadAsync(Guid clientId, CancellationToken cancellationToken) => Task.FromResult(data);
    }
}
