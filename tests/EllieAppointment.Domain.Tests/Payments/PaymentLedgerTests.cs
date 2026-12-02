using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Payments;

namespace EllieAppointment.Domain.Tests.Payments;

public sealed class PaymentLedgerTests
{
    // Started 10 January (Manila), so the trial ends and billing counts from 24 January.
    private static readonly DateTimeOffset _started = new(2026, 1, 10, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _now = new(2026, 1, 20, 3, 0, 0, TimeSpan.Zero);
    private static readonly Guid _superAdmin = Guid.NewGuid();

    [Fact]
    public void Without_payments_the_client_is_paid_until_the_trial_ends()
    {
        var client = NewClient();

        client.PaidUntil.Should().Be(new DateOnly(2026, 1, 24));
    }

    [Fact]
    public void A_payment_on_time_extends_paid_until_by_its_months()
    {
        var client = NewClient();
        var ledger = new PaymentLedger(client, []);

        var payment = ledger.Record(Details(months: 1, paidOn: new DateOnly(2026, 1, 24)), _superAdmin, _now);

        client.PaidUntil.Should().Be(new DateOnly(2026, 2, 24));
        (payment.PeriodStart, payment.PeriodEnd).Should().Be((new DateOnly(2026, 1, 24), new DateOnly(2026, 2, 24)));
        payment.ClientId.Should().Be(client.Id);
        ledger.Added.Should().Equal(payment);
    }

    [Theory]
    [InlineData("2026-01-15")]
    [InlineData("2026-02-20")]
    public void Early_and_late_payments_keep_the_billing_day(string paidOn)
    {
        var client = NewClient();
        var ledger = new PaymentLedger(client, []);

        ledger.Record(Details(months: 1, paidOn: DateOnly.Parse(paidOn)), _superAdmin, _now);

        client.PaidUntil.Should().Be(new DateOnly(2026, 2, 24));
    }

    [Fact]
    public void Several_payments_add_up_their_months_in_order()
    {
        var client = NewClient();
        var ledger = new PaymentLedger(client, []);

        var first = ledger.Record(Details(months: 3, paidOn: new DateOnly(2026, 1, 24)), _superAdmin, _now);
        var second = ledger.Record(Details(months: 2, paidOn: new DateOnly(2026, 4, 20)), _superAdmin, _now);

        client.PaidUntil.Should().Be(new DateOnly(2026, 6, 24));
        (first.PeriodStart, first.PeriodEnd).Should().Be((new DateOnly(2026, 1, 24), new DateOnly(2026, 4, 24)));
        (second.PeriodStart, second.PeriodEnd).Should().Be((new DateOnly(2026, 4, 24), new DateOnly(2026, 6, 24)));
    }

    [Fact]
    public void A_billing_day_that_a_month_lacks_falls_on_its_last_day_without_drifting()
    {
        // Started 17 January, so billing counts from 31 January.
        var client = new Client("Bella", "bella", new DateTimeOffset(2026, 1, 17, 3, 0, 0, TimeSpan.Zero));
        client.BillingAnchor.Should().Be(new DateOnly(2026, 1, 31));
        var ledger = new PaymentLedger(client, []);

        ledger.Record(Details(months: 1, paidOn: new DateOnly(2026, 1, 31)), _superAdmin, _now);
        client.PaidUntil.Should().Be(new DateOnly(2026, 2, 28));

        ledger.Record(Details(months: 1, paidOn: new DateOnly(2026, 2, 28)), _superAdmin, _now);
        client.PaidUntil.Should().Be(new DateOnly(2026, 3, 31), "each month counts from the billing day, not from 28 February");
    }

    [Fact]
    public void Voiding_a_payment_takes_its_months_back_and_moves_later_periods()
    {
        var client = NewClient();
        var ledger = new PaymentLedger(client, []);
        var first = ledger.Record(Details(months: 1, paidOn: new DateOnly(2026, 1, 24)), _superAdmin, _now);
        var second = ledger.Record(Details(months: 1, paidOn: new DateOnly(2026, 2, 24)), _superAdmin, _now);

        ledger.Void(first.Id, " Bounced ", _superAdmin, _now).Succeeded.Should().BeTrue();

        client.PaidUntil.Should().Be(new DateOnly(2026, 2, 24));
        (second.PeriodStart, second.PeriodEnd).Should().Be((new DateOnly(2026, 1, 24), new DateOnly(2026, 2, 24)));
        first.IsVoided.Should().BeTrue();
        first.VoidReason.Should().Be("Bounced");
        ledger.Payments.Should().HaveCount(2, "a voided payment stays in the history");
        ledger.Void(first.Id, "Again", _superAdmin, _now).Succeeded.Should().BeFalse();
    }

    [Fact]
    public void Correcting_the_months_recalculates_paid_until()
    {
        var client = NewClient();
        var ledger = new PaymentLedger(client, []);
        var payment = ledger.Record(Details(months: 1, paidOn: new DateOnly(2026, 1, 24)), _superAdmin, _now);

        ledger.Correct(payment.Id, Details(months: 6, paidOn: new DateOnly(2026, 1, 24)), _superAdmin, _now).Succeeded.Should().BeTrue();

        client.PaidUntil.Should().Be(new DateOnly(2026, 7, 24));
        payment.MonthsCovered.Should().Be(6);
        payment.CorrectedByUserId.Should().Be(_superAdmin);
    }

    [Fact]
    public void A_voided_payment_cannot_be_corrected()
    {
        var client = NewClient();
        var ledger = new PaymentLedger(client, []);
        var payment = ledger.Record(Details(months: 1, paidOn: new DateOnly(2026, 1, 24)), _superAdmin, _now);
        ledger.Void(payment.Id, "Mistake", _superAdmin, _now);

        ledger.Correct(payment.Id, Details(months: 2, paidOn: new DateOnly(2026, 1, 24)), _superAdmin, _now).Succeeded.Should().BeFalse();

        client.PaidUntil.Should().Be(new DateOnly(2026, 1, 24));
    }

    [Fact]
    public void Paying_up_clears_the_overdue_flag_so_a_later_lapse_is_reported_again()
    {
        var client = NewClient();
        var monthsLater = new DateTimeOffset(2026, 3, 1, 3, 0, 0, TimeSpan.Zero);
        client.FlagIfOverdue(monthsLater).Should().BeTrue();
        var ledger = new PaymentLedger(client, []);

        ledger.Record(Details(months: 2, paidOn: new DateOnly(2026, 3, 1)), _superAdmin, monthsLater);

        client.OverdueFlaggedOn.Should().BeNull();
        client.SubscriptionOn(new DateOnly(2026, 3, 1)).Should().Be(SubscriptionState.Paid);
    }

    [Fact]
    public void A_payment_that_does_not_cover_the_gap_keeps_the_overdue_flag()
    {
        var client = NewClient();
        var monthsLater = new DateTimeOffset(2026, 5, 1, 3, 0, 0, TimeSpan.Zero);
        client.FlagIfOverdue(monthsLater);
        var ledger = new PaymentLedger(client, []);

        ledger.Record(Details(months: 1, paidOn: new DateOnly(2026, 5, 1)), _superAdmin, monthsLater);

        client.OverdueFlaggedOn.Should().NotBeNull();
    }

    [Fact]
    public void A_receipt_is_stored_under_its_clients_folder()
    {
        var client = NewClient();
        var payment = new PaymentLedger(client, []).Record(Details(months: 1, paidOn: new DateOnly(2026, 1, 24)), _superAdmin, _now);

        var act = () => payment.AttachReceipt($"{Guid.NewGuid()}/receipts/x.pdf", "application/pdf", "x.pdf", 10);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(100, 0)]
    [InlineData(100, 25)]
    public void Invalid_amounts_and_months_are_refused(decimal amount, int months)
    {
        var ledger = new PaymentLedger(NewClient(), []);

        var act = () => ledger.Record(Details(months, new DateOnly(2026, 1, 24)) with { Amount = amount }, _superAdmin, _now);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Another_clients_payment_cannot_join_the_ledger()
    {
        var other = NewClient();
        var payment = new PaymentLedger(other, []).Record(Details(1, new DateOnly(2026, 1, 24)), _superAdmin, _now);

        var act = () => new PaymentLedger(NewClient(), [payment]);

        act.Should().Throw<ArgumentException>();
    }

    private static Client NewClient() => new("Bella", "bella", _started);

    private static PaymentDetails Details(int months, DateOnly paidOn) =>
        new(1500m * months, "PHP", months, PaymentMethod.GCash, "REF-1", paidOn, null);
}
