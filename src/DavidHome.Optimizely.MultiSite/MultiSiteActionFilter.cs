using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DavidHome.Optimizely.MultiSite;

/// <summary>Registers templates once for each site's view locations.</summary>
public sealed class MultiSiteViewRegistration
{
    private readonly object _gate = new();
    private readonly HashSet<string> _sites = new(StringComparer.OrdinalIgnoreCase);

    public void Register(HttpContext context, IMultiSiteCmsService cms)
    {
        if (context.Request.RouteValues[MultiSiteMatcher.SiteNameRouteKey] is not string site || string.IsNullOrEmpty(site))
        {
            return;
        }

        lock (_gate)
        {
            if (_sites.Contains(site))
            {
                return;
            }

            cms.RegisterViews(context);
            _sites.Add(site);
        }
    }
}

public class MultiSiteActionFilter(IMultiSiteCmsService cms, MultiSiteViewRegistration registrations) : IAsyncActionFilter
{
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        registrations.Register(context.HttpContext, cms);
        return next();
    }
}
