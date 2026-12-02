namespace EllieAppointment.Domain;

/// <summary>
/// Base for every entity that belongs to one client. Persistence filters and row-level security rely on
/// <see cref="ClientId"/>, so it is set once and never changes. Inside a client's request it is filled in on save;
/// code working across clients (seeding, super-admin, jobs) calls <see cref="AssignToClient"/> itself.
/// </summary>
public abstract class ClientOwnedEntity
{
    public Guid ClientId { get; private set; }

    public void AssignToClient(Guid clientId)
    {
        if (clientId == Guid.Empty)
        {
            throw new ArgumentException("A client ID cannot be empty.", nameof(clientId));
        }

        if (ClientId != Guid.Empty && ClientId != clientId)
        {
            throw new InvalidOperationException($"{GetType().Name} already belongs to another client and cannot move.");
        }

        ClientId = clientId;
    }
}
