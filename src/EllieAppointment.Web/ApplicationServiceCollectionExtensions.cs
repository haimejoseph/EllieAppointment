using EllieAppointment.Application.Appointments;
using EllieAppointment.Application.Availability;
using EllieAppointment.Application.Catalog;
using EllieAppointment.Application.ClientAdmin;
using EllieAppointment.Application.Email;
using EllieAppointment.Application.Posts;
using EllieAppointment.Application.Site;
using EllieAppointment.Application.SuperAdmin;
using EllieAppointment.Application.SuperAdmin.Payments;
using EllieAppointment.Domain.Availability;
using EllieAppointment.Web.Background;

namespace EllieAppointment.Web;

public static class ApplicationServiceCollectionExtensions
{
    public const string AppointmentsSection = "Appointments";
    public const string RetentionMonthsKey = "Retention:UnfinishedRequestMonths";
    public const string DailyWarningKey = "Email:DailyWarningAt";
    public const string ReminderHoursKey = "Reminders:HoursBefore";
    public const string PostsSection = "Posts";

    /// <summary>
    /// The Application layer's handlers, and the background jobs that run them. Registered here because Application
    /// has no dependency-injection package. Scoped: a request or an interactive circuit gets its own.
    /// Appointment settings come from the <c>Appointments</c> section (<c>HoldMinutes</c>, <c>MaxRequestsPerEmailPerHour</c>),
    /// reminders from <c>Reminders:HoursBefore</c> (24), the daily email warning from <c>Email:DailyWarningAt</c> (80),
    /// and the Posts module's limits from the <c>Posts</c> section (<c>MaxImagesPerPost</c>, <c>StorageMegabytes</c>,
    /// <c>UploadsPerMinute</c>).
    /// </summary>
    public static IServiceCollection AddApplicationHandlers(this IServiceCollection services)
    {
        services.AddSingleton(serviceProvider => new EmailLimits(
            serviceProvider.GetRequiredService<IConfiguration>().GetValue(DailyWarningKey, new EmailLimits().DailyWarningAt)));
        services.AddSingleton<OutboxSignal>();
        services.AddSingleton<IOutboxSignal>(serviceProvider => serviceProvider.GetRequiredService<OutboxSignal>());
        services.AddScoped<IEmailOutbox, EmailOutbox>();
        services.AddScoped<OutboxDispatcher>();
        services.AddHostedService<EmailOutboxJob>();
        services.AddScoped<CreateClientHandler>();
        services.AddScoped<ClientSettingsHandler>();
        services.AddScoped<ClientErasureHandler>();
        services.AddScoped<ClientDomainsHandler>();
        services.AddScoped<ClientAccountsHandler>();
        services.AddScoped<OverdueClientsHandler>();
        services.AddScoped<PaymentsHandler>();
        services.AddScoped<PaymentsExport>();
        services.AddScoped<ClientDataExport>();
        services.AddScoped<BrandingHandler>();
        services.AddSingleton(serviceProvider =>
        {
            var section = serviceProvider.GetRequiredService<IConfiguration>().GetSection(PostsSection);
            var defaults = new PostSettings();
            return new PostSettings(
                section.GetValue(nameof(PostSettings.MaxImagesPerPost), defaults.MaxImagesPerPost),
                section.GetValue(nameof(PostSettings.StorageMegabytes), defaults.StorageMegabytes),
                section.GetValue(nameof(PostSettings.UploadsPerMinute), defaults.UploadsPerMinute));
        });
        services.AddMemoryCache();
        services.AddSingleton<Branding.BrandingPreviews>();
        services.AddScoped<BranchAccess>();
        services.AddScoped<BranchesHandler>();
        services.AddScoped<BranchManagersHandler>();
        services.AddScoped<ServicesHandler>();
        services.AddScoped<StaffHandler>();
        services.AddScoped<SlotFinder>();
        services.AddSingleton<IStaffAssigner>(new FewestAppointmentsAssigner(Random.Shared));
        services.AddSingleton(serviceProvider =>
        {
            var section = serviceProvider.GetRequiredService<IConfiguration>().GetSection(AppointmentsSection);
            var defaults = new AppointmentSettings();
            return new AppointmentSettings(
                section.GetValue(nameof(AppointmentSettings.HoldMinutes), defaults.HoldMinutes),
                section.GetValue(nameof(AppointmentSettings.MaxRequestsPerEmailPerHour), defaults.MaxRequestsPerEmailPerHour));
        });
        services.AddSingleton(serviceProvider => new RetentionSettings(
            serviceProvider.GetRequiredService<IConfiguration>().GetValue(RetentionMonthsKey, new RetentionSettings().UnfinishedRequestMonths)));
        services.AddScoped<AppointmentRequestHandler>();
        services.AddScoped<ManageAppointmentHandler>();
        services.AddScoped<AppointmentsHandler>();
        services.AddScoped<CustomersHandler>();
        services.AddScoped<CustomerDataHandler>();
        services.AddScoped<AppointmentConflicts>();
        services.AddScoped<FollowUpsHandler>();
        services.AddScoped<SiteDirectory>();
        services.AddScoped<SiteListing>();
        services.AddScoped<SitePosts>();
        services.AddScoped<PostsHandler>();
        services.AddSingleton(serviceProvider => new Application.Files.UploadThrottle(
            serviceProvider.GetRequiredService<PostSettings>().UploadsPerMinute, serviceProvider.GetRequiredService<TimeProvider>()));
        services.AddScoped<ContactHandler>();
        services.AddScoped<Site.CurrentSite>();
        services.AddScoped<BranchScheduleHandler>();
        services.AddScoped<StaffScheduleHandler>();
        services.AddHostedService<OverdueClientsJob>();
        services.AddScoped<RetentionHandler>();
        services.AddHostedService<RetentionJob>();
        services.AddSingleton(serviceProvider => new NoticeSettings(
            serviceProvider.GetRequiredService<IConfiguration>().GetValue(ReminderHoursKey, new NoticeSettings().ReminderHoursBefore)));
        services.AddScoped<AppointmentUpkeepHandler>();
        services.AddScoped<AppointmentNoticesHandler>();
        services.AddHostedService<AppointmentUpkeepJob>();
        return services;
    }
}
