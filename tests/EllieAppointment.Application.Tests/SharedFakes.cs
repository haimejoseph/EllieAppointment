using EllieAppointment.Application.Audit;
using EllieAppointment.Application.Clients;
using EllieAppointment.Application.Files;

namespace EllieAppointment.Application.Tests;

internal sealed class FakeFileStorage : IFileStorage
{
    public Dictionary<string, byte[]> Stored { get; } = [];

    public List<string> Deleted { get; } = [];

    public async Task<string> SaveAsync(Guid clientId, string folder, string extension, Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var key = $"{clientId}/{folder}/{Guid.NewGuid():N}{extension}";
        Stored[key] = buffer.ToArray();
        return key;
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken) =>
        Task.FromResult<Stream?>(Stored.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);

    public Task DeleteClientFilesAsync(Guid clientId, IReadOnlyCollection<string> keepFolders, CancellationToken cancellationToken)
    {
        foreach (var key in Stored.Keys.Where(key => key.StartsWith($"{clientId}/") && !keepFolders.Contains(key.Split('/')[1])).ToList())
        {
            Stored.Remove(key);
            Deleted.Add(key);
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        Stored.Remove(key);
        Deleted.Add(key);
        return Task.CompletedTask;
    }
}

internal sealed class FixedClient(Guid clientId) : IClientContext
{
    public Guid? ClientId => clientId;
}

internal sealed class SettableCurrentAdmin : ICurrentAdmin
{
    public CurrentAdminInfo? Admin { get; set; }

    public Task<CurrentAdminInfo?> GetAsync() => Task.FromResult(Admin);
}
