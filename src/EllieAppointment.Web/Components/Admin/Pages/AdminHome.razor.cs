using EllieAppointment.Application.ClientAdmin;
using Microsoft.AspNetCore.Components;

namespace EllieAppointment.Web.Components.Admin.Pages;

public partial class AdminHome
{
    [Inject]
    private BranchAccess Access { get; set; } = default!;

    private IReadOnlyList<BranchDetails> _branches = [];

    protected override async Task OnInitializedAsync() => _branches = await Access.VisibleBranchesAsync(CancellationToken.None);
}
