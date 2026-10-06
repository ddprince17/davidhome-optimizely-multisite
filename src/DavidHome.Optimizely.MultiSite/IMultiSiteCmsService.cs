using Microsoft.AspNetCore.Http;

namespace DavidHome.Optimizely.MultiSite;

/// <summary>CMS information needed by the MultiSite routing and asset rules.</summary>
public interface IMultiSiteCmsService
{
    string? GetCurrentSiteName();
    string? GetSiteNameByHost(string host);
    MultiSiteRouteData GetRouteData(HttpContext context);
    void RegisterViews(HttpContext context);
}

public sealed record MultiSiteRouteData(string? SiteName, string? ContentTypeName);
