using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain.Clients;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Super.Pages;

public partial class Payments
{
    [Inject]
    private IClientAdministrationStore Store { get; set; } = default!;

    private sealed record Filter(string Key, string Label, Func<ClientSummary, bool> Matches);

    // Suspended and cancelled clients have their own lists, so the payment lists show active clients only.
    private static readonly Filter[] _filters =
    [
        new("all", "All", _ => true),
        new("paid", "Paid", client => client.Status == ClientStatus.Active && client.Subscription == SubscriptionState.Paid),
        new("due", "Due soon", client => client.Status == ClientStatus.Active && client.Subscription == SubscriptionState.DueSoon),
        new("grace", "In grace days", client => client.Status == ClientStatus.Active && client.Subscription == SubscriptionState.InGrace),
        new("overdue", "Overdue", client => client.Status == ClientStatus.Active && client.Subscription == SubscriptionState.Overdue),
        new("suspended", "Suspended", client => client.Status == ClientStatus.Suspended),
        new("cancelled", "Cancelled", client => client.Status == ClientStatus.Cancelled),
    ];

    private IReadOnlyList<ClientSummary> _clients = [];
    private string _filter = "all";
    private bool _loading = true;

    protected override async Task OnInitializedAsync()
    {
        _clients = await Store.ListAsync(null, null, CancellationToken.None);
        _loading = false;
    }
}
