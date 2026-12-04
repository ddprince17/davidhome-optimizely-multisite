using System.Text.RegularExpressions;
using Alloy;
using DavidHome.Optimizely.MultiSite;
using EPiServer.Cms.UI.AspNetIdentity;
using EPiServer.Data;
using EPiServer.DependencyInjection;
using EPiServer.Scheduler;
using EPiServer.Web.Routing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.SqlClient;

var state = Environment.GetEnvironmentVariable("ALLOY_STATE")
    ?? throw new InvalidOperationException("Start the Alloy fixture with tests/browser/run.sh.");
var password = Environment.GetEnvironmentVariable("ALLOY_EDITOR_PASSWORD")
    ?? throw new InvalidOperationException("Missing test editor password.");
var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ConnectionStrings__EPiServerDB"));
if (!Regex.IsMatch(connection.InitialCatalog, "^Alloy(12|13)_[a-f0-9]{24}$") ||
    connection.UserID != connection.InitialCatalog)
{
    throw new InvalidOperationException("The fixture requires its own disposable database and login.");
}

AppDomain.CurrentDomain.SetData("DataDirectory", state);
using var host = Host.CreateDefaultBuilder(args)
    .ConfigureCmsDefaults()
    .ConfigureWebHostDefaults(web => web
        .UseUrls("http://127.0.0.1:0")
        .ConfigureServices(services =>
        {
            services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(state, "keys")));
            services.Configure<SchedulerOptions>(options => options.Enabled = false);
            services.Configure<DataAccessOptions>(options => options.CreateDatabaseSchema = true);
            services.AddCmsAspNetIdentity<ApplicationUser>().AddCms();
#if CMS12
            services.AddDavidHomeMultiSiteCms12();
#else
            services.AddDavidHomeMultiSiteCms13();
#endif
        })
        .Configure(app =>
        {
            app.ApplicationServices.GetRequiredService<IWebHostEnvironment>()
                .AddDavidHomeMultiSiteFileProvider(app.ApplicationServices.GetRequiredService<IMultiSiteCmsService>());
            app.UseStaticFiles();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseEndpoints(endpoints => endpoints.MapContent());
        }))
    .Build();

await host.StartAsync();
try
{
    var addresses = host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>();
    var port = new Uri(addresses.Addresses.Single()).Port;
    using var scope = host.Services.CreateScope();
    await AlloySeed.PublishAsync(scope.ServiceProvider, state, password, port);
}
catch
{
    await host.StopAsync();
    throw;
}
await host.WaitForShutdownAsync();
