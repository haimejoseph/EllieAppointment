using System.Text.RegularExpressions;
using EllieAppointment.Application.Files;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace EllieAppointment.Infrastructure.Files;

/// <summary>
/// Files on the server's disk, under <c>Storage:Root</c> (default <c>App_Data/files</c> under the content root,
/// never <c>wwwroot</c>). Every key is checked against the exact shape this class creates, so a key can never point
/// outside the storage folder or into another client's folder by accident.
/// </summary>
internal sealed partial class LocalFileStorage(IConfiguration configuration, IHostEnvironment environment) : IFileStorage
{
    public const string RootKey = "Storage:Root";

    private string Root => Path.GetFullPath(configuration[RootKey] is { Length: > 0 } root ? root : "App_Data/files", environment.ContentRootPath);

    public async Task<string> SaveAsync(Guid clientId, string folder, string extension, Stream content, CancellationToken cancellationToken)
    {
        if (clientId == Guid.Empty || !Folder().IsMatch(folder) || !Extension().IsMatch(extension))
        {
            throw new ArgumentException("Files are stored per client, in a lowercase folder, with a known extension.");
        }

        var key = $"{clientId}/{folder}/{Guid.NewGuid():N}{extension}";
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await content.CopyToAsync(file, cancellationToken);
        return key;
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken)
    {
        var path = PathFor(key);
        return Task.FromResult<Stream?>(File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read) : null);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        File.Delete(PathFor(key));
        return Task.CompletedTask;
    }

    public Task DeleteClientFilesAsync(Guid clientId, IReadOnlyCollection<string> keepFolders, CancellationToken cancellationToken)
    {
        if (clientId == Guid.Empty)
        {
            throw new ArgumentException("Files are stored per client.", nameof(clientId));
        }

        var clientFolder = new DirectoryInfo(Path.Combine(Root, clientId.ToString()));
        if (!clientFolder.Exists)
        {
            return Task.CompletedTask;
        }

        foreach (var folder in clientFolder.EnumerateDirectories().Where(folder => !keepFolders.Contains(folder.Name)))
        {
            folder.Delete(recursive: true);
        }

        return Task.CompletedTask;
    }

    private string PathFor(string key)
    {
        if (!Key().IsMatch(key))
        {
            throw new ArgumentException("Not a storage key.", nameof(key));
        }

        return Path.Combine(Root, key.Replace('/', Path.DirectorySeparatorChar));
    }

    [GeneratedRegex("^[a-z]{1,30}$")]
    private static partial Regex Folder();

    [GeneratedRegex(@"^\.[a-z0-9]{1,5}$")]
    private static partial Regex Extension();

    [GeneratedRegex(@"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/[a-z]{1,30}/[0-9a-f]{32}\.[a-z0-9]{1,5}$")]
    private static partial Regex Key();
}
