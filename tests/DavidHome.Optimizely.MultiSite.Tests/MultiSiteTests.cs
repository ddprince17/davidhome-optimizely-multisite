using DavidHome.Optimizely.MultiSite.Integration;
using DavidHome.Optimizely.MultiSite.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using NSubstitute;
#if CMS12
using EPiServer.Web;
#else
using EPiServer.Applications;
#endif

namespace DavidHome.Optimizely.MultiSite.Tests;

[TestClass]
public class MultiSiteTests
{
    [TestMethod]
    [DataRow("editorial", 2)]
    [DataRow("EDITORIAL", 2)]
    [DataRow("missing", 1)]
    [DataRow(null, 1)]
    public void CategoryRulesChooseTheNamedSiteOrDefaultRoot(string? site, int expected)
    {
        Assert.AreEqual(expected, MultiSiteCategorySelection.GetRootId([new(2, "Editorial"), new(3, "Commerce")], site, 1));
    }

    [TestMethod]
    [DataRow("/css/site.css")]
    [DataRow("css/site.css")]
    public void AssetsArePrefixedWithTheCurrentSite(string path)
    {
        var cms = Substitute.For<IMultiSiteCmsService>();
        cms.GetCurrentSiteName().Returns("Editorial");
        var files = Substitute.For<IFileProvider>();
        var provider = new MultiSiteAssetsFileProvider(files, cms);
        provider.GetFileInfo(path);
        provider.GetDirectoryContents(path);
        provider.Watch(path);
        files.Received().GetFileInfo("/editorial/css/site.css");
        files.Received().GetDirectoryContents("/editorial/css/site.css");
        files.Received().Watch("/editorial/css/site.css");
    }

    [TestMethod]
    public void MissingSiteDoesNotAccessAnotherSitesAssets()
    {
        var files = Substitute.For<IFileProvider>();
        var provider = new MultiSiteAssetsFileProvider(files, Substitute.For<IMultiSiteCmsService>());
        Assert.IsFalse(provider.GetFileInfo("/site.css").Exists);
        files.DidNotReceiveWithAnyArgs().GetFileInfo(default!);
    }

    [TestMethod]
    public async Task RoutingValuesAndTemplateRegistrationAreSharedAcrossCmsVersions()
    {
        var cms = Substitute.For<IMultiSiteCmsService>();
        cms.GetRouteData(Arg.Any<HttpContext>()).Returns(new MultiSiteRouteData("Editorial", "Article"));
        var context = new DefaultHttpContext();
        await new MultiSiteMatcher(cms).ApplyAsync(context, null!);
        Assert.AreEqual("Editorial", context.Request.RouteValues[MultiSiteMatcher.SiteNameRouteKey]);
        Assert.AreEqual("Article", context.Request.RouteValues[MultiSiteMatcher.PageTypeNameRouteKey]);
        var registrations = new MultiSiteViewRegistration();
        registrations.Register(context, cms);
        registrations.Register(context, cms);
        cms.Received(1).RegisterViews(context);
        context.Request.RouteValues[MultiSiteMatcher.SiteNameRouteKey] = "Commerce";
        registrations.Register(context, cms);
        cms.Received(2).RegisterViews(context);
    }

    [TestMethod]
    public async Task ActionFilterContinuesExecutingTheMvcAction()
    {
        var action = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var cms = Substitute.For<IMultiSiteCmsService>();
        var called = false;
        await new MultiSiteActionFilter(cms, new MultiSiteViewRegistration()).OnActionExecutionAsync(
            new ActionExecutingContext(action, [], new Dictionary<string, object?>(), new object()),
            () =>
            {
                called = true;
                return Task.FromResult(new ActionExecutedContext(action, [], new object()));
            });
        Assert.IsTrue(called);
    }

    [TestMethod]
    public void NativeHostLookupUsesTheSelectedCmsResolver()
    {
        var services = new ServiceCollection();
#if CMS12
        var resolver = Substitute.For<ISiteDefinitionResolver>();
        resolver.GetByHostname("example.com", false).Returns(new SiteDefinition { Name = "Editorial" });
        services.AddSingleton(resolver).AddDavidHomeMultiSiteCms12();
#else
        var resolver = Substitute.For<IApplicationResolver>();
        var site = new InProcessWebsite("editorial", new(7));
        resolver.GetByHostname("example.com", false).Returns(new ApplicationHostResolution(site, new ApplicationHost("example.com")));
        services.AddSingleton(resolver).AddDavidHomeMultiSiteCms13();
#endif
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var cms = provider.GetRequiredService<IMultiSiteCmsService>();
#if CMS12
        Assert.AreEqual("Editorial", cms.GetSiteNameByHost("example.com"));
#else
        Assert.AreEqual("editorial", cms.GetSiteNameByHost("example.com"));
#endif
        resolver.Received().GetByHostname("example.com", false);
    }

    [TestMethod]
    public void CoreAndUiPolicyHaveNoEpiServerAssemblyReferences()
    {
        foreach (var assembly in new[] { typeof(MultiSiteMatcher).Assembly, typeof(MultiSiteCategorySelection).Assembly })
        {
            Assert.IsFalse(assembly.GetReferencedAssemblies().Any(reference => reference.Name!.StartsWith("EPiServer", StringComparison.Ordinal)));
        }

        Assert.AreEqual(MultiSiteUiHints.CategorySelector, MultiSiteCategoryEditorDescriptor.UiHint);
    }
}
