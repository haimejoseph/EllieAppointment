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

    /// <summary>"moved" or "cancelled" after the customer's own change.</summary>
    [SupplyParameterFromQuery(Name = "done")]
    private string? DoneQuery { get; set; }

    [Inject]
    private ManageAppointmentHandler Handler { get; set; } = default!;

    private SiteOverview? _site;
    private ManagedAppointment? _managed;
    private AppointmentSummary? _appointment;

    private bool IsNew => NewQuery == "1" && _appointment?.Status == AppointmentStatus.Confirmed;

    private bool ConfirmationNotSent => SentQuery == "0";

    private bool IsConfirmed => _appointment?.Status == AppointmentStatus.Confirmed;

    private string CutoffText => _managed!.CutoffHours == 1 ? "1 hour" : $"{_managed.CutoffHours} hours";

    private string? DoneText => DoneQuery switch
    {
        "moved" when _appointment?.Status == AppointmentStatus.Confirmed => "Your appointment is changed. We emailed you the new details.",
        "cancelled" when _appointment?.Status == AppointmentStatus.Cancelled => "Your appointment is cancelled. We emailed you a confirmation.",
        _ => null,
    };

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
        _managed = _site is null ? null : await Handler.FindAsync(Token, Aborted);
        _appointment = _managed?.Appointment;
        if (_appointment is null)
        {
            Navigation.NotFound();
        }
    }
}
