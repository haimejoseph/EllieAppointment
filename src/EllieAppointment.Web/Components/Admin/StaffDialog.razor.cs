using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Files;
using EllieAppointment.Domain;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin;

public partial class StaffDialog
{
    [Inject]
    private StaffHandler Handler { get; set; } = default!;

    private Guid _branchId;
    private string _name = "";
    private string? _bio;
    private HashSet<Guid> _serviceIds = [];
    private UploadedFile? _photo;
    private bool _removePhoto;
    private string? _error;
    private bool _saving;

    // Set once the person is saved, so saving again after a refused photo does not add them twice.
    private Guid? _staffId;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    /// <summary>The staff member to edit, or null to add one.</summary>
    [Parameter]
    public StaffDetails? Existing { get; set; }

    /// <summary>The branches the signed-in admin may work with.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<BranchDetails> Branches { get; set; } = [];

    [Parameter, EditorRequired]
    public IReadOnlyList<ServiceChoice> Services { get; set; } = [];

    /// <summary>The branch preselected for a new staff member.</summary>
    [Parameter]
    public Guid? DefaultBranchId { get; set; }

    protected override void OnInitialized()
    {
        if (Existing is { } member)
        {
            (_staffId, _branchId, _name, _bio) = (member.Id, member.BranchId, member.Name, member.Bio);
            _serviceIds = [.. member.ServiceIds];
        }
        else
        {
            _branchId = DefaultBranchId ?? Branches.FirstOrDefault(branch => branch.IsActive)?.Id ?? Branches.FirstOrDefault()?.Id ?? Guid.Empty;
        }
    }

    private string ServiceLabel(ServiceChoice service) =>
        !service.IsActive ? $"{service.Name} (inactive)"
        : !service.BranchIds.Contains(_branchId) ? $"{service.Name} (switched off at this branch)"
        : service.Name;

    private void ToggleService(Guid serviceId, bool isChecked)
    {
        if (isChecked)
        {
            _serviceIds.Add(serviceId);
        }
        else
        {
            _serviceIds.Remove(serviceId);
        }
    }

    private async Task PhotoChosenAsync(IBrowserFile? file)
    {
        _error = null;
        _photo = null;
        if (file is null)
        {
            return;
        }

        try
        {
            // One byte more than allowed, so the handler can refuse an oversized photo with its own message.
            await using var stream = file.OpenReadStream(StaffHandler.MaxPhotoBytes + 1);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            _photo = new UploadedFile(file.Name, buffer.ToArray());
        }
        catch (IOException)
        {
            _error = StaffHandler.PhotoRule;
        }
    }

    private async Task SaveAsync()
    {
        _saving = true;
        _error = null;
        try
        {
            var input = new StaffInput(_branchId, _name, _bio, _serviceIds);
            Result saved;
            if (_staffId is { } staffId)
            {
                saved = await Handler.UpdateAsync(staffId, input, CancellationToken.None);
            }
            else
            {
                var added = await Handler.AddAsync(input, CancellationToken.None);
                _staffId = added.Value;
                saved = added;
            }

            if (!saved.Succeeded)
            {
                _error = saved.Error;
                return;
            }

            var photo = _photo is not null ? await Handler.SetPhotoAsync(_staffId!.Value, _photo, CancellationToken.None)
                : _removePhoto ? await Handler.RemovePhotoAsync(_staffId!.Value, CancellationToken.None)
                : Result.Success;
            if (!photo.Succeeded)
            {
                _error = $"The details were saved, but not the photo. {photo.Error}";
                return;
            }

            Dialog.Close(DialogResult.Ok($"{_name.Trim()} was saved."));
        }
        finally
        {
            _saving = false;
        }
    }
}
