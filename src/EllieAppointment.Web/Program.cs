using EllieAppointment.Api;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Infrastructure;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Migrations;
using EllieAppointment.Web;
using EllieAppointment.Web.Accounts;
using EllieAppointment.Web.Appointments;
using EllieAppointment.Web.Branding;
using EllieAppointment.Web.Catalog;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Components;
using EllieAppointment.Web.Posts;
using EllieAppointment.Web.Security;
using EllieAppointment.Web.Site;
using MudBlazor.Services;
using Serilog;
using Serilog.Formatting.Compact;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, logger) =>
{
    logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext();

    // Readable text locally; one JSON object per line when deployed, so log tools can search by field.
    if (builder.Environment.IsDevelopment())
    {
        logger.WriteTo.Console();
    }
    else
    {
        logger.WriteTo.Console(new RenderedCompactJsonFormatter());
    }
});

builder.Services.AddClientResolution();
builder.Services.AddInfrastructure(MigrationsAssembly.Instance);
builder.Services.AddEllieApi();
builder.Services.AddApplicationHandlers();
builder.Services.AddAdminAccounts(builder.Environment);
builder.Services.AddRateLimits();
builder.Services.AddSecurityHeaders(builder.Environment);
builder.Services.AddPersistedDataProtection();
builder.Services.AddSiteOutputCache();
builder.Services.AddMudServices();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

if (args is [SuperAdminCommand.Name, ..])
{
    return await SuperAdminCommand.RunAsync(app.Services, args, Console.Out);
}

app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseSerilogRequestLogging(options => RequestLogging.Configure(options, app.Services));
app.UseCookiePolicy();
app.UseAuthentication();
app.UseClientResolution();
app.UseRateLimiter();
app.UseAuthorization();
app.UseAntiforgery();
app.UseOutputCache();

app.MapStaticAssets();
app.MapEllieApi();
app.MapAccountEndpoints();
app.MapSuperAdminEndpoints();
app.MapStaffPhotos();
app.MapThemeAssets();
app.MapPostImages();
app.MapSitemap();
app.MapBrandingPreview();
app.MapPostPreview();
app.MapFollowUpExport();
app.MapCustomerDataDownload();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("DemoData:Seed"))
{
    await app.Services.GetRequiredService<DemoDataSeeder>()
        .SeedAsync(app.Services.GetRequiredService<HostSettings>().RootDomain, CancellationToken.None);
}

await app.RunAsync();
return 0;
