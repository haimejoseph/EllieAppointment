using System.Globalization;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site.Pages;

/// <summary>
/// The customer's details for the chosen time. Sending them holds the time and emails a code; the server checks the
/// branch, service, staff member, and time again, whatever the form or the address say.
/// </summary>
public partial class AppointmentDetails
{
    [Parameter]
    public string BranchSlug { get; set; } = "";

    [Parameter]
    public Guid ServiceId { get; set; }

    [Parameter]
    public string StaffKey { get; set; } = "";

    /// <summary>The chosen start on the client's clock, <c>2026-12-08T09:30</c>.</summary>
    [SupplyParameterFromQuery(Name = "time")]
    private string? TimeQuery { get; set; }

    [SupplyParameterFromForm(FormName = "appointment-details")]
    private DetailsInput Input { get; set; } = default!;

    [Inject]
    private SlotFinder SlotFinder { get; set; } = default!;

    [Inject]
    private AppointmentRequestHandler Handler { get; set; } = default!;

    [Inject]
    private AppointmentSettings Settings { get; set; } = default!;

    private SiteOverview? _site;
    private SiteBranch? _branch;
    private SiteService? _service;
    private SiteStaff? _staff;
    private DateTime? _localStart;
    private DateTimeOffset _start;
    private bool _isFree;
    private bool _slotTaken;
    private string? _error;
    private (int Step, int Steps) _step;

    private int HoldMinutes => Settings.HoldMinutes;

    private string TimesHref => _localStart is { } local
        ? $"{SiteAreas.Times(_branch!.Slug, _service!.Id, _staff?.Id)}?month={local.ToString(ChooseTime.MonthFormat, CultureInfo.InvariantCulture)}&date={local.ToString(ChooseTime.DateFormat, CultureInfo.InvariantCulture)}"
        : SiteAreas.Times(_branch!.Slug, _service!.Id, _staff?.Id);

    protected override async Task OnInitializedAsync()
    {
        Input ??= new();
        KeepPrivate();

        _site = await Site.LoadAsync(Aborted);
        _branch = _site?.FindBranch(BranchSlug);
        _service = _branch?.FindService(ServiceId);
        if (_site is null || _branch is null || _service is null
            || !ChooseTime.TryFindStaff(_service, StaffKey, out _staff)
            || !DateTime.TryParseExact(TimeQuery, ChooseTime.TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            Navigation.NotFound();
            return;
        }

        _step = StepOf(_site, 4);
        _localStart = local;
        _start = LocalTimes.ToUtc(LocalTimes.Zone(_site.TimeZone), local);

        // A post goes to the handler even when the time was taken meanwhile, so the details are kept for follow-up.
        if (!HttpMethods.IsPost(HttpContext.Request.Method))
        {
            var choice = await SlotFinder.ChooseAsync(_branch.Id, _service.Id, _staff?.Id, _start, Aborted);
            _isFree = choice.Succeeded && choice.Value!.Slot is not null;
        }
        else
        {
            _isFree = true;
        }
    }

    private async Task HoldAsync()
    {
        var request = new AppointmentRequest(
            _branch!.Id,
            _service!.Id,
            _staff?.Id,
            _start,
            Input.Name,
            Input.Email,
            Input.Mobile,
            Input.Notes,
            Input.AcceptPrivacy,
            Input.Website);
        var held = await Handler.HoldAsync(request, Aborted);
        if (held.Succeeded)
        {
            var notSent = held.Value!.CodeSent ? "" : "?sent=0";
            Navigation.NavigateTo($"{SiteAreas.ConfirmCode(held.Value.AppointmentId)}{notSent}");
            return;
        }

        _error = held.Error;
        _slotTaken = held.Error == AppointmentRequestHandler.SlotTaken;
    }

    private sealed class DetailsInput
    {
        public string? Name { get; set; }

        public string? Email { get; set; }

        public string? Mobile { get; set; }

        public string? Notes { get; set; }

        public bool AcceptPrivacy { get; set; }

        /// <summary>The honeypot: people never see it, so it stays empty.</summary>
        public string? Website { get; set; }
    }
}
