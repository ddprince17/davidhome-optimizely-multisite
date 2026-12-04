using System.Diagnostics;
using EPiServer.Core;
using EPiServer.DataAbstraction.RuntimeModel.Internal;
using EPiServer.Web.Routing;
using EPiServer.Web.Routing.Matching;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Razor.Compilation;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
#if CMS12
using EPiServer.Web;
#else
using EPiServer.Applications;
#endif

namespace DavidHome.Optimizely.MultiSite.Tests;

[TestClass]
public class RoutedViewTests
{
    private class ArticlePage : PageData;

    [DynamicContentProxy]
    private sealed class ArticlePageProxy : ArticlePage;

    private sealed class LandingPage : PageData;

    [TestMethod]
    public async Task RazorCachesViewsByMatchedSiteAndOriginalContentType()
    {
        var pages = Substitute.For<IRazorPageFactoryProvider>();
        string[] available =
        [
            "/Views/Editorial/ArticlePage/Index.cshtml", "/Views/Editorial/Index.cshtml",
            "/Views/Commerce/ArticlePage/Index.cshtml", "/Views/ArticlePage/Index.cshtml",
            "/Views/Pages/Index.cshtml", "/Views/Editorial/Shared/Blocks/Teaser.cshtml",
            "/Views/Shared/Blocks/Teaser.cshtml", "/Views/Shared/Teaser.cshtml"
        ];
        foreach (var path in available)
        {
            var descriptor = new CompiledViewDescriptor { RelativePath = path };
            pages.CreateFactory(path).Returns(new RazorPageFactoryResult(descriptor, () =>
            {
                var page = Substitute.For<IRazorPage>();
                page.Path = path;
                return page;
            }));
        }

        var services = AdapterTestHost.CreateServices();
        services.AddLogging();
        services.AddMvcCore().AddRazorViewEngine();
        services.AddSingleton(pages);
        using var diagnostics = new DiagnosticListener(nameof(RoutedViewTests));
        services.AddSingleton(diagnostics);
        services.AddSingleton<DiagnosticSource>(diagnostics);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var engine = provider.GetRequiredService<IRazorViewEngine>();

        async Task AssertViews(string? site, IContent? content, string expectedIndex, string expectedTeaser)
        {
            using var request = new AdapterTestRequest(provider, "preview.example.test");
            var action = await MatchRoute(request.Context, site, content);
            Assert.AreEqual(expectedIndex, engine.FindView(action, "Index", isMainPage: false).View?.Path);
            Assert.AreEqual(expectedTeaser, engine.FindView(action, "Teaser", isMainPage: false).View?.Path);
        }

        const string editorialTeaser = "/Views/Editorial/Shared/Blocks/Teaser.cshtml";
        const string sharedTeaser = "/Views/Shared/Blocks/Teaser.cshtml";
        await AssertViews("Editorial", new ArticlePageProxy(), "/Views/Editorial/ArticlePage/Index.cshtml", editorialTeaser);
        await AssertViews("Commerce", new ArticlePageProxy(), "/Views/Commerce/ArticlePage/Index.cshtml", sharedTeaser);
        await AssertViews("Editorial", new LandingPage(), "/Views/Editorial/Index.cshtml", editorialTeaser);
        await AssertViews(null, new ArticlePageProxy(), "/Views/ArticlePage/Index.cshtml", sharedTeaser);
        await AssertViews(null, null, "/Views/Pages/Index.cshtml", sharedTeaser);
        await AssertViews("Editorial", new ArticlePageProxy(), "/Views/Editorial/ArticlePage/Index.cshtml", editorialTeaser);
        pages.Received(1).CreateFactory("/Views/Editorial/ArticlePage/Index.cshtml");
    }

    [TestMethod]
    public async Task MvcRegistersNativeViewsOncePerMatchedSiteAcrossRequestScopes()
    {
        var services = AdapterTestHost.CreateServices();
        services.AddScoped(_ => Substitute.For<IViewRegistrator>());
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var filterFactory = provider.GetRequiredService<IOptions<MvcOptions>>().Value.Filters.OfType<TypeFilterAttribute>()
            .Single(filter => filter.ImplementationType == typeof(MultiSiteActionFilter));

        async Task AssertRegistration(string? site, bool shouldRegister)
        {
            using var request = new AdapterTestRequest(provider, "preview.example.test");
            var action = await MatchRoute(request.Context, site, new ArticlePageProxy());
            Assert.AreEqual(site, request.Context.Request.RouteValues["siteName"]);
            Assert.AreEqual(nameof(ArticlePage), request.Context.Request.RouteValues["pageTypeName"]);

            var scope = request.Context.RequestServices;
            var filter = (IAsyncActionFilter)filterFactory.CreateInstance(scope);
            var controller = new object();
            await filter.OnActionExecutionAsync(new ActionExecutingContext(action, [], new Dictionary<string, object?>(), controller),
                () => Task.FromResult(new ActionExecutedContext(action, [], controller)));
            scope.GetRequiredService<IViewRegistrator>().Received(shouldRegister ? 1 : 0).RegisterViews(request.Context);
        }

        await AssertRegistration(null, false);
        await AssertRegistration("Editorial", true);
        await AssertRegistration("Commerce", true);
        await AssertRegistration("EDITORIAL", false);
    }

    [TestMethod]
    public async Task FailedNativeViewRegistrationCanBeRetriedOnTheNextRequest()
    {
        var services = AdapterTestHost.CreateServices();
        services.AddScoped(_ => Substitute.For<IViewRegistrator>());
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var registrations = provider.GetRequiredService<MultiSiteViewRegistration>();
        var cms = provider.GetRequiredService<IMultiSiteCmsService>();
        using (var first = new AdapterTestRequest(provider, AdapterTestHost.Editorial))
        {
            await MatchRoute(first.Context, "Editorial", new ArticlePage());
            first.Context.RequestServices.GetRequiredService<IViewRegistrator>().When(it => it.RegisterViews(first.Context))
                .Do(_ => throw new InvalidOperationException("Template registration failed"));
            Assert.ThrowsExactly<InvalidOperationException>(() => registrations.Register(first.Context, cms));
        }

        using var retry = new AdapterTestRequest(provider, AdapterTestHost.Editorial);
        await MatchRoute(retry.Context, "Editorial", new ArticlePage());
        registrations.Register(retry.Context, cms);
        registrations.Register(retry.Context, cms);
        retry.Context.RequestServices.GetRequiredService<IViewRegistrator>().Received(1).RegisterViews(retry.Context);
    }

    private static async Task<ActionContext> MatchRoute(HttpContext context, string? site, IContent? content)
    {
        if (site != null || content != null)
        {
            var host = context.Request.Host.Host;
#if CMS12
            var definition = site == null ? null : new SiteDefinition { Name = site, Hosts = [new HostDefinition { Name = host }] };
            var route = new ContentRouteData(content, "en", "", null, definition?.Hosts.Single());
#else
            var application = site == null ? null : new InProcessWebsite(site, new(7));
            var route = new ContentRouteData(content, "en", "", null, application, new ApplicationHost(host), null);
#endif
            var feature = Substitute.For<IContentRouteFeature>();
            feature.RoutedContentData.Returns(route);
            context.Features.Set(feature);
        }

        context.Request.RouteValues["controller"] = "Pages";
        var matcher = context.RequestServices.GetServices<MatcherPolicy>().OfType<MultiSiteMatcher>().Single();
        await matcher.ApplyAsync(context, new CandidateSet([], [], []));
        return new ActionContext(context, new RouteData(context.Request.RouteValues), new ActionDescriptor());
    }
}
