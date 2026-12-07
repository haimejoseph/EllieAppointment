using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Tests.Catalog;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Availability;

namespace EllieAppointment.Application.Tests.Availability;

/// <summary>
/// One client's schedule in memory, over the branches and staff of a <see cref="FakeCatalogStore"/>. Like the real
/// store, rows are kept only when a change succeeds.
/// </summary>
internal sealed class FakeScheduleStore(FakeCatalogStore catalog, Guid clientId) : IScheduleStore
{
    public List<BranchHours> BranchHours { get; } = [];

    public List<StaffHours> StaffHours { get; } = [];

    public List<SpecialHours> SpecialHours { get; } = [];

    public List<BranchClosure> Closures { get; } = [];

    public List<BranchBlockedTime> BlockedTimes { get; } = [];

    public List<StaffTimeOff> TimeOff { get; } = [];

    public Task<ClientSchedule?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult<ClientSchedule?>(Schedule());

    public Task<Result> UpdateAsync(Func<ClientSchedule, Result> change, CancellationToken cancellationToken)
    {
        var schedule = Schedule();
        var result = change(schedule);
        if (result.Succeeded)
        {
            Apply(BranchHours, schedule);
            Apply(StaffHours, schedule);
            Apply(SpecialHours, schedule);
            Apply(Closures, schedule);
            Apply(BlockedTimes, schedule);
            Apply(TimeOff, schedule);
        }

        return Task.FromResult(result);
    }

    private static void Apply<T>(List<T> rows, ClientSchedule schedule)
    {
        rows.RemoveAll(row => schedule.Removed.Contains(row as Domain.ClientOwnedEntity));
        rows.AddRange(schedule.Added.OfType<T>());
    }

    private ClientSchedule Schedule() =>
        new(clientId, "Asia/Manila", catalog.Branches, catalog.Staff, BranchHours, StaffHours, SpecialHours, Closures, BlockedTimes, TimeOff);
}
