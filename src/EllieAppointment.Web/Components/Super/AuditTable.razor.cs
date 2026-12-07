using EllieAppointment.Application.Audit;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Super;

public partial class AuditTable
{
    [Parameter, EditorRequired]
    public IReadOnlyList<AuditEntryInfo> Entries { get; set; } = [];

    [Parameter]
    public bool ShowClient { get; set; }
}
