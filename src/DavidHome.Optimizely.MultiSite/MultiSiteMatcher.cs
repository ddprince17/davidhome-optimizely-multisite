using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;

namespace DavidHome.Optimizely.MultiSite;

public class MultiSiteMatcher(IMultiSiteCmsService cms) : MatcherPolicy, IEndpointSelectorPolicy
{
    public const string SiteNameRouteKey = "siteName";
    public const string PageTypeNameRouteKey = "pageTypeName";
    public override int Order => 2147483548;
    public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints) => ContainsDynamicEndpoints(endpoints);

    public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        var data = cms.GetRouteData(httpContext);
        if (!string.IsNullOrEmpty(data.SiteName))
        {
            httpContext.Request.RouteValues[SiteNameRouteKey] = data.SiteName;
        }

        if (!string.IsNullOrEmpty(data.ContentTypeName))
        {
            httpContext.Request.RouteValues[PageTypeNameRouteKey] = data.ContentTypeName;
        }

        return Task.CompletedTask;
    }
}
