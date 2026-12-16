#!/usr/bin/env python3
"""CI audit script for the Platform Navigation 2D UPM package and repository standards.

Checks:
1. package.json schema, allowed runtime dependencies, and sample paths.
2. All .asmdef files: valid JSON, naming, acyclic dependency graph (DAG), layer rules,
   and strict isolation of PlatformNavigation2D.Samples.
3. C# source audit per docs/architecture/CodingStandards.md:
   - UTF-8 without BOM
   - 3-line file header (// Copyright ..., // Package: ..., // Purpose: ...)
   - No UnityEditor references in Runtime/
   - No MonoBehaviour/Collider2D/Rigidbody2D/etc. references in Runtime/Core/
   - No library/editor references or InternalsVisibleTo targeting PlatformNavigation2D.Samples
4. .meta file integrity inside NavMesh2D/Packages/com.platformnavigation2d/ (paired .meta
   outside *~ directories, no orphan .meta, valid and unique GUIDs).
5. Synchronization of C# scripts and .asmdef between NavMesh2D/Assets/Samples/PlatformNavigation2D/
   and NavMesh2D/Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path
from typing import Dict, List, Set, Tuple

PACKAGE_REL = Path("NavMesh2D/Packages/com.platformnavigation2d")
SAMPLES_ASSETS_REL = Path("NavMesh2D/Assets/Samples/PlatformNavigation2D")
SAMPLES_TILDE_REL = PACKAGE_REL / "Samples~/InteractiveShowcase"
MAX_PNG_BYTES = 2 * 1024 * 1024  # 2 MiB hard ceiling for individual PNGs in package/Samples
TEXT_ART_EXTS = {".meta", ".mat", ".asset", ".anim", ".controller", ".shader", ".shadergraph", ".txt", ".md", ".json"}

CORE_FORBIDDEN_SYMBOLS = (
    "MonoBehaviour",
    "ScriptableObject",
    "GameObject",
    "Collider2D",
    "BoxCollider2D",
    "PolygonCollider2D",
    "EdgeCollider2D",
    "CompositeCollider2D",
    "PlatformEffector2D",
    "Rigidbody2D",
    "Physics2D",
    "SceneManager",
    "UnityEditor",
)

CORE_FORBIDDEN_RE = re.compile(r"\b(?:" + "|".join(CORE_FORBIDDEN_SYMBOLS) + r")\b")
UNITY_EDITOR_RE = re.compile(r"\bUnityEditor\b")
SAMPLES_NS_RE = re.compile(r"\bPlatformNavigation2D\.Samples\b")
INTERNALS_VISIBLE_SAMPLES_RE = re.compile(
    r'InternalsVisibleTo\s*\(\s*"PlatformNavigation2D\.Samples"\s*\)'
)
GUID_RE = re.compile(r"^guid:\s*([0-9a-fA-F]{32})\s*$", re.MULTILINE)
SEMVER_RE = re.compile(r"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$")

# Strips verbatim strings, regular strings, char literals, line comments, and block comments
# so architectural symbol checks do not false-positive on XML docs or explanatory comments.
CS_TOKEN_RE = re.compile(
    r'@"(?:""|[^"])*"'
    r'|"(?:\\.|[^"\\])*"'
    r"|'(?:\\.|[^'\\])*'"
    r"|//[^\n]*"
    r"|/\*.*?\*/",
    re.DOTALL,
)


def rel_posix(path: Path, root: Path) -> str:
    return path.relative_to(root).as_posix()


def read_utf8_no_bom(path: Path, root: Path, errors: List[str]) -> str | None:
    raw = path.read_bytes()
    if raw.startswith(b"\xef\xbb\xbf"):
        errors.append(f"{rel_posix(path, root)}: file has UTF-8 BOM (must be UTF-8 without BOM)")
        raw = raw[3:]
    try:
        return raw.decode("utf-8")
    except UnicodeDecodeError as exc:
        errors.append(f"{rel_posix(path, root)}: invalid UTF-8 ({exc})")
        return None


def strip_comments_and_strings(source: str) -> str:
    def _replace(match: re.Match[str]) -> str:
        text = match.group(0)
        # Preserve newlines so line counts remain meaningful if ever needed.
        return "\n" * text.count("\n")

    return CS_TOKEN_RE.sub(_replace, source)


def check_package_json(root: Path) -> Tuple[List[str], str]:
    errors: List[str] = []
    pkg_dir = root / PACKAGE_REL
    pkg_json = pkg_dir / "package.json"
    if not pkg_json.is_file():
        return [f"Missing package manifest: {rel_posix(pkg_json, root)}"], "package.json missing"

    text = read_utf8_no_bom(pkg_json, root, errors)
    if text is None:
        return errors, "package.json unreadable"

    try:
        data = json.loads(text)
    except json.JSONDecodeError as exc:
        errors.append(f"{rel_posix(pkg_json, root)}: invalid JSON ({exc})")
        return errors, "package.json invalid JSON"

    if not isinstance(data, dict):
        errors.append(f"{rel_posix(pkg_json, root)}: root JSON value must be an object")
        return errors, "package.json invalid root"

    if data.get("name") != "com.platformnavigation2d":
        errors.append(
            f"{rel_posix(pkg_json, root)}: 'name' must be 'com.platformnavigation2d', got {data.get('name')!r}"
        )

    version = data.get("version")
    if not isinstance(version, str) or not SEMVER_RE.match(version):
        errors.append(f"{rel_posix(pkg_json, root)}: invalid semver 'version': {version!r}")

    for field in ("displayName", "description", "unity", "license"):
        val = data.get(field)
        if not isinstance(val, str) or not val.strip():
            errors.append(f"{rel_posix(pkg_json, root)}: missing or empty required string field '{field}'")

    unity_ver = data.get("unity")
    if isinstance(unity_ver, str) and not unity_ver.startswith("6000."):
        errors.append(f"{rel_posix(pkg_json, root)}: expected Unity 6 ('6000.x'), got {unity_ver!r}")

    deps = data.get("dependencies")
    if not isinstance(deps, dict):
        errors.append(f"{rel_posix(pkg_json, root)}: 'dependencies' must be an object")
    else:
        for dep_name, dep_ver in deps.items():
            if not isinstance(dep_name, str) or not isinstance(dep_ver, str):
                errors.append(f"{rel_posix(pkg_json, root)}: invalid dependency entry {dep_name!r}: {dep_ver!r}")
                continue
            if not dep_name.startswith("com.unity.modules."):
                errors.append(
                    f"{rel_posix(pkg_json, root)}: unexpected third-party runtime dependency '{dep_name}' "
                    f"(only built-in com.unity.modules.* allowed without ADR update)"
                )

    samples = data.get("samples")
    if samples is not None:
        if not isinstance(samples, list):
            errors.append(f"{rel_posix(pkg_json, root)}: 'samples' must be an array")
        else:
            for idx, entry in enumerate(samples):
                if not isinstance(entry, dict):
                    errors.append(f"{rel_posix(pkg_json, root)}: samples[{idx}] must be an object")
                    continue
                sample_path = entry.get("path")
                if not isinstance(sample_path, str) or not sample_path.strip():
                    errors.append(f"{rel_posix(pkg_json, root)}: samples[{idx}].path missing")
                    continue
                resolved = pkg_dir / sample_path
                if not resolved.is_dir():
                    errors.append(
                        f"{rel_posix(pkg_json, root)}: samples[{idx}].path does not exist: {sample_path}"
                    )

    return errors, f"package.json ({data.get('name')}@{version})"


def _find_cycles(graph: Dict[str, List[str]]) -> List[List[str]]:
    # Standard 3-color DFS over internal assemblies.
    state: Dict[str, int] = {}  # 0=unvisited, 1=visiting, 2=visited
    stack: List[str] = []
    cycles: List[List[str]] = []

    def dfs(node: str) -> None:
        state[node] = 1
        stack.append(node)
        for dep in graph.get(node, []):
            if dep not in graph:
                continue
            dep_state = state.get(dep, 0)
            if dep_state == 1:
                idx = stack.index(dep)
                cycles.append(stack[idx:] + [dep])
            elif dep_state == 0:
                dfs(dep)
        stack.pop()
        state[node] = 2

    for node in sorted(graph):
        if state.get(node, 0) == 0:
            dfs(node)
    return cycles


def check_asmdefs(root: Path) -> Tuple[List[str], str]:
    errors: List[str] = []
    pkg_dir = root / PACKAGE_REL
    samples_assets_dir = root / SAMPLES_ASSETS_REL

    asmdef_paths = sorted(
        list(pkg_dir.rglob("*.asmdef"))
        + (list(samples_assets_dir.rglob("*.asmdef")) if samples_assets_dir.is_dir() else [])
    )
    if not asmdef_paths:
        return ["No .asmdef files found in package or Samples"], "0 .asmdef files"

    assemblies: Dict[str, Tuple[Path, dict]] = {}
    graph: Dict[str, List[str]] = {}

    for path in asmdef_paths:
        text = read_utf8_no_bom(path, root, errors)
        if text is None:
            continue
        try:
            data = json.loads(text)
        except json.JSONDecodeError as exc:
            errors.append(f"{rel_posix(path, root)}: invalid JSON ({exc})")
            continue
        if not isinstance(data, dict):
            errors.append(f"{rel_posix(path, root)}: root JSON value must be an object")
            continue

        name = data.get("name")
        if not isinstance(name, str) or not name.strip():
            errors.append(f"{rel_posix(path, root)}: missing or empty 'name'")
            continue
        if path.stem != name:
            errors.append(f"{rel_posix(path, root)}: filename stem '{path.stem}' does not match name '{name}'")

        refs = data.get("references", [])
        if not isinstance(refs, list) or not all(isinstance(r, str) for r in refs):
            errors.append(f"{rel_posix(path, root)}: 'references' must be a list of strings")
            refs = []

        root_ns = data.get("rootNamespace")
        if not isinstance(root_ns, str) or not root_ns.strip():
            errors.append(f"{rel_posix(path, root)}: missing or empty 'rootNamespace'")

        # Samples~ mirror is allowed to share the same assembly name as Assets/Samples working copy.
        is_samples_tilde = "Samples~" in path.relative_to(root).parts
        if not is_samples_tilde:
            if name in assemblies:
                other_path = assemblies[name][0]
                errors.append(
                    f"{rel_posix(path, root)}: duplicate assembly name '{name}' "
                    f"(also defined in {rel_posix(other_path, root)})"
                )
            else:
                assemblies[name] = (path, data)
                graph[name] = list(refs)

        # Samples isolation & layer contracts apply to every .asmdef (including Samples~ mirror).
        include_platforms = data.get("includePlatforms", [])
        define_constraints = data.get("defineConstraints", [])
        auto_referenced = data.get("autoReferenced", True)

        if name != "PlatformNavigation2D.Samples" and "PlatformNavigation2D.Samples" in refs:
            errors.append(
                f"{rel_posix(path, root)}: assembly '{name}' must NEVER reference 'PlatformNavigation2D.Samples'"
            )

        if name == "PlatformNavigation2D.Core":
            if refs:
                errors.append(f"{rel_posix(path, root)}: Core assembly must have empty references, got {refs}")
            if include_platforms:
                errors.append(
                    f"{rel_posix(path, root)}: Core assembly must target all platforms (empty includePlatforms)"
                )
        elif name == "PlatformNavigation2D.Unity":
            allowed_unity_refs = {"PlatformNavigation2D.Core"}
            unexpected = [r for r in refs if r not in allowed_unity_refs]
            if unexpected:
                errors.append(
                    f"{rel_posix(path, root)}: Unity runtime assembly has disallowed references: {unexpected}"
                )
            if include_platforms:
                errors.append(
                    f"{rel_posix(path, root)}: Unity runtime assembly must target all platforms (empty includePlatforms)"
                )
        elif name == "PlatformNavigation2D.Editor":
            if include_platforms != ["Editor"]:
                errors.append(
                    f"{rel_posix(path, root)}: Editor assembly must set includePlatforms=['Editor'], got {include_platforms}"
                )
            for forbidden_prefix in ("PlatformNavigation2D.Tests", "PlatformNavigation2D.Samples", "Unity.InputSystem"):
                if any(r == forbidden_prefix or r.startswith(forbidden_prefix + ".") for r in refs):
                    errors.append(
                        f"{rel_posix(path, root)}: Editor assembly must not reference '{forbidden_prefix}'"
                    )
        elif name == "PlatformNavigation2D.Tests.EditMode":
            if include_platforms != ["Editor"]:
                errors.append(
                    f"{rel_posix(path, root)}: EditMode tests must set includePlatforms=['Editor'], got {include_platforms}"
                )
            if auto_referenced is not False:
                errors.append(f"{rel_posix(path, root)}: EditMode tests must set autoReferenced=false")
            if "UNITY_INCLUDE_TESTS" not in define_constraints:
                errors.append(f"{rel_posix(path, root)}: EditMode tests must define constraint 'UNITY_INCLUDE_TESTS'")
        elif name == "PlatformNavigation2D.Tests.PlayMode":
            if auto_referenced is not False:
                errors.append(f"{rel_posix(path, root)}: PlayMode tests must set autoReferenced=false")
            if "UNITY_INCLUDE_TESTS" not in define_constraints:
                errors.append(f"{rel_posix(path, root)}: PlayMode tests must define constraint 'UNITY_INCLUDE_TESTS'")

    expected_assemblies = {
        "PlatformNavigation2D.Core",
        "PlatformNavigation2D.Unity",
        "PlatformNavigation2D.Editor",
        "PlatformNavigation2D.Tests.EditMode",
        "PlatformNavigation2D.Tests.PlayMode",
        "PlatformNavigation2D.Samples",
    }
    missing = sorted(expected_assemblies - set(assemblies))
    if missing:
        errors.append(f"Missing expected assemblies: {', '.join(missing)}")

    for cycle in _find_cycles(graph):
        errors.append(f"Assembly dependency cycle detected: {' -> '.join(cycle)}")

    return errors, f"{len(asmdef_paths)} .asmdef files ({len(assemblies)} unique assemblies, DAG verified)"


def check_csharp_standards(root: Path) -> Tuple[List[str], str]:
    errors: List[str] = []
    pkg_dir = root / PACKAGE_REL
    samples_assets_dir = root / SAMPLES_ASSETS_REL
    runtime_dir = pkg_dir / "Runtime"
    core_dir = runtime_dir / "Core"
    editor_dir = pkg_dir / "Editor"

    cs_files = sorted(
        list(pkg_dir.rglob("*.cs"))
        + (list(samples_assets_dir.rglob("*.cs")) if samples_assets_dir.is_dir() else [])
    )
    if not cs_files:
        return ["No C# source files found to audit"], "0 .cs files"

    for path in cs_files:
        text = read_utf8_no_bom(path, root, errors)
        if text is None:
            continue

        rel = rel_posix(path, root)
        lines = text.splitlines()
        if len(lines) < 3:
            errors.append(f"{rel}: file has fewer than 3 lines (missing CodingStandards 3-line header)")
        else:
            if not lines[0].startswith("// Copyright "):
                errors.append(f"{rel}:1: header line 1 must start with '// Copyright '")
            if not lines[1].startswith("// Package: com.platformnavigation2d"):
                errors.append(f"{rel}:2: header line 2 must start with '// Package: com.platformnavigation2d'")
            if not lines[2].startswith("// Purpose: ") or not lines[2][len("// Purpose: "):].strip():
                errors.append(f"{rel}:3: header line 3 must start with '// Purpose: <description>'")

        code_only = strip_comments_and_strings(text)

        if path.is_relative_to(runtime_dir):
            if UNITY_EDITOR_RE.search(code_only):
                errors.append(f"{rel}: forbidden UnityEditor reference in Runtime/")
            if SAMPLES_NS_RE.search(code_only) or INTERNALS_VISIBLE_SAMPLES_RE.search(text):
                errors.append(f"{rel}: forbidden reference/InternalsVisibleTo to PlatformNavigation2D.Samples in Runtime/")

        if path.is_relative_to(editor_dir):
            if SAMPLES_NS_RE.search(code_only) or INTERNALS_VISIBLE_SAMPLES_RE.search(text):
                errors.append(f"{rel}: forbidden reference/InternalsVisibleTo to PlatformNavigation2D.Samples in Editor/")

        if path.is_relative_to(core_dir):
            found = sorted(set(CORE_FORBIDDEN_RE.findall(code_only)))
            if found:
                errors.append(f"{rel}: forbidden Unity runtime/editor symbol(s) in Runtime/Core/: {', '.join(found)}")

    return errors, f"{len(cs_files)} .cs files audited"


def check_meta_integrity(root: Path) -> Tuple[List[str], str]:
    errors: List[str] = []
    pkg_dir = root / PACKAGE_REL
    if not pkg_dir.is_dir():
        return [f"Missing package directory: {rel_posix(pkg_dir, root)}"], "package dir missing"

    package_guids: Dict[str, List[str]] = {}
    samples_tilde_guids: Dict[str, List[str]] = {}
    checked_meta = 0
    checked_entries = 0

    for entry in sorted(pkg_dir.rglob("*")):
        rel_parts = entry.relative_to(pkg_dir).parts
        if any(part.startswith(".") for part in rel_parts):
            continue

        in_tilde = any(part.endswith("~") for part in rel_parts)
        if in_tilde:
            # Unity ignores *~ folders inside embedded packages, so paired .meta files are not
            # required for Documentation~; still validate GUID uniqueness within Samples~/.
            if rel_parts[0] == "Samples~" and entry.is_file() and entry.name.endswith(".meta"):
                text = entry.read_text(encoding="utf-8", errors="replace")
                m = GUID_RE.search(text)
                if not m:
                    errors.append(f"{rel_posix(entry, root)}: .meta file missing valid 32-hex guid")
                else:
                    samples_tilde_guids.setdefault(m.group(1).lower(), []).append(rel_posix(entry, root))
            continue

        if entry.name.endswith(".meta"):
            checked_meta += 1
            target = entry.with_name(entry.name[:-5])
            if not target.exists():
                errors.append(f"{rel_posix(entry, root)}: orphan .meta file (missing target '{target.name}')")
            text = entry.read_text(encoding="utf-8", errors="replace")
            m = GUID_RE.search(text)
            if not m:
                errors.append(f"{rel_posix(entry, root)}: .meta file missing valid 32-hex guid")
            else:
                package_guids.setdefault(m.group(1).lower(), []).append(rel_posix(entry, root))
        else:
            checked_entries += 1
            meta = entry.with_name(entry.name + ".meta")
            if not meta.is_file():
                errors.append(f"{rel_posix(entry, root)}: missing paired .meta file")

    for guid, paths in sorted(package_guids.items()):
        if len(paths) > 1:
            errors.append(f"Duplicate Unity GUID '{guid}' in package: {', '.join(paths)}")

    for guid, paths in sorted(samples_tilde_guids.items()):
        if len(paths) > 1:
            errors.append(f"Duplicate Unity GUID '{guid}' in Samples~/: {', '.join(paths)}")

    return errors, f"{checked_entries} package entries, {checked_meta} .meta files, {len(package_guids)} unique GUIDs"


def check_samples_sync(root: Path) -> Tuple[List[str], str]:
    errors: List[str] = []
    assets_root = root / SAMPLES_ASSETS_REL
    tilde_root = root / SAMPLES_TILDE_REL

    if not assets_root.is_dir():
        return [f"Missing Assets Samples directory: {rel_posix(assets_root, root)}"], "Assets Samples missing"
    if not tilde_root.is_dir():
        return [f"Missing Samples~ directory: {rel_posix(tilde_root, root)}"], "Samples~ missing"

    def collect_code_files(base: Path) -> Dict[str, Path]:
        out: Dict[str, Path] = {}
        for ext in ("*.cs", "*.asmdef"):
            for p in base.rglob(ext):
                out[p.relative_to(base).as_posix()] = p
        return out

    assets_files = collect_code_files(assets_root)
    tilde_files = collect_code_files(tilde_root)

    only_assets = sorted(set(assets_files) - set(tilde_files))
    only_tilde = sorted(set(tilde_files) - set(assets_files))
    for rel in only_assets:
        errors.append(f"Samples sync mismatch: '{rel}' exists in Assets/Samples but missing in Samples~/InteractiveShowcase")
    for rel in only_tilde:
        errors.append(f"Samples sync mismatch: '{rel}' exists in Samples~/InteractiveShowcase but missing in Assets/Samples")

    common = sorted(set(assets_files) & set(tilde_files))
    for rel in common:
        a_text = assets_files[rel].read_text(encoding="utf-8").replace("\r\n", "\n")
        t_text = tilde_files[rel].read_text(encoding="utf-8").replace("\r\n", "\n")
        if a_text != t_text:
            errors.append(
                f"Samples sync drift: '{rel}' differs between Assets/Samples/PlatformNavigation2D and "
                f"Packages/com.platformnavigation2d/Samples~/InteractiveShowcase"
            )

    return errors, f"{len(common)} synced Samples files (.cs/.asmdef)"


def check_art_sync_and_png_limits(root: Path) -> Tuple[List[str], str]:
    errors: List[str] = []
    pkg_dir = root / PACKAGE_REL
    assets_samples_dir = root / SAMPLES_ASSETS_REL
    assets_art = assets_samples_dir / "Art"
    tilde_art = root / SAMPLES_TILDE_REL / "Art"

    # 1. PNG size limit across package and Samples
    png_files = sorted(
        list(pkg_dir.rglob("*.png"))
        + (list(assets_samples_dir.rglob("*.png")) if assets_samples_dir.is_dir() else [])
    )
    for png in png_files:
        size = png.stat().st_size
        if size > MAX_PNG_BYTES:
            errors.append(
                f"{rel_posix(png, root)}: PNG size {size / (1024 * 1024):.2f} MiB exceeds "
                f"limit {MAX_PNG_BYTES // (1024 * 1024)} MiB (optimize with .claude/crew/tools/art_preview.py optimize)"
            )

    # 2. Synchronization of Assets/Samples/.../Art and Samples~/InteractiveShowcase/Art
    has_assets_art = assets_art.is_dir()
    has_tilde_art = tilde_art.is_dir()
    if not has_assets_art and not has_tilde_art:
        return errors, f"{len(png_files)} PNG(s) checked (<= 2 MiB), Art/ not yet created"

    if has_assets_art != has_tilde_art:
        missing_side = tilde_art if has_assets_art else assets_art
        errors.append(
            f"Art sync mismatch: '{rel_posix(missing_side, root)}' is missing while its counterpart Art/ exists"
        )
        return errors, f"{len(png_files)} PNG(s) checked, Art/ directory mismatch"

    def collect_art_files(base: Path) -> Dict[str, Path]:
        out: Dict[str, Path] = {}
        for p in sorted(base.rglob("*")):
            if not p.is_file():
                continue
            rel_parts = p.relative_to(base).parts
            if any(part.startswith(".") for part in rel_parts):
                continue
            out[p.relative_to(base).as_posix()] = p
        return out

    a_files = collect_art_files(assets_art)
    t_files = collect_art_files(tilde_art)

    for rel in sorted(set(a_files) - set(t_files)):
        errors.append(f"Art sync mismatch: 'Art/{rel}' exists in Assets/Samples but missing in Samples~/InteractiveShowcase")
    for rel in sorted(set(t_files) - set(a_files)):
        errors.append(f"Art sync mismatch: 'Art/{rel}' exists in Samples~/InteractiveShowcase but missing in Assets/Samples")

    common = sorted(set(a_files) & set(t_files))
    for rel in common:
        a_path = a_files[rel]
        t_path = t_files[rel]
        if a_path.suffix.casefold() in TEXT_ART_EXTS:
            a_norm = a_path.read_text(encoding="utf-8", errors="replace").replace("\r\n", "\n")
            t_norm = t_path.read_text(encoding="utf-8", errors="replace").replace("\r\n", "\n")
            same = a_norm == t_norm
        else:
            same = a_path.read_bytes() == t_path.read_bytes()
        if not same:
            errors.append(
                f"Art sync drift: 'Art/{rel}' differs between Assets/Samples/PlatformNavigation2D/Art "
                f"and Packages/com.platformnavigation2d/Samples~/InteractiveShowcase/Art"
            )

    return errors, f"{len(png_files)} PNG(s) checked (<= 2 MiB), {len(common)} synced Art/ file(s)"


def main(argv: List[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Verify Platform Navigation 2D UPM package and standards.")
    parser.add_argument(
        "--root",
        type=Path,
        default=Path(__file__).resolve().parents[2],
        help="Repository root path (defaults to repo root inferred from script location).",
    )
    args = parser.parse_args(argv)
    root = args.root.resolve()

    checks = [
        ("Package Manifest", check_package_json),
        ("Assembly Definitions & DAG", check_asmdefs),
        ("C# CodingStandards & Layer Boundaries", check_csharp_standards),
        ("Unity .meta Integrity & GUID Uniqueness", check_meta_integrity),
        ("Samples Synchronization", check_samples_sync),
        ("Art Synchronization & PNG Size Limits", check_art_sync_and_png_limits),
    ]

    total_errors: List[str] = []
    for title, fn in checks:
        errs, summary = fn(root)
        status = "PASS" if not errs else "FAIL"
        print(f"[{status}] {title}: {summary}")
        for err in errs:
            print(f"  - {err}")
        total_errors.extend(errs)

    if total_errors:
        print(f"\nPackage verification FAILED with {len(total_errors)} error(s).", file=sys.stderr)
        return 1

    print("\nPackage verification PASSED (0 errors).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
