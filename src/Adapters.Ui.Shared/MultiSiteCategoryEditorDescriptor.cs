using DavidHome.Optimizely.MultiSite;
using EPiServer.Core;
using EPiServer.DataAbstraction;
using EPiServer.Shell.ObjectEditing;
using EPiServer.Shell.ObjectEditing.EditorDescriptors;
using EPiServer.Web;
using Microsoft.Extensions.DependencyInjection;

namespace DavidHome.Optimizely.MultiSite.Ui;

[EditorDescriptorRegistration(TargetType = typeof(CategoryList), UIHint = UiHint, EditorDescriptorBehavior = EditorDescriptorBehavior.ExtendBase)]
public class MultiSiteCategoryEditorDescriptor(IServiceScopeFactory scopes) : EditorDescriptor
{
    public const string UiHint = MultiSiteUiHints.CategorySelector;

    public override void ModifyMetadata(ExtendedMetadata metadata, IEnumerable<Attribute> attributes)
    {
        base.ModifyMetadata(metadata, attributes);
        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;
        var root = services.GetRequiredService<CategoryRepository>().GetRoot();
        var host = services.GetRequiredService<IRequestHostResolver>().HostName;
        var site = services.GetRequiredService<IMultiSiteCmsService>().GetSiteNameByHost(host);
        var rootId = MultiSiteCategorySelection.GetRootId(root.GetList().Cast<Category>().Select(category => new MultiSiteCategory(category.ID, category.Name)), site, root.ID);
        // Editor descriptors are shared; set only this request's metadata.
        metadata.ClientEditingClass = "epi-cms/widget/CategorySelector";
        metadata.EditorConfiguration["multiple"] = true;
        metadata.EditorConfiguration["root"] = rootId;
    }
}
