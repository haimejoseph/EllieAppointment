namespace EllieAppointment.Domain.Availability;

/// <summary>
/// A branch's rules for when customers can make and cancel appointments. Set by the owner or the branch's managers.
/// Buffers are not here: they belong to each service.
/// </summary>
/// <param name="MinimumNoticeMinutes">How long before its start an appointment can still be made.</param>
/// <param name="CancellationCutoffHours">How long before its start a customer can still cancel or reschedule.</param>
/// <param name="MaxDaysAhead">How many days ahead customers can make an appointment; today is day 0.</param>
/// <param name="SlotIntervalMinutes">The step between start times offered, counted from midnight (09:00, 09:30, ...).</param>
public sealed record AppointmentRules(int MinimumNoticeMinutes, int CancellationCutoffHours, int MaxDaysAhead, int SlotIntervalMinutes)
{
    public const int MaxNoticeMinutes = 30 * 24 * 60;
    public const int MaxCancellationCutoffHours = 30 * 24;
    public const int MaxBookingDays = 365;

    public static AppointmentRules Default { get; } = new(MinimumNoticeMinutes: 120, CancellationCutoffHours: 24, MaxDaysAhead: 60, SlotIntervalMinutes: 30);

    /// <summary>Each divides a day evenly, so start times line up the same way every day.</summary>
    public static IReadOnlyList<int> SlotIntervals { get; } = [5, 10, 15, 20, 30, 45, 60, 90, 120];

    /// <returns>Why the rules cannot be used, in words for the person setting them, or null when they are fine.</returns>
    public string? Problem() =>
        MinimumNoticeMinutes is < 0 or > MaxNoticeMinutes ? $"Minimum notice is 0 to {MaxNoticeMinutes / 60} hours."
        : CancellationCutoffHours is < 0 or > MaxCancellationCutoffHours ? $"The cancellation cutoff is 0 to {MaxCancellationCutoffHours} hours."
        : MaxDaysAhead is < 1 or > MaxBookingDays ? $"Customers can book 1 to {MaxBookingDays} days ahead."
        : !SlotIntervals.Contains(SlotIntervalMinutes) ? $"Choose a slot interval of {string.Join(", ", SlotIntervals)} minutes."
        : null;
}
