using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Web.Security;

/// <summary>
/// The keys that sign sign-in cookies, anti-forgery tokens, and password-reset and invite links are kept on disk
/// under <c>DataProtection:KeysPath</c> (default <c>App_Data/keys</c> under the content root, never <c>wwwroot</c>).
/// Without this they live in memory or a user profile, so a restart or a new container would sign everyone out and
/// break the links already emailed. The folder must survive deployments (a Docker volume) and be in backups.
/// </summary>
public static class DataProtectionKeys
{
    public const string KeysPathKey = "DataProtection:KeysPath";
    public const string ApplicationName = "EllieAppointment";

    public static IServiceCollection AddPersistedDataProtection(this IServiceCollection services)
    {
        services.AddDataProtection().SetApplicationName(ApplicationName);

        // Read when first used, not now, so settings added after registration (tests) still apply.
        services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(serviceProvider =>
        {
            var configuration = serviceProvider.GetRequiredService<IConfiguration>();
            var environment = serviceProvider.GetRequiredService<IHostEnvironment>();
            var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();
            var path = Path.GetFullPath(configuration[KeysPathKey] is { Length: > 0 } configured ? configured : "App_Data/keys", environment.ContentRootPath);
            return new ConfigureOptions<KeyManagementOptions>(options =>
                options.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(path), loggerFactory));
        });

        return services;
    }
}
