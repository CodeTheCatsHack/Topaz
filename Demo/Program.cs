using Microsoft.AspNetCore.DataProtection;
using Topaz.Demo;

var builder = WebApplication.CreateBuilder(args);
var port = builder.Configuration.GetValue("DemoPort", 52847);
builder.WebHost.UseStaticWebAssets();
builder.WebHost.ConfigureKestrel(server => server.Listen(System.Net.IPAddress.Loopback, port));
builder.Services.AddHostFiltering(options => options.AllowedHosts = ["127.0.0.1", "localhost"]);
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddScoped<Measurements>();

var app = builder.Build();
app.UseHostFiltering();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapGet("/example.xlsx", () => Results.File(Workbooks.Example(), Workbooks.Mime, "topaz-example.xlsx"));
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
