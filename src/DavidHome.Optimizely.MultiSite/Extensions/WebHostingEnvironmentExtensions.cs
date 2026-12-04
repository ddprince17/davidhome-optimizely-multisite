using DavidHome.Optimizely.MultiSite;
using Microsoft.Extensions.FileProviders;
// ReSharper disable CheckNamespace

namespace Microsoft.AspNetCore.Hosting;

public static class WebHostingEnvironmentExtensions
{
    public static IWebHostEnvironment AddDavidHomeMultiSiteFileProvider(this IWebHostEnvironment webHostEnvironment, IMultiSiteCmsService cms)
    {
        var webRootFileProvider = webHostEnvironment.WebRootFileProvider;
        var webRootPath = webHostEnvironment.WebRootPath;

        if (webRootFileProvider is CompositeFileProvider compositeFileProvider && !string.IsNullOrEmpty(webRootPath))
        {
            var physicalFileProvider = compositeFileProvider.FileProviders.OfType<PhysicalFileProvider>()
                .FirstOrDefault(provider => Path.GetRelativePath(provider.Root, webRootPath) == ".");

            if (physicalFileProvider != null)
            {
                webHostEnvironment.WebRootFileProvider = new CompositeFileProvider(compositeFileProvider.FileProviders.Prepend(new MultiSiteAssetsFileProvider(physicalFileProvider, cms)));

                return webHostEnvironment;
            }
        }

        webHostEnvironment.WebRootFileProvider = new CompositeFileProvider(new MultiSiteAssetsFileProvider(webRootFileProvider, cms), webRootFileProvider);

        return webHostEnvironment;
    }
}
