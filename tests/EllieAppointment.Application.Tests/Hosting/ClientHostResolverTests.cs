using EllieAppointment.Application.Hosting;

namespace EllieAppointment.Application.Tests.Hosting;

public sealed class ClientHostResolverTests
{
    private static readonly Guid _demo1 = Guid.CreateVersion7();

    private readonly FakeHostLookup _lookup = new() { ["demo1.localhost"] = _demo1 };

    private ClientHostResolver Resolver() => new(new HostSettings("localhost", "admin.localhost"), _lookup);

    [Theory]
    [InlineData("demo1.localhost")]
    [InlineData("DEMO1.localhost.")]
    public async Task A_verified_client_hostname_resolves_to_that_client(string host)
    {
        var resolution = await Resolver().ResolveAsync(host, TestContext.Current.CancellationToken);

        resolution.Should().Be(HostResolution.ForClient(_demo1));
    }

    [Theory]
    [InlineData("admin.localhost")]
    [InlineData("Admin.Localhost")]
    public async Task The_admin_address_is_not_tied_to_a_client(string host)
    {
        var resolution = await Resolver().ResolveAsync(host, TestContext.Current.CancellationToken);

        resolution.Should().Be(HostResolution.Admin);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("www.localhost")]
    public async Task The_root_domain_is_the_platform(string host)
    {
        var resolution = await Resolver().ResolveAsync(host, TestContext.Current.CancellationToken);

        resolution.Should().Be(HostResolution.Platform);
    }

    [Theory]
    [InlineData("demo3.localhost")]
    [InlineData("evil.com")]
    [InlineData("127.0.0.1")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("bad_host")]
    public async Task Any_other_host_is_unknown(string? host)
    {
        var resolution = await Resolver().ResolveAsync(host, TestContext.Current.CancellationToken);

        resolution.Should().Be(HostResolution.Unknown);
    }

    [Fact]
    public async Task A_client_hostname_cannot_take_over_the_admin_address()
    {
        _lookup["admin.localhost"] = Guid.CreateVersion7();

        var resolution = await Resolver().ResolveAsync("admin.localhost", TestContext.Current.CancellationToken);

        resolution.Should().Be(HostResolution.Admin);
    }

    [Fact]
    public async Task The_lookup_receives_the_normalized_hostname()
    {
        await Resolver().ResolveAsync("  Demo1.LocalHost. ", TestContext.Current.CancellationToken);

        _lookup.Requested.Should().Equal("demo1.localhost");
    }

    private sealed class FakeHostLookup : Dictionary<string, Guid>, IClientHostLookup
    {
        public List<string> Requested { get; } = [];

        public Task<ClientHostMatch?> FindByVerifiedHostnameAsync(string hostname, CancellationToken cancellationToken)
        {
            Requested.Add(hostname);
            return Task.FromResult(TryGetValue(hostname, out var clientId) ? new ClientHostMatch(clientId, IsActive: true) : null);
        }
    }
}
