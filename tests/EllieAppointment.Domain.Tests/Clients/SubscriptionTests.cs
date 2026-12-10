using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Domain.Tests.Clients;

public sealed class SubscriptionTests
{
    [Fact]
    public void A_new_client_gets_a_14_day_trial_and_is_billed_from_the_day_it_ends()
    {
        var client = new Client("Bella", "bella", new DateTimeOffset(2026, 1, 10, 3, 0, 0, TimeSpan.Zero));

        client.PaidUntil.Should().Be(new DateOnly(2026, 1, 24));
        client.BillingAnchor.Should().Be(new DateOnly(2026, 1, 24));
        client.GraceDays.Should().Be(7);
        client.OverdueFlaggedOn.Should().BeNull();
    }

    [Fact]
    public void The_start_day_is_counted_in_the_clients_time_zone()
    {
        // 17:00 UTC on 9 January is already 10 January in Manila (UTC+8).
        var client = new Client("Bella", "bella", new DateTimeOffset(2026, 1, 9, 17, 0, 0, TimeSpan.Zero));

        client.PaidUntil.Should().Be(new DateOnly(2026, 1, 24));
    }

    [Theory]
    [InlineData("2026-01-01", SubscriptionState.Paid)]
    [InlineData("2026-01-16", SubscriptionState.Paid)]
    [InlineData("2026-01-17", SubscriptionState.DueSoon)]
    [InlineData("2026-01-24", SubscriptionState.DueSoon)]
    [InlineData("2026-01-25", SubscriptionState.InGrace)]
    [InlineData("2026-01-31", SubscriptionState.InGrace)]
    [InlineData("2026-02-01", SubscriptionState.Overdue)]
    public void The_payment_state_depends_on_paid_until_and_grace_days(string today, SubscriptionState expected)
    {
        var client = new Client("Bella", "bella", new DateTimeOffset(2026, 1, 10, 3, 0, 0, TimeSpan.Zero));

        client.SubscriptionOn(DateOnly.Parse(today)).Should().Be(expected);
    }

    [Fact]
    public void Without_grace_days_a_client_is_overdue_the_day_after_paid_until()
    {
        var client = new Client("Bella", "bella", new DateTimeOffset(2026, 1, 10, 3, 0, 0, TimeSpan.Zero));
        client.SetGraceDays(0);

        client.SubscriptionOn(new DateOnly(2026, 1, 24)).Should().Be(SubscriptionState.DueSoon);
        client.SubscriptionOn(new DateOnly(2026, 1, 25)).Should().Be(SubscriptionState.Overdue);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(Client.MaxGraceDays + 1)]
    public void Grace_days_stay_in_range(int graceDays)
    {
        var client = new Client("Bella", "bella", DateTimeOffset.UtcNow);

        var act = () => client.SetGraceDays(graceDays);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void An_overdue_client_is_flagged_once_and_nothing_else_changes()
    {
        var client = new Client("Bella", "bella", new DateTimeOffset(2026, 1, 10, 3, 0, 0, TimeSpan.Zero));
        var afterGrace = new DateTimeOffset(2026, 2, 1, 1, 0, 0, TimeSpan.Zero);

        client.FlagIfOverdue(afterGrace).Should().BeTrue();
        client.FlagIfOverdue(afterGrace.AddDays(1)).Should().BeFalse();

        client.OverdueFlaggedOn.Should().Be(new DateOnly(2026, 2, 1));
        client.Status.Should().Be(ClientStatus.Active, "the super-admin decides whether to suspend");
    }

    [Fact]
    public void A_client_in_its_grace_days_is_not_flagged()
    {
        var client = new Client("Bella", "bella", new DateTimeOffset(2026, 1, 10, 3, 0, 0, TimeSpan.Zero));

        client.FlagIfOverdue(new DateTimeOffset(2026, 1, 31, 1, 0, 0, TimeSpan.Zero)).Should().BeFalse();
    }

    [Fact]
    public void The_grace_period_ends_at_midnight_in_the_clients_time_zone()
    {
        var client = new Client("Bella", "bella", new DateTimeOffset(2026, 1, 10, 3, 0, 0, TimeSpan.Zero));

        // 15:59 UTC on 31 January is 23:59 in Manila, the last grace day; a minute later it is 1 February there.
        client.FlagIfOverdue(new DateTimeOffset(2026, 1, 31, 15, 59, 0, TimeSpan.Zero)).Should().BeFalse();
        client.FlagIfOverdue(new DateTimeOffset(2026, 1, 31, 16, 0, 0, TimeSpan.Zero)).Should().BeTrue();
    }

    [Theory]
    [InlineData(ClientStatus.Suspended)]
    [InlineData(ClientStatus.Cancelled)]
    public void Inactive_clients_are_not_flagged(ClientStatus status)
    {
        var client = new Client("Bella", "bella", new DateTimeOffset(2026, 1, 10, 3, 0, 0, TimeSpan.Zero));
        client.ChangeStatus(status, DateTimeOffset.UtcNow);

        client.FlagIfOverdue(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)).Should().BeFalse();
    }
}
