using EllieAppointment.Web.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace EllieAppointment.Web.Tests.Security;

public sealed class DataProtectionKeysTests(WebAppFactory app)
{
    [Fact]
    public void Keys_are_kept_in_the_configured_folder_and_read_again_after_a_restart()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"ellie-keys-{Guid.NewGuid():N}");
        try
        {
            string token;
            using (var first = app.WithConfiguration(DataProtectionKeys.KeysPathKey, folder))
            {
                token = first.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("hello");
            }

            Directory.GetFiles(folder, "key-*.xml").Should().ContainSingle();

            using var restarted = app.WithConfiguration(DataProtectionKeys.KeysPathKey, folder);
            restarted.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Unprotect(token).Should().Be("hello");
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
