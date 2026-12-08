using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Site;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>The customer cancels their appointment through the private link, after confirming.</summary>
public partial class CancelAppointment
{
    [Parameter]
    public string Token { get; set; } = "";

    [Inject]
    private ManageAppointmentHandler Handler { get; set; } = default!;

    private SiteOverview? _site;
    private ManagedAppointment? _managed;
    private string? _error;

    protected override async Task OnInitializedAsync()
    {
        KeepPrivate();
        _site = await Site.LoadAsync(Aborted);
        _managed = _site is null ? null : await Handler.FindAsync(Token, Aborted);
        if (_managed is null)
        {
            Navigation.NotFound();
            return;
        }

        if (!_managed.CanChange && !HttpMethods.IsPost(HttpContext.Request.Method))
        {
            _error = _managed.Appointment.Status == Domain.Appointments.AppointmentStatus.Confirmed
                ? ManageAppointmentHandler.NotOnline
                : "This appointment can no longer be changed.";
        }
    }

    private async Task CancelAsync()
    {
        var cancelled = await Handler.CancelAsync(Token, Aborted);
        if (cancelled.Succeeded)
        {
            Navigation.NavigateTo($"{SiteAreas.Manage(Token)}?done=cancelled");
            return;
        }

        _error = cancelled.Error;
    }
}
