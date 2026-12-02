using EllieAppointment.Application.Files;
using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Application.Tests.Files;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Payments;

namespace EllieAppointment.Application.Tests.SuperAdmin;

public sealed class PaymentsHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 1, 20, 3, 0, 0, TimeSpan.Zero);
    private static readonly Guid _superAdmin = Guid.NewGuid();

    private readonly Client _client = new("Bella", "bella", new DateTimeOffset(2026, 1, 10, 3, 0, 0, TimeSpan.Zero));
    private readonly FakePaymentStore _store;
    private readonly FakeFileStorage _files = new();
    private readonly FakeAuditLog _audit = new();
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    public PaymentsHandlerTests() => _store = new FakePaymentStore(_client);

    [Fact]
    public async Task A_payment_with_a_receipt_is_recorded_and_paid_until_moves()
    {
        var result = await Handler().RecordAsync(_client.Id, Input(), new UploadedFile("GCash.pdf", FileTypesTests.PdfBytes), _superAdmin, _cancellationToken);

        result.Succeeded.Should().BeTrue();
        _client.PaidUntil.Should().Be(new DateOnly(2026, 2, 24));
        var payment = _store.Payments.Should().ContainSingle().Subject;
        payment.Id.Should().Be(result.Value);
        payment.RecordedByUserId.Should().Be(_superAdmin);
        payment.Currency.Should().Be("PHP");
        payment.ReceiptContentType.Should().Be("application/pdf");
        payment.ReceiptFileName.Should().Be("GCash.pdf");
        payment.ReceiptKey.Should().StartWith($"{_client.Id}/receipts/").And.EndWith(".pdf");
        _files.Stored.Keys.Should().Equal(payment.ReceiptKey);
        _audit.Entries.Should().Equal((_client.Id, "payment.recorded", "Recorded a payment of 1,500.00 PHP for 1 month, paid 2026-01-20, with receipt.", payment.Id));
    }

    [Fact]
    public async Task A_receipt_is_optional()
    {
        var result = await Handler().RecordAsync(_client.Id, Input(), null, _superAdmin, _cancellationToken);

        result.Succeeded.Should().BeTrue();
        _store.Payments.Single().ReceiptKey.Should().BeNull();
    }

    [Fact]
    public async Task A_receipt_that_is_not_a_pdf_jpg_or_png_is_refused_and_nothing_is_saved()
    {
        var fake = new UploadedFile("receipt.pdf", "MZ this is really a program"u8.ToArray());

        var result = await Handler().RecordAsync(_client.Id, Input(), fake, _superAdmin, _cancellationToken);

        result.Error.Should().Contain("PDF, JPG, or PNG");
        _store.Payments.Should().BeEmpty();
        _files.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task A_receipt_over_5_MB_is_refused()
    {
        var big = FileTypesTests.PdfBytes.Concat(new byte[PaymentsHandler.MaxReceiptBytes]).ToArray();

        var result = await Handler().RecordAsync(_client.Id, Input(), new UploadedFile("big.pdf", big), _superAdmin, _cancellationToken);

        result.Error.Should().Contain("5 MB");
        _files.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task The_saved_receipt_is_deleted_when_the_payment_is_refused()
    {
        var future = Input() with { PaidOn = new DateOnly(2026, 3, 1) };

        var result = await Handler().RecordAsync(_client.Id, future, new UploadedFile("r.png", FileTypesTests.PngBytes), _superAdmin, _cancellationToken);

        result.Error.Should().Contain("future");
        _store.Payments.Should().BeEmpty();
        _files.Stored.Should().BeEmpty();
        _files.Deleted.Should().ContainSingle();
    }

    [Theory]
    [InlineData(0, "PHP", 1, "amount")]
    [InlineData(10.555, "PHP", 1, "two decimals")]
    [InlineData(100, "PESO", 1, "currency")]
    [InlineData(100, "PHP", 0, "1 to 24 months")]
    [InlineData(100, "PHP", 25, "1 to 24 months")]
    public async Task Invalid_payments_are_refused(double amount, string currency, int months, string expected)
    {
        var input = Input() with { Amount = (decimal)amount, Currency = currency, MonthsCovered = months };

        var result = await Handler().RecordAsync(_client.Id, input, null, _superAdmin, _cancellationToken);

        result.Error.Should().Contain(expected);
        _store.Payments.Should().BeEmpty();
    }

    [Fact]
    public async Task Long_references_and_notes_are_refused()
    {
        (await Handler().RecordAsync(_client.Id, Input() with { ReferenceNumber = new string('x', 101) }, null, _superAdmin, _cancellationToken))
            .Error.Should().Contain("reference");
        (await Handler().RecordAsync(_client.Id, Input() with { Notes = new string('x', 1001) }, null, _superAdmin, _cancellationToken))
            .Error.Should().Contain("Notes");
    }

    [Fact]
    public async Task A_void_needs_a_reason()
    {
        var recorded = await Handler().RecordAsync(_client.Id, Input(), null, _superAdmin, _cancellationToken);

        (await Handler().VoidAsync(_client.Id, recorded.Value, " ", _superAdmin, _cancellationToken)).Error.Should().Contain("why");
        (await Handler().VoidAsync(_client.Id, recorded.Value, "Bounced", _superAdmin, _cancellationToken)).Succeeded.Should().BeTrue();

        _client.PaidUntil.Should().Be(new DateOnly(2026, 1, 24));
    }

    [Fact]
    public async Task A_correction_is_validated_and_recalculates()
    {
        var recorded = await Handler().RecordAsync(_client.Id, Input(), null, _superAdmin, _cancellationToken);

        (await Handler().CorrectAsync(_client.Id, recorded.Value, Input() with { MonthsCovered = 0 }, _superAdmin, _cancellationToken)).Succeeded.Should().BeFalse();
        (await Handler().CorrectAsync(_client.Id, recorded.Value, Input() with { MonthsCovered = 3 }, _superAdmin, _cancellationToken)).Succeeded.Should().BeTrue();

        _client.PaidUntil.Should().Be(new DateOnly(2026, 4, 24));
    }

    [Fact]
    public async Task Replacing_a_receipt_keeps_only_the_new_file()
    {
        var recorded = await Handler().RecordAsync(_client.Id, Input(), new UploadedFile("first.pdf", FileTypesTests.PdfBytes), _superAdmin, _cancellationToken);
        var firstKey = _store.Payments.Single().ReceiptKey;

        var result = await Handler().AttachReceiptAsync(_client.Id, recorded.Value, new UploadedFile("second.jpg", FileTypesTests.JpegBytes), _cancellationToken);

        result.Succeeded.Should().BeTrue();
        var payment = _store.Payments.Single();
        payment.ReceiptFileName.Should().Be("second.jpg");
        payment.ReceiptContentType.Should().Be("image/jpeg");
        _files.Stored.Keys.Should().Equal(payment.ReceiptKey);
        _files.Deleted.Should().Equal(firstKey);
    }

    [Fact]
    public async Task A_receipt_for_an_unknown_payment_is_not_kept()
    {
        var result = await Handler().AttachReceiptAsync(_client.Id, Guid.NewGuid(), new UploadedFile("r.pdf", FileTypesTests.PdfBytes), _cancellationToken);

        result.Succeeded.Should().BeFalse();
        _files.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task A_receipt_is_opened_with_its_detected_type_and_clean_name()
    {
        var recorded = await Handler().RecordAsync(_client.Id, Input(), new UploadedFile("../evil name.png", FileTypesTests.PngBytes), _superAdmin, _cancellationToken);

        var download = await Handler().OpenReceiptAsync(recorded.Value, _cancellationToken);

        download.Value!.ContentType.Should().Be("image/png");
        download.Value.FileName.Should().Be("evil name.png");
        (await Handler().OpenReceiptAsync(Guid.NewGuid(), _cancellationToken)).Succeeded.Should().BeFalse();
    }

    private PaymentsHandler Handler() => new(_store, _files, _audit, new FixedTimeProvider(_now));

    private static PaymentInput Input() => new(1500m, "php", 1, PaymentMethod.GCash, "REF-1", new DateOnly(2026, 1, 20), null);

    private sealed class FakePaymentStore(Client client) : IPaymentStore
    {
        public List<Payment> Payments { get; } = [];

        public Task<IReadOnlyList<PaymentInfo>> ListAsync(Guid? clientId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result> UpdateLedgerAsync(Guid clientId, Func<Client, PaymentLedger, Result> change, CancellationToken cancellationToken)
        {
            var ledger = new PaymentLedger(client, Payments);
            var result = change(client, ledger);
            if (result.Succeeded)
            {
                Payments.AddRange(ledger.Added);
            }

            return Task.FromResult(result);
        }

        public Task<PaymentReceiptInfo?> FindReceiptAsync(Guid paymentId, CancellationToken cancellationToken) =>
            Task.FromResult(Payments.SingleOrDefault(payment => payment.Id == paymentId && payment.ReceiptKey != null) is { } payment
                ? new PaymentReceiptInfo(payment.Id, payment.ClientId, payment.ReceiptKey!, payment.ReceiptContentType!, payment.ReceiptFileName!)
                : null);
    }

    private sealed class FakeFileStorage : IFileStorage
    {
        public Dictionary<string, byte[]> Stored { get; } = [];

        public List<string> Deleted { get; } = [];

        public async Task<string> SaveAsync(Guid clientId, string folder, string extension, Stream content, CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            var key = $"{clientId}/{folder}/{Guid.NewGuid():N}{extension}";
            Stored[key] = buffer.ToArray();
            return key;
        }

        public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(Stored.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);

        public Task DeleteAsync(string key, CancellationToken cancellationToken)
        {
            Stored.Remove(key);
            Deleted.Add(key);
            return Task.CompletedTask;
        }
    }
}
