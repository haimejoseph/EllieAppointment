using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Clients;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;

namespace EllieAppointment.Web.Components.Admin;

public partial class AdminLayout
{
    [Inject]
    private ClientContext ClientContext { get; set; } = default!;

    [Inject]
    private IDbContextFactory<AppDbContext> DbContextFactory { get; set; } = default!;

    private string _clientName = "";

    protected override async Task OnInitializedAsync()
    {
        if (ClientContext.ClientId is null)
        {
            return;
        }

        await using var context = await DbContextFactory.CreateDbContextAsync();
        _clientName = await context.Clients.Select(client => client.Name).SingleOrDefaultAsync() ?? "";
    }
}
