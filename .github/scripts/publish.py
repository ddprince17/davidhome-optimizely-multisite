"""Publish the packages from this run, including retries of a partially published set."""

import os
import re
import subprocess
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import urlopen
from xml.etree import ElementTree
from zipfile import ZipFile


def repository_commit(manifest):
    repository = manifest.find("{*}metadata/{*}repository")
    return repository.get("commit") if repository is not None else None


def main():
    sha = os.environ["GITHUB_SHA"]
    key = os.environ.get("NUGET_API_KEY")
    if not key:
        raise SystemExit("NuGet/login did not supply a temporary publishing key.")

    packages = {}
    for path in sorted(Path("out").glob("*.nupkg")):
        with ZipFile(path) as archive:
            spec, = (name for name in archive.namelist() if name.endswith(".nuspec"))
            manifest = ElementTree.fromstring(archive.read(spec))
        package_id = manifest.findtext("{*}metadata/{*}id")
        version = manifest.findtext("{*}metadata/{*}version")
        if repository_commit(manifest) != sha or package_id in packages:
            raise SystemExit(f"Unexpected commit or duplicate package ID in {path}")
        packages[package_id] = (path, version)

    expected = {project.stem for project in Path("src").glob("DavidHome.Optimizely.MultiSite*/*.csproj")}
    versions = {version for _, version in packages.values()}
    if packages.keys() != expected or len(versions) != 1:
        raise SystemExit("Expected all MultiSite packages at a single version.")
    if os.environ.get("GITHUB_REF") == "refs/heads/release/3.0.0":
        version, = versions
        if not re.fullmatch(r"3\.0\.0-beta\.(0|[1-9][0-9]*)", version.split("+", 1)[0]):
            raise SystemExit(f"Expected a 3.0.0-beta.N package set on release/3.0.0, got {version}.")

    for package_id, (path, version) in packages.items():
        result = subprocess.run(
            ["dotnet", "nuget", "push", str(path), "--source", "https://api.nuget.org/v3/index.json"],
            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace",
        )
        print(result.stdout.replace(key, "***"), end="", flush=True)
        if result.returncode == 0:
            continue

        # NuGet package identities omit SemVer build metadata. A retry may encounter an
        # immutable version uploaded by a previous attempt. Verify its origin before skipping it.
        name = package_id.lower()
        normalized = version.split("+", 1)[0].lower()
        url = f"https://api.nuget.org/v3-flatcontainer/{name}/{normalized}/{name}.nuspec"
        try:
            with urlopen(url, timeout=30) as response:
                existing = ElementTree.parse(response).getroot()
        except HTTPError as error:
            if error.code == 404:
                raise SystemExit(f"Push failed and NuGet.org has no indexed copy of {package_id} {version}.") from None
            raise
        if repository_commit(existing) != sha:
            raise SystemExit(f"{package_id} {version} on NuGet.org belongs to another commit.")
        print(f"Already published {package_id} {version} from {sha}.")


if __name__ == "__main__":
    main()
