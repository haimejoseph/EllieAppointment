using EllieAppointment.Application.SuperAdmin.Payments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Super;

public partial class VoidPaymentDialog
{
    [Inject]
    private PaymentsHandler Payments { get; set; } = default!;

    private string? _reason;
    private string? _error;
    private bool _saving;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public PaymentInfo Payment { get; set; } = default!;

    [Parameter, EditorRequired]
    public Guid ActingUserId { get; set; }

    private async Task VoidAsync()
    {
        _saving = true;
        var result = await Payments.VoidAsync(Payment.ClientId, Payment.Id, _reason ?? "", ActingUserId, CancellationToken.None);
        _saving = false;

        if (result.Succeeded)
        {
            Dialog.Close(DialogResult.Ok(true));
        }
        else
        {
            _error = result.Error;
        }
    }
}
