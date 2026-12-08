using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Site;

/// <summary>A field people never see. The form's model binds it by <see cref="FieldName"/>, such as <c>Input.Website</c>.</summary>
public partial class Honeypot
{
    [Parameter, EditorRequired]
    public string FieldName { get; set; } = "";
}
