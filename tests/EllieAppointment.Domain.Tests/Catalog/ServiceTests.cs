using EllieAppointment.Domain.Catalog;

namespace EllieAppointment.Domain.Tests.Catalog;

public sealed class ServiceTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 7, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_service_is_active_with_no_buffers_or_price()
    {
        var service = new Service("  Haircut ", 45, _now);

        (service.Name, service.DurationMinutes, service.IsActive).Should().Be(("Haircut", 45, true));
        (service.BufferBeforeMinutes, service.BufferAfterMinutes, service.Price, service.Description).Should().Be((0, 0, (decimal?)null, (string?)null));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-15)]
    [InlineData(Service.MaxDurationMinutes + 1)]
    public void A_duration_must_be_positive_and_at_most_twelve_hours(int minutes)
    {
        Service.IsValidDuration(minutes).Should().BeFalse();
        var create = () => new Service("Haircut", minutes, _now);
        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_name_is_required(string? name)
    {
        Service.IsValidName(name).Should().BeFalse();
        Service.IsValidName(new string('x', Service.MaxNameLength + 1)).Should().BeFalse();
        Service.IsValidName(new string('x', Service.MaxNameLength)).Should().BeTrue();
    }

    [Fact]
    public void Buffers_and_price_have_limits()
    {
        Service.IsValidBuffer(-1).Should().BeFalse();
        Service.IsValidBuffer(Service.MaxBufferMinutes + 1).Should().BeFalse();
        Service.IsValidBuffer(0).Should().BeTrue();
        Service.IsValidPrice(-0.01m).Should().BeFalse();
        Service.IsValidPrice(Service.MaxPrice + 1).Should().BeFalse();
        Service.IsValidPrice(null).Should().BeTrue();
    }

    [Fact]
    public void Prices_are_kept_to_cents_and_an_empty_description_is_none()
    {
        var service = new Service("Haircut", 45, _now);

        service.SetPrice(350.555m);
        service.Describe("  ");
        service.SetBuffers(5, 10);

        service.Price.Should().Be(350.56m);
        service.Description.Should().BeNull();
        (service.BufferBeforeMinutes, service.BufferAfterMinutes).Should().Be((5, 10));
    }
}
