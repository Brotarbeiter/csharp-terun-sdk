#!/usr/bin/env python3
# Copyright (c) 2026 Jianbin Liu and Unity2Foxglove contributors.
# SPDX-License-Identifier: Apache-2.0

"""Validate the Foxglove SDK and the Rerun package in separate Unity projects."""

from __future__ import annotations

import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(errors="replace")

REPO_ROOT = Path(__file__).resolve().parents[2]
if str(REPO_ROOT) not in sys.path:
    sys.path.insert(0, str(REPO_ROOT))

from Scripts.release.rerun_integration.common import DEFAULT_UNITY, RERUN_PACKAGE, write_json  # noqa: E402
from Scripts.release.rerun_integration.editmode_tests import write_integration_tests  # noqa: E402
from Scripts.release.rerun_integration.il2cpp_builder import write_il2cpp_builder  # noqa: E402
from Scripts.release.rerun_integration.modes import run_mode, select_modes  # noqa: E402
from Scripts.release.rerun_integration.project_files import _is_link_or_junction, create_project, prepare_cached_project  # noqa: E402


def run(
    unity: Path,
    output: Path,
    timeout: int,
    il2cpp: bool,
    selected_modes: tuple[str, ...],
    cache_root: Path | None = None,
) -> int:
    """Run the selected products and emit a machine-readable summary."""
    unity = unity.resolve()
    output = output.resolve()
    if not unity.is_file():
        raise RuntimeError(f"Unity executable not found: {unity}")
    modes = select_modes(selected_modes)
    output.mkdir(parents=True, exist_ok=True)
    results = {}
    if cache_root is not None:
        if _is_link_or_junction(cache_root):
            raise ValueError(f"--cache-root must not be a symlink or junction: {cache_root}")
        workspace_root = cache_root.resolve()
        if workspace_root in {REPO_ROOT, REPO_ROOT.parent}:
            raise ValueError(f"--cache-root must be a dedicated subdirectory: {workspace_root}")
        if workspace_root.exists() and not workspace_root.is_dir():
            raise ValueError(f"--cache-root must be a directory: {workspace_root}")
        workspace_root.mkdir(parents=True, exist_ok=True)
    else:
        workspace_root = Path(tempfile.mkdtemp(prefix="u2f-rr-"))
    try:
        for mode in modes:
            project = workspace_root / mode.short_code
            if cache_root is not None:
                prepare_cached_project(project, mode.package)
            else:
                create_project(project, mode.package)
            write_il2cpp_builder(project, mode.name)
            write_integration_tests(project, mode.name)
            results[mode.name] = run_mode(unity, project, mode.name, il2cpp, timeout, output / mode.name)
            if cache_root is None:
                shutil.rmtree(project, ignore_errors=True)
    finally:
        if cache_root is None:
            shutil.rmtree(workspace_root, ignore_errors=True)
    write_json(output / "summary.json", {"modes": results})
    print(json.dumps(results, indent=2))
    return 0


def main(argv: list[str] | None = None) -> int:
    """CLI entry point for the per-product Unity integration gate."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", type=Path, default=DEFAULT_UNITY)
    parser.add_argument("--output", type=Path, default=REPO_ROOT / "build" / "226b" / "rerun-integration")
    parser.add_argument("--timeout-seconds", type=int, default=3600)
    parser.add_argument("--modes", default="", help="comma-separated mode names; empty runs every mode")
    parser.add_argument("--il2cpp", choices=("none", "all"), default="all")
    parser.add_argument(
        "--cache-root", default=None,
        help="reuse per-mode Library/ caches under this directory")
    parser.add_argument(
        "--create-project", type=Path, metavar="DIR",
        help="create a persistent Rerun project with live transport and samples, then exit")
    args = parser.parse_args(argv)
    try:
        if args.create_project and args.cache_root is not None:
            raise ValueError("--cache-root cannot be combined with --create-project")
        if args.create_project:
            create_project(args.create_project.resolve(), RERUN_PACKAGE, live_transport=True)
            print(f"RERUN_PROJECT_CREATED: {args.create_project.resolve()}")
            return 0
        if args.cache_root is not None and not args.cache_root.strip():
            raise ValueError("--cache-root must not be empty")
        cache_root = Path(args.cache_root) if args.cache_root is not None else None
        selected_modes = tuple(item.strip() for item in args.modes.split(",") if item.strip())
        return run(args.unity, args.output, args.timeout_seconds, args.il2cpp == "all", selected_modes, cache_root)
    except (AssertionError, OSError, RuntimeError, subprocess.TimeoutExpired, ValueError) as exc:
        print(f"RERUN_INTEGRATION_FAIL: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
