using EllieAppointment.Api;
using EllieAppointment.Application.Hosting;
using EllieAppointment.Infrastructure;
using EllieAppointment.Infrastructure.Persistence;
using EllieAppointment.Migrations;
using EllieAppointment.Web.Clients;
using EllieAppointment.Web.Components;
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

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseSerilogRequestLogging();
app.UseClientResolution();

app.MapStaticAssets();
app.MapEllieApi();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("DemoData:Seed"))
{
    await app.Services.GetRequiredService<DemoDataSeeder>()
        .SeedAsync(app.Services.GetRequiredService<HostSettings>().RootDomain, CancellationToken.None);
}

await app.RunAsync();
