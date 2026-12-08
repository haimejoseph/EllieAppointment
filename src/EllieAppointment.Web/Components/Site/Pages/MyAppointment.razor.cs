using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Appointments;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>
/// The private link from the confirmation email. The token in the address is the only key, so the page is kept out of
/// caches, search engines, and other sites' referrer headers. An unknown, expired, or other client's token is a 404.
/// </summary>
public partial class MyAppointment
{
    [Parameter]
    public string Token { get; set; } = "";

    [SupplyParameterFromQuery(Name = "new")]
    private string? NewQuery { get; set; }

    [SupplyParameterFromQuery(Name = "sent")]
    private string? SentQuery { get; set; }

    [Inject]
    private AppointmentRequestHandler Handler { get; set; } = default!;

    private SiteOverview? _site;
    private AppointmentSummary? _appointment;

    private bool IsNew => NewQuery == "1" && _appointment?.Status == AppointmentStatus.Confirmed;

    private bool ConfirmationNotSent => SentQuery == "0";

    private string StatusText => _appointment!.Status switch
    {
        AppointmentStatus.Confirmed => "Confirmed",
        AppointmentStatus.Cancelled => "Cancelled",
        AppointmentStatus.Completed => "Completed",
        AppointmentStatus.NoShow => "Missed",
        _ => "Not confirmed",
    };

    protected override async Task OnInitializedAsync()
    {
        KeepPrivate();
        _site = await Site.LoadAsync(Aborted);
        _appointment = _site is null ? null : await Handler.FindByManageTokenAsync(Token, Aborted);
        if (_appointment is null)
        {
            Navigation.NotFound();
        }
    }
}
