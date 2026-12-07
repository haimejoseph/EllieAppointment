using EllieAppointment.Application.Audit;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Super.Pages;

public partial class AuditLogPage
{
    [Inject]
    private IAuditLog Audit { get; set; } = default!;

    private const int Limit = 300;
    private IReadOnlyList<AuditEntryInfo> _entries = [];

    protected override async Task OnInitializedAsync() => _entries = await Audit.ListAsync(null, Limit, CancellationToken.None);
}
