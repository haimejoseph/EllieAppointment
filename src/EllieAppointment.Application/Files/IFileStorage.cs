namespace EllieAppointment.Application.Files;

/// <summary>
/// Private file storage (receipts, later images), outside the web root. Files are namespaced per client
/// (<c>{clientId}/{folder}/{random name}</c>) and are only ever served through endpoints that check access.
/// </summary>
public interface IFileStorage
{
    /// <param name="clientId">The client the file belongs to.</param>
    /// <param name="folder">Lowercase letters only, such as <c>receipts</c>.</param>
    /// <param name="extension">With the dot, such as <c>.pdf</c>, from the detected file type.</param>
    /// <param name="content">The file's bytes.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>The key to open or delete the file later.</returns>
    Task<string> SaveAsync(Guid clientId, string folder, string extension, Stream content, CancellationToken cancellationToken);

    /// <returns>The file, or null when it does not exist.</returns>
    Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);

    /// <summary>Deletes every file of the client except those in <paramref name="keepFolders"/>.</summary>
    Task DeleteClientFilesAsync(Guid clientId, IReadOnlyCollection<string> keepFolders, CancellationToken cancellationToken);
}

/// <param name="FileName">The name the browser sent; used only for display after cleaning.</param>
/// <param name="Content">The bytes, already limited in size by the page that read them.</param>
public sealed record UploadedFile(string FileName, byte[] Content);
