namespace EllieAppointment.Application.Hosting;

public enum HostKind
{
    /// <summary>Not ours: answered with 404.</summary>
    Unknown,

    /// <summary>The product domain itself.</summary>
    Platform,

    /// <summary>The central admin address. The client, if any, comes from the signed-in user.</summary>
    Admin,

    /// <summary>A verified hostname of one client.</summary>
    Client,
}

/// <param name="Kind">What the host is.</param>
/// <param name="ClientId">The client, for a client host.</param>
/// <param name="IsClientActive">False when the client is suspended or cancelled.</param>
public sealed record HostResolution(HostKind Kind, Guid? ClientId = null, bool IsClientActive = true)
{
    public static HostResolution Unknown { get; } = new(HostKind.Unknown);

    public static HostResolution Platform { get; } = new(HostKind.Platform);

    public static HostResolution Admin { get; } = new(HostKind.Admin);

    public static HostResolution ForClient(Guid clientId, bool isActive = true) => new(HostKind.Client, clientId, isActive);
}
