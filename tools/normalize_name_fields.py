#!/usr/bin/env python3
"""Normalize the exact locale-specific name field identifier across the repository.

This is an intentional development-schema reset: migration segment checksums are
regenerated, so databases created with the previous migration set must be rebuilt.
"""

from __future__ import annotations

import hashlib
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OLD_SNAKE = "name" + "_" + "ar"
OLD_PASCAL = "Name" + "Ar"
OLD_CAMEL = "name" + "Ar"
OLD_UPPER = "NAME" + "_" + "AR"

SNAKE_RE = re.compile(r"(?<![A-Za-z0-9_])" + re.escape(OLD_SNAKE) + r"(?![A-Za-z0-9_])")
PASCAL_RE = re.compile(re.escape(OLD_PASCAL) + r"\\b")
CAMEL_RE = re.compile(re.escape(OLD_CAMEL) + r"\\b")
UPPER_RE = re.compile(r"(?<![A-Za-z0-9_])" + re.escape(OLD_UPPER) + r"(?![A-Za-z0-9_])")

BUNDLE_DIRS = {
    ROOT / "dba" / "mig" / "sqlite",
    ROOT / "dba" / "mig" / "postgresql",
}


def replace_identifiers(text: str) -> str:
    text = SNAKE_RE.sub("name", text)
    text = PASCAL_RE.sub("Name", text)
    text = CAMEL_RE.sub("name", text)
    text = UPPER_RE.sub("NAME", text)
    return text


def rewrite_bundle(path: Path) -> bool:
    from bundle_migrations import MARKER, segment_bytes

    raw = path.read_bytes()
    matches = list(MARKER.finditer(raw))
    if not matches:
        raise ValueError(f"Migration bundle has no markers: {path}")

    chunks: list[bytes] = [raw[: matches[0].start()]]
    changed = False
    for index, match in enumerate(matches):
        start = match.end()
        if raw.startswith(b"\\r\\n", start):
            start += 2
        elif raw.startswith(b"\\n", start):
            start += 1
        end = matches[index + 1].start() if index + 1 < len(matches) else len(raw)
        segment = raw[start:end]
        text = segment.decode("utf-8")
        updated = replace_identifiers(text)
        changed = changed or updated != text
        chunks.append(segment_bytes(updated.encode("utf-8"), match.group("id").decode("ascii")))

    if changed:
        path.write_bytes(b"".join(chunks))
    return changed


def tracked_files() -> list[Path]:
    result = subprocess.run(
        ["git", "ls-files", "-z"],
        cwd=ROOT,
        check=True,
        stdout=subprocess.PIPE,
    )
    return [
        ROOT / item.decode("utf-8")
        for item in result.stdout.split(b"\\0")
        if item
    ]


def rewrite_text_file(path: Path) -> bool:
    raw = path.read_bytes()
    if b"\\0" in raw:
        return False

    bom = raw.startswith(b"\\xef\\xbb\\xbf")
    try:
        text = raw.decode("utf-8-sig")
    except UnicodeDecodeError:
        return False

    updated = replace_identifiers(text)
    if updated == text:
        return False

    path.write_bytes((b"\\xef\\xbb\\xbf" if bom else b"") + updated.encode("utf-8"))
    return True


def audit_no_legacy_identifiers(paths: list[Path]) -> None:
    failures: list[str] = []
    for path in paths:
        raw = path.read_bytes()
        if b"\\0" in raw:
            continue
        try:
            text = raw.decode("utf-8-sig")
        except UnicodeDecodeError:
            continue
        if SNAKE_RE.search(text) or PASCAL_RE.search(text) or CAMEL_RE.search(text) or UPPER_RE.search(text):
            failures.append(str(path.relative_to(ROOT)))

    if failures:
        raise RuntimeError("Legacy name identifiers remain in: " + ", ".join(failures))


def main() -> int:
    paths = tracked_files()
    changed_files: list[str] = []

    for path in paths:
        if not path.is_file():
            continue
        if any(path.parent == directory or directory in path.parents for directory in BUNDLE_DIRS):
            if path.suffix.lower() == ".sql" and rewrite_bundle(path):
                changed_files.append(str(path.relative_to(ROOT)))
            continue
        if rewrite_text_file(path):
            changed_files.append(str(path.relative_to(ROOT)))

    subprocess.run(
        [sys.executable, str(ROOT / "tools" / "migcheck.py"), "--write"],
        cwd=ROOT,
        check=True,
    )
    subprocess.run(
        [sys.executable, str(ROOT / "tools" / "bundle_migrations.py"), "verify"],
        cwd=ROOT,
        check=True,
    )
    subprocess.run(
        [sys.executable, str(ROOT / "tools" / "migcheck.py")],
        cwd=ROOT,
        check=True,
    )

    current_paths = tracked_files()
    audit_no_legacy_identifiers(current_paths)

    print(f"normalize_name_fields: changed {len(changed_files)} tracked files")
    for path in changed_files:
        print(path)
    print("normalize_name_fields: no legacy name identifiers remain")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as error:  # noqa: BLE001
        print(f"normalize_name_fields: {error}", file=sys.stderr)
        raise SystemExit(1)
