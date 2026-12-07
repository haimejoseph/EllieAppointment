using EllieAppointment.Application.Hosting;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Web.Clients;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using MudBlazor;

namespace EllieAppointment.Web.Components.Pages;

public partial class Home
{
    [Inject]
    private ClientContext ClientContext { get; set; } = default!;

    [Inject]
    private IDbContextFactory<AppDbContext> DbContextFactory { get; set; } = default!;

    [Inject]
    private IConfiguration Configuration { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private string? _clientName;

    /// <summary>
    /// Set in Development only: opening the app on a developer's machine leads to sign-in. Elsewhere the product
    /// domain shows its own page.
    /// </summary>
    public const string ProductPageRedirectKey = "Hosting:ProductPageRedirect";

    protected override async Task OnInitializedAsync()
    {
        if (ClientContext.HostKind == HostKind.Platform && Configuration[ProductPageRedirectKey] is { Length: > 0 } redirect)
        {
            Navigation.NavigateTo(redirect);
            return;
        }

        if (ClientContext is { HostKind: HostKind.Client, ClientId: { } clientId })
        {
            await using var context = await DbContextFactory.CreateDbContextAsync();
            _clientName = await context.Clients
                .Where(client => client.Id == clientId)
                .Select(client => client.Name)
                .SingleAsync();
        }
    }
}
