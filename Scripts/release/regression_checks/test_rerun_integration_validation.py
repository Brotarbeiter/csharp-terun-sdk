"""Regression tests for the per-product Unity integration gate."""

from __future__ import annotations

import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import unittest
from unittest import mock

from Scripts.release import run_rerun_integration_validation as runner
from Scripts.release.regression_checks.test_release_tooling.foundation import parse_workflow_jobs
from Scripts.release.rerun_integration import checks, common, modes, project_files


_REPO_ROOT = Path(__file__).resolve().parents[3]
_FOXGLOVE = "dev.terun.foxglove"
_RERUN = "dev.terun.rerun"


def _manifest(project: Path) -> dict:
    """Read the generated Unity package manifest."""
    return json.loads((project / "Packages/manifest.json").read_text(encoding="utf-8"))


class RerunIntegrationValidationTests(unittest.TestCase):
    """Behavioral tests for mode selection, generated projects, and recording checks."""

    def test_validation_builds_only_the_requested_players(self) -> None:
        """Selected modes run in the Editor and share one IL2CPP switch."""
        both = ("foxglove-only", "rerun-only")
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            unity = root / "Unity.exe"
            unity.touch()
            for arguments, expected_modes, expected_players in (
                ([], both, both),
                (["--il2cpp", "all"], both, both),
                (["--il2cpp", "none"], both, ()),
                (["--modes", "rerun-only"], ("rerun-only",), ("rerun-only",)),
                (["--modes", "rerun-only,foxglove-only", "--il2cpp", "none"], both, ()),
                (["--modes", "foxglove-only", "--il2cpp", "all"], ("foxglove-only",), ("foxglove-only",)),
            ):
                with self.subTest(arguments), \
                        mock.patch.object(runner, "create_project"), \
                        mock.patch.object(runner, "write_il2cpp_builder"), \
                        mock.patch.object(runner, "write_integration_tests"), \
                        mock.patch.object(runner, "run_mode", return_value={}) as run_mode, \
                        mock.patch("builtins.print"):
                    self.assertEqual(0, runner.main([
                        "--unity", str(unity), "--output", str(root / "out"), *arguments]))
                    calls = [call.args for call in run_mode.call_args_list]
                    self.assertEqual(expected_modes, tuple(call[2] for call in calls))
                    self.assertEqual(expected_players, tuple(call[2] for call in calls if call[3]))

    def test_unknown_mode_is_rejected_before_unity_starts(self) -> None:
        """A misspelled mode cannot pass as an empty selection."""
        with tempfile.TemporaryDirectory() as temp:
            unity = Path(temp) / "Unity.exe"
            unity.touch()
            with mock.patch.object(runner, "run_mode") as run_mode, mock.patch("builtins.print"):
                self.assertEqual(1, runner.main([
                    "--unity", str(unity), "--output", temp, "--modes", "combined-positive"]))
            run_mode.assert_not_called()

    def test_each_mode_installs_exactly_one_product(self) -> None:
        """The two mutually exclusive packages never share a generated project."""
        installed = {}
        for mode in modes.MODES:
            with tempfile.TemporaryDirectory() as temp:
                project = Path(temp) / "project"
                project_files.create_project(project, mode.package)
                dependencies = _manifest(project)["dependencies"]
                products = [name for name in dependencies if name.startswith("dev.terun.")]
                self.assertEqual([mode.package], products)
                source = Path(dependencies[mode.package].removeprefix("file:"))
                self.assertEqual(
                    mode.package, json.loads((source / "package.json").read_text(encoding="utf-8"))["name"])
                installed[mode.name] = products[0]
        self.assertEqual({"foxglove-only": _FOXGLOVE, "rerun-only": _RERUN}, installed)

    def test_rerun_project_relies_on_the_package_dependencies(self) -> None:
        """The project must not add a Unity package that the Rerun package forgot to declare."""
        with tempfile.TemporaryDirectory() as temp:
            project = Path(temp) / "project"
            project_files.create_project(project, _RERUN)
            manifest = _manifest(project)
        declared = json.loads(
            (_REPO_ROOT / "Packages" / "backends" / _RERUN / "package.json").read_text(encoding="utf-8"))["dependencies"]
        self.assertTrue(declared)
        self.assertEqual(set(), set(declared) & set(manifest["dependencies"]))
        self.assertNotIn("com.unity.burst", manifest["dependencies"])
        self.assertNotIn("scopedRegistries", manifest)
        self.assertEqual([_RERUN], manifest["testables"])

    def test_create_project_adds_live_transport_and_samples(self) -> None:
        """The persistent development project has every sample and the live-view packages."""
        with tempfile.TemporaryDirectory() as temp:
            project = Path(temp) / "rerun-dev"
            with mock.patch.object(runner, "run_mode") as run_mode, mock.patch("builtins.print"):
                self.assertEqual(0, runner.main([
                    "--unity", str(Path(temp) / "missing.exe"), "--create-project", str(project)]))
            run_mode.assert_not_called()
            manifest = _manifest(project)
            self.assertEqual([["org.nuget"]], [registry["scopes"] for registry in manifest["scopedRegistries"]])
            self.assertEqual("https://unitynuget-registry.openupm.com", manifest["scopedRegistries"][0]["url"])
            dependencies = manifest["dependencies"]
            for name in ("com.cysharp.yetanotherhttphandler", "com.cysharp.yetanotherhttphandler.dependencies"):
                self.assertTrue(dependencies[name].endswith("#1.11.5"), dependencies[name])
            shipped = {path.name for path in (_REPO_ROOT / "Packages" / "backends" / _RERUN / "Samples~").iterdir() if path.is_dir()}
            copied = {path.name for path in (project / "Assets/Samples/Rerun").iterdir() if path.is_dir()}
            self.assertEqual(6, len(shipped))
            self.assertEqual(shipped, copied)
            self.assertTrue((project / "ProjectSettings/ProjectVersion.txt").is_file())

    def test_create_project_keeps_an_existing_folder(self) -> None:
        """A wrong path must never delete or overwrite user files."""
        with tempfile.TemporaryDirectory() as temp:
            project = Path(temp) / "existing"
            project.mkdir()
            (project / "notes.txt").write_text("keep", encoding="utf-8")
            with mock.patch("builtins.print"):
                self.assertEqual(1, runner.main(["--create-project", str(project)]))
            self.assertEqual(["notes.txt"], [path.name for path in project.iterdir()])
            self.assertEqual("keep", (project / "notes.txt").read_text(encoding="utf-8"))

    def test_full_rerun_validation_rejects_the_foxglove_sdk(self) -> None:
        """The packages fail together with one clear error, and removing the SDK repairs the project."""
        guard = ("Packages/backends/dev.terun.rerun/Runtime/PackageExclusivity.cs(8,8): error CS1029: #error: "
                 f"'Unity2Foxglove SDK ({_FOXGLOVE}) and Unity2Rerun SDK ({_RERUN}) cannot be installed in the "
                 "same project. Remove one of them in Window > Package Manager.'\n")
        other = "Packages/A.cs(1,1): error CS0433: The type 'B' exists in both 'C' and 'D'\n"
        for rejected, repaired, accepted in (
            ((1, guard * 3), (0, ""), True),
            ((0, ""), (0, ""), False),
            ((1, other), (0, ""), False),
            ((1, guard + other), (0, ""), False),
            ((1, guard), (1, other), False),
        ):
            with self.subTest(rejected=rejected, repaired=repaired), tempfile.TemporaryDirectory() as temp:
                project = Path(temp) / "project"
                project_files.create_project(project, _RERUN)
                original = _manifest(project)
                installed = []

                def compile_project(*_arguments: object) -> tuple[int, str]:
                    """Record the installed packages and return the next Unity result."""
                    installed.append(_manifest(project)["dependencies"])
                    return (rejected, repaired)[len(installed) - 1]

                with mock.patch.object(modes, "run_logged", side_effect=compile_project):
                    if accepted:
                        modes.verify_exclusivity(Path("Unity.exe"), project, {}, 60, Path(temp) / "out")
                    else:
                        with self.assertRaises(RuntimeError):
                            modes.verify_exclusivity(Path("Unity.exe"), project, {}, 60, Path(temp) / "out")
                self.assertTrue({_FOXGLOVE, _RERUN} <= set(installed[0]))
                for dependencies in installed[1:]:
                    self.assertEqual(original["dependencies"], dependencies)

    def test_exclusivity_runs_only_with_the_rerun_player_build(self) -> None:
        """Editor-only and Foxglove runs do not pay for the two extra compilations."""
        for mode, il2cpp, expected in (
            ("rerun-only", True, 1), ("rerun-only", False, 0), ("foxglove-only", True, 0),
        ):
            with self.subTest(mode=mode, il2cpp=il2cpp), \
                    mock.patch.object(modes, "run_logged", return_value=(0, "")), \
                    mock.patch.object(modes, "_run_editmode_tests", return_value=(Path("results.xml"), {})), \
                    mock.patch.object(modes, "_build_and_capture_player", return_value={}), \
                    mock.patch.object(modes, "verify_exclusivity") as verify:
                result = modes.run_mode(Path("Unity.exe"), Path("project"), mode, il2cpp, 60, Path("out"))
                self.assertEqual(expected, verify.call_count)
                self.assertEqual("PASS" if expected else None, result.get("exclusivity"))

    def test_test_results_fail_closed(self) -> None:
        """Skipped, failed, empty, or missing tests cannot count as a pass."""
        with tempfile.TemporaryDirectory() as temp:
            results = Path(temp) / "results.xml"
            for attributes, marker, accepted in (
                ('total="1" passed="1" failed="0" inconclusive="0" skipped="0"', "Expected", True),
                ('total="1" passed="1" failed="0" inconclusive="0" skipped="0"', "Missing", False),
                ('total="1" passed="0" failed="0" inconclusive="0" skipped="1"', "Expected", False),
                ('total="1" passed="0" failed="1" inconclusive="0" skipped="0"', "Expected", False),
                ('total="0" passed="0" failed="0" inconclusive="0" skipped="0"', "Expected", False),
            ):
                results.write_text(
                    f'<test-run {attributes}><test-case fullname="Suite.Expected" /></test-run>', encoding="utf-8")
                with self.subTest(attributes=attributes, marker=marker):
                    if accepted:
                        self.assertEqual(1, checks.parse_nunit_results(results, (marker,))["passed"])
                    else:
                        with self.assertRaises(RuntimeError):
                            checks.parse_nunit_results(results, (marker,))

    def test_player_recording_requires_the_pinned_rerun_cli(self) -> None:
        """Player RRD verification must fail closed unless the resolved CLI reports the pinned version."""
        pinned = checks.RERUN_CLI_VERSION
        with mock.patch.dict(os.environ, {"RERUN_CLI": "pinned-rerun"}):
            for reported, code, accepted in (
                (f"rerun-cli {pinned} (base web_viewer) [rustc 1.92.0]", 0, True),
                (f"rerun-cli {pinned}0 (base)", 0, False),
                ("rerun-cli 0.46.1 (base)", 0, False),
                (f"rerun-cli {pinned} (base)", 1, False),
                ("", 0, False),
            ):
                completed = subprocess.CompletedProcess(["pinned-rerun"], code, reported, "")
                with self.subTest(reported=reported, code=code), \
                        mock.patch.object(checks, "_run_cli", return_value=completed) as run_cli:
                    if accepted:
                        self.assertEqual("pinned-rerun", checks.resolve_rerun_cli())
                    else:
                        with self.assertRaises(RuntimeError):
                            checks.resolve_rerun_cli()
                    run_cli.assert_called_once_with("pinned-rerun", "--version", timeout=60)

    def test_player_recording_needs_every_expected_value(self) -> None:
        """A Player recording that lacks one expected value is rejected, and entity and value are named."""
        printed = {
            "/telemetry/player/value": (
                "2023-11-14T22:13:20.000000123", "[1.0]",
                "index_name: log_tick", "index_name: log_time", "index_name: source_time"),
            "/world/Arm": ("[[1.0, 2.0, -3.0]]",),
            "/logs/player": ("generated in the player",),
            "/metrics/player": ("[42.0]",),
            "/metrics/asmdef": ("[7.0]",),
            "/world/terun_member": ("[[1.0, 2.0, -3.0]]",),
            "/world/terun": ("[[4.0, 5.0, -6.0]]",),
            "/world/Camera": ("[[255, 216, 255, ", "[image/jpeg]"),
        }
        self.assertEqual(printed, checks.PLAYER_ROWS)
        cases = [(None, None), *((entity, value) for entity, values in printed.items() for value in values)]
        for missing_entity, missing_value in cases:
            def run_cli(_cli: str, _group: str, command: str, *arguments: str) -> subprocess.CompletedProcess[str]:
                """Print the rows of the requested entity without the missing value."""
                entity = arguments[arguments.index("--entity") + 1] if command == "print" else None
                values = [f"entity_path: {entity}", *printed.get(entity, ())]
                if entity == missing_entity and missing_value:
                    values.remove(missing_value)
                return subprocess.CompletedProcess(["rerun"], 0, "\n".join(values), "")
            with self.subTest(entity=missing_entity, value=missing_value), \
                    mock.patch.object(checks, "resolve_rerun_cli", return_value="rerun"), \
                    mock.patch.object(checks, "_run_cli", side_effect=run_cli):
                if missing_entity is None:
                    self.assertEqual(list(printed), checks.verify_player_rrd(Path("player.rrd"))["entities"])
                else:
                    with self.assertRaisesRegex(RuntimeError, re.escape(f"{missing_entity}: {missing_value}")):
                        checks.verify_player_rrd(Path("player.rrd"))

    def test_rerun_workflow_pins_the_cli_and_uploads_nested_evidence(self) -> None:
        """The CI job installs the pinned CLI and its upload globs cover every evidence file the gate writes."""
        workflow = (_REPO_ROOT / ".github/workflows/unity-compile.yml").read_text(encoding="utf-8")
        job = workflow.split("\n  unity_rerun_integration:\n", 1)[1].split("\n  unity_required:\n", 1)[0]
        self.assertIn(f" rerun-sdk=={common.RERUN_CLI_VERSION}", job)
        upload = job.split("uses: actions/upload-artifact@", 1)[1]
        block = upload.split("path: |\n", 1)[1].split("if-no-files-found:", 1)[0]
        patterns = [line.strip() for line in block.splitlines() if line.strip()]
        output = "build/226b/rerun-integration"
        evidence = {
            "summary.json",
            "rerun-only/compile.log",
            "rerun-only/editmode-results.xml",
            "rerun-only/player.log",
            f"rerun-only/{common.CAPTURE_PREFIX}c3/player.rrd",
        }
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            for name in evidence:
                path = root / output / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(b"x")
            uploaded = {
                path.relative_to(root / output).as_posix()
                for pattern in patterns
                for path in root.glob(pattern)
                if path.is_file()
            }
        self.assertEqual(evidence, uploaded)

    def test_cached_project_reuses_library_and_resets_ephemeral_folders(self) -> None:
        """Cached runs keep Library/ and lockfile when inputs match while wiping Assets/, Temp/, Obj/, Logs/."""
        with tempfile.TemporaryDirectory() as temp:
            project = Path(temp) / "ro"
            project.mkdir()
            project_files.prepare_cached_project(project, _RERUN)
            library_marker = project / "Library" / "Bee" / "cache.bin"
            library_marker.parent.mkdir(parents=True)
            library_marker.write_bytes(b"bee")
            lockfile = project / "Packages" / "packages-lock.json"
            lockfile.write_text('{"dependencies":{}}\n', encoding="utf-8")
            stale_asset = project / "Assets" / "Stale.cs"
            stale_asset.write_text("// stale\n", encoding="utf-8")
            settings_path = project / "ProjectSettings" / "ProjectSettings.asset"
            settings_path.write_text("  scriptingDefineSymbols:\n    Standalone: STALE\n", encoding="utf-8")
            for folder in ("Temp", "Obj", "Logs"):
                (project / folder).mkdir(parents=True, exist_ok=True)
                (project / folder / "junk.tmp").write_text("x", encoding="utf-8")

            project_files.prepare_cached_project(project, _RERUN)

            self.assertEqual(b"bee", library_marker.read_bytes())
            self.assertTrue(lockfile.is_file())
            self.assertFalse(stale_asset.exists())
            for folder in ("Temp", "Obj", "Logs"):
                self.assertFalse((project / folder).exists())
            self.assertTrue((project / "Assets" / "Samples" / "Rerun").is_dir())
            self.assertIn("  scriptingDefineSymbols: {}\n", settings_path.read_text(encoding="utf-8"))

            foxglove_project = Path(temp) / "fo"
            project_files.prepare_cached_project(foxglove_project, _FOXGLOVE)
            fg_marker = foxglove_project / "Library" / "marker.bin"
            fg_marker.parent.mkdir(parents=True)
            fg_marker.write_bytes(b"fg")
            project_files.prepare_cached_project(foxglove_project, _FOXGLOVE)
            self.assertEqual(b"fg", fg_marker.read_bytes())
            self.assertFalse((foxglove_project / "Assets" / "Samples").exists())

    def test_cached_project_self_heals_stale_manifest_and_version_mismatch(self) -> None:
        """Stale manifests, dirty/corrupt lockfiles, missing/mismatched versions, and non-Unity dirs fail safely."""
        source_version = (_REPO_ROOT / "Unity2Foxglove" / "ProjectSettings" / "ProjectVersion.txt").read_bytes()
        with tempfile.TemporaryDirectory() as temp:
            project = Path(temp) / "ro"
            project_files.prepare_cached_project(project, _RERUN)
            expected_manifest = (project / "Packages" / "manifest.json").read_text(encoding="utf-8")
            library_marker = project / "Library" / "Bee" / "cache.bin"
            library_marker.parent.mkdir(parents=True)
            library_marker.write_bytes(b"bee")
            lockfile = project / "Packages" / "packages-lock.json"
            lockfile.write_text('{"dependencies":{}}\n', encoding="utf-8")

            tampered = json.loads(expected_manifest)
            tampered["dependencies"][_FOXGLOVE] = "file:D:/stale"
            (project / "Packages" / "manifest.json").write_text(json.dumps(tampered, indent=2) + "\n", encoding="utf-8")
            project_files.prepare_cached_project(project, _RERUN)
            self.assertEqual(expected_manifest, (project / "Packages" / "manifest.json").read_text(encoding="utf-8"))
            self.assertFalse(lockfile.exists())
            self.assertTrue(library_marker.is_file())

            lockfile.write_text(json.dumps({"dependencies": {_FOXGLOVE: {"version": "file:x"}}}), encoding="utf-8")
            project_files.prepare_cached_project(project, _RERUN)
            self.assertFalse(lockfile.exists())

            lockfile.write_text("{truncated", encoding="utf-8")
            project_files.prepare_cached_project(project, _RERUN)
            self.assertFalse(lockfile.exists())

            lockfile.write_text('{"dependencies":{}}\n', encoding="utf-8")
            (project / "Packages" / "manifest.json").write_bytes(b"\xff\xfe")
            project_files.prepare_cached_project(project, _RERUN)
            self.assertEqual(expected_manifest, (project / "Packages" / "manifest.json").read_text(encoding="utf-8"))
            self.assertFalse(lockfile.exists())

            version_path = project / "ProjectSettings" / "ProjectVersion.txt"
            version_path.write_text("m_EditorVersion: 0.0.0f0\n", encoding="utf-8")
            project_files.prepare_cached_project(project, _RERUN)
            self.assertFalse((project / "Library").exists())
            self.assertEqual(source_version, version_path.read_bytes())

            library_marker.parent.mkdir(parents=True)
            library_marker.write_bytes(b"bee")
            version_path.unlink()
            project_files.prepare_cached_project(project, _RERUN)
            self.assertFalse((project / "Library").exists())
            self.assertEqual(source_version, version_path.read_bytes())

            foreign = Path(temp) / "foreign"
            foreign.mkdir()
            notes = foreign / "notes.txt"
            notes.write_text("keep", encoding="utf-8")
            with self.assertRaises(RuntimeError):
                project_files.prepare_cached_project(foreign, _RERUN)
            self.assertEqual("keep", notes.read_text(encoding="utf-8"))

            unowned_unity = Path(temp) / "unowned"
            (unowned_unity / "Library").mkdir(parents=True)
            user_asset = unowned_unity / "Assets" / "User.cs"
            user_asset.parent.mkdir(parents=True)
            user_asset.write_text("// user file\n", encoding="utf-8")
            with self.assertRaises(RuntimeError):
                project_files.prepare_cached_project(unowned_unity, _RERUN)
            self.assertEqual("// user file\n", user_asset.read_text(encoding="utf-8"))

            with self.assertRaises(RuntimeError):
                project_files.prepare_cached_project(project, _FOXGLOVE)

    def test_cached_project_rejects_linked_settings_and_packages(self) -> None:
        """Symlinked or junctioned ProjectSettings/ or Packages/ must fail before deleting Assets/ or writing outside."""
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            external = root / "external"
            external.mkdir()
            ext_version = external / "ProjectVersion.txt"
            ext_version.write_text("external-version\n", encoding="utf-8")
            ext_settings = external / "ProjectSettings.asset"
            ext_settings.write_text("external-settings\n", encoding="utf-8")
            ext_manifest = external / "manifest.json"
            ext_manifest.write_text("external-manifest\n", encoding="utf-8")

            for target_dir_name, expected_file, expected_text in (
                ("ProjectSettings", ext_settings, "external-settings\n"),
                ("Packages", ext_manifest, "external-manifest\n"),
            ):
                with self.subTest(target=target_dir_name):
                    project = root / f"linked-{target_dir_name}"
                    project_files.prepare_cached_project(project, _RERUN)
                    asset_marker = project / "Assets" / "KeepBeforePreflight.cs"
                    asset_marker.write_text("// keep\n", encoding="utf-8")
                    link_path = project / target_dir_name
                    shutil.rmtree(link_path)
                    if os.name == "nt":
                        import _winapi
                        _winapi.CreateJunction(str(external), str(link_path))
                    else:
                        os.symlink(external, link_path, target_is_directory=True)
                    try:
                        self.assertTrue(project_files._is_link_or_junction(link_path))
                        self.assertFalse(project_files._is_link_or_junction(external))
                        with self.assertRaises(RuntimeError):
                            project_files.prepare_cached_project(project, _RERUN)
                        self.assertTrue(asset_marker.is_file())
                        self.assertEqual(expected_text, expected_file.read_text(encoding="utf-8"))
                    finally:
                        if os.name == "nt":
                            os.rmdir(link_path)
                        else:
                            link_path.unlink()

            if os.name == "nt":
                import _winapi
                unity = root / "Unity.exe"
                unity.touch()
                linked_root = root / "linked-cache-root"
                _winapi.CreateJunction(str(external), str(linked_root))
                try:
                    with mock.patch.object(runner, "run_mode", return_value={"compile": "PASS"}), \
                            mock.patch("builtins.print"):
                        self.assertEqual(1, runner.main([
                            "--unity", str(unity), "--output", str(root / "out-junction"),
                            "--cache-root", str(linked_root), "--il2cpp", "none",
                        ]))
                finally:
                    os.rmdir(linked_root)

    def test_runner_persists_cache_root_and_cleans_ephemeral_mode(self) -> None:
        """Cached runs keep per-mode Library/ after generating scripts; ephemeral runs clean per mode and on error."""
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            unity = root / "Unity.exe"
            unity.touch()
            cache_root = root / "Library-rr"
            seen: list[tuple[Path, bool, bool]] = []

            def fake_run_mode(_unity: Path, project: Path, _mode: str, _il2cpp: bool, _timeout: int, _output: Path) -> dict:
                """Verify generated scripts are present when Unity runs and persist Library/."""
                builder_ok = (project / "Assets" / "Editor" / "RerunIl2CppValidation.cs").is_file()
                tests_ok = any((project / "Assets").rglob("*Tests.cs"))
                seen.append((project, builder_ok, tests_ok))
                (project / "Library").mkdir(parents=True, exist_ok=True)
                return {"compile": "PASS"}

            with mock.patch.object(runner, "run_mode", side_effect=fake_run_mode), \
                    mock.patch("builtins.print"):
                self.assertEqual(0, runner.main([
                    "--unity", str(unity), "--output", str(root / "out"),
                    "--cache-root", str(cache_root), "--il2cpp", "none",
                ]))
            self.assertEqual(
                [(cache_root.resolve() / "fo", True, True), (cache_root.resolve() / "ro", True, True)],
                seen,
            )
            self.assertTrue((cache_root.resolve() / "fo" / "Library").is_dir())
            self.assertTrue((cache_root.resolve() / "ro" / "Library").is_dir())

            def fail_on_second(_unity: Path, project: Path, mode: str, _il2cpp: bool, _timeout: int, _output: Path) -> dict:
                """Fail on the second mode to verify cleanup behavior."""
                if mode == "rerun-only":
                    raise RuntimeError("boom")
                return {"compile": "PASS"}

            with mock.patch.object(runner, "run_mode", side_effect=fail_on_second), \
                    mock.patch("builtins.print"):
                self.assertEqual(1, runner.main([
                    "--unity", str(unity), "--output", str(root / "out-cache-fail"),
                    "--cache-root", str(cache_root), "--il2cpp", "none",
                ]))
            self.assertTrue((cache_root.resolve() / "fo" / "Library").is_dir())

            ephemeral_seen: list[Path] = []

            def record_ephemeral(_unity: Path, project: Path, _mode: str, _il2cpp: bool, _timeout: int, _output: Path) -> dict:
                """Confirm the prior mode's project directory is deleted before the next mode starts."""
                for previous in ephemeral_seen:
                    self.assertFalse(previous.exists())
                ephemeral_seen.append(project)
                return {"compile": "PASS"}

            with mock.patch.object(runner, "run_mode", side_effect=record_ephemeral), \
                    mock.patch("builtins.print"):
                self.assertEqual(0, runner.main([
                    "--unity", str(unity), "--output", str(root / "out-ephemeral"),
                    "--il2cpp", "none",
                ]))
            self.assertEqual(2, len(ephemeral_seen))
            self.assertFalse(ephemeral_seen[0].parent.exists())

            failed_ephemeral: list[Path] = []

            def fail_ephemeral(_unity: Path, project: Path, _mode: str, _il2cpp: bool, _timeout: int, _output: Path) -> dict:
                """Record ephemeral root and fail to test finally cleanup."""
                failed_ephemeral.append(project)
                raise RuntimeError("boom")

            with mock.patch.object(runner, "run_mode", side_effect=fail_ephemeral):
                self.assertEqual(1, runner.main([
                    "--unity", str(unity), "--output", str(root / "out-ephemeral-fail"),
                    "--modes", "rerun-only", "--il2cpp", "none",
                ]))
            self.assertFalse(failed_ephemeral[0].parent.exists())

            self.assertEqual(1, runner.main([
                "--create-project", str(root / "created"), "--cache-root", str(cache_root),
            ]))
            self.assertEqual(1, runner.main([
                "--unity", str(unity), "--output", str(root / "out-bad"), "--cache-root", "",
            ]))
            self.assertEqual(1, runner.main([
                "--unity", str(unity), "--output", str(root / "out-repo"), "--cache-root", str(_REPO_ROOT),
            ]))

    def test_workflows_route_build_temp_outside_workspace(self) -> None:
        """Windows self-hosted workflows must keep TEMP/TMP under RUNNER_TEMP instead of build/tmp."""
        for rel in (".github/workflows/windows-ros2-native.yml", ".github/workflows/package-topology-unity.yml"):
            text = (_REPO_ROOT / rel).read_text(encoding="utf-8")
            self.assertNotIn("build/tmp", text.lower(), rel)
            jobs = parse_workflow_jobs(text)
            temp_steps = [
                str(step["run"])
                for job in jobs.values()
                for step in job["steps"]
                if step.get("name") == "Configure build temporary directories"
            ]
            self.assertEqual(1, len(temp_steps), rel)
            script = temp_steps[0]
            self.assertIn("Join-Path $env:RUNNER_TEMP ('u2f-build-tmp-{0}' -f $env:GITHUB_RUN_ID)", script, rel)
            self.assertIn('"TEMP=$tempRoot"', script, rel)
            self.assertIn('"TMP=$tempRoot"', script, rel)
        unity_jobs = parse_workflow_jobs((_REPO_ROOT / ".github/workflows/unity-compile.yml").read_text(encoding="utf-8"))
        rerun_cmds = [
            str(step["run"])
            for step in unity_jobs["unity_rerun_integration"]["steps"]
            if "run_rerun_integration_validation.py" in str(step.get("run", ""))
        ]
        self.assertEqual(1, len(rerun_cmds))
        self.assertIn("--cache-root Unity2Foxglove/Library-rr", rerun_cmds[0])


if __name__ == "__main__":
    unittest.main()
