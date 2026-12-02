using EllieAppointment.Infrastructure.Files;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

namespace EllieAppointment.Infrastructure.Tests.Files;

public sealed class LocalFileStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"ellie-storage-test-{Guid.NewGuid():N}");
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_file_is_stored_under_its_client_with_a_random_name_and_read_back()
    {
        var storage = Storage();
        var clientId = Guid.NewGuid();

        var key = await storage.SaveAsync(clientId, "receipts", ".pdf", new MemoryStream("%PDF-1"u8.ToArray()), _cancellationToken);

        key.Should().MatchRegex($"^{clientId}/receipts/[0-9a-f]{{32}}\\.pdf$");
        File.Exists(Path.Combine(_root, clientId.ToString(), "receipts", Path.GetFileName(key))).Should().BeTrue();
        await using var read = (await storage.OpenReadAsync(key, _cancellationToken))!;
        using var reader = new StreamReader(read);
        (await reader.ReadToEndAsync(_cancellationToken)).Should().Be("%PDF-1");
    }

    [Fact]
    public async Task A_deleted_file_is_gone()
    {
        var storage = Storage();
        var key = await storage.SaveAsync(Guid.NewGuid(), "receipts", ".png", new MemoryStream([1, 2, 3]), _cancellationToken);

        await storage.DeleteAsync(key, _cancellationToken);

        (await storage.OpenReadAsync(key, _cancellationToken)).Should().BeNull();
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("00000000-0000-0000-0000-000000000000/receipts/../../x.pdf")]
    [InlineData("/etc/passwd")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("not-a-guid/receipts/0123456789abcdef0123456789abcdef.pdf")]
    public async Task Keys_that_are_not_storage_keys_are_refused(string key)
    {
        var open = () => Storage().OpenReadAsync(key, _cancellationToken);

        await open.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData("Receipts", ".pdf")]
    [InlineData("../x", ".pdf")]
    [InlineData("receipts", "pdf")]
    [InlineData("receipts", ".p/df")]
    public async Task Folders_and_extensions_are_checked(string folder, string extension)
    {
        var save = () => Storage().SaveAsync(Guid.NewGuid(), folder, extension, new MemoryStream(), _cancellationToken);

        await save.Should().ThrowAsync<ArgumentException>();
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private LocalFileStorage Storage() =>
        new(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LocalFileStorage.RootKey] = _root }).Build(),
            new HostingEnvironment { EnvironmentName = Environments.Development, ContentRootPath = AppContext.BaseDirectory });
}
