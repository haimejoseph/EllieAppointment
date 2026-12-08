using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <summary>Records whether someone on the follow-up list was contacted, and what came of it.</summary>
public partial class FollowUpDialog
{
    private bool _contacted;
    private FollowUpOutcome _outcome;
    private string? _notes;
    private bool _saving;
    private string? _error;

    [Inject]
    private FollowUpsHandler Handler { get; set; } = default!;

    [CascadingParameter]
    private IMudDialogInstance Dialog { get; set; } = default!;

    [Parameter, EditorRequired]
    public FollowUpRow Row { get; set; } = default!;

    protected override void OnInitialized() => (_contacted, _outcome, _notes) = (Row.FollowUp.Contacted, Row.FollowUp.Outcome, Row.FollowUp.Notes);

    private async Task SaveAsync()
    {
        _saving = true;
        var result = await Handler.RecordAsync(new FollowUpInput(Row.Id, Row.IsInquiry, _contacted, _outcome, _notes), CancellationToken.None);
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
