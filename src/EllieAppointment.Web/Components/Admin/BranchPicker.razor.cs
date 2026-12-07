using EllieAppointment.Application.ClientAdmin;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin;

public partial class BranchPicker
{
    [Parameter, EditorRequired]
    public IReadOnlyList<BranchDetails> Branches { get; set; } = [];

    [Parameter]
    public IReadOnlyCollection<Guid> Selected { get; set; } = [];

    [Parameter]
    public EventCallback<IReadOnlyCollection<Guid>> SelectedChanged { get; set; }

    private Task ToggleAsync(Guid branchId, bool isChecked)
    {
        Selected = isChecked ? [.. Selected.Append(branchId).Distinct()] : [.. Selected.Where(id => id != branchId)];
        return SelectedChanged.InvokeAsync(Selected);
    }
}
