# Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
# SPDX-License-Identifier: Apache-2.0

"""Scaffold one isolated Unity project that contains a single product."""

from __future__ import annotations

import json
import os
from pathlib import Path
import re
import shutil
import stat

from Scripts.package.package_catalog import PACKAGES

from .common import (
    LIVE_TRANSPORT_PACKAGES,
    LIVE_TRANSPORT_REGISTRY,
    REPO_ROOT,
    RERUN_PACKAGE,
    STANDARD_UNITY_PACKAGES,
    write_json,
)


def write_project_settings(source: Path, destination: Path) -> None:
    """Copy ProjectSettings.asset without the host project's scripting defines."""
    text, count = re.subn(
        r"(?m)^  scriptingDefineSymbols:(?: \{\})?\r?\n(?:    .*\r?\n)*",
        "  scriptingDefineSymbols: {}\n",
        source.read_text(encoding="utf-8"),
        count=1,
    )
    if count != 1:
        raise RuntimeError("ProjectSettings.asset has no scriptingDefineSymbols block")
    destination.write_text(text, encoding="utf-8")


def _manifest_for_package(package: str, live_transport: bool) -> dict[str, object]:
    """Build the Unity package manifest dictionary for one isolated product."""
    source = REPO_ROOT / PACKAGES[package].directory
    declared = json.loads((source / "package.json").read_text(encoding="utf-8"))["dependencies"]
    manifest: dict[str, object] = {"dependencies": {
        **{name: version for name, version in STANDARD_UNITY_PACKAGES.items() if name not in declared},
        **(LIVE_TRANSPORT_PACKAGES if live_transport else {}),
        package: "file:" + source.resolve().as_posix(),
    }}
    if live_transport:
        manifest["scopedRegistries"] = [LIVE_TRANSPORT_REGISTRY]
    if package == RERUN_PACKAGE:
        manifest["testables"] = [package]
    return manifest


def create_project(project: Path, package: str, live_transport: bool = False) -> None:
    """Create a Unity project that installs one product from this repository and imports its Rerun samples."""
    if project.exists() and any(project.iterdir()):
        raise RuntimeError(f"Project folder is not empty: {project}")
    settings = project / "ProjectSettings"
    settings.mkdir(parents=True)
    (project / "Assets").mkdir()
    source_settings = REPO_ROOT / "Unity2Foxglove" / "ProjectSettings"
    shutil.copy2(source_settings / "ProjectVersion.txt", settings / "ProjectVersion.txt")
    write_project_settings(source_settings / "ProjectSettings.asset", settings / "ProjectSettings.asset")
    source = REPO_ROOT / PACKAGES[package].directory
    if package == RERUN_PACKAGE:
        shutil.copytree(source / "Samples~", project / "Assets" / "Samples" / "Rerun")
    write_json(project / "Packages" / "manifest.json", _manifest_for_package(package, live_transport))


_CACHE_MARKER = ".terun-rerun-cache.json"
_CACHE_MARKER_SCHEMA = 1


def _is_link_or_junction(path: Path) -> bool:
    """Return True when path is a symlink or a Windows reparse point (junction)."""
    if path.is_symlink():
        return True
    if hasattr(path, "is_junction") and path.is_junction():
        return True
    try:
        st = os.lstat(path)
    except FileNotFoundError:
        return False
    return bool(getattr(st, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0))


def _assert_safe_cache_dir(path: Path) -> None:
    """Ensure a cache directory path is absent or a real directory (not a symlink or junction)."""
    if _is_link_or_junction(path) or (path.exists() and not path.is_dir()):
        raise RuntimeError(f"Expected real directory, found non-directory, symlink, or junction: {path}")


def _assert_safe_cache_file(path: Path, project_root: Path) -> None:
    """Ensure a cache target file is not a link/junction and resolves strictly inside project_root."""
    if _is_link_or_junction(path) or (path.exists() and not path.is_file()):
        raise RuntimeError(f"Expected regular file, found non-file, symlink, or junction: {path}")
    resolved_root = project_root.resolve()
    resolved_target = path.resolve(strict=False)
    if resolved_target != resolved_root and resolved_root not in resolved_target.parents:
        raise RuntimeError(f"Cache target escapes project root: {path}")


