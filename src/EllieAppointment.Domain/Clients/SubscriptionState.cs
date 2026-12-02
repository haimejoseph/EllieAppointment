namespace EllieAppointment.Domain.Clients;

/// <summary>Where a client stands with payment on a given day. Shown to the super-admin; it never changes access.</summary>
public enum SubscriptionState
{
    /// <summary>More than <see cref="Client.DueSoonDays"/> days before <see cref="Client.PaidUntil"/>.</summary>
    Paid,

    /// <summary>Payment is due within <see cref="Client.DueSoonDays"/> days.</summary>
    DueSoon,

    /// <summary>Past <see cref="Client.PaidUntil"/>, within the grace days.</summary>
    InGrace,

    /// <summary>Past the grace days.</summary>
    Overdue,
}
