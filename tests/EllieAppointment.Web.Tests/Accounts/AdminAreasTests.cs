using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Accounts;
using EllieAppointment.Web.Accounts;

namespace EllieAppointment.Web.Tests.Accounts;

public sealed class AdminAreasTests
{
    [Theory]
    [InlineData("/admin/settings?tab=2", AccountKind.Owner, "/admin/settings?tab=2")]
    [InlineData("/admin", AccountKind.BranchManager, "/admin")]
    [InlineData("/super/clients", AccountKind.SuperAdmin, "/super/clients")]
    [InlineData(null, AccountKind.Owner, "/admin")]
    [InlineData("", AccountKind.SuperAdmin, "/super")]
    [InlineData("/super/clients", AccountKind.Owner, "/admin")]
    [InlineData("/admin", AccountKind.SuperAdmin, "/super")]
    [InlineData("/administrator", AccountKind.Owner, "/admin")]
    [InlineData("/admin/login", AccountKind.Owner, "/admin")]
    [InlineData("https://evil.example.com/admin", AccountKind.Owner, "/admin")]
    [InlineData("//evil.example.com/admin", AccountKind.Owner, "/admin")]
    [InlineData("/\\evil.example.com/admin", AccountKind.Owner, "/admin")]
    [InlineData("/admin\r\nLocation: https://evil.example.com", AccountKind.Owner, "/admin")]
    public void Only_local_paths_in_the_users_own_area_are_returned_to(string? returnUrl, AccountKind kind, string expected)
    {
        AdminAreas.SafeReturnUrl(returnUrl, kind).Should().Be(expected);
    }

    [Theory]
    [InlineData("/super", "/super/login")]
    [InlineData("/super/clients?x=1", "/super/login")]
    [InlineData("/admin", "/admin/login")]
    [InlineData("/superb", "/admin/login")]
    [InlineData(null, "/admin/login")]
    public void Each_area_has_its_own_sign_in_page(string? path, string expected)
    {
        AdminAreas.LoginForPath(path).Should().Be(expected);
    }

    [Fact]
    public void Set_password_tokens_survive_the_link()
    {
        var token = "CfDJ8+/abc==";

        var link = AccountLinks.SetPassword(new Uri("https://admin.example.com"), Guid.Empty, token);

        link.AbsoluteUri.Should().StartWith("https://admin.example.com/account/set-password?userId=");
        var code = System.Web.HttpUtility.ParseQueryString(link.Query)["code"];
        AccountLinks.DecodeToken(code).Should().Be(token);
        AccountLinks.DecodeToken("not base64 at all!").Should().BeNull();
    }
}
