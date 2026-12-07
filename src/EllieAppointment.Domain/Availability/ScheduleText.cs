namespace EllieAppointment.Domain.Availability;

/// <summary>The optional reason on closures, blocked time, and time off.</summary>
public static class ScheduleText
{
    public const int MaxReasonLength = 200;

    public static bool IsValidReason(string? reason) => reason is null || reason.Trim().Length <= MaxReasonLength;

    internal static string? Clean(string? reason) =>
        !IsValidReason(reason) ? throw new ArgumentException($"A reason is at most {MaxReasonLength} characters.", nameof(reason))
        : string.IsNullOrWhiteSpace(reason) ? null
        : reason.Trim();
}
