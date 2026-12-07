using EllieAppointment.Application.Files;
using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Web.Accounts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;

namespace EllieAppointment.Web.Components.Super;

public partial class ClientPayments
{
    [Inject]
    private IPaymentStore Store { get; set; } = default!;

    [Inject]
    private PaymentsHandler Payments { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    private IReadOnlyList<PaymentInfo> _payments = [];
    private PaymentFormModel _newPayment = default!;
    private UploadedFile? _receipt;
    private string? _error;
    private bool _busy;

    [Parameter, EditorRequired]
    public Guid ClientId { get; set; }

    [Parameter, EditorRequired]
    public string Currency { get; set; } = "";

    [Parameter, EditorRequired]
    public DateOnly Today { get; set; }

    /// <summary>Called after a change, so the page can show the new paid-until date.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    [CascadingParameter]
    private Task<AuthenticationState> AuthenticationState { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        _newPayment = PaymentFormModel.New(Currency, Today);
        await LoadAsync();
    }

    private async Task LoadAsync() => _payments = await Store.ListAsync(ClientId, CancellationToken.None);

    private async Task<Guid> ActingUserIdAsync() => CurrentUser.IdOf((await AuthenticationState).User);

    private async Task ReceiptChosenAsync(IBrowserFile? file)
    {
        _error = null;
        _receipt = file is null ? null : await ReadAsync(file);
    }

    private async Task RecordAsync()
    {
        _busy = true;
        _error = null;
        var result = await Payments.RecordAsync(ClientId, _newPayment.ToInput(), _receipt, await ActingUserIdAsync(), CancellationToken.None);
        _busy = false;

        if (!result.Succeeded)
        {
            _error = result.Error;
            return;
        }

        Snackbar.Add("The payment was recorded.", Severity.Success);
        _newPayment = PaymentFormModel.New(Currency, Today);
        _receipt = null;
        await ChangedAsync();
    }

    private async Task AttachReceiptAsync(PaymentInfo payment, IBrowserFile? file)
    {
        if (file is null || await ReadAsync(file) is not { } receipt)
        {
            return;
        }

        var result = await Payments.AttachReceiptAsync(ClientId, payment.Id, receipt, CancellationToken.None);
        Snackbar.Add(result.Succeeded ? "The receipt was saved." : result.Error!, result.Succeeded ? Severity.Success : Severity.Error);
        await LoadAsync();
    }

    private async Task CorrectAsync(PaymentInfo payment)
    {
        var parameters = new DialogParameters { [nameof(CorrectPaymentDialog.Payment)] = payment, [nameof(CorrectPaymentDialog.ActingUserId)] = await ActingUserIdAsync() };
        var dialog = await Dialogs.ShowAsync<CorrectPaymentDialog>("Correct payment", parameters, new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The payment was corrected.", Severity.Success);
            await ChangedAsync();
        }
    }

    private async Task VoidAsync(PaymentInfo payment)
    {
        var parameters = new DialogParameters { [nameof(VoidPaymentDialog.Payment)] = payment, [nameof(VoidPaymentDialog.ActingUserId)] = await ActingUserIdAsync() };
        var dialog = await Dialogs.ShowAsync<VoidPaymentDialog>("Void payment", parameters);
        if (await dialog.Result is { Canceled: false })
        {
            Snackbar.Add("The payment was voided.", Severity.Success);
            await ChangedAsync();
        }
    }

    private async Task ChangedAsync()
    {
        await LoadAsync();
        await OnChanged.InvokeAsync();
    }

    /// <summary>Reads at most one byte more than allowed, so the handler can refuse an oversized file.</summary>
    private async Task<UploadedFile?> ReadAsync(IBrowserFile file)
    {
        try
        {
            await using var stream = file.OpenReadStream(PaymentsHandler.MaxReceiptBytes);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            return new UploadedFile(file.Name, buffer.ToArray());
        }
        catch (IOException)
        {
            _error = "A receipt must be a PDF, JPG, or PNG file of at most 5 MB.";
            Snackbar.Add(_error, Severity.Error);
            return null;
        }
    }
}
