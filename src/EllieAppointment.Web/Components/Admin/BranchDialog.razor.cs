using EllieAppointment.Application.ClientAdmin;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin;

public partial class BranchDialog
{
    [Inject]
    private BranchesHandler Branches { get; set; } = default!;

    private string _name = "";
    private string? _slug, _addressLine, _city, _province, _postalCode, _phone, _email;
    private string? _error;
    private bool _saving;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    /// <summary>The branch to edit, or null to add one.</summary>
    [Parameter]
    public BranchDetails? Existing { get; set; }

    protected override void OnInitialized()
    {
        if (Existing is { } branch)
        {
            (_name, _slug, _addressLine, _city, _province, _postalCode, _phone, _email) =
                (branch.Name, branch.Slug, branch.AddressLine, branch.City, branch.Province, branch.PostalCode, branch.Phone, branch.Email);
        }
    }

    private async Task SaveAsync()
    {
        _saving = true;
        var input = new BranchInput(_name, _slug, _addressLine, _city, _province, _postalCode, _phone, _email);
        var result = Existing is null
            ? await Branches.AddAsync(input, CancellationToken.None)
            : await Branches.UpdateAsync(Existing.Id, input, CancellationToken.None);
        _saving = false;

        if (result.Succeeded)
        {
            Dialog.Close(DialogResult.Ok(true));
        }
        else
        {
            _error = result.Error;
        }
    }
}
