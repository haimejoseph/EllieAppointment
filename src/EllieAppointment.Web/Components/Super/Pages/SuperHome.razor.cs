using EllieAppointment.Application.Email;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Super.Pages;

public partial class SuperHome
{
    [Inject]
    private OutboxDispatcher Outbox { get; set; } = default!;

    private OutboxSummary? _emails;

    protected override async Task OnInitializedAsync() => _emails = await Outbox.SummarizeAsync(CancellationToken.None);
}
