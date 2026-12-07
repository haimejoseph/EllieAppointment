using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Files;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Clients;
using EllieAppointment.Domain.Payments;

namespace EllieAppointment.Application.SuperAdmin.Payments;

/// <param name="Amount">In <paramref name="Currency"/>.</param>
/// <param name="Currency">ISO 4217 code; usually the client's own.</param>
/// <param name="MonthsCovered">1 to 24.</param>
/// <param name="Method">How the client paid.</param>
/// <param name="ReferenceNumber">Bank or e-wallet reference, optional.</param>
/// <param name="PaidOn">The day the money arrived.</param>
/// <param name="Notes">Optional.</param>
public sealed record PaymentInput(
    decimal Amount,
    string Currency,
    int MonthsCovered,
    PaymentMethod Method,
    string? ReferenceNumber,
    DateOnly PaidOn,
    string? Notes);

/// <param name="ContentType">Detected when the file was uploaded.</param>
/// <param name="FileName">A cleaned name for the download.</param>
/// <param name="Content">The caller disposes it.</param>
public sealed record ReceiptDownload(string ContentType, string FileName, Stream Content);

/// <summary>
/// The super-admin records, corrects, and voids client payments, and attaches receipts. Each change recalculates
/// the client's paid-until date. Payments are never deleted.
/// </summary>
public sealed class PaymentsHandler(IPaymentStore store, IFileStorage files, IAuditLog audit, TimeProvider timeProvider)
{
    public const int MaxReceiptBytes = 5 * 1024 * 1024;
    public const string ReceiptsFolder = "receipts";

    private static readonly DateOnly _earliestPaymentDay = new(2020, 1, 1);

    /// <returns>The new payment's ID.</returns>
    public async Task<Result<Guid>> RecordAsync(Guid clientId, PaymentInput input, UploadedFile? receipt, Guid actingUserId, CancellationToken cancellationToken)
    {
        if (Validate(input) is { } invalid)
        {
            return Result.Failure<Guid>(invalid);
        }

        var receiptType = receipt is null ? null : CheckReceipt(receipt);
        if (receipt is not null && receiptType is null)
        {
            return Result.Failure<Guid>(ReceiptRule);
        }

        var now = timeProvider.GetUtcNow();
        string? key = null;
        if (receipt is not null)
        {
            key = await SaveReceiptAsync(clientId, receipt, receiptType!, cancellationToken);
        }

        Guid paymentId = default;
        var result = await store.UpdateLedgerAsync(clientId, (client, ledger) =>
        {
            if (TooLate(client, input.PaidOn, now) is { } error)
            {
                return Result.Failure(error);
            }

            var payment = ledger.Record(Details(input), actingUserId, now);
            if (key is not null)
            {
                payment.AttachReceipt(key, receiptType!.ContentType, FileTypes.CleanFileName(receipt!.FileName, receiptType, "receipt"), receipt.Content.Length);
            }

            paymentId = payment.Id;
            return Result.Success;
        }, cancellationToken);

        if (!result.Succeeded)
        {
            if (key is not null)
            {
                await files.DeleteAsync(key, cancellationToken);
            }

            return Result.Failure<Guid>(result.Error!);
        }

        await audit.RecordAsync(clientId, AuditActions.PaymentRecorded, $"Recorded a payment of {Describe(input)}{(key is null ? "" : ", with receipt")}.", paymentId, cancellationToken);
        return Result.Of(paymentId);
    }

    public async Task<Result> CorrectAsync(Guid clientId, Guid paymentId, PaymentInput input, Guid actingUserId, CancellationToken cancellationToken)
    {
        if (Validate(input) is { } invalid)
        {
            return Result.Failure(invalid);
        }

        var now = timeProvider.GetUtcNow();
        var result = await store.UpdateLedgerAsync(clientId, (client, ledger) =>
            TooLate(client, input.PaidOn, now) is { } error
                ? Result.Failure(error)
                : ledger.Correct(paymentId, Details(input), actingUserId, now), cancellationToken);

        if (result.Succeeded)
        {
            await audit.RecordAsync(clientId, AuditActions.PaymentCorrected, $"Corrected a payment to {Describe(input)}.", paymentId, cancellationToken);
        }

        return result;
    }

    public async Task<Result> VoidAsync(Guid clientId, Guid paymentId, string reason, Guid actingUserId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > Payment.MaxVoidReasonLength)
        {
            return Result.Failure($"Say why the payment is voided, up to {Payment.MaxVoidReasonLength} characters.");
        }

        var now = timeProvider.GetUtcNow();
        var result = await store.UpdateLedgerAsync(clientId, (_, ledger) => ledger.Void(paymentId, reason, actingUserId, now), cancellationToken);
        if (result.Succeeded)
        {
            await audit.RecordAsync(clientId, AuditActions.PaymentVoided, $"Voided a payment: {reason.Trim()}", paymentId, cancellationToken);
        }