def _remove_directory(path: Path) -> None:
    """Remove a directory strictly without following symlinks, junctions, or hiding lock errors."""
    _assert_safe_cache_dir(path)
    if path.exists():
        shutil.rmtree(path)


def _has_valid_cache_marker(project: Path, package: str) -> bool:
    """Return True only when project contains a valid ownership marker for package."""
    marker = project / _CACHE_MARKER
    if _is_link_or_junction(marker) or not marker.is_file():
        return False
    try:
        data = json.loads(marker.read_text(encoding="utf-8"))
    except (OSError, UnicodeDecodeError, json.JSONDecodeError):
        return False
    return isinstance(data, dict) and data.get("schema") == _CACHE_MARKER_SCHEMA and data.get("package") == package


def _preflight_cached_project(project: Path) -> None:
    """Verify every managed directory and target file before any cache deletion or write."""
    for name in ("Library", "Temp", "Obj", "Logs", "Assets", "ProjectSettings", "Packages"):
        _assert_safe_cache_dir(project / name)
    for rel in (
        "ProjectSettings/ProjectVersion.txt",
        "ProjectSettings/ProjectSettings.asset",
        "Packages/manifest.json",
        "Packages/packages-lock.json",
    ):
        _assert_safe_cache_file(project / rel, project)


def _lockfile_is_clean(lockfile: Path, package: str) -> bool:
    """Return True when packages-lock.json parses cleanly and has no foreign dev.terun.* package."""
    try:
        data = json.loads(lockfile.read_text(encoding="utf-8"))
    except (OSError, UnicodeDecodeError, json.JSONDecodeError):
        return False
    deps = data.get("dependencies") if isinstance(data, dict) else None
    if not isinstance(deps, dict):
        return False
    return not any(name.startswith("dev.terun.") and name != package for name in deps)


def prepare_cached_project(project: Path, package: str) -> None:
    """Reuse Library/ across runs while resetting Assets/, Temp/, Obj/, Logs/, and stale manifests."""
    _assert_safe_cache_dir(project)
    if not project.exists() or not any(project.iterdir()):
        create_project(project, package)
        write_json(project / _CACHE_MARKER, {"schema": _CACHE_MARKER_SCHEMA, "package": package})
        return
    if not _has_valid_cache_marker(project, package):
        raise RuntimeError(f"Refusing to reuse unowned cache directory: {project}")
    _preflight_cached_project(project)
    source_settings = REPO_ROOT / "Unity2Foxglove" / "ProjectSettings"
    settings = project / "ProjectSettings"
    settings.mkdir(parents=True, exist_ok=True)
    expected_version = (source_settings / "ProjectVersion.txt").read_bytes()
    cached_version_path = settings / "ProjectVersion.txt"
    if not cached_version_path.is_file() or cached_version_path.read_bytes() != expected_version:
        _remove_directory(project / "Library")
    for ephemeral in ("Temp", "Obj", "Logs", "Assets"):
        _remove_directory(project / ephemeral)
    (project / "Assets").mkdir(parents=True, exist_ok=True)
    shutil.copy2(source_settings / "ProjectVersion.txt", cached_version_path)
    write_project_settings(source_settings / "ProjectSettings.asset", settings / "ProjectSettings.asset")
    source = REPO_ROOT / PACKAGES[package].directory
    if package == RERUN_PACKAGE:
        shutil.copytree(source / "Samples~", project / "Assets" / "Samples" / "Rerun")
    manifest_path = project / "Packages" / "manifest.json"
    lockfile = project / "Packages" / "packages-lock.json"
    expected_manifest = json.dumps(_manifest_for_package(package, False), indent=2) + "\n"
    try:
        manifest_ok = manifest_path.is_file() and manifest_path.read_text(encoding="utf-8") == expected_manifest
    except UnicodeDecodeError:
        manifest_ok = False
    if not manifest_ok:
        manifest_path.parent.mkdir(parents=True, exist_ok=True)
        manifest_path.write_text(expected_manifest, encoding="utf-8")
        lockfile.unlink(missing_ok=True)
    elif lockfile.is_file() and not _lockfile_is_clean(lockfile, package):
        lockfile.unlink()
