using EllieAppointment.Application.Site;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Branding;
using EllieAppointment.Infrastructure.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EllieAppointment.Infrastructure.Tests.Branding;

/// <summary>
/// Isolation tests for <see cref="ClientTheme"/>: a client's site reads only its own theme, the app role can never
/// write one, and only the super-admin's system access saves them.
/// </summary>
public sealed class ThemeIsolationTests(PostgresFixture postgres)
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_client_sees_only_its_own_theme()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var clientA = await data.CreateClientAsync(_cancellationToken);
        var clientB = await data.CreateClientAsync(_cancellationToken);
        await SaveThemeAsync(data, clientA.Id, SiteDesign.Bold, "logo-a");
        await SaveThemeAsync(data, clientB.Id, SiteDesign.Elegant, "logo-b");

        await using var context = await data.ForClientAsync(clientA.Id, _cancellationToken);

        (await context.ClientThemes.Select(theme => theme.ClientId).ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await context.ClientThemes.IgnoreQueryFilters().Select(theme => theme.ClientId).ToListAsync(_cancellationToken)).Should().Equal(clientA.Id);
        (await DataAccess.QueryAsync<Guid>(context, "SELECT client_id FROM client_themes", _cancellationToken)).Should().Equal(clientA.Id);

        var store = data.ForClient<IThemeStore>(clientA.Id);
        (await store.LoadAsync(_cancellationToken))!.Design.Should().Be(SiteDesign.Bold);
        (await store.FindImageKeyAsync(BrandingImage.Logo, _cancellationToken)).Should().Be("logo-a");
    }

    [Fact]
    public async Task Without_a_client_there_is_no_theme()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await SaveThemeAsync(data, client.Id, SiteDesign.Bold, "logo");

        await using var context = await data.ForClientAsync(null, _cancellationToken);

        (await DataAccess.QueryAsync<long>(context, "SELECT count(*) FROM client_themes", _cancellationToken)).Should().Equal(0L);
        var store = data.ForClient<IThemeStore>(null);
        (await store.LoadAsync(_cancellationToken)).Should().BeNull();
        (await store.FindImageKeyAsync(BrandingImage.Logo, _cancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task A_client_without_a_saved_theme_shows_the_default()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);

        var theme = await data.ForClient<IThemeStore>(client.Id).LoadAsync(_cancellationToken);

        theme!.ClientId.Should().Be(client.Id);
        theme.Design.Should().Be(SiteDesign.Fresh);
    }

    [Fact]
    public async Task The_app_role_cannot_write_any_theme_not_even_its_own()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        await SaveThemeAsync(data, client.Id, SiteDesign.Bold, "logo");
        await using var context = await data.ForClientAsync(client.Id, _cancellationToken);

        var update = () => context.Database.ExecuteSqlAsync($"UPDATE client_themes SET logo_key = 'other' WHERE client_id = {client.Id}", _cancellationToken);
        var insert = () => context.Database.ExecuteSqlAsync(
            $"INSERT INTO client_themes (id, client_id, design, primary_color, background_color, text_color, updated_utc) VALUES ({Guid.CreateVersion7()}, {client.Id}, 'Fresh', '#000000', '#ffffff', '#000000', {DataAccess.Now})",
            _cancellationToken);

        (await update.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
        (await insert.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task The_super_admin_saves_a_theme_and_a_failed_change_saves_nothing()
    {
        await using var data = await DataAccess.CreateAsync(postgres, _cancellationToken);
        var client = await data.CreateClientAsync(_cancellationToken);
        var store = data.Get<IClientAdministrationStore>();

        (await store.UpdateThemeAsync(client.Id, theme =>
        {
            theme.ChangeDesign(SiteDesign.Elegant);
            theme.SetTexts(new ThemeTexts("Welcome", null, null, null));
            return Result.Success;
        }, _cancellationToken)).Succeeded.Should().BeTrue();
        (await store.UpdateThemeAsync(client.Id, theme =>
        {
            theme.ChangeDesign(SiteDesign.Bold);
            return Result.Failure("No.");
        }, _cancellationToken)).Error.Should().Be("No.");

        var (name, saved) = (await store.GetThemeAsync(client.Id, _cancellationToken))!.Value;
        name.Should().Be(client.Name);
        saved.Design.Should().Be(SiteDesign.Elegant);
        saved.HeroHeading.Should().Be("Welcome");
        (await store.GetThemeAsync(Guid.NewGuid(), _cancellationToken)).Should().BeNull();
    }

    private async Task SaveThemeAsync(DataAccess data, Guid clientId, SiteDesign design, string logoKey) =>
        (await data.Get<IClientAdministrationStore>().UpdateThemeAsync(clientId, theme =>
        {
            theme.ChangeDesign(design);
            theme.SetImage(BrandingImage.Logo, logoKey);
            return Result.Success;
        }, _cancellationToken)).Succeeded.Should().BeTrue();
}
