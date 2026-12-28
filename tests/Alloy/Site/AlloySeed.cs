using System.Globalization;
using System.Text.Json;
using Alloy.Models;
using EPiServer;
using EPiServer.Cms.UI.AspNetIdentity;
using EPiServer.Core;
using EPiServer.DataAbstraction;
using EPiServer.DataAccess;
using EPiServer.Security;
using EPiServer.SpecializedProperties;
using EPiServer.Web;
using Microsoft.AspNetCore.Identity;
#if !CMS12
using EPiServer.Applications;
#endif

namespace Alloy;

internal static class AlloySeed
{
    private const string Editor = "alloy-editor";
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

    public static async Task PublishAsync(IServiceProvider services, string state, string password, int port)
    {
        var users = services.GetRequiredService<ApplicationUserManager<ApplicationUser>>();
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        var editor = new ApplicationUser { UserName = Editor, Email = "editor@alloy.test", IsApproved = true, EmailConfirmed = true };
        Check(await users.CreateAsync(editor, password));
        const string editorRole = "WebEditors";
        if (!await roles.RoleExistsAsync(editorRole))
        {
            Check(await roles.CreateAsync(new IdentityRole(editorRole)));
        }
        Check(await users.AddToRoleAsync(editor, editorRole));

        var content = services.GetRequiredService<IContentRepository>();
        var categories = services.GetRequiredService<CategoryRepository>();
        var sites = new List<object>();
        foreach (var site in new[] { "Plan", "Track" })
        {
            var url = new Uri($"http://{site.ToLowerInvariant()}.localhost:{port}/");
            var start = content.GetDefault<StartPage>(services.GetRequiredService<SystemDefinition>().RootPage, English);
            start.Name = $"Alloy {site} team";
            start.MetaDescription = "Alloy solves the two most pressing problems in long distance collaboration.";
            var startLink = content.Save(start, SaveAction.Publish, AccessLevel.NoAccess);
            var access = new ContentAccessControlList(startLink);
            access.AddEntry(new AccessControlEntry("Everyone", AccessLevel.Read));
            access.AddEntry(new AccessControlEntry(editorRole, AccessLevel.Read | AccessLevel.Create | AccessLevel.Edit | AccessLevel.Publish));
            services.GetRequiredService<IContentSecurityRepository>().Save(startLink, access, SecuritySaveType.Replace);

#if CMS12
            services.GetRequiredService<ISiteDefinitionRepository>().Save(new SiteDefinition
            {
                Id = Guid.NewGuid(), Name = site, StartPage = startLink, SiteUrl = url,
                Hosts = [new HostDefinition { Name = url.Authority, Type = HostDefinitionType.Primary }]
            });
#else
            var application = new InProcessWebsite(site, startLink);
            application.Hosts.Add(new ApplicationHost(url.Authority) { Type = ApplicationHostType.Primary, PreferredUrlScheme = UrlScheme.Http });
            await services.GetRequiredService<IApplicationRepository>().SaveAsync(application);
#endif
            var product = content.GetDefault<ProductPage>(startLink, English);
            product.Name = $"Alloy {site}";
            product.URLSegment = "product";
            if (site == "Plan")
            {
                product.MetaDescription = "Project management has never been easier!";
                product.MainBody = new XhtmlString("<p>Planning is crucial to the success of any project.</p>");
                product.UniqueSellingPoints = ["Project planning", "Reporting and statistics", "Risk calculations"];
            }
            else
            {
                product.MetaDescription = "Projects have a natural lifecycle with well-defined stages.";
                product.MainBody = new XhtmlString("<p>Sales figures are just a click away.</p>");
                product.UniqueSellingPoints = ["Shared timeline", "Project emails", "Status reports"];
            }
            var productLink = content.Save(product, SaveAction.Publish, AccessLevel.NoAccess);
            var about = content.GetDefault<StandardPage>(startLink, English);
            about.Name = $"About the {site} team";
            about.URLSegment = "about";
            about.MainBody = new XhtmlString("<p>Alloy improves the effectiveness of project teams.</p>");
            content.Save(about, SaveAction.Publish, AccessLevel.NoAccess);

            var updatedStart = (StartPage)content.Get<StartPage>(startLink).CreateWritableClone();
            updatedStart.ProductPageLinks = new LinkItemCollection
            {
                new LinkItem { Text = product.Name, Href = $"~/link/{content.Get<ProductPage>(productLink).ContentGuid:N}.aspx" }
            };
            content.Save(updatedStart, SaveAction.Publish, AccessLevel.NoAccess);

            var category = AddCategory(categories, categories.GetRoot(), site);
            var topic = AddCategory(categories, category, $"{site} releases");
            sites.Add(new { name = site, url, productId = productLink.ID, categoryId = category.ID, topicId = topic.ID });
        }

        var manifest = new { port, runtime = Environment.Version.ToString(),
            cms = typeof(IContentRepository).Assembly.GetName().Version.ToString(),
            ui = typeof(ApplicationUser).Assembly.GetName().Version.ToString(), editor = Editor, sites };
        var ready = Path.Combine(state, "ready.json");
        await File.WriteAllTextAsync(ready + ".tmp", JsonSerializer.Serialize(manifest));
        File.Move(ready + ".tmp", ready);
    }

    private static Category AddCategory(CategoryRepository repository, Category parent, string name)
    {
        var category = new Category(parent, name) { Description = name, Available = true, Selectable = true };
        repository.Save(category);
        return category;
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Description)));
        }
    }
}
