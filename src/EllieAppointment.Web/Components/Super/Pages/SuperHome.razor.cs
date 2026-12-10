using EllieAppointment.Application.Email;
using EllieAppointment.Application.SuperAdmin;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Super.Pages;

public partial class SuperHome
{
    [Inject]
    private OutboxDispatcher Outbox { get; set; } = default!;

    [Inject]
    private ClientErasureHandler Erasure { get; set; } = default!;

    private OutboxSummary? _emails;
    private IReadOnlyList<ClientDueForErasure> _dueForErasure = [];

    protected override async Task OnInitializedAsync()
    {
        _dueForErasure = await Erasure.ListDueAsync(CancellationToken.None);
        _emails = await Outbox.SummarizeAsync(CancellationToken.None);
    }
}
