using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Domain.Tests.Clients;

public sealed class ClientChangesTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(ClientStatus.Active, ClientStatus.Suspended)]
    [InlineData(ClientStatus.Active, ClientStatus.Cancelled)]
    [InlineData(ClientStatus.Suspended, ClientStatus.Active)]
    [InlineData(ClientStatus.Suspended, ClientStatus.Cancelled)]
    [InlineData(ClientStatus.Cancelled, ClientStatus.Active)]
    public void Allowed_status_changes_apply(ClientStatus from, ClientStatus to)
    {
        var client = ClientWithStatus(from);

        client.ChangeStatus(to, DateTimeOffset.UtcNow).Succeeded.Should().BeTrue();

        client.Status.Should().Be(to);
    }

    [Theory]
    [InlineData(ClientStatus.Active, ClientStatus.Active)]
    [InlineData(ClientStatus.Suspended, ClientStatus.Suspended)]
    [InlineData(ClientStatus.Cancelled, ClientStatus.Cancelled)]
    [InlineData(ClientStatus.Cancelled, ClientStatus.Suspended)]
    public void Other_status_changes_are_refused(ClientStatus from, ClientStatus to)
    {
        var client = ClientWithStatus(from);

        var result = client.ChangeStatus(to, DateTimeOffset.UtcNow);

        result.Succeeded.Should().BeFalse();
        result.Error.Should().Contain(from.ToString().ToLowerInvariant());
        client.Status.Should().Be(from);
    }

    [Fact]
    public void A_new_client_may_have_one_branch()
    {
        new Client("Bella", "bella", _now).BranchLimit.Should().Be(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(Client.MaxBranchLimit + 1)]
    public void The_branch_limit_stays_in_range(int limit)
    {
        var client = new Client("Bella", "bella", _now);

        var act = () => client.SetBranchLimit(limit);

        act.Should().Throw<ArgumentException>();
        client.BranchLimit.Should().Be(1);
    }

    [Fact]
    public void Settings_can_change_but_the_slug_cannot()
    {
        var client = new Client("Bella", "bella", _now);

        client.Rename("  Bella Salon  ");
        client.ChangeRegion("Asia/Singapore", "SGD");
        client.SetBranchLimit(3);

        client.Name.Should().Be("Bella Salon");
        client.TimeZone.Should().Be("Asia/Singapore");
        client.Currency.Should().Be("SGD");
        client.BranchLimit.Should().Be(3);
        client.Slug.Should().Be("bella");
    }

    private static Client ClientWithStatus(ClientStatus status)
    {
        var client = new Client("Bella", "bella", _now);
        if (status == ClientStatus.Cancelled)
        {
            client.ChangeStatus(ClientStatus.Cancelled, DateTimeOffset.UtcNow);
        }
        else if (status == ClientStatus.Suspended)
        {
            client.ChangeStatus(ClientStatus.Suspended, DateTimeOffset.UtcNow);
        }

        return client;
    }
}
