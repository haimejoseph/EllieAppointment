using EllieAppointment.Domain.Clients;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Super;

public partial class SubscriptionChip
{
    [Parameter, EditorRequired]
    public SubscriptionState State { get; set; }

    private static Color ColorFor(SubscriptionState state) => state switch
    {
        SubscriptionState.Paid => Color.Success,
        SubscriptionState.DueSoon => Color.Info,
        SubscriptionState.InGrace => Color.Warning,
        _ => Color.Error,
    };

    private static string LabelFor(SubscriptionState state) => state switch
    {
        SubscriptionState.Paid => "Paid",
        SubscriptionState.DueSoon => "Due soon",
        SubscriptionState.InGrace => "In grace days",
        _ => "Overdue",
    };
}
