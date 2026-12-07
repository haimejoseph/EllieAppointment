using EllieAppointment.Domain.Clients;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Super;

public partial class ClientStatusChip
{
    [Parameter, EditorRequired]
    public ClientStatus Status { get; set; }

    private static Color ColorFor(ClientStatus status) => status switch
    {
        ClientStatus.Active => Color.Success,
        ClientStatus.Suspended => Color.Warning,
        _ => Color.Default,
    };
}
