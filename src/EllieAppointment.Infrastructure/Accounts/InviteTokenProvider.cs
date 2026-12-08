using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Infrastructure.Accounts;

/// <summary>
/// Invite links last 7 days, longer than password-reset links. A separate provider, because Identity gives every
/// token from one provider the same lifespan. Setting the password changes the security stamp, so a link works once.
/// </summary>
public sealed class InviteTokenProvider(
    IDataProtectionProvider dataProtectionProvider,
    IOptions<InviteTokenProviderOptions> options,
    ILogger<DataProtectorTokenProvider<AppUser>> logger)
    : DataProtectorTokenProvider<AppUser>(dataProtectionProvider, options, logger)
{
    public const string ProviderName = "Invite";
    public const string Purpose = "AcceptInvite";

    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);
}

public sealed class InviteTokenProviderOptions : DataProtectionTokenProviderOptions
{
    public InviteTokenProviderOptions()
    {
        Name = InviteTokenProvider.ProviderName;
        TokenLifespan = InviteTokenProvider.Lifetime;
    }
}
