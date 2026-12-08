using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Appointments;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>
/// A client's home page: hero, about, services, branches, and the contact form. The wording is plain placeholder text
/// until the designs and client text of Phase 8. A sent message redirects to <c>/?sent=1#contact</c>, so reloading the
/// page does not send it again.
/// </summary>
public partial class ClientHome
{
    private const int MaxMessageLength = Inquiry.MaxMessageLength;

    [SupplyParameterFromQuery(Name = "sent")]
    private string? SentQuery { get; set; }

    [SupplyParameterFromForm(FormName = "contact")]
    private ContactForm Input { get; set; } = default!;

    [Inject]
    private ContactHandler ContactHandler { get; set; } = default!;

    private SiteOverview? _site;
    private bool _sent;
    private string? _error;

    private bool TakesAppointments => _site!.Branches.Any(branch => branch.Services.Count > 0);

    private string Description => TakesAppointments
        ? $"Make an appointment with {_site!.BusinessName} online."
        : _site!.BusinessName;

    protected override async Task OnInitializedAsync()
    {
        Input ??= new();
        _site = await Site.LoadAsync(Aborted);
        if (_site is null)
        {
            Navigation.NotFound();
            return;
        }

        _sent = SentQuery == "1" && !HttpMethods.IsPost(HttpContext.Request.Method);
    }

    private async Task SendAsync()
    {
        var message = new ContactMessage(Input.BranchId, Input.Name, Input.Email, Input.Mobile, Input.Message, Input.AcceptPrivacy, Input.Website);
        var sent = await ContactHandler.SendAsync(message, Aborted);
        if (sent.Succeeded)
        {
            Navigation.NavigateTo("/?sent=1#contact");
            return;
        }

        _error = sent.Error;
    }

    private sealed class ContactForm
    {
        public string? Name { get; set; }

        public string? Email { get; set; }

        public string? Mobile { get; set; }

        public Guid? BranchId { get; set; }

        public string? Message { get; set; }

        public bool AcceptPrivacy { get; set; }

        /// <summary>The honeypot: people never see it, so it stays empty.</summary>
        public string? Website { get; set; }
    }
}
