using EllieAppointment.Application.Hosting;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Domain.Clients;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Super.Pages;

public partial class NewClient
{
    [Inject]
    private CreateClientHandler Handler { get; set; } = default!;

    [Inject]
    private HostSettings Hosts { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    private string _name = "";
    private string _slug = "";
    private bool _slugEdited;
    private string? _timeZone = Client.DefaultTimeZone;
    private string _currency = Client.DefaultCurrency;
    private int _branchLimit = 1;
    private string _firstBranchName = "Main";
    private string? _ownerName;
    private string? _ownerEmail;
    private SiteDesign _design = SiteDesign.Fresh;
    private string? _error;
    private bool _saving;

    private void NameChanged(string name)
    {
        // The subdomain follows the name until it is edited by hand.
        _slugEdited |= _slug.Length > 0 && _slug != Slugs.FromName(_name);
        _name = name;
        if (!_slugEdited)
        {
            _slug = Slugs.FromName(name);
        }
    }

    private async Task CreateAsync()
    {
        _saving = true;
        _error = null;
        var result = await Handler.HandleAsync(
            new CreateClientRequest(_name, _slug, _timeZone ?? "", _currency, _branchLimit, _firstBranchName, _ownerName, _ownerEmail, _design),
            CancellationToken.None);
        _saving = false;

        if (!result.Succeeded)
        {
            _error = result.Error;
            return;
        }

        if (result.Value!.Warning is { } warning)
        {
            Snackbar.Add(warning, Severity.Warning);
        }
        else
        {
            Snackbar.Add($"{_name.Trim()} was added.", Severity.Success);
        }

        Navigation.NavigateTo($"/super/clients/{result.Value.ClientId}");
    }
}
