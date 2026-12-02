using EllieAppointment.Application.Accounts;
using EllieAppointment.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;

namespace EllieAppointment.Web.Accounts;

/// <summary>
/// <c>create-super-admin &lt;email&gt; [full name]</c>: creates a super-admin account without a password and prints a
/// link to set it, valid for a few hours. There is no sign-up page for super-admins on purpose. The authenticator is
/// set up at the first sign-in.
/// </summary>
public static class SuperAdminCommand
{
    public const string Name = "create-super-admin";
    public const string AdminUrlKey = AccountLinks.AdminUrlKey;

    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<string> args, TextWriter output)
    {
        if (args.Count < 2)
        {
            await output.WriteLineAsync($"Usage: {Name} <email> [full name]");
            return 2;
        }

        var configuration = services.GetRequiredService<IConfiguration>();
        if (!Uri.TryCreate(configuration[AdminUrlKey], UriKind.Absolute, out var adminUrl))
        {
            await output.WriteLineAsync($"Set {AdminUrlKey} to the admin address, for example https://admin.example.com.");
            return 2;
        }

        var email = args[1];
        var fullName = args.Count > 2 ? string.Join(' ', args.Skip(2)) : "Super-admin";

        await using var scope = services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();

        AppUser user;
        try
        {
            user = new AppUser(email, fullName, AccountKind.SuperAdmin, clientId: null, now) { EmailConfirmed = true };
        }
        catch (ArgumentException exception)
        {
            await output.WriteLineAsync(exception.Message);
            return 1;
        }

        var result = await userManager.CreateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                await output.WriteLineAsync(error.Description);
            }

            return 1;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        await output.WriteLineAsync($"Super-admin {user.Email} created. Open this link within 3 hours to set the password:");
        await output.WriteLineAsync(AccountLinks.SetPassword(adminUrl, user.Id, token).AbsoluteUri);
        return 0;
    }
}
