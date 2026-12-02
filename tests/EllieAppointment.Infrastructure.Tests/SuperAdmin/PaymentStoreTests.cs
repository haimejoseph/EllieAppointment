using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Payments;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.SuperAdmin;

public sealed class PaymentStoreTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_recorded_payment_and_the_new_paid_until_are_saved_together()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var superAdmin = await data.CreateUserAsync(AccountKind.SuperAdmin, null, _cancellationToken);
        var store = data.Get<IPaymentStore>();
        Guid paymentId = default;

        var result = await store.UpdateLedgerAsync(client.Id, (_, ledger) =>
        {
            var payment = ledger.Record(Details(3), superAdmin.Id, DataAccess.Now);
            payment.AttachReceipt($"{client.Id}/receipts/{Guid.NewGuid():N}.pdf", "application/pdf", "r.pdf", 100);
            paymentId = payment.Id;
            return Result.Success;
        }, _cancellationToken);

        result.Succeeded.Should().BeTrue();
        var listed = (await store.ListAsync(client.Id, _cancellationToken)).Should().ContainSingle().Subject;
        listed.Id.Should().Be(paymentId);
        listed.ClientName.Should().Be(client.Name);
        listed.RecordedBy.Should().Be("Test User");
        listed.Amount.Should().Be(4500m);
        listed.PeriodEnd.Should().Be(client.BillingAnchor.AddMonths(3));
        (await store.FindReceiptAsync(paymentId, _cancellationToken))!.FileName.Should().Be("r.pdf");

        await using var system = await data.SystemAsync(_cancellationToken);
        (await system.Clients.SingleAsync(saved => saved.Id == client.Id, _cancellationToken)).PaidUntil.Should().Be(client.BillingAnchor.AddMonths(3));
    }

    [Fact]
    public async Task A_refused_change_saves_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var store = data.Get<IPaymentStore>();

        await store.UpdateLedgerAsync(client.Id, (_, ledger) =>
        {
            ledger.Record(Details(1), Guid.NewGuid(), DataAccess.Now);
            return Result.Failure("No.");
        }, _cancellationToken);

        (await store.ListAsync(client.Id, _cancellationToken)).Should().BeEmpty();
    }

    [Fact]
    public async Task Voids_and_corrections_are_saved()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var store = data.Get<IPaymentStore>();
        Guid first = default, second = default;
        await store.UpdateLedgerAsync(client.Id, (_, ledger) =>
        {
            first = ledger.Record(Details(1), Guid.NewGuid(), DataAccess.Now).Id;
            second = ledger.Record(Details(1), Guid.NewGuid(), DataAccess.Now).Id;
            return Result.Success;
        }, _cancellationToken);

        await store.UpdateLedgerAsync(client.Id, (_, ledger) => ledger.Void(first, "Bounced", Guid.NewGuid(), DataAccess.Now), _cancellationToken);
        await store.UpdateLedgerAsync(client.Id, (_, ledger) => ledger.Correct(second, Details(2), Guid.NewGuid(), DataAccess.Now), _cancellationToken);

        var payments = await store.ListAsync(client.Id, _cancellationToken);
        payments.Single(payment => payment.Id == first).VoidReason.Should().Be("Bounced");
        payments.Single(payment => payment.Id == second).MonthsCovered.Should().Be(2);
        payments.Single(payment => payment.Id == second).PeriodStart.Should().Be(client.BillingAnchor);
        (await data.Get<Application.SuperAdmin.IClientAdministrationStore>().GetAsync(client.Id, _cancellationToken))!
            .PaidUntil.Should().Be(client.BillingAnchor.AddMonths(2));
    }

    [Theory]
    [InlineData("SELECT count(*) FROM payments")]
    [InlineData("UPDATE payments SET amount = 1")]
    public async Task A_clients_own_context_cannot_reach_payments(string sql)
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);

        var execute = () => context.Database.ExecuteSqlRawAsync(sql, _cancellationToken);

        (await execute.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    private static PaymentDetails Details(int months) => new(1500m * months, "PHP", months, PaymentMethod.BankTransfer, null, new DateOnly(2026, 12, 1), null);
}
