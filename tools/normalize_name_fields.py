#!/usr/bin/env python3
"""Normalize the exact locale-specific name field identifier across the repository.

This is an intentional development-schema reset: migration segment checksums are
regenerated, so databases created with the previous migration set must be rebuilt.
"""

from __future__ import annotations

import json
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
PASCAL_RE = re.compile(r"(?<![A-Za-z0-9_])" + re.escape(OLD_PASCAL) + r"(?![A-Za-z0-9_])")
CAMEL_RE = re.compile(r"(?<![A-Za-z0-9_])" + re.escape(OLD_CAMEL) + r"(?![A-Za-z0-9_])")
CONTROL_RE = re.compile(re.escape("_txt" + OLD_PASCAL) + r"\b")
UPPER_RE = re.compile(r"(?<![A-Za-z0-9_])" + re.escape(OLD_UPPER) + r"(?![A-Za-z0-9_])")

BUNDLE_DIRS = {
    ROOT / "dba" / "mig" / "sqlite",
    ROOT / "dba" / "mig" / "postgresql",
}


def replace_identifiers(text: str) -> str:
    text = SNAKE_RE.sub("name", text)
    text = PASCAL_RE.sub("Name", text)
    text = CAMEL_RE.sub("name", text)
    text = CONTROL_RE.sub("_txtName", text)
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
        if raw.startswith(b"\r\n", start):
            start += 2
        elif raw.startswith(b"\n", start):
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
        for item in result.stdout.split(b"\0")
        if item
    ]


def rewrite_text_file(path: Path) -> bool:
    raw = path.read_bytes()
    if b"\0" in raw:
        return False

    bom = raw.startswith(b"\xef\xbb\xbf")
    try:
        text = raw.decode("utf-8-sig")
    except UnicodeDecodeError:
        return False

    updated = replace_identifiers(text)
    if updated == text:
        return False

    path.write_bytes((b"\xef\xbb\xbf" if bom else b"") + updated.encode("utf-8"))
    return True


def normalize_resource_labels() -> None:
    labels = {
        "En": "Name",
        "Ar": "\u0627\u0644\u0627\u0633\u0645",
        "Fr": "Nom",
        "Tr": "Ad",
    }
    for locale, label in labels.items():
        path = ROOT / "app" / "Resources" / "Lang" / f"{locale}.json"
        raw = path.read_bytes()
        bom = raw.startswith(b"\xef\xbb\xbf")
        text = raw.decode("utf-8-sig")
        duplicate_keys: set[str] = set()

        def keep_last_and_normalize(pairs):
            result = {}
            for key, value in pairs:
                if key in result:
                    duplicate_keys.add(key)
                result[key] = value
            if "Name" in result:
                result["Name"] = label
            return result

        data = json.loads(text, object_pairs_hook=keep_last_and_normalize)
        if duplicate_keys or json.dumps(data, ensure_ascii=False, indent=2) + "\n" != text:
            serialized = json.dumps(data, ensure_ascii=False, indent=2) + "\n"
            path.write_bytes((b"\xef\xbb\xbf" if bom else b"") + serialized.encode("utf-8"))
            if duplicate_keys:
                print(f"normalize_name_fields: deduplicated {len(duplicate_keys)} resource keys in {path.name}")


def audit_no_legacy_identifiers(paths: list[Path]) -> None:
    failures: list[str] = []
    for path in paths:
        raw = path.read_bytes()
        if b"\0" in raw:
            continue
        try:
            text = raw.decode("utf-8-sig")
        except UnicodeDecodeError:
            continue
        if SNAKE_RE.search(text) or PASCAL_RE.search(text) or CAMEL_RE.search(text) or CONTROL_RE.search(text) or UPPER_RE.search(text):
            failures.append(str(path.relative_to(ROOT)))

    if failures:
        raise RuntimeError("Legacy name identifiers remain in: " + ", ".join(failures))


def audit_material_name_schema() -> None:
    for provider in ("sqlite", "postgresql"):
        inventory = ROOT / "dba" / "mig" / provider / "inv.sql"
        system = ROOT / "dba" / "mig" / provider / "sys.sql"
        inventory_text = inventory.read_text(encoding="utf-8")
        system_text = system.read_text(encoding="utf-8")

        if not re.search(r"CREATE TABLE IF NOT EXISTS materials\\s*\\([\\s\\S]*?\\bname\\s+TEXT\\s+NOT NULL", inventory_text, re.IGNORECASE):
            raise RuntimeError(f"{provider}: materials schema must define the canonical name column")

        convergence = system_text[system_text.find("140_migration_variant_convergence.sql"):]
        if not convergence or re.search(r"ALTER TABLE materials DROP COLUMN(?: IF EXISTS)? name\\s*;", convergence, re.IGNORECASE):
            raise RuntimeError(f"{provider}: migration convergence must never drop materials.name")
        if re.search(r"UPDATE materials SET name\\s*=\\s*name\\b", convergence, re.IGNORECASE):
            raise RuntimeError(f"{provider}: migration convergence contains a destructive self-copy")
        if "UPDATE materials SET name = code" not in convergence:
            raise RuntimeError(f"{provider}: migration convergence must backfill empty material names from code")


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

    normalize_resource_labels()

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

    audit_no_legacy_identifiers(tracked_files())
    audit_material_name_schema()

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
