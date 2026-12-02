namespace EllieAppointment.Domain.Clients;

/// <summary>
/// Subscription status. Phase 2 adds the rules (sign-in blocked, public pages unavailable); Phase 1 only stores it.
/// </summary>
public enum ClientStatus
{
    Active,
    Suspended,
    Cancelled,
}
