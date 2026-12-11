using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>
/// A client's home page (<see cref="HomeContent"/>) with its working contact form. A sent message redirects to
/// <c>/?sent=1#contact</c>, so reloading the page does not send it again.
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

    [Inject]
    private SiteListing Listing { get; set; } = default!;

    private IReadOnlyList<ListedBranch> _branches = [];

    private string HomeUrl => Absolute("/");

    /// <summary>The hero picture, else the logo, for shared links and search results.</summary>
    private string? ShareImage
    {
        get
        {
            var media = ThemeAssets.Live(_site!.Look);
            var path = media.Hero ?? media.Logo;
            return path is null ? null : Absolute(path);
        }
    }

    protected override async Task OnInitializedAsync()
    {
        Input ??= new();
        _site = await Site.LoadAsync(Aborted);
        if (_site is null)
        {
            Navigation.NotFound();
            return;
        }

        _branches = await Listing.LoadAsync(Aborted);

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
