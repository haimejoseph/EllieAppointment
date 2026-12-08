using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Web.Appointments;
using EllieAppointment.Web.Components.Admin.Appointments;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Pages;

public partial class FollowUpsPage
{
    private const int DefaultDaysBack = 30;
    private const int MaxAboutLength = 80;

    private IReadOnlyList<BranchDetails> _branches = [];
    private FollowUpReport _report = new([], false);
    private Guid? _branchId;
    private FollowUpKind? _kind;
    private bool? _contacted;
    private DateTime? _from;
    private DateTime? _to;
    private DateTime _today;

    [Inject]
    private FollowUpsHandler Handler { get; set; } = default!;

    [Inject]
    private AppointmentsHandler Appointments { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private RetentionSettings Retention { get; set; } = default!;

    private string RetentionText => Retention.UnfinishedRequestMonths == 1 ? "1 month" : $"{Retention.UnfinishedRequestMonths} months";

    private string ExportHref => FollowUpExport.Href(_branchId, From, To, _kind, _contacted);

    private DateOnly From => DateOnly.FromDateTime(_from ?? _today);

    private DateOnly To => DateOnly.FromDateTime(_to ?? _from ?? _today);

    protected override async Task OnInitializedAsync()
    {
        _branches = await Handler.BranchesAsync(CancellationToken.None);
        _today = (await Appointments.TodayAsync(CancellationToken.None)).ToDateTime(TimeOnly.MinValue);
        (_from, _to) = (_today.AddDays(-DefaultDaysBack), _today);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_branches.Count > 0)
        {
            _report = await Handler.ListAsync(new FollowUpQuery(_branchId, From, To, _kind, _contacted), CancellationToken.None);
        }
    }

    private static string About(FollowUpRow row)
    {
        if (row.ServiceName is not null)
        {
            var when = row.LocalStart is { } start ? $", {AppointmentDisplay.Date(start)} {AppointmentDisplay.Time(start)}" : "";
            return $"{row.ServiceName} with {row.StaffName}{when}";
        }

        var message = row.Message ?? "";
        return message.Length > MaxAboutLength ? $"{message[..MaxAboutLength]}…" : message;
    }

    private Task BranchChangedAsync(Guid? branchId)
    {
        _branchId = branchId;
        return LoadAsync();
    }

    private Task KindChangedAsync(FollowUpKind? kind)
    {
        _kind = kind;
        return LoadAsync();
    }

    private Task ContactedChangedAsync(bool? contacted)
    {
        _contacted = contacted;
        return LoadAsync();
    }

    private Task FromChangedAsync(DateTime? from)
    {
        _from = from;
        if (_to < _from)
        {
            _to = _from;
        }

        return LoadAsync();
    }

    private Task ToChangedAsync(DateTime? to)
    {
        _to = to;
        if (_from > _to)
        {
            _from = _to;
        }

        return LoadAsync();
    }

    private async Task EditAsync(FollowUpRow row)
    {
        var parameters = new DialogParameters { [nameof(FollowUpDialog.Row)] = row };
        var dialog = await Dialogs.ShowAsync<FollowUpDialog>(row.Name, parameters, new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        if (await dialog.Result is { Canceled: false })
        {
            await LoadAsync();
        }
    }
}
