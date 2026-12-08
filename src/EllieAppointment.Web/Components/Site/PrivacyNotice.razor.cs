using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>The Philippine Data Privacy Act notice shown wherever the site collects personal details.</summary>
public partial class PrivacyNotice
{
    [Parameter, EditorRequired]
    public string BusinessName { get; set; } = "";

    /// <summary>"appointment request" or "message".</summary>
    [Parameter]
    public string Purpose { get; set; } = "request";
}
