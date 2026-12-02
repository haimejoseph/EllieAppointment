using EllieAppointment.Domain.Branches;

namespace EllieAppointment.Domain.Tests;

public sealed class ClientOwnedEntityTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 0, 30, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_entity_has_no_client_until_assigned()
    {
        var branch = new Branch("Main", "main", _now);

        branch.ClientId.Should().BeEmpty();
    }

    [Fact]
    public void Assigning_the_same_client_again_is_allowed()
    {
        var clientId = Guid.CreateVersion7();
        var branch = new Branch("Main", "main", _now);

        branch.AssignToClient(clientId);
        branch.AssignToClient(clientId);

        branch.ClientId.Should().Be(clientId);
    }

    [Fact]
    public void An_entity_cannot_move_to_another_client()
    {
        var branch = new Branch("Main", "main", _now);
        branch.AssignToClient(Guid.CreateVersion7());

        var act = () => branch.AssignToClient(Guid.CreateVersion7());

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void An_empty_client_ID_is_rejected()
    {
        var branch = new Branch("Main", "main", _now);

        var act = () => branch.AssignToClient(Guid.Empty);

        act.Should().Throw<ArgumentException>();
    }
}
