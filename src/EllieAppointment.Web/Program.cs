using EllieAppointment.Api;
using EllieAppointment.Application.Clients;
using EllieAppointment.Infrastructure;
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

builder.Services.AddScoped<ClientContext>();
builder.Services.AddScoped<IClientContext>(services => services.GetRequiredService<ClientContext>());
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

app.MapStaticAssets();
app.MapEllieApi();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
