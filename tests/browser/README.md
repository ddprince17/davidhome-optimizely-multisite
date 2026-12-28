# Alloy browser tests

From the repository root, run the same commands locally and in CI.

```bash
bash tests/browser/run.sh 12
bash tests/browser/run.sh 13
# Run both sequentially on one disposable SQL Server.
bash tests/browser/run.sh all
```

| Target | Alloy host | Native packages in the lock | Editor entry point |
| --- | --- | --- | --- |
| CMS 12 | `net8.0` | CMS/UI 12.34.7, CMS Core/MVC 12.24.2 | `/EPiServer/CMS/` |
| CMS 13 | `net10.0` | CMS, UI and Core 13.0.0 | `/Optimizely/CMS/` |

## Prerequisites

- Linux x86-64, Bash, OpenSSL and access to a running Docker Engine. The runner starts Microsoft SQL Server 2025 Developer CU11 on a random loopback port using the image digest in the script. The Docker invocation accepts Microsoft's SQL Server EULA for this test instance.
- .NET 10 SDK or later on `PATH`. The same `dotnet` installation must list `Microsoft.AspNetCore.App 8.x` for CMS 12 and `10.x` for CMS 13. Check with `dotnet --list-runtimes`. The runner uses patch-only roll-forward and asserts the executing runtime major in the browser suite.
- Node.js 22 or later, npm and the Linux libraries Chromium needs. On an Ubuntu CI runner set `ALLOY_INSTALL_BROWSER_DEPS=1` to have Playwright install its system dependencies as well as Chromium. This needs root or sudo for the system packages.
- The initial run downloads packages from the repository's NuGet feeds, npm, Playwright's browser distribution and Microsoft's container registry. The checked-in NuGet locks, npm lock and SQL image digest select the dependencies.

The default uses Playwright 1.57.0's Chromium. To use an installed Chrome and an existing local SQL Server container, supply their names in the environment.

```bash
ALLOY_CHROME_PATH=/usr/bin/google-chrome \
ALLOY_SQL_CONTAINER=sqlserver \
bash tests/browser/run.sh all
```

The existing SQL container must publish `1433/tcp` on a port reachable from `127.0.0.1`, include `/opt/mssql-tools18/bin/sqlcmd`, and have a working `MSSQL_SA_PASSWORD` or `SA_PASSWORD` in its environment. The runner uses that credential inside the container to provision and remove one randomly named database and SQL login per CMS version. The web host connects with its own database-scoped credentials.

## What runs

Each version publishes a separate Kestrel web project with its own native editor modules. Both projects reference this checkout's matching MultiSite UI and routing assemblies and compile the shared Alloy pages and Razor views. The setup follows the sibling VirtualText Alloy host and the official MVC template. The product names, copy, selling points, content type GUIDs and view structure come from the Alloy sample. [Fixture source and attribution](../Alloy/NOTICE.md) · [CMS 12 installation](https://docs.optimizely.com/cms-12/docs/installing-optimizely-net-5) · [Official Alloy templates](https://github.com/episerver/content-templates) · [Optimizely's CMS 13 Alloy migration guide](https://docs.optimizely.com/cms-13/docs/migrate-alloy-12-to-13)

Kestrel binds an ephemeral port on IPv4 loopback. The CMS creates its SQL schema and ASP.NET Identity tables. The seed publishes two start pages, two products and two standard pages with `IContentRepository`. It registers Plan and Track as CMS 12 site definitions or CMS 13 in-process websites. Chromium resolves `plan.localhost` and `track.localhost` to loopback. The runner passes the assigned port and persisted content/category IDs to the suite in a private readiness file.

Each target runs nine named cases covering the following behavior.

- The host's actual CMS, UI and .NET major versions match the requested target.
- Each host resolves its published start page, renders the CMS-generated product link and serves its own product at the same language-qualified path. Razor exposes the site and page type from the request's route values.
- Both sites use the shared Standard Page template. Alternating Plan and Track four times exercises the Razor view cache and the two site-specific Product Page views. The tests check template identity, published rich text, selling points and the browser's computed CSS.
- A shared stylesheet resolves on both hosts. A Plan-only asset returns 200 on Plan and 404 on Track. An absent asset returns 404 on both.
- A real WebEditors account signs in separately on each host. The suite opens All Properties in CMS 12 and the property form in CMS 13. It checks the native Product topics widget's root ID, multi-selection and editability, opens the category picker, verifies the other site's topic is absent, and selects the local topic. A successful content-store write and a reload showing the persisted topic ID complete the test. [CMS 13 editor path](https://docs.optimizely.com/cms-13/docs/change-urls-for-edit-and-admin-view)

## Results and cleanup

The runner prints SQL, SDK, Node, CMS, UI, runtime and browser versions, followed by case names and test counts. An assertion, setup or cleanup failure exits nonzero. A failed host run prints the tail of the host log. CI can capture the run with `set -o pipefail` and `bash tests/browser/run.sh 13 2>&1 | tee cms13.log`.

The editor password, SQL login and database are generated for each run. The editor has content permissions on the two fixture trees. Build intermediates, published files, data-protection keys, the readiness file and logs live in a private temporary directory. The exit trap stops Kestrel, drops the fixture database and login, removes the temporary directory, and removes a container it created. When reusing a SQL container, the runner leaves that container running.

On December 4, 2026, `bash tests/browser/run.sh all` passed all nine cases per target with SDK 10.0.302, ASP.NET Core 8.0.32 and 10.0.10, Node 24.18.0, SQL Server 2025 CU11 (17.0.5065.9) and Playwright Chromium 143.0.7499.4. The same 18 cases also passed using the existing local SQL container and Google Chrome 158.0.8127.107.
