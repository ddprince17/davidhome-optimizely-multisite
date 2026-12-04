using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using NSubstitute;

namespace DavidHome.Optimizely.MultiSite.Tests;

[TestClass]
public class AssetSelectionTests
{
    [TestMethod]
    public void WebRootSelectsFilesAndDirectoriesForEachRequest()
    {
        using var services = AdapterTestHost.CreateServices().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var root = Directory.CreateTempSubdirectory();
        try
        {
            WriteAsset(root, "editorial/css/brand.css", "editorial");
            WriteAsset(root, "commerce/css/brand.css", "commerce");
            WriteAsset(root, "commerce/css/shop.css", "shop");
            WriteAsset(root, "css/brand.css", "shared");

            using var physical = new PhysicalFileProvider(root.FullName);
            var files = ConfigureWebRoot(services, root, physical);

            void AssertAssets(string host, string brand, bool hasShop)
            {
                using var request = new AdapterTestRequest(services, host);
                Assert.AreEqual(brand, ReadAsset(files, "/css/brand.css"));
                Assert.AreEqual(hasShop, files.GetFileInfo("/css/shop.css").Exists);
                Assert.AreEqual(hasShop, files.GetDirectoryContents("/css").Any(file => file.Name == "shop.css"));
            }

            AssertAssets(AdapterTestHost.Editorial, "editorial", false);
            AssertAssets(AdapterTestHost.Commerce, "commerce", true);
            AssertAssets(AdapterTestHost.Archive, "shared", false);
            AssertAssets(AdapterTestHost.Unknown, "shared", false);
            AssertAssets(AdapterTestHost.Editorial, "editorial", false);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void CompositeProviderUsesTheConfiguredWebRootForSiteOverrides()
    {
        using var services = AdapterTestHost.CreateServices().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var webRoot = temp.CreateSubdirectory("wwwroot");
            var libraryRoot = temp.CreateSubdirectory("wwwroot-library");
            WriteAsset(webRoot, "editorial/css/brand.css", "web root");
            WriteAsset(libraryRoot, "editorial/css/brand.css", "library");
            WriteAsset(libraryRoot, "css/library.css", "shared library asset");
            using var library = new PhysicalFileProvider(libraryRoot.FullName);
            using var physical = new PhysicalFileProvider(webRoot.FullName);
            var files = ConfigureWebRoot(services, webRoot, new CompositeFileProvider(library, physical));

            using var request = new AdapterTestRequest(services, AdapterTestHost.Editorial);
            Assert.AreEqual("web root", ReadAsset(files, "/css/brand.css"));
            Assert.AreEqual("shared library asset", ReadAsset(files, "/css/library.css"));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static IFileProvider ConfigureWebRoot(IServiceProvider services, DirectoryInfo root, IFileProvider files)
    {
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.WebRootPath = root.FullName;
        environment.WebRootFileProvider = files;
        environment.AddDavidHomeMultiSiteFileProvider(services.GetRequiredService<IMultiSiteCmsService>());
        return environment.WebRootFileProvider;
    }

    private static void WriteAsset(DirectoryInfo root, string relativePath, string value)
    {
        var path = Path.Combine(root.FullName, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, value);
    }

    private static string ReadAsset(IFileProvider files, string path)
    {
        using var reader = new StreamReader(files.GetFileInfo(path).CreateReadStream());
        return reader.ReadToEnd();
    }
}
