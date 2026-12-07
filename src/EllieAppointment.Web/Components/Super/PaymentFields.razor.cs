using EllieAppointment.Domain.Payments;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Super;

public partial class PaymentFields
{
    /// <summary>The form's values; the parent keeps them so it can submit and reset them.</summary>
    [Parameter, EditorRequired]
    public PaymentFormModel Model { get; set; } = default!;

    [Parameter]
    public EventCallback<PaymentFormModel> ModelChanged { get; set; }

    public static string MethodName(PaymentMethod method) => method switch
    {
        PaymentMethod.BankTransfer => "Bank transfer",
        _ => method.ToString(),
    };

    private Task Change(PaymentFormModel model)
    {
        Model = model;
        return ModelChanged.InvokeAsync(model);
    }
}
