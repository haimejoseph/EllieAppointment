namespace EllieAppointment.Application.Clients;

/// <summary>
/// The client the current request or circuit works for: from the request host on public pages, from the
/// signed-in user in the admin area. Null when there is none (the admin address before sign-in, the product page),
/// and then client-owned data can be neither read nor saved.
/// </summary>
public interface IClientContext
{
    Guid? ClientId { get; }
}
