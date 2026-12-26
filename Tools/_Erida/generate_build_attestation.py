#!/usr/bin/env python3
"""Generates build attestation JSON files (attestations/<version>.json and latest.json)
from release/SS14.Client.zip for ss14-discord-bridge BuildVerificationService."""

import argparse
import datetime
import hashlib
import json
import os
import pathlib
import xml.etree.ElementTree as ET
import zipfile


def sha256_file(path: pathlib.Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def get_engine_version(props_path: pathlib.Path) -> str:
    tree = ET.parse(props_path)
    elem = tree.getroot().find(".//Version")
    if elem is None or not elem.text or not elem.text.strip():
        raise RuntimeError(f"Could not find <Version> in {props_path}")
    return elem.text.strip()


def build_manifest_info(zip_path: pathlib.Path) -> tuple[str, dict[str, str], int]:
    entries: list[tuple[str, str]] = []
    with zipfile.ZipFile(zip_path, "r") as zf:
        for info in zf.infolist():
            if info.is_dir():
                continue
            rel_path = info.filename.replace("\\", "/").lstrip("/")
            if not rel_path or rel_path.endswith("/"):
                continue
            digest = hashlib.blake2b(zf.read(info), digest_size=32).hexdigest().upper()
            entries.append((rel_path, digest))

    entries.sort(key=lambda item: item[0])

    manifest_lines = ["Robust Content Manifest 1"]
    manifest_lines.extend(f"{digest} {rel_path}" for rel_path, digest in entries)
    manifest_bytes = ("\n".join(manifest_lines) + "\n").encode("utf-8")
    manifest_hash = hashlib.blake2b(manifest_bytes, digest_size=32).hexdigest().upper()

    assemblies = {
        rel_path: digest
        for rel_path, digest in entries
        if rel_path.startswith("Assemblies/")
    }
    return manifest_hash, assemblies, len(entries)


def main() -> None:
    parser = argparse.ArgumentParser(description="Generate SS14 client build attestation")
    parser.add_argument("--zip", dest="zip_path", default="release/SS14.Client.zip")
    parser.add_argument(
        "--engine-props",
        default="RobustToolbox/MSBuild/Robust.Engine.Version.props",
    )
    parser.add_argument("--fork-id", default=os.environ.get("FORK_ID", "dserida"))
    parser.add_argument(
        "--version",
        default=os.environ.get("PUBLISH_VERSION") or os.environ.get("GITHUB_SHA", ""),
    )
    parser.add_argument("--out-dir", required=True)
    args = parser.parse_args()

    if not args.version:
        raise RuntimeError("Build version is empty; pass --version or set GITHUB_SHA")

    zip_path = pathlib.Path(args.zip_path)
    if not zip_path.is_file():
        raise FileNotFoundError(f"Client zip not found: {zip_path}")

    engine_version = get_engine_version(pathlib.Path(args.engine_props))
    zip_sha256 = sha256_file(zip_path)
    manifest_hash, assemblies, file_count = build_manifest_info(zip_path)
    built_at_utc = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")

    server_url = os.environ.get("GITHUB_SERVER_URL", "https://github.com").rstrip("/")
    repo = os.environ.get("GITHUB_REPOSITORY", "")
    run_id = os.environ.get("GITHUB_RUN_ID", "")
    run_url = f"{server_url}/{repo}/actions/runs/{run_id}" if repo and run_id else ""

    attestation = {
        "version": args.version,
        "fork_id": args.fork_id,
        "engine_version": engine_version,
        "zip_sha256": zip_sha256,
        "manifest_hash": manifest_hash,
        "assemblies": assemblies,
        "file_count": file_count,
        "built_at_utc": built_at_utc,
        "run_url": run_url,
    }
    latest = {
        "version": args.version,
        "built_at_utc": built_at_utc,
    }

    out_dir = pathlib.Path(args.out_dir)
    att_dir = out_dir / "attestations"
    att_dir.mkdir(parents=True, exist_ok=True)

    att_file = att_dir / f"{args.version}.json"
    latest_file = out_dir / "latest.json"

    att_file.write_text(json.dumps(attestation, indent=2) + "\n", encoding="utf-8")
    latest_file.write_text(json.dumps(latest, indent=2) + "\n", encoding="utf-8")

    print(f"Wrote {att_file}")
    print(f"  version:       {args.version}")
    print(f"  fork_id:       {args.fork_id}")
    print(f"  engine:        {engine_version}")
    print(f"  zip_sha256:    {zip_sha256}")
    print(f"  manifest_hash: {manifest_hash}")
    print(f"  assemblies:    {len(assemblies)}, total files: {file_count}")


if __name__ == "__main__":
    main()
