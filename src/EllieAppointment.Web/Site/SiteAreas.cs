namespace EllieAppointment.Web.Site;

/// <summary>The public site's own addresses (appointments, posts, the policies, the sitemap). They exist only on a client's own site.</summary>
public static class SiteAreas
{
    public const string Appointment = "/appointment";
    public const string Confirm = "/confirm";
    public const string MyAppointment = "/my-appointment";
    public const string Posts = "/posts";
    public const string Sitemap = "/sitemap.xml";
    public const string Robots = "/robots.txt";
    public const string Privacy = "/privacy";
    public const string Terms = "/terms";

    public const string AnyStaff = "any";

    public static bool IsSitePath(PathString path) =>
        path.StartsWithSegments(Appointment) || path.StartsWithSegments(Confirm) || path.StartsWithSegments(MyAppointment)
        || path.StartsWithSegments(Posts) || path == Sitemap || path == Robots
        || path.StartsWithSegments(Privacy) || path.StartsWithSegments(Terms);

    public static string Branch(string branchSlug) => $"{Appointment}/{Uri.EscapeDataString(branchSlug)}";

    public static string Service(string branchSlug, Guid serviceId) => $"{Branch(branchSlug)}/{serviceId}";

    public static string Times(string branchSlug, Guid serviceId, Guid? staffId) =>
        $"{Service(branchSlug, serviceId)}/{(staffId is { } id ? id.ToString() : AnyStaff)}";

    public static string ConfirmCode(Guid appointmentId) => $"{Confirm}/{appointmentId}";

    public static string Manage(string token) => $"{MyAppointment}/{token}";

    public static string ManageChange(string token) => $"{Manage(token)}/change";

    public static string ManageCancel(string token) => $"{Manage(token)}/cancel";

    public static string Post(string slug) => $"{Posts}/{Uri.EscapeDataString(slug)}";

    public static string PostsPage(int page) => page <= 1 ? Posts : $"{Posts}?page={page}";
}
