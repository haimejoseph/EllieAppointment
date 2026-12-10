using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Domain.Tests.Clients;

/// <summary>A cancelled client's data is kept for 90 days, then the super-admin may erase it, once.</summary>
public sealed class ClientDataErasureTests
{
    private static readonly DateTimeOffset _created = new(2026, 1, 5, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _cancelled = new(2026, 6, 1, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Cancelling_starts_the_period_and_reactivating_clears_it()
    {
        var client = new Client("Bella Salon", "bella", _created);

        client.ChangeStatus(ClientStatus.Cancelled, _cancelled);

        client.CancelledUtc.Should().Be(_cancelled);
        client.DataErasableFromUtc.Should().Be(_cancelled.AddDays(Client.DataKeptAfterCancelledDays));

        client.ChangeStatus(ClientStatus.Active, _cancelled.AddDays(10));
        client.CancelledUtc.Should().BeNull();
        client.DataErasableFromUtc.Should().BeNull();
    }

    [Fact]
    public void The_data_can_be_erased_only_after_the_period()
    {
        var client = new Client("Bella Salon", "bella", _created);
        client.ChangeStatus(ClientStatus.Cancelled, _cancelled);
        var end = _cancelled.AddDays(90);

        client.IsDueForErasure(end.AddSeconds(-1)).Should().BeFalse();
        client.MarkDataErased(end.AddSeconds(-1)).Error.Should().Contain("kept for 90 days").And.Contain("2026-08-30");
        client.IsDueForErasure(end).Should().BeTrue();
        client.MarkDataErased(end).Succeeded.Should().BeTrue();
        client.DataErasedUtc.Should().Be(end);
        client.IsDueForErasure(end).Should().BeFalse("it is erased already");
    }

    [Theory]
    [InlineData(ClientStatus.Active)]
    [InlineData(ClientStatus.Suspended)]
    public void Only_a_cancelled_clients_data_can_be_erased(ClientStatus status)
    {
        var client = new Client("Bella Salon", "bella", _created);
        if (status == ClientStatus.Suspended)
        {
            client.ChangeStatus(status, _cancelled);
        }

        client.MarkDataErased(_cancelled.AddYears(1)).Succeeded.Should().BeFalse();
    }

    [Fact]
    public void An_erased_client_cannot_be_reactivated_or_erased_again()
    {
        var client = new Client("Bella Salon", "bella", _created);
        client.ChangeStatus(ClientStatus.Cancelled, _cancelled);
        client.MarkDataErased(_cancelled.AddDays(100));

        client.ChangeStatus(ClientStatus.Active, _cancelled.AddDays(101)).Error.Should().Contain("erased");
        client.MarkDataErased(_cancelled.AddDays(101)).Succeeded.Should().BeFalse();
        client.Status.Should().Be(ClientStatus.Cancelled);
    }
}
