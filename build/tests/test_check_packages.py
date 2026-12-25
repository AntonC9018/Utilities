from io import BytesIO
from pathlib import Path
import sys
import tempfile
import unittest
from zipfile import ZipFile

BUILD_DIRECTORY = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(BUILD_DIRECTORY))
from check_packages import (
    ANALYZER_PACKAGE_IDS,
    EXPECTED_DEPENDENCIES,
    GENERATOR_CARRIERS,
    PACKAGES,
    WRAPPERS_PACKAGE_ID,
    package_metadata,
    required_package_files,
)

PRERELEASE_PACKAGES = frozenset({
    "Anton.Utilities.DependencyInjection.Helpers",
    "Anton.Utilities.DependencyInjection.ScopePlans",
    "Anton.Utilities.DependencyInjection.CommandDotNet",
    "Anton.Utilities.Trees",
    "Anton.Utilities.BasicOperations",
    "Anton.Utilities.Building",
    "Anton.Utilities.Layers",
    "Anton.Utilities.Layers.Json",
    "Anton.Utilities.ScopedConfigs",
    "Anton.Utilities.Generators",
})
EXTERNAL_DEPENDENCY_VERSIONS = {
    "Microsoft.Extensions.DependencyInjection": "10.0.1",
    "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.1",
    "Microsoft.Extensions.Options": "10.0.1",
    "CommandDotNet": "8.1.1",
}


class PackageMetadataTests(unittest.TestCase):
    def setUp(self):
        self.commit = "a" * 40
        self.expected_versions = {
            package_id: "0.2.0-preview.1" if package_id in PRERELEASE_PACKAGES else "0.2.0"
            for package_id, _ in PACKAGES
        }

    def _build_fixture_nupkg(
        self,
        package_id,
        version,
        *,
        dependencies=None,
        dependency_versions=None,
        dependency_attributes="",
        files=None,
        omit_files=(),
    ):
        dep_ids = EXPECTED_DEPENDENCIES[package_id] if dependencies is None else dependencies
        dep_items = []
        for dep_id in sorted(dep_ids):
            if dependency_versions and dep_id in dependency_versions:
                dep_version = dependency_versions[dep_id]
            elif dep_id in EXTERNAL_DEPENDENCY_VERSIONS:
                dep_version = EXTERNAL_DEPENDENCY_VERSIONS[dep_id]
            else:
                dep_version = self.expected_versions[dep_id]
            dep_items.append(f'<dependency id="{dep_id}" version="{dep_version}" {dependency_attributes} />')
        target_framework = ".NETStandard2.0" if package_id in ANALYZER_PACKAGE_IDS else "net10.0"
        deps_xml = (
            f'<dependencies><group targetFramework="{target_framework}">{"".join(dep_items)}</group></dependencies>'
            if dep_items
            else f'<dependencies><group targetFramework="{target_framework}" /></dependencies>'
        )
        package_files = set(required_package_files(package_id)) if files is None else set(files)
        package_files -= set(omit_files)
        stream = BytesIO()
        with ZipFile(stream, "w") as package:
            spec_xml = f'''
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata>
    <id>{package_id}</id>
    <version>{version}</version>
    <repository commit="{self.commit}" />
    {deps_xml}
  </metadata>
</package>'''
            package.writestr(f"{package_id}.nuspec", spec_xml)
            for entry in sorted(package_files):
                package.writestr(entry, b"fixture")
        return stream.getvalue()

    def test_package_metadata_validates_all_packages_and_rejects_drift(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            for package_id, _ in PACKAGES:
                path = root / f"{package_id}.nupkg"
                path.write_bytes(self._build_fixture_nupkg(package_id, self.expected_versions[package_id]))
                version, commit = package_metadata(path, package_id, expected_versions=self.expected_versions)
                self.assertEqual(self.expected_versions[package_id], version)
                self.assertEqual(self.commit, commit)

            coding_rules = root / "leaks-coding-rules.nupkg"
            coding_rules.write_bytes(
                self._build_fixture_nupkg(
                    "Anton.Utilities",
                    "0.2.0",
                    dependencies={"Anton.CodingRules"},
                    dependency_versions={"Anton.CodingRules": "0.2.0"},
                )
            )
            with self.assertRaisesRegex(ValueError, "Anton.CodingRules"):
                package_metadata(coding_rules, "Anton.Utilities")

            wrong_deps = root / "wrong-richtext-deps.nupkg"
            wrong_deps.write_bytes(
                self._build_fixture_nupkg("Anton.Utilities.RichText.Html", "0.2.0", dependencies=set())
            )
            with self.assertRaisesRegex(ValueError, "Unexpected dependencies"):
                package_metadata(wrong_deps, "Anton.Utilities.RichText.Html")

            stale_dep_version = root / "stale-dep-version.nupkg"
            stale_dep_version.write_bytes(
                self._build_fixture_nupkg(
                    "Anton.Utilities.RichText.Markdown",
                    "0.2.0",
                    dependency_versions={"Anton.Utilities.RichText": "0.1.0"},
                )
            )
            with self.assertRaisesRegex(ValueError, "dependency version"):
                package_metadata(
                    stale_dep_version,
                    "Anton.Utilities.RichText.Markdown",
                    expected_versions=self.expected_versions,
                )

            for omitted in (
                "analyzers/dotnet/cs/Wrappers.SourceGenerator.dll",
                "lib/netstandard2.0/Wrappers.Shared.dll",
                "README.md",
            ):
                missing_file = root / f"wrappers-missing-{Path(omitted).name}.nupkg"
                missing_file.write_bytes(
                    self._build_fixture_nupkg(WRAPPERS_PACKAGE_ID, "0.2.0", omit_files=(omitted,))
                )
                with self.subTest(omitted=omitted), self.assertRaisesRegex(ValueError, "Missing required package files"):
                    package_metadata(missing_file, WRAPPERS_PACKAGE_ID)

            wrong_lib = root / "wrappers-with-net10-lib.nupkg"
            wrong_lib.write_bytes(
                self._build_fixture_nupkg(
                    WRAPPERS_PACKAGE_ID,
                    "0.2.0",
                    files=required_package_files(WRAPPERS_PACKAGE_ID) | {"lib/net10.0/Anton.Utilities.Wrappers.dll"},
                )
            )
            with self.assertRaisesRegex(ValueError, "lib/net10.0"):
                package_metadata(wrong_lib, WRAPPERS_PACKAGE_ID)

    def test_every_package_has_to_pass_the_generator_on(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary) / "carrier.nupkg"
            for package_id in GENERATOR_CARRIERS:
                version = self.expected_versions[package_id]
                for attributes, passes in (
                    ('include="All"', True),
                    ('exclude="Runtime,Compile"', True),
                    ('exclude="Build,Analyzers"', False),
                    ('include="Compile"', False),
                ):
                    path.write_bytes(
                        self._build_fixture_nupkg(package_id, version, dependency_attributes=attributes)
                    )
                    with self.subTest(package_id=package_id, attributes=attributes):
                        if passes:
                            package_metadata(path, package_id)
                        else:
                            with self.assertRaisesRegex(ValueError, "pass on the generator"):
                                package_metadata(path, package_id)


if __name__ == "__main__":
    unittest.main()
