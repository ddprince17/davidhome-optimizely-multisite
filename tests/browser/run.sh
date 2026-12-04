#!/usr/bin/env bash
set -euo pipefail
umask 077

usage() { echo "Usage: bash tests/browser/run.sh {12|13|all}" >&2; exit 2; }
[[ $# == 1 ]] || usage
case "$1" in
    12|13) versions=("$1") ;;
    all) versions=(12 13) ;;
    *) usage ;;
esac
root=$(cd "$(dirname "$0")/../.." && pwd)
cd "$root"
for command in dotnet docker node npm openssl; do
    if ! command -v "$command" >/dev/null; then echo "Missing required command: $command" >&2; exit 1; fi
done
sdk=$(dotnet --version)
if (( ${sdk%%.*} < 10 )); then echo "Building the Alloy hosts requires the .NET 10 SDK or later." >&2; exit 1; fi
if ! node -e 'process.exit(Number(process.versions.node.split(".")[0]) >= 22 ? 0 : 1)'; then
    echo "The browser suite requires Node.js 22 or later." >&2; exit 1
fi
for major in "${versions[@]}"; do
    runtime=8
    if [[ $major == 13 ]]; then runtime=10; fi
    if ! dotnet --list-runtimes | grep -E "^Microsoft.AspNetCore.App ${runtime}\." >/dev/null; then
        echo "CMS $major requires Microsoft.AspNetCore.App $runtime.x on PATH." >&2
        exit 1
    fi
done

# This immutable Microsoft SQL Server image includes sqlcmd 18.
image=mcr.microsoft.com/mssql/server@sha256:05644dad1266ca3d445d1e8f6d2ebb9a6a03df9a39376e0f7b48917356dca9d9
scratch=$(mktemp -d)
container=${ALLOY_SQL_CONTAINER:-}
owned_container=
database=
host_pid=
host_log=
password() {
    local random
    random=$(openssl rand -hex 16) || return 1
    printf 'Aa1!%s\n' "$random"
}

sql() {
    # The administrator credential stays inside SQL Server. Feed SQL over stdin.
    docker exec -i "$container" sh -ec '
        export SQLCMDPASSWORD="${MSSQL_SA_PASSWORD:-${SA_PASSWORD:?missing SQL admin password}}"
        exec /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -b -l 4 -t 60 -W
    '
}

cleanup_site() {
    if [[ -n $host_pid ]]; then
        kill "$host_pid" 2>/dev/null || true
        wait "$host_pid" 2>/dev/null || true
        host_pid=
    fi
    if [[ -n $database ]]; then
        sql <<SQL || return 1
IF DB_ID('$database') IS NOT NULL
BEGIN
    ALTER DATABASE [$database] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [$database];
END
IF SUSER_ID('$database') IS NOT NULL DROP LOGIN [$database];
GO
SQL
        database=
    fi
}

finish() {
    local result=$?
    trap - EXIT
    set +e
    if [[ $result != 0 && -s $host_log ]]; then tail -n 100 "$host_log" >&2; fi
    cleanup_site || result=1
    if [[ -n $owned_container ]]; then docker rm -f "$owned_container" >/dev/null || result=1; fi
    rm -rf -- "$scratch"
    exit "$result"
}
trap finish EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
# Each invocation gets its own dependency tree, publish directory and browser profile.
mkdir "$scratch/browser"
cp tests/browser/{package.json,package-lock.json,alloy.test.mjs} "$scratch/browser/"
npm ci --prefix "$scratch/browser" --ignore-scripts --no-fund --no-audit
if [[ -z ${ALLOY_CHROME_PATH:-} ]]; then
    browser_args=(chromium)
    if [[ ${ALLOY_INSTALL_BROWSER_DEPS:-0} == 1 ]]; then browser_args=(--with-deps chromium); fi
    "$scratch/browser/node_modules/.bin/playwright" install "${browser_args[@]}"
elif [[ ! -x $ALLOY_CHROME_PATH ]]; then
    echo "Chrome is not executable: $ALLOY_CHROME_PATH" >&2
    exit 1
fi

if [[ -z $container ]]; then
    container="alloy-sql-$(openssl rand -hex 12)"
    owned_container=$(MSSQL_SA_PASSWORD=$(password) docker create --name "$container" --label "ao.session=${AO_SESSION_ID:-local}" \
        -p 127.0.0.1::1433 -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD \
        -e MSSQL_MEMORY_LIMIT_MB=2048 "$image")
    docker start "$owned_container" >/dev/null
fi
port=$(docker port "$container" 1433/tcp | sed -nE '1s/.*:([0-9]+)$/\1/p')
if [[ -z $port ]]; then echo "SQL Server must publish port 1433/tcp." >&2; exit 1; fi
for (( attempt=1; attempt<=60; attempt++ )); do
    if sql <<< 'SET NOCOUNT ON; SELECT @@VERSION;' >"$scratch/sql-version" 2>"$scratch/sql-error"; then break; fi
    if [[ $attempt == 60 || $(docker inspect --format '{{.State.Running}}' "$container") != true ]]; then
        cat "$scratch/sql-error" >&2
        if [[ -n $owned_container ]]; then docker logs --tail 80 "$owned_container" >&2; fi
        exit 1
    fi
    sleep 1
done
cat "$scratch/sql-version"
echo "SDK $sdk, Node $(node --version)"

for major in "${versions[@]}"; do
    project="tests/Alloy/Cms$major/Alloy.Cms$major.csproj"
    site="$scratch/site$major"
    state="$scratch/state$major"
    mkdir "$state"
    build="$scratch/build$major"
    dotnet restore "$project" --locked-mode --artifacts-path "$build"
    # A test-site publish also works in a standalone checkout without a local release branch.
    dotnet publish "$project" -c Release --no-restore --artifacts-path "$build" -o "$site" -m:1 -p:DisableGitVersionTask=true

    database="Alloy${major}_$(openssl rand -hex 12)"
    db_password=$(password)
    sql <<SQL
CREATE DATABASE [$database];
GO
CREATE LOGIN [$database] WITH PASSWORD = '$db_password', DEFAULT_DATABASE = [$database];
GO
USE [$database];
CREATE USER [$database] FOR LOGIN [$database];
ALTER ROLE db_owner ADD MEMBER [$database];
GO
SQL
    export ALLOY_EDITOR_PASSWORD
    ALLOY_EDITOR_PASSWORD=$(password)
    host_log="$state/host.log"
    (
        cd "$site"
        export ConnectionStrings__EPiServerDB="Server=127.0.0.1,$port;Database=$database;User ID=$database;Password=$db_password;Encrypt=True;TrustServerCertificate=True"
        export ALLOY_STATE="$state" ASPNETCORE_ENVIRONMENT=AlloyTests DOTNET_ROLL_FORWARD=LatestPatch
        exec dotnet "Alloy.Cms$major.dll"
    ) >"$host_log" 2>&1 &
    host_pid=$!
    for (( attempt=1; attempt<=120; attempt++ )); do
        if [[ -s "$state/ready.json" ]]; then break; fi
        if ! kill -0 "$host_pid" 2>/dev/null || [[ $attempt == 120 ]]; then
            echo "CMS $major failed to finish startup and seed its database." >&2; exit 1
        fi
        sleep 1
    done
    ALLOY_MANIFEST="$state/ready.json" ALLOY_CMS="$major" node --test --test-timeout=180000 "$scratch/browser/alloy.test.mjs"
    cleanup_site
    host_log=
done
