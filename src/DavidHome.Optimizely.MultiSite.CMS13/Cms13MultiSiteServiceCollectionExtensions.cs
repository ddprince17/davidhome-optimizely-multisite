using DavidHome.Optimizely.MultiSite;
using DavidHome.Optimizely.MultiSite.Integration;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class Cms13MultiSiteServiceCollectionExtensions
{
    public static IServiceCollection AddDavidHomeMultiSiteCms13(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.TryAddSingleton<IMultiSiteCmsService, MultiSiteCmsService>();
        return services.AddDavidHomeMultiSiteRouting();
    }
}
