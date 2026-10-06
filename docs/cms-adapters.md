# CMS12 and CMS13 support

DavidHome.Optimizely.MultiSite 3.x supports both CMS versions in one release line.

| Consumer | Adapter target | Shared package targets |
| --- | --- | --- |
| Optimizely CMS12 | .NET 8 (`net8.0`) | `net8.0;net10.0` |
| Optimizely CMS13 | .NET 10 (`net10.0`) | `net8.0;net10.0` |

Install the adapter for your application's CMS version. Use one CMS adapter per feature in an application, and keep packages from this repository on the same release version. An application targeting .NET 10 while remaining on CMS12 can use the CMS12 adapter's .NET 8 assets.

Business code stays in the existing common projects, which have no EPiServer package or assembly references. Native SDK calls are compiled into the local CMS adapters. `src/Adapters.Shared` is linked into both adapters so changes to common integration behavior are maintained once. Small CMS-specific branches preserve native API differences. The optional UI integrations have their own adapter packages.

CMS12 continues to use site-definition identities; CMS13 continues to use application identities. Existing storage keys and identifiers remain version-specific. Installing these releases does not migrate content, configuration, or stored files between CMS versions.

## Migrating from MultiSite 1.x or 2.x

1. Replace the runtime integration dependency with `DavidHome.Optimizely.MultiSite.CMS12` or `.CMS13`, version 3.x. The selected adapter includes the shared `DavidHome.Optimizely.MultiSite` package.
2. If category selection is needed, install `DavidHome.Optimizely.MultiSite.Ui.CMS12` or `.Ui.CMS13` with the same version. It includes the matching runtime adapter and shared UI rules.
3. Replace `AddDavidHomeMultiSiteRouting()` with `AddDavidHomeMultiSiteCms12()` or `AddDavidHomeMultiSiteCms13()`. Pass the registered `IMultiSiteCmsService` when configuring the file provider.

```csharp
using DavidHome.Optimizely.MultiSite;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

// ConfigureServices, after AddCms():
services.AddDavidHomeMultiSiteCms12();
// CMS13: services.AddDavidHomeMultiSiteCms13();

// Configure, before UseStaticFiles():
environment.AddDavidHomeMultiSiteFileProvider(
    app.ApplicationServices.GetRequiredService<IMultiSiteCmsService>());
app.UseStaticFiles();
```

The file-provider overload now takes the package-owned CMS service explicitly. Direct callers of `MultiSiteAssetsFileProvider` likewise supply that service. This removes native service-location from shared code. Custom routing/view integrations can implement the four-operation `IMultiSiteCmsService` contract without referencing an EPiServer assembly.

The existing route keys, site-named view folders and lower-case asset folders remain unchanged. CMS12 uses the site-definition name for folder selection; CMS13 uses the application name. Native view registration is cached once per site.

For category properties, use `[UIHint(MultiSiteUiHints.CategorySelector)]` from `DavidHome.Optimizely.MultiSite.Ui`. Its value remains `MultiSiteCategorySelector`; `MultiSiteCategoryEditorDescriptor.UiHint` is also retained in the selected UI adapter. Category rules stay in the common UI package, while metadata and `CategoryList` handling live in the adapter.

## Maintaining the new release line

Use the .NET 10 SDK to build the repository. It compiles both targets; consumers of the CMS12 packages can use a .NET 8 application. The tests compile separately against the two native SDKs. `RollForward=Major` lets the .NET 8 test target run when only a newer runtime is installed; install .NET 8 separately when testing its runtime behavior is required.

```bash
dotnet restore DavidHome.Optimizely.MultiSite.sln --locked-mode
dotnet build DavidHome.Optimizely.MultiSite.sln --no-restore -c Release
dotnet test tests/DavidHome.Optimizely.MultiSite.Tests/DavidHome.Optimizely.MultiSite.Tests.csproj --no-build --no-restore -c Release
dotnet pack DavidHome.Optimizely.MultiSite.sln --no-build --no-restore -c Release -o out
```

GitVersion starts the new line at 3.0.0. Every common and adapter package receives that same repository version. Make subsequent feature and bug fixes here; both CMS adapters are built, tested, and packed by the same CI pipeline. Central package versions constrain native EPiServer dependencies to the selected CMS major, and checked-in lock files cover both targets.

When the current checkout is still on the previous tagged commit, GitVersion reports that tag until these changes are committed. The `next-version` configuration applies to the next commit; the existing release tags are preserved.
