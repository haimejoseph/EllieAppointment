using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin;

public partial class AdminShell
{
    private readonly MudTheme _theme = new()
    {
        PaletteLight = new PaletteLight { Primary = "#4f46e5", AppbarBackground = "#4f46e5" },
    };

    private bool _drawerOpen = true;

    /// <summary>The area's name in the top bar: the client's name, or "Super-admin".</summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = "";

    /// <summary>The area's home page; signing out returns to its sign-in page.</summary>
    [Parameter, EditorRequired]
    public string Home { get; set; } = "";

    [Parameter, EditorRequired]
    public RenderFragment Navigation { get; set; } = default!;

    [Parameter, EditorRequired]
    public RenderFragment ChildContent { get; set; } = default!;
}
