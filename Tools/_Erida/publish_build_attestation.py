#!/usr/bin/env python3
"""Publishes generated build attestation JSON files to a dedicated git branch."""

import argparse
import base64
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile
import time


class GitCommandError(RuntimeError):
    pass


NON_RETRYABLE_GIT_ERROR_PATTERNS = (
    "authentication failed",
    "could not read username",
    "invalid username or token",
    "permission to ",
    "write access to repository not granted",
    "requested url returned error: 401",
    "requested url returned error: 403",
    "repository not found",
)


def is_non_retryable_git_error(exc: GitCommandError) -> bool:
    message = str(exc).lower()
    return any(pattern in message for pattern in NON_RETRYABLE_GIT_ERROR_PATTERNS)


def run_git(
    work_dir: pathlib.Path,
    args: list[str],
    *,
    env: dict[str, str],
    check: bool = True,
) -> subprocess.CompletedProcess[str]:
    result = subprocess.run(
        ["git", "-C", str(work_dir), *args],
        env=env,
        text=True,
        capture_output=True,
    )
    if check and result.returncode != 0:
        stderr = result.stderr.strip()
        stdout = result.stdout.strip()
        details = stderr or stdout or f"exit code {result.returncode}"
        raise GitCommandError(f"git {' '.join(args)} failed: {details}")
    return result


def build_git_env(server_url: str, token: str | None) -> dict[str, str]:
    env = os.environ.copy()
    env["GIT_TERMINAL_PROMPT"] = "0"
    normalized_server_url = server_url.rstrip("/")
    if token:
        auth_b64 = base64.b64encode(f"x-access-token:{token}".encode("utf-8")).decode("ascii")
        count = int(env.get("GIT_CONFIG_COUNT") or "0")
        env["GIT_CONFIG_COUNT"] = str(count + 1)
        env[f"GIT_CONFIG_KEY_{count}"] = f"http.{normalized_server_url}/.extraheader"
        env[f"GIT_CONFIG_VALUE_{count}"] = f"AUTHORIZATION: basic {auth_b64}"
    return env


def parse_bool(value: str) -> bool:
    return value.strip().lower() in {"1", "true", "yes"}


def _publish_attestation_once(
    *,
    in_dir: pathlib.Path,
    branch: str,
    version: str,
    remote_url: str,
    git_env: dict[str, str],
    cdn_already_exists: bool,
) -> bool:
    with tempfile.TemporaryDirectory(prefix="build-attestation-") as tmp:
        work_dir = pathlib.Path(tmp)
        run_git(work_dir, ["init"], env=git_env)
        run_git(work_dir, ["config", "user.name", "github-actions[bot]"], env=git_env)
        run_git(
            work_dir,
            ["config", "user.email", "41898282+github-actions[bot]@users.noreply.github.com"],
            env=git_env,
        )
        run_git(work_dir, ["remote", "add", "origin", remote_url], env=git_env)

        ref = f"refs/heads/{branch}"
        ls_remote = run_git(
            work_dir,
            ["ls-remote", "--exit-code", "--heads", "origin", ref],
            env=git_env,
            check=False,
        )
        if ls_remote.returncode == 0:
            run_git(work_dir, ["fetch", "--depth=1", "origin", ref], env=git_env)
            run_git(work_dir, ["checkout", "-B", branch, "FETCH_HEAD"], env=git_env)
        elif ls_remote.returncode == 2:
            run_git(work_dir, ["checkout", "--orphan", branch], env=git_env)
        else:
            details = ls_remote.stderr.strip() or ls_remote.stdout.strip() or f"exit code {ls_remote.returncode}"
            raise GitCommandError(f"git ls-remote for branch '{branch}' failed: {details}")

        att_dest = work_dir / "attestations" / f"{version}.json"
        if att_dest.is_file():
            print(f"Attestation for {version} already exists; skipping overwrite.")
            return False

        if cdn_already_exists:
            raise RuntimeError(
                f"CDN reported version {version} already exists (409), and no attestation exists in '{branch}'. "
                "Refusing to publish zip_sha256 from a locally rebuilt SS14.Client.zip because it will not match the CDN archive. "
                "Download the published SS14.Client.zip from the CDN and generate the attestation from it instead."
            )

        att_src = in_dir / "attestations" / f"{version}.json"
        latest_src = in_dir / "latest.json"
        if not att_src.is_file():
            raise FileNotFoundError(f"Generated attestation file not found: {att_src}")
        if not latest_src.is_file():
            raise FileNotFoundError(f"Generated latest.json file not found: {latest_src}")

        att_dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(att_src, att_dest)
        shutil.copy2(latest_src, work_dir / "latest.json")

        run_git(work_dir, ["add", f"attestations/{version}.json", "latest.json"], env=git_env)
        run_git(work_dir, ["commit", "-m", f"Attest build {version}"], env=git_env)
        run_git(work_dir, ["push", "origin", f"HEAD:refs/heads/{branch}"], env=git_env)
        print(f"Published attestation for {version} to branch '{branch}'.")
        return True


