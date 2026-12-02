using System.Net.Http.Headers;
using EllieAppointment.Application.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EllieAppointment.Infrastructure.Email;

internal static class EmailServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IEmailSender"/> for the provider in <c>Email:Provider</c>. The settings are checked at
    /// startup, so a server without a Resend key does not start rather than failing on the first email.
    /// </summary>
    public static IServiceCollection AddEmail(this IServiceCollection services)
    {
        services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.Section).ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();

        services.AddHttpClient<ResendEmailSender>((serviceProvider, httpClient) =>
        {
            var resend = serviceProvider.GetRequiredService<IOptions<EmailOptions>>().Value.Resend;
            httpClient.BaseAddress = resend.BaseAddress;
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", resend.ApiKey);
            httpClient.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddSingleton<FileEmailSender>();

        services.AddTransient<IEmailSender>(serviceProvider =>
            serviceProvider.GetRequiredService<IOptions<EmailOptions>>().Value.Provider switch
            {
                EmailProvider.Resend => serviceProvider.GetRequiredService<ResendEmailSender>(),
                EmailProvider.File => serviceProvider.GetRequiredService<FileEmailSender>(),
                var provider => throw new InvalidOperationException($"Unknown email provider {provider}."),
            });

        return services;
    }
}
