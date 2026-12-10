using EllieAppointment.Application.SuperAdmin;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Super;

public partial class EraseClientDataDialog
{
    [Inject]
    private ClientErasureHandler Erasure { get; set; } = default!;

    private string? _typedName;
    private string? _error;
    private bool _saving;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public Guid ClientId { get; set; }

    [Parameter, EditorRequired]
    public string ClientName { get; set; } = "";

    private async Task EraseAsync()
    {
        _saving = true;
        var result = await Erasure.EraseAsync(ClientId, _typedName, CancellationToken.None);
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
