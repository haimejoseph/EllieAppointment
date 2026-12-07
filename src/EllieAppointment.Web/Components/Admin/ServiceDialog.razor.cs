using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin;

public partial class ServiceDialog
{
    [Inject]
    private ServicesHandler Services { get; set; } = default!;

    private string _name = "";
    private string? _description;
    private int _durationMinutes = 30;
    private decimal? _price;
    private int _bufferBeforeMinutes;
    private int _bufferAfterMinutes;
    private IReadOnlyCollection<Guid> _branchIds = [];
    private string? _error;
    private bool _saving;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    /// <summary>The service to edit, or null to add one.</summary>
    [Parameter]
    public ServiceOverview? Existing { get; set; }

    [Parameter, EditorRequired]
    public IReadOnlyList<BranchDetails> Branches { get; set; } = [];

    protected override void OnInitialized()
    {
        if (Existing is { } service)
        {
            (_name, _description, _durationMinutes, _price, _bufferBeforeMinutes, _bufferAfterMinutes) =
                (service.Name, service.Description, service.DurationMinutes, service.Price, service.BufferBeforeMinutes, service.BufferAfterMinutes);
            _branchIds = service.Branches.Where(branch => branch.IsOffered).Select(branch => branch.BranchId).ToList();
        }
        else
        {
            // A new service is usually offered everywhere; untick the branches that do not offer it.
            _branchIds = Branches.Where(branch => branch.IsActive).Select(branch => branch.Id).ToList();
        }
    }

    private async Task SaveAsync()
    {
        _saving = true;
        var input = new ServiceInput(_name, _description, _durationMinutes, _price, _bufferBeforeMinutes, _bufferAfterMinutes, _branchIds);
        var result = Existing is null
            ? await Services.AddAsync(input, CancellationToken.None)
            : await Services.UpdateAsync(Existing.Id, input, CancellationToken.None);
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
