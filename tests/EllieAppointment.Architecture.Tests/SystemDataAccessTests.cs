using System.Reflection;
using NetArchTest.Rules;

namespace EllieAppointment.Architecture.Tests;

/// <summary>
/// System data access sees every client, so its users are listed here on purpose. Adding a class to the list is a
/// decision to review: is there really no current client for that work?
/// </summary>
public sealed class SystemDataAccessTests
{
    private const string SystemAccessNamespace = "EllieAppointment.Infrastructure.Persistence";

    private static readonly string[] _systemAccessTypes =
    [
        $"{SystemAccessNamespace}.SystemDbContext",
        $"{SystemAccessNamespace}.ISystemDbContextFactory",
    ];

    private static readonly string[] _allowedUsers =
    [
        $"{SystemAccessNamespace}.SystemDbContext",
        $"{SystemAccessNamespace}.SystemDbContextFactory",
        $"{SystemAccessNamespace}.ISystemDbContextFactory",
        "EllieAppointment.Infrastructure.InfrastructureServiceCollectionExtensions",

        // Finds the client for a request host, before any client is known.
        "EllieAppointment.Infrastructure.Hosting.ClientHostLookup",

        // Creates demo clients in Development.
        $"{SystemAccessNamespace}.DemoDataSeeder",

        // Identity's user store: sign-in runs before the request has a client, and emails are unique across clients.
        "EllieAppointment.Infrastructure.Accounts.AccountStoreExtensions",

        // Reads a user's client status at sign-in and on every session check.
        "EllieAppointment.Infrastructure.Accounts.ClientAccessChecker",

        // Names the business in a re-sent invite; the account itself comes through Identity.
        "EllieAppointment.Infrastructure.Accounts.AdminAccountService",

        // The super-admin's client management, across all clients.
        "EllieAppointment.Infrastructure.SuperAdmin.ClientAdministrationStore",
        "EllieAppointment.Infrastructure.SuperAdmin.PaymentStore",
        "EllieAppointment.Infrastructure.SuperAdmin.ClientDataExportStore",

        // The super-admin's erasure of a cancelled client's data, after the kept period.
        "EllieAppointment.Infrastructure.SuperAdmin.ClientErasureStore",

        // The background purge of old unfinished requests, which runs for every client.
        "EllieAppointment.Infrastructure.Appointments.RetentionStore",

        // The background upkeep: expiring holds, completing past appointments, finding clients with reminders due.
        "EllieAppointment.Infrastructure.Appointments.AppointmentUpkeepStore",

        // The email outbox: one queue for every client, holding codes and links the app role must not read.
        "EllieAppointment.Infrastructure.Email.OutboxStore",

        // Writes and reads the audit log, which spans all clients.
        "EllieAppointment.Infrastructure.Audit.AuditLog",
    ];

    [Fact]
    public void Only_listed_classes_use_system_data_access()
    {
        var users = Types.InAssemblies(Solution.Projects.Select(Assembly.Load))
            .That()
            .HaveDependencyOnAny(_systemAccessTypes)
            .GetTypes()
            .Select(type => OutermostType(type).FullName!)
            .Distinct()
            .ToList();

        users.Should().Contain($"{SystemAccessNamespace}.SystemDbContextFactory", "the dependency scan must find the known users");
        users.Should().BeSubsetOf(_allowedUsers);
    }

    // Lambdas and async methods compile to nested types; they belong to the class that declares them.
    private static Type OutermostType(Type type) => type.DeclaringType is { } declaring ? OutermostType(declaring) : type;
}
