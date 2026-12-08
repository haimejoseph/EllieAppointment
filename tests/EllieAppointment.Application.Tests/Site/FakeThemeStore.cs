using EllieAppointment.Application.Site;
using EllieAppointment.Domain.Branding;

namespace EllieAppointment.Application.Tests.Site;

internal sealed class FakeThemeStore(ClientTheme? theme) : IThemeStore
{
    public ClientTheme? Theme { get; set; } = theme;

    public Task<ClientTheme?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Theme);

    public Task<string?> FindImageKeyAsync(BrandingImage image, CancellationToken cancellationToken) => Task.FromResult(Theme?.ImageKey(image));
}