        return result;
    }

    /// <summary>Adds a receipt to a payment, or replaces its receipt.</summary>
    public async Task<Result> AttachReceiptAsync(Guid clientId, Guid paymentId, UploadedFile receipt, CancellationToken cancellationToken)
    {
        if (CheckReceipt(receipt) is not { } type)
        {
            return Result.Failure(ReceiptRule);
        }

        var key = await SaveReceiptAsync(clientId, receipt, type, cancellationToken);
        string? replacedKey = null;
        var result = await store.UpdateLedgerAsync(clientId, (_, ledger) =>
        {
            if (ledger.Payments.SingleOrDefault(payment => payment.Id == paymentId) is not { } payment)
            {
                return Result.Failure("That payment no longer exists. Refresh the page.");
            }

            replacedKey = payment.ReceiptKey;
            payment.AttachReceipt(key, type.ContentType, FileTypes.CleanFileName(receipt.FileName, type, "receipt"), receipt.Content.Length);
            return Result.Success;
        }, cancellationToken);

        // Keep exactly one file: the replaced receipt after a success, the new upload after a failure.
        if ((result.Succeeded ? replacedKey : key) is { } unused)
        {
            await files.DeleteAsync(unused, cancellationToken);
        }

        if (result.Succeeded)
        {
            await audit.RecordAsync(clientId, AuditActions.ReceiptAttached, replacedKey is null ? "Attached a receipt to a payment." : "Replaced a payment's receipt.", paymentId, cancellationToken);
        }

        return result;
    }

    public async Task<Result<ReceiptDownload>> OpenReceiptAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        if (await store.FindReceiptAsync(paymentId, cancellationToken) is not { } receipt
            || await files.OpenReadAsync(receipt.Key, cancellationToken) is not { } content)
        {
            return Result.Failure<ReceiptDownload>("This payment has no receipt.");
        }

        return Result.Of(new ReceiptDownload(receipt.ContentType, receipt.FileName, content));
    }

    private const string ReceiptRule = "A receipt must be a PDF, JPG, or PNG file of at most 5 MB.";

    private static readonly DetectedFileType[] _receiptTypes = [FileTypes.Pdf, FileTypes.Jpeg, FileTypes.Png];

    private static DetectedFileType? CheckReceipt(UploadedFile receipt) =>
        receipt.Content.Length is > 0 and <= MaxReceiptBytes && FileTypes.Detect(receipt.Content) is { } type && _receiptTypes.Contains(type)
            ? type
            : null;

    private async Task<string> SaveReceiptAsync(Guid clientId, UploadedFile receipt, DetectedFileType type, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream(receipt.Content, writable: false);
        return await files.SaveAsync(clientId, ReceiptsFolder, type.Extension, content, cancellationToken);
    }

    private static string? Validate(PaymentInput input)
    {
        if (input.Amount <= 0 || input.Amount > Payment.MaxAmount || decimal.Round(input.Amount, 2) != input.Amount)
        {
            return "Enter the amount received, more than 0, with at most two decimals.";
        }

        if (!Client.IsValidCurrency(input.Currency?.Trim().ToUpperInvariant()))
        {
            return "The currency is a three-letter code, such as PHP.";
        }

        if (input.MonthsCovered is < 1 or > Payment.MaxMonths)
        {
            return $"A payment covers 1 to {Payment.MaxMonths} months.";
        }

        if (!Enum.IsDefined(input.Method))
        {
            return "Choose how the client paid.";
        }

        if (input.ReferenceNumber?.Trim().Length > Payment.MaxReferenceLength)
        {
            return $"The reference number is at most {Payment.MaxReferenceLength} characters.";
        }

        if (input.Notes?.Trim().Length > Payment.MaxNotesLength)
        {
            return $"Notes are at most {Payment.MaxNotesLength} characters.";
        }

        return input.PaidOn < _earliestPaymentDay ? "Check the payment date." : null;
    }

    /// <summary>A payment date may not be in the future for the client; one day of slack covers time zones.</summary>
    private static string? TooLate(Client client, DateOnly paidOn, DateTimeOffset now) =>
        paidOn > client.LocalDate(now).AddDays(1) ? "The payment date cannot be in the future." : null;

    private static string Describe(PaymentInput input) =>
        $"{input.Amount:N2} {input.Currency.Trim().ToUpperInvariant()} for {input.MonthsCovered} month{(input.MonthsCovered == 1 ? "" : "s")}, paid {input.PaidOn:yyyy-MM-dd}";

    private static PaymentDetails Details(PaymentInput input) =>
        new(input.Amount, input.Currency.Trim().ToUpperInvariant(), input.MonthsCovered, input.Method, input.ReferenceNumber, input.PaidOn, input.Notes);
}
