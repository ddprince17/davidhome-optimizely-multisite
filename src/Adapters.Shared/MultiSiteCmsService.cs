using DavidHome.Optimizely.MultiSite;
using EPiServer;
using EPiServer.Core;
using EPiServer.DataAbstraction.RuntimeModel.Internal;
using EPiServer.Web.Routing.Matching;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
#if CMS12
using EPiServer.Web;
#else
using EPiServer.Applications;
#endif

namespace DavidHome.Optimizely.MultiSite.Integration;

public sealed class MultiSiteCmsService(IHttpContextAccessor contexts, IServiceScopeFactory scopes) : IMultiSiteCmsService
{
    public string? GetCurrentSiteName()
    {
#if CMS12
        return SiteDefinition.Current?.Name;
#else
        return WithServices(services => services.GetRequiredService<IApplicationResolver>().GetByContext()?.Name);
#endif
    }

    public string? GetSiteNameByHost(string host) => WithServices(services =>
#if CMS12
        services.GetRequiredService<ISiteDefinitionResolver>().GetByHostname(host, false)?.Name);
#else
        services.GetRequiredService<IApplicationResolver>().GetByHostname(host, false).Application?.Name);
#endif

    public MultiSiteRouteData GetRouteData(HttpContext context)
    {
        var data = context.Features.Get<IContentRouteFeature>()?.RoutedContentData;
#if CMS12
        var name = data?.MatchedHost?.Site?.Name;
#else
        var name = data?.MatchedApplication?.Name;
#endif
        return new(name, data?.Content?.GetOriginalType().Name);
    }

    public void RegisterViews(HttpContext context) => context.RequestServices.GetRequiredService<IViewRegistrator>().RegisterViews(context);

    private T WithServices<T>(Func<IServiceProvider, T> action)
    {
        if (contexts.HttpContext is { } context)
        {
            return action(context.RequestServices);
        }

        using var scope = scopes.CreateScope();
        return action(scope.ServiceProvider);
    }
}
