using EPiServer.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using static EPiServer.ServiceLocation.ServiceProviderExtensions;
#if CMS12
using EPiServer.Framework.Cache;
#else
using EPiServer.Applications;
#endif

namespace DavidHome.Optimizely.MultiSite.Tests;

internal static class AdapterTestHost
{
    public const string Editorial = "news.example.test";
    public const string Commerce = "shop.example.test";
    public const string Archive = "archive.example.test";
    public const string Unknown = "unknown.example.test";

    public static IServiceCollection CreateServices()
    {
        var services = new ServiceCollection();
        var sites = new Dictionary<string, string>
        {
            [Editorial] = "Editorial",
            [Commerce] = "Commerce",
            [Archive] = "Archive"
        };

        services.AddScoped(provider =>
        {
            var contexts = provider.GetRequiredService<IHttpContextAccessor>();
            var host = Substitute.For<IRequestHostResolver>();
            host.HostName.Returns(_ => contexts.HttpContext!.Request.Host.Host);
            return host;
        });
#if CMS12
        // SiteDefinition.Current normally consults the CMS request cache before resolving the host.
        services.AddScoped(_ =>
        {
            var cache = Substitute.For<IRequestCache>();
            cache.IsActive.Returns(true);
            return cache;
        });
        services.AddScoped(_ =>
        {
            var resolver = Substitute.For<ISiteDefinitionResolver>();
            foreach (var (host, site) in sites)
            {
                resolver.GetByHostname(host, Arg.Any<bool>()).Returns(new SiteDefinition { Name = site });
            }
            return resolver;
        });
        return services.AddDavidHomeMultiSiteCms12();
#else
        services.AddScoped(provider =>
        {
            var hostResolver = provider.GetRequiredService<IRequestHostResolver>();
            var resolver = Substitute.For<IApplicationResolver>();
            var applications = sites.ToDictionary(site => site.Key, site => new InProcessWebsite(site.Value, new(7)));
            resolver.GetByHostname(Arg.Any<string>(), false).Returns(ApplicationHostResolution.Empty);
            foreach (var (host, application) in applications)
            {
                resolver.GetByHostname(host, false).Returns(new ApplicationHostResolution(application, new ApplicationHost(host)));
            }
            resolver.GetByContext().Returns(_ => applications.GetValueOrDefault(hostResolver.HostName));
            return resolver;
        });
        return services.AddDavidHomeMultiSiteCms13();
#endif
    }
}

internal sealed class AdapterTestRequest : IDisposable
{
    private readonly IServiceScope _scope;
    private readonly IHttpContextAccessor _contexts;

    public AdapterTestRequest(IServiceProvider services, string host)
    {
        _scope = services.CreateServiceLocatorScope();
        Context = new DefaultHttpContext { RequestServices = _scope.ServiceProvider };
        Context.Request.Host = new HostString(host);
        _contexts = services.GetRequiredService<IHttpContextAccessor>();
        _contexts.HttpContext = Context;
    }

    public HttpContext Context { get; }

    public void Dispose()
    {
        _contexts.HttpContext = null;
        _scope.Dispose();
    }
}
