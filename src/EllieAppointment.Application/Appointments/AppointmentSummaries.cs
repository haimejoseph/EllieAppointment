using EllieAppointment.Application.Catalog;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Appointments;

/// <summary>Appointments as their emails and private link describe them.</summary>
internal static class AppointmentSummaries
{
    /// <returns>Null when the branch, staff member, or service line is missing from the catalog.</returns>
    public static AppointmentSummary? Describe(Appointment appointment, LoadedCatalog loaded)
    {
        if (loaded.Catalog.Branches.SingleOrDefault(branch => branch.Id == appointment.BranchId) is not { } branch
            || loaded.Catalog.FindStaff(appointment.StaffId) is not { } member
            || appointment.Services.FirstOrDefault() is not { } line)
        {
            return null;
        }

        var zone = LocalTimes.Zone(loaded.TimeZone);
        var address = string.Join(", ", new[] { branch.AddressLine, branch.City, branch.Province }.Where(part => !string.IsNullOrWhiteSpace(part)));
        return new AppointmentSummary(
            appointment.Id,
            appointment.Status,
            loaded.BusinessName,
            branch.Name,
            branch.Slug,
            address.Length > 0 ? address : null,
            branch.Phone,
            branch.Email,
            member.Name,
            line.ServiceName,
            line.DurationMinutes,
            line.Price is { } price ? AppointmentText.Price(price, loaded.Currency) : null,
            LocalTimes.ToLocal(zone, appointment.StartUtc),
            LocalTimes.ToLocal(zone, appointment.EndUtc),
            appointment.CustomerName,
            appointment.CustomerEmail,
            appointment.CustomerMobile,
            appointment.Notes);
    }
}
