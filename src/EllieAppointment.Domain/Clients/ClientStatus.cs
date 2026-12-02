namespace EllieAppointment.Domain.Clients;

/// <summary>
/// Subscription status. Only <see cref="Active"/> lets owners and branch managers sign in and keeps the public
/// pages open. Changed by the super-admin, never automatically.
/// </summary>
public enum ClientStatus
{
    Active,
    Suspended,
    Cancelled,
}
