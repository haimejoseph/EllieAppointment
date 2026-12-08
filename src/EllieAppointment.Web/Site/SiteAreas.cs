namespace EllieAppointment.Web.Site;

/// <summary>The public appointment pages' addresses. They exist only on a client's own site.</summary>
public static class SiteAreas
{
    public const string Appointment = "/appointment";
    public const string Confirm = "/confirm";
    public const string MyAppointment = "/my-appointment";

    public const string AnyStaff = "any";

    public static bool IsSitePath(PathString path) =>
        path.StartsWithSegments(Appointment) || path.StartsWithSegments(Confirm) || path.StartsWithSegments(MyAppointment);

    public static string Branch(string branchSlug) => $"{Appointment}/{Uri.EscapeDataString(branchSlug)}";

    public static string Service(string branchSlug, Guid serviceId) => $"{Branch(branchSlug)}/{serviceId}";

    public static string Times(string branchSlug, Guid serviceId, Guid? staffId) =>
        $"{Service(branchSlug, serviceId)}/{(staffId is { } id ? id.ToString() : AnyStaff)}";

    public static string ConfirmCode(Guid appointmentId) => $"{Confirm}/{appointmentId}";

    public static string Manage(string token) => $"{MyAppointment}/{token}";

    public static string ManageChange(string token) => $"{Manage(token)}/change";

    public static string ManageCancel(string token) => $"{Manage(token)}/cancel";
}
