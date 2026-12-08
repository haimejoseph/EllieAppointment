using System.Reflection;
using NetArchTest.Rules;

namespace EllieAppointment.Architecture.Tests;

/// <summary>
/// Every email goes through the outbox (<c>IEmailOutbox</c>), so it is retried instead of lost and codes go first.
/// Only the outbox's own worker hands emails to the provider.
/// </summary>
public sealed class EmailSendingTests
{
    private static readonly string[] _allowedUsers =
    [
        "EllieAppointment.Application.Email.IEmailSender",
        "EllieAppointment.Application.Email.OutboxDispatcher",
        "EllieAppointment.Infrastructure.Email.ResendEmailSender",
        "EllieAppointment.Infrastructure.Email.FileEmailSender",
        "EllieAppointment.Infrastructure.Email.EmailServiceCollectionExtensions",
    ];

    [Fact]
    public void Only_the_outbox_sends_through_the_provider()
    {
        var users = Types.InAssemblies(Solution.Projects.Select(Assembly.Load))
            .That()
            .HaveDependencyOn("EllieAppointment.Application.Email.IEmailSender")
            .GetTypes()
            .Select(type => OutermostType(type).FullName!)
            .Distinct()
            .ToList();

        users.Should().Contain("EllieAppointment.Application.Email.OutboxDispatcher", "the dependency scan must find the known users");
        users.Should().BeSubsetOf(_allowedUsers, "queue emails with IEmailOutbox instead");
    }

    private static Type OutermostType(Type type) => type.DeclaringType is { } declaring ? OutermostType(declaring) : type;
}
