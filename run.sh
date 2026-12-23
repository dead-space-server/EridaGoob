#!/usr/bin/env bash
# SPDX-FileCopyrightText: 2026 Lytheriia <289052288+Lytheriia@users.noreply.github.com>
# SPDX-License-Identifier: MIT

set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
VENV_DIR="$REPO_ROOT/Tools/_Erida/.venv"
VENV_PY="$VENV_DIR/bin/python"
DEPS_MARKER="$VENV_DIR/.deps_installed"

if [[ ! -x "$VENV_PY" ]]; then
    if ! command -v python3 >/dev/null 2>&1; then
        echo "[Erida] python3 was not found in PATH. Please install Python 3.10+." >&2
        exit 1
    fi
    echo "[Erida] Creating Python virtual environment in Tools/_Erida/.venv..."
    python3 -m venv "$VENV_DIR"
fi

if [[ ! -f "$DEPS_MARKER" ]]; then
    echo "[Erida] Installing TUI dependencies (textual)..."
    "$VENV_PY" -m pip install --quiet --disable-pip-version-check textual
    touch "$DEPS_MARKER"
fi

exec "$VENV_PY" "$REPO_ROOT/Tools/_Erida/launcher.py" "$@"
