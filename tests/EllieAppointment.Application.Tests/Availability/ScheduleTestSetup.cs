using EllieAppointment.Application.Accounts;
using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Tests.Appointments;
using EllieAppointment.Application.Tests.Catalog;
using EllieAppointment.Application.Tests.Email;
using EllieAppointment.Application.Tests.SuperAdmin;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Domain.Branches;
using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Application.Tests.Availability;

/// <summary>
/// A client with two branches, Makati (managed by Mark) and Cebu. Ana and Cara work in Makati, Ben in Cebu. Haircut is
/// offered at both branches and performed by Ana and Ben; Cara only does color. "Now" is Monday 7 December 2026,
/// 10:00 in Manila.
/// </summary>
internal sealed class ScheduleTestSetup
{
    public static readonly DateTimeOffset Now = new(2026, 12, 7, 2, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = new(2026, 12, 7);

    public ScheduleTestSetup()
    {
        Catalog = new FakeCatalogStore(ClientId);
        Schedule = new FakeScheduleStore(Catalog, ClientId);
        Makati = Catalog.AddBranch("Makati");
        Cebu = Catalog.AddBranch("Cebu");
        Catalog.Assignments.Add(new ManagerAssignment(ManagerId, Makati.Id));

        Haircut = Owned(new Service("Haircut", 60, Now));
        var color = Owned(new Service("Hair color", 120, Now));
        Catalog.Services.AddRange([Haircut, color]);
        Catalog.BranchServices.AddRange([Owned(new BranchService(Makati.Id, Haircut.Id, Now)), Owned(new BranchService(Cebu.Id, Haircut.Id, Now)), Owned(new BranchService(Makati.Id, color.Id, Now))]);

        Ana = Owned(new Staff(Makati.Id, "Ana", Now));
        Cara = Owned(new Staff(Makati.Id, "Cara", Now));
        Ben = Owned(new Staff(Cebu.Id, "Ben", Now));
        Catalog.Staff.AddRange([Ana, Cara, Ben]);
        Catalog.StaffServices.AddRange([Owned(new StaffService(Ana.Id, Haircut.Id, Now)), Owned(new StaffService(Ben.Id, Haircut.Id, Now)), Owned(new StaffService(Cara.Id, color.Id, Now))]);
    }

    public Guid ClientId { get; } = Guid.CreateVersion7();

    public Guid ManagerId { get; } = Guid.NewGuid();

    public FakeCatalogStore Catalog { get; }

    public FakeScheduleStore Schedule { get; }

    /// <summary>Starts at <see cref="Now"/>; appointment tests move it.</summary>
    public ManualClock Clock { get; } = new(Now);

    public FakeAppointmentStore Appointments => field ??= new FakeAppointmentStore(Clock);

    /// <summary>Picks the first of the tied people, so tests know who "Any available" gets.</summary>
    public IStaffAssigner Assigner { get; set; } = new FewestAppointmentsAssigner(new FirstRandom());

    public SettableCurrentAdmin CurrentAdmin { get; } = new() { Admin = new CurrentAdminInfo(Guid.NewGuid(), "Olivia Owner", AccountKind.Owner) };

    public FakeAuditLog Audit { get; } = new();

    public Branch Makati { get; }

    public Branch Cebu { get; }

    public Service Haircut { get; }

    public Staff Ana { get; }

    public Staff Cara { get; }

    public Staff Ben { get; }

    public void SignInAsManager() => CurrentAdmin.Admin = new CurrentAdminInfo(ManagerId, "Mark Manager", AccountKind.BranchManager);

    public SlotFinder Slots() => new(Catalog, Schedule, Appointments, Assigner, Clock);

    public BranchScheduleHandler BranchHandler() =>
        new(Schedule, new BranchAccess(CurrentAdmin, Catalog), Slots(), Conflicts(), new FixedClient(ClientId), Audit, Clock);

    public RecordingOutbox Emails { get; } = new();

    public FakeSiteLinks SiteLinks { get; } = new();

    public AppointmentsHandler AppointmentsHandler() =>
        new(Appointments, Appointments, Catalog, Schedule, Slots(), new BranchAccess(CurrentAdmin, Catalog), new FixedClient(ClientId), Audit, Emails, SiteLinks, Clock);

    public FakeAlertRecipients Alerts { get; } = new();

    public ManageAppointmentHandler ManageHandler() => new(Slots(), Appointments, Catalog, Schedule, Alerts, Emails, Clock);

    public AppointmentNoticesHandler NoticesHandler() => new(Appointments, Catalog, SiteLinks, Emails, new NoticeSettings(), Clock);

    public CustomersHandler CustomersHandler() => new(Appointments, Catalog, new BranchAccess(CurrentAdmin, Catalog), Clock);

    public CustomerDataHandler CustomerDataHandler() =>
        new(Appointments, Catalog, new BranchAccess(CurrentAdmin, Catalog), new FixedClient(ClientId), Audit, Clock);

    public StaffScheduleHandler StaffHandler() =>
        new(Schedule, new BranchAccess(CurrentAdmin, Catalog), Conflicts(), new FixedClient(ClientId), Audit, Clock);

    public FollowUpsHandler FollowUpsHandler() =>
        new(Appointments, Appointments, Catalog, new BranchAccess(CurrentAdmin, Catalog), new FixedClient(ClientId), Audit, Clock);

    public AppointmentConflicts Conflicts() => new(Appointments, Catalog, Clock);

    public static WeeklyRange[] Weekdays(int startHour, int endHour) =>
        [.. new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
            .Select(day => new WeeklyRange(day, new TimeOfDayRange(startHour * 60, endHour * 60)))];

    public static DateTime Local(DateOnly date, int hour, int minute = 0) => date.ToDateTime(new TimeOnly(hour, minute));

    private T Owned<T>(T entity)
        where T : Domain.ClientOwnedEntity
    {
        entity.AssignToClient(ClientId);
        return entity;
    }

    /// <summary>Always the lowest choice.</summary>
    private sealed class FirstRandom : Random
    {
        public override int Next(int maxValue) => 0;
    }
}
