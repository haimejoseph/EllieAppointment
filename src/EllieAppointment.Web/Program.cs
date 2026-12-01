using EllieAppointment.Infrastructure;
using EllieAppointment.Migrations;
using EllieAppointment.Web.Components;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(MigrationsAssembly.Instance);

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

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