def publish_attestation(
    *,
    in_dir: pathlib.Path,
    branch: str,
    version: str,
    remote_url: str,
    server_url: str,
    token: str | None,
    cdn_already_exists: bool,
    max_attempts: int = 4,
    retry_delay_seconds: float = 2.0,
) -> bool:
    if max_attempts < 1:
        raise ValueError("max_attempts must be >= 1")

    git_env = build_git_env(server_url, token)

    for attempt in range(1, max_attempts + 1):
        try:
            return _publish_attestation_once(
                in_dir=in_dir,
                branch=branch,
                version=version,
                remote_url=remote_url,
                git_env=git_env,
                cdn_already_exists=cdn_already_exists,
            )
        except GitCommandError as exc:
            if attempt >= max_attempts or is_non_retryable_git_error(exc):
                raise
            delay = retry_delay_seconds * (2 ** (attempt - 1))
            print(
                f"Git attempt {attempt}/{max_attempts} failed ({exc}); retrying in {delay:.1f}s...",
                file=sys.stderr,
            )
            time.sleep(delay)

    raise AssertionError("Unreachable")


def main() -> None:
    parser = argparse.ArgumentParser(description="Publish SS14 client build attestation to a git branch")
    parser.add_argument("--in-dir", required=True)
    parser.add_argument("--branch", default=os.environ.get("ATTESTATION_BRANCH", "build-attestations"))
    parser.add_argument(
        "--version",
        default=os.environ.get("PUBLISH_VERSION") or os.environ.get("GITHUB_SHA", ""),
    )
    parser.add_argument("--remote-url", default="")
    parser.add_argument(
        "--cdn-already-exists",
        action="store_true",
        default=parse_bool(os.environ.get("CDN_ALREADY_EXISTS", "")),
    )
    args = parser.parse_args()

    if not args.version:
        raise RuntimeError("Build version is empty; pass --version or set PUBLISH_VERSION/GITHUB_SHA")

    server_url = os.environ.get("GITHUB_SERVER_URL", "https://github.com").rstrip("/")
    remote_url = args.remote_url
    if not remote_url:
        repo = os.environ.get("GITHUB_REPOSITORY", "")
        if not repo:
            raise RuntimeError("Remote URL is empty; pass --remote-url or set GITHUB_REPOSITORY")
        remote_url = f"{server_url}/{repo}.git"

    token = os.environ.get("GITHUB_TOKEN") or None
    if not args.remote_url and not token:
        raise RuntimeError("GITHUB_TOKEN is not set")

    publish_attestation(
        in_dir=pathlib.Path(args.in_dir),
        branch=args.branch,
        version=args.version,
        remote_url=remote_url,
        server_url=server_url,
        token=token,
        cdn_already_exists=args.cdn_already_exists,
    )


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        print(f"Error: {exc}", file=sys.stderr)
        sys.exit(1)
