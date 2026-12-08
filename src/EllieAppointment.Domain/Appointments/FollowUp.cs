namespace EllieAppointment.Domain.Appointments;

public enum FollowUpOutcome
{
    /// <summary>Nothing recorded yet.</summary>
    None,

    /// <summary>They made an appointment after all.</summary>
    Booked,

    NotInterested,

    NoReply,

    Other,
}

/// <summary>
/// What the business recorded after contacting someone on the follow-up list: an unfinished request, a cancelled or
/// missed appointment, or an inquiry. Follow-up is manual in v1; nothing here sends a message.
/// </summary>
/// <param name="Contacted">Whether someone has contacted the person.</param>
/// <param name="Outcome">What came of it.</param>
/// <param name="Notes">Plain text for the business; never shown to customers.</param>
/// <param name="UpdatedUtc">When it was last changed; null when never recorded.</param>
public sealed record FollowUp(bool Contacted, FollowUpOutcome Outcome, string? Notes, DateTimeOffset? UpdatedUtc)
{
    public const int MaxNotesLength = 1000;

    public static FollowUp None { get; } = new(false, FollowUpOutcome.None, null, null);

    public static Result<FollowUp> Create(bool contacted, FollowUpOutcome outcome, string? notes, DateTimeOffset now)
    {
        if (!Enum.IsDefined(outcome))
        {
            return Result.Failure<FollowUp>("Choose an outcome from the list.");
        }

        if (notes?.Trim().Length > MaxNotesLength)
        {
            return Result.Failure<FollowUp>($"Notes are at most {MaxNotesLength} characters.");
        }

        return Result.Of(new FollowUp(contacted, outcome, string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(), now.ToUniversalTime()));
    }
}
