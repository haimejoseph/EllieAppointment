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

public sealed record HostResolution(HostKind Kind, Guid? ClientId = null)
{
    public static HostResolution Unknown { get; } = new(HostKind.Unknown);

    public static HostResolution Platform { get; } = new(HostKind.Platform);

    public static HostResolution Admin { get; } = new(HostKind.Admin);

    public static HostResolution ForClient(Guid clientId) => new(HostKind.Client, clientId);
}
