using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain.Clients;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Super.Pages;

public partial class Clients
{
    [Inject]
    private IClientAdministrationStore Store { get; set; } = default!;

    private IReadOnlyList<ClientSummary> _clients = [];
    private string? _search;
    private ClientStatus? _status;
    private bool _loading = true;

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task SearchChangedAsync(string? search)
    {
        _search = search;
        await LoadAsync();
    }

    private async Task StatusChangedAsync(ClientStatus? status)
    {
        _status = status;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _loading = true;
        _clients = await Store.ListAsync(_search, _status, CancellationToken.None);
        _loading = false;
    }
}
