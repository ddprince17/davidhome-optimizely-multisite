using System.ComponentModel.DataAnnotations;
using DavidHome.Optimizely.MultiSite.Ui;
using EPiServer.Cms.Shell.UI.ObjectEditing.EditorDescriptors;
using EPiServer.Core;
using EPiServer.DataAbstraction;
using EPiServer.Framework.Localization;
using EPiServer.Shell.ObjectEditing;
using EPiServer.Shell.ObjectEditing.EditorDescriptors;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace DavidHome.Optimizely.MultiSite.Tests;

[TestClass]
public class CategoryEditorTests
{
    public class CategoryFields
    {
        [UIHint(MultiSiteUiHints.CategorySelector)]
        public CategoryList SiteTopics { get; set; } = new();

        public CategoryList AllTopics { get; set; } = new();
    }

    [TestMethod]
    public async Task HintedCategoryRootsFollowAlternatingHostsOnTheSameDescriptor()
    {
        using var services = CreateEditorServices();
        var editorial = await GetFields(services, AdapterTestHost.Editorial);
        var commerce = await GetFields(services, AdapterTestHost.Commerce);
        var editorialAgain = await GetFields(services, AdapterTestHost.Editorial);

        Assert.AreEqual("MultiSiteCategorySelector", editorial[nameof(CategoryFields.SiteTopics)].UIHint);
        AssertSelector(editorial[nameof(CategoryFields.SiteTopics)], 21);
        AssertSelector(commerce[nameof(CategoryFields.SiteTopics)], 31);
        AssertSelector(editorialAgain[nameof(CategoryFields.SiteTopics)], 21);
    }

    [TestMethod]
    public async Task UnhintedCategoryListKeepsTheBuiltInDescriptorsMetadata()
    {
        using var native = CreateEditorServices(includeMultiSiteDescriptor: false);
        using var multiSite = CreateEditorServices();
        var expected = (await GetFields(native, AdapterTestHost.Editorial))[nameof(CategoryFields.AllTopics)];
        var actual = (await GetFields(multiSite, AdapterTestHost.Editorial))[nameof(CategoryFields.AllTopics)];

        Assert.AreEqual(expected.ClientEditingClass, actual.ClientEditingClass);
        CollectionAssert.AreEquivalent(expected.EditorConfiguration.ToArray(), actual.EditorConfiguration.ToArray());
    }

    [TestMethod]
    [DataRow(AdapterTestHost.Archive)]
    [DataRow(AdapterTestHost.Unknown)]
    public async Task MissingSiteCategoryOrUnresolvedHostUsesTheRepositoryRoot(string host)
    {
        using var services = CreateEditorServices();
        await GetFields(services, AdapterTestHost.Commerce);
        var fields = await GetFields(services, host);

        AssertSelector(fields[nameof(CategoryFields.SiteTopics)], 10);
    }

    private static ServiceProvider CreateEditorServices(bool includeMultiSiteDescriptor = true)
    {
        var root = new Category { ID = 10, Name = "All" };
        var group = new Category(root, "Sites") { ID = 20 };
        root.Categories.Add(group);
        group.Categories.Add(new Category(group, "EDITORIAL") { ID = 21 });
        root.Categories.Add(new Category(root, "Commerce") { ID = 31 });
        var repository = Substitute.For<CategoryRepository>();
        repository.GetRoot().Returns(root);

        var services = AdapterTestHost.CreateServices();
        services.AddSingleton(repository);
        var native = new CategoryListEditorDescriptor(repository);
        native.EditorConfiguration["style"] = "width: 24rem";
        services.AddSingleton<EditorDescriptor>(native);
        if (includeMultiSiteDescriptor)
        {
            services.AddSingleton<EditorDescriptor, MultiSiteCategoryEditorDescriptor>();
        }
        services.AddLogging();
        services.AddMvcCore().AddDataAnnotations();
        services.AddSingleton(Substitute.For<IEditorDefinitionRepository>());
        services.AddSingleton<MetadataHandlerRegistry>();
        services.AddSingleton<LocalizationService, MemoryLocalizationService>();
        services.AddSingleton<ExtensibleMetadataProvider>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static async Task<Dictionary<string, ExtendedMetadata>> GetFields(IServiceProvider services, string host)
    {
        using var request = new AdapterTestRequest(services, host);
        var provider = request.Context.RequestServices.GetRequiredService<ExtensibleMetadataProvider>();
        var fields = new CategoryFields();
#if CMS12
        var model = provider.GetExtendedMetadataForType(typeof(CategoryFields), () => fields);
        var properties = Task.FromResult(model.Properties);
#else
        var model = await provider.GetExtendedMetadataForTypeAsync(typeof(CategoryFields), () => fields, CancellationToken.None);
        var properties = model.GetPropertiesAsync(CancellationToken.None);
#endif
        return (await properties).ToDictionary(property => property.PropertyName);
    }

    private static void AssertSelector(ExtendedMetadata field, int root)
    {
        Assert.AreEqual(typeof(CategoryList), field.ModelType);
        Assert.AreEqual("epi-cms/widget/CategorySelector", field.ClientEditingClass);
        Assert.AreEqual(true, field.EditorConfiguration["multiple"]);
        Assert.AreEqual(root, field.EditorConfiguration["root"]);
        Assert.AreEqual("width: 24rem", field.EditorConfiguration["style"]);
    }
}
