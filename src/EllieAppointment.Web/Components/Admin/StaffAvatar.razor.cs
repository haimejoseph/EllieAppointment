using EllieAppointment.Application.Catalog;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin;

public partial class StaffAvatar
{
    [Parameter, EditorRequired]
    public StaffDetails Staff { get; set; } = default!;

    [Parameter]
    public Size Size { get; set; } = Size.Medium;

    private string Initials => string.Concat(Staff.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(part => char.ToUpperInvariant(part[0])));
}
