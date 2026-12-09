using EllieAppointment.Domain.Clients;

namespace EllieAppointment.Domain.Tests.Clients;

public sealed class ClientTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 8, 30, 0, TimeSpan.FromHours(8));

    [Fact]
    public void A_new_client_is_active_with_Manila_and_PHP_defaults()
    {
        var client = new Client("  Bella Salon ", "bella-salon", _now);

        client.Name.Should().Be("Bella Salon");
        client.Slug.Should().Be("bella-salon");
        client.TimeZone.Should().Be("Asia/Manila");
        client.Currency.Should().Be("PHP");
        client.Status.Should().Be(ClientStatus.Active);
        client.Id.Should().NotBeEmpty();
    }

    [Fact]
    public void The_created_time_is_stored_in_UTC()
    {
        var client = new Client("Bella Salon", "bella-salon", _now);

        client.CreatedUtc.Offset.Should().Be(TimeSpan.Zero);
        client.CreatedUtc.Should().Be(_now);
    }

    [Fact]
    public void Another_IANA_time_zone_and_currency_can_be_chosen()
    {
        var client = new Client("Bella Salon", "bella-salon", _now, "Asia/Singapore", "SGD");

        client.TimeZone.Should().Be("Asia/Singapore");
        client.Currency.Should().Be("SGD");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Not/AZone")]
    [InlineData("Singapore Standard Time")]
    public void A_time_zone_that_is_not_IANA_is_rejected(string timeZone)
    {
        var act = () => new Client("Bella Salon", "bella-salon", _now, timeZone);

        act.Should().Throw<ArgumentException>().WithParameterName("timeZone");
    }

    [Theory]
    [InlineData("php")]
    [InlineData("PH")]
    [InlineData("PHPX")]
    public void A_currency_that_is_not_three_capital_letters_is_rejected(string currency)
    {
        var act = () => new Client("Bella Salon", "bella-salon", _now, currency: currency);

        act.Should().Throw<ArgumentException>().WithParameterName("currency");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_name_is_required(string name)
    {
        var act = () => new Client(name, "bella-salon", _now);

        act.Should().Throw<ArgumentException>().WithParameterName("name");
    }

    [Fact]
    public void An_invalid_slug_is_rejected()
    {
        var act = () => new Client("Bella Salon", "Bella Salon", _now);

        act.Should().Throw<ArgumentException>().WithParameterName("slug");
    }

    [Fact]
    public void A_domain_hostname_is_normalized()
    {
        var domain = new ClientDomain("Bella-Salon.LOCALHOST.", _now, isPrimary: true, isVerified: true);

        domain.Hostname.Should().Be("bella-salon.localhost");
    }

    [Fact]
    public void A_client_has_no_staff_limit_until_the_super_admin_sets_one()
    {
        var client = new Client("Bella Salon", "bella-salon", _now);
        client.StaffLimit.Should().BeNull();

        client.SetStaffLimit(5);
        client.StaffLimit.Should().Be(5);
        client.SetStaffLimit(null);
        client.StaffLimit.Should().BeNull();

        var tooLow = () => client.SetStaffLimit(0);
        tooLow.Should().Throw<ArgumentException>();
        Client.IsValidStaffLimit(Client.MaxStaffLimit + 1).Should().BeFalse();
    }

    [Fact]
    public void The_posts_module_has_an_optional_storage_limit()
    {
        var client = new Client("Bella", "bella", _now);
        client.PostsEnabled.Should().BeFalse();

        client.SetPostsModule(true, 500);

        (client.PostsEnabled, client.PostStorageMegabytes).Should().Be((true, (int?)500));
        Client.IsValidPostStorageMegabytes(null).Should().BeTrue();
        Client.IsValidPostStorageMegabytes(0).Should().BeFalse();
        var act = () => client.SetPostsModule(true, Client.MaxPostStorageMegabytes + 1);
        act.Should().Throw<ArgumentException>();
    }
}
