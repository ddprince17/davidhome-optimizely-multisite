namespace DavidHome.Optimizely.MultiSite.Ui;

public static class MultiSiteUiHints
{
    public const string CategorySelector = "MultiSiteCategorySelector";
}

public sealed record MultiSiteCategory(int Id, string Name);

/// <summary>Scopes category selection to the category named after the current site.</summary>
public static class MultiSiteCategorySelection
{
    public static int GetRootId(IEnumerable<MultiSiteCategory> categories, string? siteName, int defaultRootId) =>
        string.IsNullOrEmpty(siteName) ? defaultRootId :
            categories.FirstOrDefault(category => string.Equals(category.Name, siteName, StringComparison.OrdinalIgnoreCase))?.Id ?? defaultRootId;
}
