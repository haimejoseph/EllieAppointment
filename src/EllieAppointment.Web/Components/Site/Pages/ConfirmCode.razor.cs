using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>
/// Where the customer enters the emailed code. The page shows nothing that identifies the customer, because anyone
/// with its address can open it; the code itself is what proves the email address.
/// </summary>
public partial class ConfirmCode
{
    [Parameter]
    public Guid AppointmentId { get; set; }

    /// <summary>"0" when the first code could not be emailed.</summary>
    [SupplyParameterFromQuery(Name = "sent")]
    private string? SentQuery { get; set; }

    [SupplyParameterFromForm(FormName = "code")]
    private CodeInput Input { get; set; } = default!;

    [Inject]
    private AppointmentRequestHandler Handler { get; set; } = default!;

    private const int CodeLength = Secrets.CodeLength;

    private SiteOverview? _site;
    private PendingRequest? _pending;
    private string? _message;
    private string? _error;
    private (int Step, int Steps) _step;

    protected override async Task OnInitializedAsync()
    {
        Input ??= new();
        KeepPrivate();

        _site = await Site.LoadAsync(Aborted);
        _pending = _site is null ? null : await Handler.FindPendingAsync(AppointmentId, Aborted);
        if (_site is null || _pending is null)
        {
            Navigation.NotFound();
            return;
        }

        _step = StepOf(_site, 5);
        if (HttpMethods.IsPost(HttpContext.Request.Method))
        {
            return;
        }

        _error = _pending switch
        {
            { Status: AppointmentStatus.Confirmed } => "This appointment is already confirmed. The confirmation email has a link to see it.",
            { IsHolding: false } => "This request has expired. Please choose a time again.",
            _ when SentQuery == "0" => "We could not send the code just now. Please use \"send a new code\" below.",
            _ => null,
        };
    }

    private async Task ConfirmAsync()
    {
        var confirmed = await Handler.EnterCodeAsync(AppointmentId, Input.Code, new Uri(Navigation.BaseUri), Aborted);
        if (confirmed.Succeeded)
        {
            var notSent = confirmed.Value!.ConfirmationSent ? "" : "&sent=0";
            Navigation.NavigateTo($"{SiteAreas.Manage(confirmed.Value.ManageToken)}?new=1{notSent}");
            return;
        }

        _error = confirmed.Error;
        await RefreshAsync();
    }

    private async Task ResendAsync()
    {
        var resent = await Handler.ResendCodeAsync(AppointmentId, Aborted);
        if (resent.Succeeded)
        {
            _message = $"We sent a new code to {_pending!.MaskedEmail}. The earlier code no longer works.";
        }
        else
        {
            _error = resent.Error;
        }

        await RefreshAsync();
    }

    /// <summary>The request after a code or a resend: it may have been released or confirmed meanwhile.</summary>
    private async Task RefreshAsync() => _pending = await Handler.FindPendingAsync(AppointmentId, Aborted) ?? _pending;

    private sealed class CodeInput
    {
        public string? Code { get; set; }
    }
}
