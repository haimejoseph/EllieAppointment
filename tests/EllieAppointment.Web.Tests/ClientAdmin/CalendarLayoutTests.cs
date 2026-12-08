using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Domain.Appointments;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Web.Components.Admin.Appointments;

namespace EllieAppointment.Web.Tests.ClientAdmin;

public sealed class CalendarLayoutTests
{
    private static readonly DateOnly _monday = new(2026, 12, 7);
    private static readonly StaffChoice _ana = new(Guid.NewGuid(), "Ana");
    private static readonly StaffChoice _ben = new(Guid.NewGuid(), "Ben");

    [Fact]
    public void A_day_has_a_column_per_staff_member_spanning_the_open_hours_and_appointments()
    {
        var view = View([Appointment(_ana, _monday, "07:30", "08:30"), Appointment(_ben, _monday, "10:00", "11:00")]);

        var grid = CalendarLayout.Day(view, _monday);

        grid.Should().BeEquivalentTo(new { FirstHour = 7, LastHour = 17 }, "the grid starts at the early appointment and ends with the hours");
        grid.Columns.Select(column => column.Title).Should().Equal("Ana", "Ben");
        grid.Columns[0].Blocks.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Top = 30.0, Height = 60.0, Left = 0.0, Width = 100.0 });
        grid.Columns[0].Open.Should().Equal((120.0, 480.0));
    }

    [Fact]
    public void Overlapping_appointments_in_a_week_column_share_its_width()
    {
        var view = View([Appointment(_ana, _monday, "10:00", "11:00"), Appointment(_ben, _monday, "10:30", "11:30"), Appointment(_ana, _monday, "11:00", "12:00")]);

        var monday = CalendarLayout.Week(view, _monday).Columns[0];

        monday.Blocks.Select(block => (block.Left, block.Width)).Should().Equal((0.0, 50.0), (50.0, 50.0), (0.0, 50.0));
    }

    [Fact]
    public void An_appointment_past_midnight_ends_at_the_bottom_of_its_day()
    {
        var late = Appointment(_ana, _monday, "23:00", "00:00") with { LocalEnd = _monday.AddDays(1).ToDateTime(new TimeOnly(0, 30)) };

        var grid = CalendarLayout.Day(View([late]), _monday);

        grid.LastHour.Should().Be(24);
        grid.Columns[0].Blocks.Single().Height.Should().Be(60);
    }

    [Fact]
    public void Weeks_start_on_monday()
    {
        CalendarLayout.WeekOf(new DateOnly(2026, 12, 13)).Should().Be(_monday);
        CalendarLayout.WeekOf(_monday).Should().Be(_monday);
    }

    private static CalendarView View(IReadOnlyList<AppointmentView> appointments) => new(
        new BranchDetails(Guid.NewGuid(), "Main", "main", null, null, null, null, null, null, true),
        "Asia/Manila",
        _monday,
        [_ana, _ben],
        Enumerable.Range(0, 7).ToDictionary(day => _monday.AddDays(day), _ => (IReadOnlyList<TimeOfDayRange>)[TimeOfDayRange.Parse("09:00", "17:00")]),
        appointments);

    private static AppointmentView Appointment(StaffChoice staff, DateOnly date, string start, string end) => new(
        Guid.NewGuid(), Guid.NewGuid(), "Main", staff.Id, staff.Name, Guid.NewGuid(), "Haircut", 60, null,
        AppointmentStatus.Confirmed, null,
        date.ToDateTime(TimeOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture)), date.ToDateTime(TimeOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture)), date.ToDateTime(TimeOnly.MinValue),
        null, "Juan", "juan@example.com", "0917", null, true, false, FollowUp.None);
}
