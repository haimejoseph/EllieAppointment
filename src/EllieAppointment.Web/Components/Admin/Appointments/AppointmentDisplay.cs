using System.Globalization;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Domain.Appointments;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Appointments;

/// <summary>How the admin screens write appointment times and color their statuses.</summary>
public static class AppointmentDisplay
{
    private static readonly CultureInfo _culture = CultureInfo.InvariantCulture;

    /// <summary>"Tue 8 Dec 2026, 10:00 to 11:00".</summary>
    public static string When(AppointmentView appointment) =>
        $"{appointment.LocalStart.ToString("ddd d MMM yyyy, HH:mm", _culture)} to {appointment.LocalEnd.ToString("HH:mm", _culture)}";

    /// <summary>"10:00 to 11:00".</summary>
    public static string Times(AppointmentView appointment) => $"{appointment.LocalStart.ToString("HH:mm", _culture)} to {appointment.LocalEnd.ToString("HH:mm", _culture)}";

    /// <summary>"8 Dec 2026, 09:12".</summary>
    public static string Created(AppointmentView appointment) => Created(appointment.LocalCreated);

    /// <summary>"8 Dec 2026, 09:12".</summary>
    public static string Created(DateTime local) => local.ToString("d MMM yyyy, HH:mm", _culture);

    /// <summary>"Tue 8 Dec 2026".</summary>
    public static string Date(DateTime local) => local.ToString("ddd d MMM yyyy", _culture);

    public static string Time(DateTime local) => local.ToString("HH:mm", _culture);

    public static Color StatusColor(AppointmentView appointment) => appointment.Status switch
    {
        AppointmentStatus.Confirmed => Color.Primary,
        AppointmentStatus.Completed => Color.Success,
        AppointmentStatus.Unverified when appointment.HoldsTime => Color.Info,
        AppointmentStatus.NoShow => Color.Warning,
        AppointmentStatus.Cancelled => Color.Error,
        _ => Color.Default,
    };

    /// <summary>Statuses an admin can filter by, with their names.</summary>
    public static IReadOnlyList<(AppointmentStatus Status, string Name)> Statuses { get; } =
    [
        (AppointmentStatus.Confirmed, "Confirmed"),
        (AppointmentStatus.Completed, "Completed"),
        (AppointmentStatus.NoShow, "No-show"),
        (AppointmentStatus.Cancelled, "Cancelled"),
        (AppointmentStatus.Unverified, "Waiting for code"),
        (AppointmentStatus.Expired, "Not verified"),
    ];
}
