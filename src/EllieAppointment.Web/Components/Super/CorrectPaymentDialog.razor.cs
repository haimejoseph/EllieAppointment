using EllieAppointment.Application.SuperAdmin.Payments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Super;

public partial class CorrectPaymentDialog
{
    [Inject]
    private PaymentsHandler Payments { get; set; } = default!;

    private PaymentFormModel _model = default!;
    private string? _error;
    private bool _saving;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public PaymentInfo Payment { get; set; } = default!;

    [Parameter, EditorRequired]
    public Guid ActingUserId { get; set; }

    protected override void OnInitialized() => _model = PaymentFormModel.From(Payment);

    private async Task SaveAsync()
    {
        _saving = true;
        var result = await Payments.CorrectAsync(Payment.ClientId, Payment.Id, _model.ToInput(), ActingUserId, CancellationToken.None);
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
