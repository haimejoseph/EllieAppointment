using System.Net;
using System.Text;
using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Domain.Payments;
using EllieAppointment.Web.Tests.Accounts;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.SuperAdmin;

/// <summary>Receipts and the payments CSV are private: only the super-admin gets them.</summary>
public sealed class PaymentPagesTests(WebAppFactory app)
{
    private static readonly byte[] _pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nreceipt");

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_super_admin_downloads_a_receipt_as_an_attachment()
    {
        var (_, paymentId) = await ClientWithPaymentAsync("=cmd|' /C calc'!A0");
        using var browser = await SuperAdminBrowserAsync();

        using var response = await browser.GetAsync($"/super/payments/{paymentId}/receipt");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        response.Content.Headers.ContentDisposition.FileNameStar.Should().Be("GCash receipt.pdf");
        response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        (await response.Content.ReadAsByteArrayAsync(_cancellationToken)).Should().Equal(_pdf);
    }

    [Fact]
    public async Task An_owner_cannot_download_receipts_or_the_csv_even_their_own()
    {
        var (client, paymentId) = await ClientWithPaymentAsync(null);
        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client, withAuthenticator: true, _cancellationToken);
        using var browser = new AdminBrowser(app);
        await browser.SignInAsync(owner);

        (await browser.RedirectOfAsync($"/super/payments/{paymentId}/receipt")).Should().StartWith("/account/access-denied");
        (await browser.RedirectOfAsync($"/super/payments/export.csv?clientId={client}")).Should().StartWith("/account/access-denied");
        (await browser.RedirectOfAsync("/super/payments")).Should().StartWith("/account/access-denied");
    }

    [Fact]
    public async Task Signed_out_visitors_cannot_download_receipts()
    {
        var (_, paymentId) = await ClientWithPaymentAsync(null);
        using var browser = new AdminBrowser(app);

        (await browser.RedirectOfAsync($"/super/payments/{paymentId}/receipt")).Should().StartWith("/super/login");
    }

    [Fact]
    public async Task Receipts_do_not_exist_on_a_clients_site()
    {
        var (_, paymentId) = await ClientWithPaymentAsync(null);
        var site = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        using var browser = new AdminBrowser(app, site.Hostname);

        using var response = await browser.GetAsync($"/super/payments/{paymentId}/receipt");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_payment_without_a_receipt_answers_not_found()
    {
        var (client, _) = await ClientWithPaymentAsync(null);
        var other = await RecordAsync(client, receipt: null, notes: null);
        using var browser = await SuperAdminBrowserAsync();

        using var response = await browser.GetAsync($"/super/payments/{other}/receipt");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_csv_lists_one_clients_payments_with_formulas_made_harmless()
    {
        var (client, _) = await ClientWithPaymentAsync("=cmd|' /C calc'!A0");
        await ClientWithPaymentAsync("someone else's payment");
        using var browser = await SuperAdminBrowserAsync();

        using var response = await browser.GetAsync($"/super/payments/export.csv?clientId={client}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        var bytes = await response.Content.ReadAsByteArrayAsync(_cancellationToken);
        bytes.Take(3).Should().Equal(Encoding.UTF8.GetPreamble());
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines[0].Should().StartWith("Client,Paid on,Amount");
        lines.Should().HaveCount(2);
        lines[1].Should().Contain("1500.00,PHP,1").And.Contain("'=cmd").And.NotContain("someone else");
    }

    [Fact]
    public async Task The_payment_pages_show_the_clients_standing_and_history()
    {
        var (client, _) = await ClientWithPaymentAsync("Paid by GCash");
        using var browser = await SuperAdminBrowserAsync();

        (await browser.GetPageAsync("/super/payments")).Should().Contain("Payments").And.Contain("Overdue");
        var detail = await browser.GetPageAsync($"/super/clients/{client}");
        detail.Should().Contain("Record a payment").And.Contain("1,500.00 PHP").And.Contain("REF-123");
    }

    [Fact]
    public async Task The_super_admin_downloads_a_clients_data_and_owners_cannot()
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        using var browser = await SuperAdminBrowserAsync();

        (await browser.GetPageAsync($"/super/clients/{client.Client.Id}")).Should().Contain($"/super/clients/{client.Client.Id}/export.zip");
        using var response = await browser.GetAsync($"/super/clients/{client.Client.Id}/export.zip");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/zip");
        using var missing = await browser.GetAsync($"/super/clients/{Guid.NewGuid()}/export.zip");
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var owner = await TestAccounts.CreateAsync(app, AccountKind.Owner, client.Client.Id, withAuthenticator: true, _cancellationToken);
        using var ownerBrowser = new AdminBrowser(app);
        await ownerBrowser.SignInAsync(owner);
        (await ownerBrowser.RedirectOfAsync($"/super/clients/{client.Client.Id}/export.zip")).Should().StartWith("/account/access-denied");
    }

    private async Task<AdminBrowser> SuperAdminBrowserAsync()
    {
        var superAdmin = await TestAccounts.CreateAsync(app, AccountKind.SuperAdmin, null, withAuthenticator: true, _cancellationToken);
        var browser = new AdminBrowser(app);
        await browser.SignInAsync(superAdmin);
        return browser;
    }

    private async Task<(Guid ClientId, Guid PaymentId)> ClientWithPaymentAsync(string? notes)
    {
        var client = await TestClients.CreateAsync(app, "Bella Salon", verified: true, _cancellationToken);
        return (client.Client.Id, await RecordAsync(client.Client.Id, new UploadedFile("GCash receipt.pdf", _pdf), notes));
    }

    private async Task<Guid> RecordAsync(Guid clientId, UploadedFile? receipt, string? notes)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<PaymentsHandler>();
        var input = new PaymentInput(1500m, "PHP", 1, PaymentMethod.GCash, "REF-123", DateOnly.FromDateTime(DateTime.UtcNow), notes);
        var result = await handler.RecordAsync(clientId, input, receipt, Guid.NewGuid(), _cancellationToken);
        result.Succeeded.Should().BeTrue(result.Error);
        return result.Value;
    }
}
