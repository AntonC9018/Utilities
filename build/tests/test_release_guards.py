import copy
import hashlib
from io import BytesIO
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

BUILD_DIRECTORY = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(BUILD_DIRECTORY))
import prepare_release
from package_artifact import (
    EXPECTED_DEPENDENCIES,
    PACKAGES,
    PROPS_PATH,
    WRAPPERS_PACKAGE_ID,
    package_metadata,
    required_package_files,
)
from prepare_release import select_artifact, valid_run, verify_archive

PRERELEASE_PACKAGES = frozenset({
    "Anton.Utilities.DependencyInjection.Helpers",
    "Anton.Utilities.DependencyInjection.ScopePlans",
    "Anton.Utilities.DependencyInjection.CommandDotNet",
})
EXTERNAL_DEPENDENCY_VERSIONS = {
    "Microsoft.Extensions.DependencyInjection": "10.0.1",
    "CommandDotNet": "8.1.1",
}


class ReleaseGuardTests(unittest.TestCase):
    def setUp(self):
        self.commit = "a" * 40
        self.repository = {"id": 123, "full_name": "AntonC9018/Utilities"}
        self.run = {
            "id": 789,
            "run_attempt": 2,
            "workflow_id": 456,
            "path": ".github/workflows/ci.yml",
            "event": "push",
            "head_branch": "main",
            "head_sha": self.commit,
            "status": "completed",
            "conclusion": "success",
            "repository": {"id": 123},
            "head_repository": {"id": 123},
        }
        self.expected_versions = {
            package_id: "0.2.0-preview.1" if package_id in PRERELEASE_PACKAGES else "0.2.0"
            for package_id, _ in PACKAGES
        }
        self.packages = {
            package_id: f"tested bytes for {package_id}".encode()
            for package_id, _ in PACKAGES
        }
        self.manifest = {
            "schema": 1,
            "repository": self.repository["full_name"],
            "commit": self.commit,
            "run_id": 789,
            "run_attempt": 2,
            "release_version": "0.2.0",
            "packages": [
                {
                    "package_id": package_id,
                    "version": self.expected_versions[package_id],
                    "file": f"{package_id}.{self.expected_versions[package_id]}.nupkg",
                    "sha256": hashlib.sha256(self.packages[package_id]).hexdigest(),
                }
                for package_id, _ in PACKAGES
            ],
        }
        self.artifact = {
            "id": 101,
            "name": f"utilities-packages-{self.commit}-attempt-2",
            "expired": False,
            "digest": "sha256:" + "b" * 64,
            "workflow_run": {
                "id": 789,
                "repository_id": 123,
                "head_repository_id": 123,
                "head_branch": "main",
                "head_sha": self.commit,
            },
        }

    def archive(self, manifest=None, packages=None, extra=None):
        output = BytesIO()
        selected_manifest = manifest or self.manifest
        selected_packages = self.packages if packages is None else packages
        with ZipFile(output, "w") as archive:
            archive.writestr("manifest.json", json.dumps(selected_manifest))
            for package_id, _ in PACKAGES:
                filename = f"{package_id}.{self.expected_versions[package_id]}.nupkg"
                archive.writestr(filename, selected_packages[package_id])
            if extra:
                archive.writestr(extra, "unexpected")
        data = output.getvalue()
        artifact = copy.deepcopy(self.artifact)
        artifact["digest"] = "sha256:" + hashlib.sha256(data).hexdigest()
        return data, artifact

    def verify(self, data, artifact):
        return verify_archive(
            data,
            artifact,
            self.repository,
            self.run,
            self.commit,
            "0.2.0",
            self.expected_versions,
        )

    def test_only_exact_successful_main_push_workflow_is_accepted(self):
        self.assertTrue(valid_run(self.run, self.repository, 456, self.commit))
        mutations = {
            "workflow_id": 999,
            "path": ".github/workflows/other.yml",
            "event": "pull_request",
            "head_branch": "feature",
            "head_sha": "c" * 40,
            "status": "in_progress",
            "conclusion": "failure",
            "repository": {"id": 999},
            "head_repository": {"id": 999},
        }
        for key, value in mutations.items():
            with self.subTest(key=key):
                self.assertFalse(valid_run(dict(self.run, **{key: value}), self.repository, 456, self.commit))

    def test_artifact_must_match_successful_run_attempt_and_provenance(self):
        self.assertEqual(self.artifact, select_artifact([self.artifact], self.run, self.repository, self.commit))
        for key, value in {
            "id": 999,
            "repository_id": 999,
            "head_repository_id": 999,
            "head_branch": "feature",
            "head_sha": "c" * 40,
        }.items():
            with self.subTest(key=key):
                artifact = copy.deepcopy(self.artifact)
                artifact["workflow_run"][key] = value
                with self.assertRaises(ValueError):
                    select_artifact([artifact], self.run, self.repository, self.commit)
        for changes in [{"expired": True}, {"digest": None}, {"name": "attempt-1"}]:
            with self.subTest(changes=changes), self.assertRaises((ValueError, TypeError)):
                select_artifact([dict(self.artifact, **changes)], self.run, self.repository, self.commit)
        with self.assertRaises(ValueError):
            select_artifact([self.artifact, self.artifact], self.run, self.repository, self.commit)

    def test_verified_archive_returns_exact_package_bytes(self):
        data, artifact = self.archive()
        verified = self.verify(data, artifact)
        expected = [
            (
                package_id,
                f"{package_id}.{self.expected_versions[package_id]}.nupkg",
                self.packages[package_id],
            )
            for package_id, _ in PACKAGES
        ]
        self.assertEqual(expected, verified)

    def test_archive_digest_mismatch_is_fatal(self):
        data, artifact = self.archive()
        artifact["digest"] = "sha256:" + "0" * 64
        with self.assertRaisesRegex(ValueError, "archive SHA-256"):
            self.verify(data, artifact)

    def test_manifest_provenance_and_version_mismatches_are_fatal(self):
        top_mutations = {
            "schema": 2,
            "repository": "attacker/fork",
            "commit": "c" * 40,
            "run_id": 999,
            "run_attempt": 1,
            "release_version": "0.3.0",
        }
        for key, value in top_mutations.items():
            with self.subTest(key=key):
                manifest = copy.deepcopy(self.manifest)
                manifest[key] = value
                data, artifact = self.archive(manifest)
                with self.assertRaises(ValueError):
                    self.verify(data, artifact)

        for key, value in {"package_id": "Other.Package", "version": "0.3.0", "file": "../injected.nupkg"}.items():
            with self.subTest(entry_key=key):
                manifest = copy.deepcopy(self.manifest)
                manifest["packages"][0][key] = value
                data, artifact = self.archive(manifest)
                with self.assertRaises(ValueError):
                    self.verify(data, artifact)

    def test_changed_package_bytes_are_rejected_even_with_valid_archive_digest(self):
        tampered = dict(self.packages)
        tampered["Anton.Utilities.DependencyInjection.ScopePlans"] = b"tampered"
        data, artifact = self.archive(packages=tampered)
        with self.assertRaisesRegex(ValueError, "nupkg SHA-256"):
            self.verify(data, artifact)

    def test_unexpected_entries_and_path_traversal_are_rejected(self):
        for name in ["extra.nupkg", "../script.py"]:
            data, artifact = self.archive(extra=name)
            with self.subTest(name=name), self.assertRaises(ValueError):
                self.verify(data, artifact)

    def _build_fixture_nupkg(
        self,
        package_id,
        version,
        *,
        dependencies=None,
        dependency_versions=None,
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
            dep_items.append(f'<dependency id="{dep_id}" version="{dep_version}" />')
        target_framework = ".NETStandard2.0" if package_id == WRAPPERS_PACKAGE_ID else "net10.0"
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

    def invoke_release(self, tag="v0.2.0", ancestor=True, runs=None, event_commit=None):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            event = root / "event.json"
            event.write_text(json.dumps({"action": "published", "release": {"draft": False, "tag_name": tag}}))
            self.repository["default_branch"] = "main"

            for idx, (package_id, _) in enumerate(PACKAGES):
                nupkg = self._build_fixture_nupkg(package_id, self.expected_versions[package_id])
                self.packages[package_id] = nupkg
                self.manifest["packages"][idx]["sha256"] = hashlib.sha256(nupkg).hexdigest()
            data, artifact = self.archive()

            def fake_api(endpoint, paginated=False):
                if endpoint.endswith("Utilities"):
                    return self.repository
                if endpoint.endswith("/actions/workflows/ci.yml"):
                    return {"id": 456, "path": ".github/workflows/ci.yml"}
                if "/runs?" in endpoint:
                    return [{"workflow_runs": [self.run] if runs is None else runs}]
                if endpoint.endswith("/actions/runs/789"):
                    return self.run
                if "/artifacts?" in endpoint:
                    return [{"artifacts": [artifact]}]
                self.fail(f"Unexpected API endpoint: {endpoint}")

            def fake_git(*arguments):
                if arguments[0] == "rev-parse":
                    return self.commit
                if arguments[0] == "show":
                    spec = arguments[1]
                    if spec == f"{self.commit}:{PROPS_PATH}":
                        return "<Project><PropertyGroup><VersionPrefix>0.2.0</VersionPrefix></PropertyGroup></Project>"
                    if any(spec.endswith(f"/{p}.csproj") for p in PRERELEASE_PACKAGES):
                        return "<Project><PropertyGroup><VersionSuffix>preview.1</VersionSuffix></PropertyGroup></Project>"
                    return "<Project><PropertyGroup /></Project>"
                self.fail(f"Unexpected git call: {arguments}")

            error = None if ancestor else subprocess.CalledProcessError(1, "git merge-base")
            env = {
                "GITHUB_EVENT_PATH": str(event),
                "GITHUB_EVENT_NAME": "release",
                "GITHUB_REPOSITORY": self.repository["full_name"],
                "GITHUB_SHA": self.commit if event_commit is None else event_commit,
            }
            output = root / "publish"
            with patch.dict(os.environ, env), patch.object(sys, "argv", ["prepare_release.py", str(output)]), \
                    patch.object(prepare_release, "api", side_effect=fake_api), \
                    patch.object(prepare_release, "git", side_effect=fake_git), \
                    patch.object(prepare_release.subprocess, "check_output", return_value=data), \
                    patch.object(prepare_release.subprocess, "run", side_effect=error) as ancestry:
                prepare_release.main()
                ancestry.assert_called_once_with(
                    ["git", "merge-base", "--is-ancestor", self.commit, "origin/main"], check=True
                )
                for package_id, _ in PACKAGES:
                    filename = f"{package_id}.{self.expected_versions[package_id]}.nupkg"
                    self.assertEqual(self.packages[package_id], (output / filename).read_bytes())

    def test_release_can_use_an_older_reachable_main_commit(self):
        self.invoke_release()

    def test_release_rejects_non_main_commit(self):
        with self.assertRaises(subprocess.CalledProcessError):
            self.invoke_release(ancestor=False)

    def test_release_rejects_tag_moved_after_publication(self):
        with self.assertRaisesRegex(ValueError, "tag moved"):
            self.invoke_release(event_commit="c" * 40)

    def test_release_rejects_source_tag_version_mismatch(self):
        with self.assertRaisesRegex(ValueError, "tag does not match"):
            self.invoke_release(tag="v0.3.0")

    def test_release_rejects_missing_successful_push_ci(self):
        with self.assertRaisesRegex(ValueError, "No successful main push"):
            self.invoke_release(runs=[])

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


if __name__ == "__main__":
    unittest.main()
