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

Use a full clone with tags, the .NET 10 SDK, and both .NET and ASP.NET Core runtimes for 8 and 10. The browser suites also require Bash, Linux x86-64 with Docker running, OpenSSL and Node.js 22 or newer with npm. CI uses Node.js 24. Run these commands from the repository root.

```bash
dotnet restore DavidHome.Optimizely.MultiSite.sln --locked-mode
dotnet build DavidHome.Optimizely.MultiSite.sln --no-restore -c Release -p:RollForward=LatestPatch
DOTNET_ROLL_FORWARD=LatestPatch dotnet test tests/DavidHome.Optimizely.MultiSite.Tests/DavidHome.Optimizely.MultiSite.Tests.csproj \
  -c Release --no-build --no-restore --logger "trx;LogFilePrefix=cms-adapters" --results-directory TestResults
bash tests/browser/run.sh 12
bash tests/browser/run.sh 13
dotnet pack DavidHome.Optimizely.MultiSite.sln --no-build --no-restore -c Release -o out
```

The Alloy runner installs locked Playwright and Chromium, starts SQL Server in Docker and restores the matching host in locked mode. Each invocation starts a live site and tests it in the browser. On Ubuntu, set `ALLOY_INSTALL_BROWSER_DEPS=1` to install Chromium's OS dependencies as CI does. See the [Alloy runner guide](../tests/browser/README.md).

GitVersion.MsBuild reads `GitVersion.yml` and assigns the repository version to all six packages. Inspect `src/DavidHome.Optimizely.MultiSite/obj/gitversion.json` for the build's `FullSemVer`, `MajorMinorPatch` and `Sha`. The 3.x line starts at 3.0.0. Central dependency ranges and checked-in lock files cover both CMS majors.

### GitHub Actions setup

1. Enable Actions for `ddprince17/davidhome-optimizely-multisite`, allow at least seven days of artifact retention, and allow the pinned GitHub actions and `NuGet/login` in [the workflow](../.github/workflows/ci.yml).
2. In the `ddprince` NuGet.org account, create a GitHub Trusted Publishing policy with repository owner `ddprince17`, repository `davidhome-optimizely-multisite`, workflow filename `ci.yml` and environment `production`. Allow new packages and new versions for `DavidHome.Optimizely.MultiSite*`. [NuGet Trusted Publishing setup](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing)
3. Allow trusted repository branches to deploy to the GitHub `production` environment. Every repository branch push is a publication event, so limit branch write access to trusted publishers. The publish job alone gets `id-token: write` and exchanges its GitHub identity for a temporary NuGet key immediately before pushing.
4. Allow the release job's `GITHUB_TOKEN` to use `contents: write` and create version tags under the repository's tag rules. Other jobs use read-only contents permissions. Fork pull requests run through the ordinary `pull_request` event with the repository's fork approval policy.

Branch pushes and pull requests build, run unit and UI tests on both runtimes, pack, and run both Alloy suites. Actions retains packages, GitVersion JSON, TRX files and browser results for seven days. A successful trusted branch push publishes its tested package artifact to NuGet.org. After publication on the repository's default branch, Actions creates `Release <MajorMinorPatch>` using the bare version tag, the tested commit and the full checked-in `CHANGELOG`. Tag pushes do not trigger CI.

Re-run failed jobs to resume a partial publication. NuGet retries accept an existing ID and version only when its indexed manifest names the tested commit. Allow time for NuGet.org to index a previous upload. The release job accepts an existing tag at the same commit and a release with matching metadata. It fails on a conflicting tag or release.
