// Adapted from the Optimizely Alloy MVC template. See tests/Alloy/NOTICE.md.
using System.ComponentModel.DataAnnotations;
using DavidHome.Optimizely.MultiSite.Ui;
using EPiServer.Core;
using EPiServer.DataAbstraction;
using EPiServer.DataAnnotations;
using EPiServer.SpecializedProperties;

namespace Alloy.Models;

public abstract class SitePageData : PageData
{
    [CultureSpecific]
    [Display(GroupName = SystemTabNames.Content, Order = 200)]
    public virtual string MetaDescription { get; set; }
}

[ContentType(GUID = "19671657-B684-4D95-A61F-8DD4FE60D559")]
public class StartPage : SitePageData
{
    [Display(GroupName = SystemTabNames.Content)]
    public virtual LinkItemCollection ProductPageLinks { get; set; }
}

[ContentType(GUID = "9CCC8A41-5C8C-4BE0-8E73-520FF3DE8267")]
public class StandardPage : SitePageData
{
    [CultureSpecific]
    [Display(GroupName = SystemTabNames.Content, Order = 310)]
    public virtual XhtmlString MainBody { get; set; }

    [Display(GroupName = SystemTabNames.Content, Order = 320)]
    public virtual ContentArea MainContentArea { get; set; }
}

[ContentType(GUID = "17583DCD-3C11-49DD-A66D-0DEF0DD601FC")]
public class ProductPage : StandardPage
{
    [CultureSpecific]
    [Display(GroupName = SystemTabNames.Content, Order = 305)]
    public virtual IList<string> UniqueSellingPoints { get; set; }

    [UIHint(MultiSiteUiHints.CategorySelector)]
    [Display(Name = "Product topics", GroupName = SystemTabNames.Content, Order = 100)]
    public virtual CategoryList ProductTopics { get; set; }
}
