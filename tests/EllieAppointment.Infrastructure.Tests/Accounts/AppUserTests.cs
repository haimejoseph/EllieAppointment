using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Accounts;

namespace EllieAppointment.Infrastructure.Tests.Accounts;

public sealed class AppUserTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_user_name_is_the_email()
    {
        var user = new AppUser(" ana@example.com ", " Ana Cruz ", AccountKind.Owner, Guid.NewGuid(), _now);

        user.UserName.Should().Be("ana@example.com");
        user.Email.Should().Be("ana@example.com");
        user.FullName.Should().Be("Ana Cruz");
        user.SecurityStamp.Should().NotBeNullOrEmpty();
    }

    [Theory]
    [InlineData(AccountKind.Owner)]
    [InlineData(AccountKind.BranchManager)]
    public void Client_users_need_a_client(AccountKind kind)
    {
        var act = () => new AppUser("ana@example.com", "Ana", kind, clientId: null, _now);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void The_super_admin_has_no_client()
    {
        var act = () => new AppUser("me@example.com", "Me", AccountKind.SuperAdmin, Guid.NewGuid(), _now);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void An_empty_client_id_is_refused()
    {
        var act = () => new AppUser("ana@example.com", "Ana", AccountKind.Owner, Guid.Empty, _now);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_name_is_required(string fullName)
    {
        var act = () => new AppUser("ana@example.com", fullName, AccountKind.Owner, Guid.NewGuid(), _now);

        act.Should().Throw<ArgumentException>();
    }
}
