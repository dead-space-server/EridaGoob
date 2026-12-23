#!/usr/bin/env python3
# SPDX-FileCopyrightText: 2026 Lytheriia <289052288+Lytheriia@users.noreply.github.com>
# SPDX-License-Identifier: MIT

from __future__ import annotations

import argparse
from dataclasses import asdict, dataclass
import importlib.util
import json
import os
from pathlib import Path
import shlex
import shutil
import subprocess
import sys
import time
from typing import Any

from rich.console import Console
from rich.panel import Panel
from textual import events, work
from textual.app import App, ComposeResult
from textual.binding import Binding
from textual.containers import Container, Horizontal, Vertical, VerticalScroll
from textual.widgets import Button, Footer, OptionList, Select, Static, Switch
from textual.widgets.option_list import Option

REPO_ROOT = Path(__file__).resolve().parents[2]
STATE_FILE = Path(__file__).resolve().parent / ".launcher_state.json"

SOLUTION_FILE = "SpaceStation14.slnx"
SERVER_PROJECT = "Content.Goobstation.Server/Content.Goobstation.Server.csproj"
CLIENT_PROJECT = "Content.Goobstation.Client/Content.Goobstation.Client.csproj"
YAML_LINTER_PROJECT = "Content.YAMLLinter/Content.YAMLLinter.csproj"
UNIT_TESTS_PROJECT = "Content.Tests/Content.Tests.csproj"
INTEGRATION_TESTS_PROJECT = "Content.IntegrationTests/Content.IntegrationTests.csproj"
SUBMODULE_SENTINEL = REPO_ROOT / "RobustToolbox" / "Robust.Client" / "Robust.Client.csproj"
SHARD_SCRIPT = Path(__file__).resolve().parent / "integration_test_shards.py"
DEFAULT_SHARD_COUNT = 8

CONFIGS: tuple[str, ...] = ("Tools", "DebugOpt", "Debug", "Release")

ACTION_GROUPS: tuple[tuple[str, tuple[str, ...]], ...] = (
    ("group_dev", ("build_and_run", "build", "run_all", "run_server", "run_client")),
    ("group_checks", ("yaml_linter", "unit_tests", "integration_tests")),
    ("group_maint", ("update_engine", "clean")),
)

ACTION_IDS: tuple[str, ...] = tuple(
    act_id for _, group_items in ACTION_GROUPS for act_id in group_items
)

ACTION_ICONS: dict[str, str] = {
    "build_and_run": "»",
    "build": "⚙",
    "run_all": "▶",
    "run_server": "●",
    "run_client": "○",
    "yaml_linter": "✓",
    "unit_tests": "◎",
    "integration_tests": "◉",
    "update_engine": "↻",
    "clean": "✕",
}

SUBMODULE_ACTIONS: frozenset[str] = frozenset({"build", "build_and_run"})
NO_BUILD_ACTIONS: frozenset[str] = frozenset({"run_all", "run_server", "run_client"})
SHARD_ACTIONS: frozenset[str] = frozenset({"integration_tests"})

STRINGS: dict[str, dict[str, str]] = {
    "ru": {
        "status_loading": "Проверка окружения...",
        "status_branch": "Ветка",
        "status_dotnet": ".NET",
        "status_missing": "не найден",
        "status_submodule_ok": "RobustToolbox OK",
        "status_submodule_missing": "RobustToolbox не загружен",
        "section_config": "Режим сборки",
        "section_config_hint": "1–4",
        "section_options": "Параметры",
        "section_actions": "Действия",
        "section_actions_hint": "ЛКМ — выбор, Enter — запуск",
        "section_preview": "Будет выполнено",
        "group_dev": "Разработка",
        "group_checks": "Проверки",
        "group_maint": "Обслуживание",
        "opt_submodules": "Обновлять сабмодули перед сборкой",
        "opt_no_build": "Запуск без пересборки (--no-build)",
        "opt_shard_label": "Шард Integration-тестов (как в CI)",
        "opt_shard_all": "Все шарды (1–{count} по очереди)",
        "opt_shard_none": "Все тесты (шарды недоступны)",
        "run_button": "▶  Запустить  [Enter]",
        "cfg_desc_Tools": "Оптимизированная сборка с инструментами маппинга и отладки.",
        "cfg_desc_DebugOpt": "Дебаг с оптимизациями — быстрый стандарт для разработки и тестов.",
        "cfg_desc_Debug": "Полный дебаг без оптимизаций для пошаговой отладки в IDE.",
        "cfg_desc_Release": "Релизная сборка с максимальной оптимизацией (как на сервере).",
        "act_build_and_run": "Собрать и запустить (Server + Client)",
        "act_build": "Собрать решение (Build Solution)",
        "act_run_all": "Запустить Server + Client",
        "act_run_server": "Запустить только Server",
        "act_run_client": "Запустить только Client",
        "act_yaml_linter": "YAML Linter",
        "act_unit_tests": "Unit-тесты (Content.Tests)",
        "act_integration_tests": "Integration-тесты (Content.IntegrationTests)",
        "act_update_engine": "Обновить движок (git submodule update)",
        "act_clean": "Очистить сборку (dotnet clean)",
        "last_badge": "★ посл.",
        "bind_run": "Запуск",
        "bind_repeat": "Повтор",
        "bind_lang": "RU/EN",
        "bind_quit": "Выход",
        "running_title": "Выполнение",
        "done_ok": "Готово за {sec:.1f}с",
        "done_fail": "Ошибка (код {code}) за {sec:.1f}с",
        "shards_summary_ok": "Все шарды ({total}/{total}) прошли успешно.",
        "shards_summary_fail": "Упавшие шарды ({failed_count}/{total}): {failed}",
        "press_enter": "Нажми Enter, чтобы вернуться в лаунчер...",
        "launched_windows": "Запущено в отдельных окнах консоли ({what}).",
        "launched_window": "Запущено в отдельном окне консоли ({what}).",
        "build_failed_abort_run": "Сборка завершилась с ошибкой — запуск отменён.",
        "no_terminal_fallback": "Отдельный терминал не найден — запуск в текущей консоли (Ctrl+C для остановки).",
        "last_cli_header": "Повтор последнего действия (--last)",
    },
    "en": {
        "status_loading": "Checking environment...",
        "status_branch": "Branch",
        "status_dotnet": ".NET",
        "status_missing": "missing",
        "status_submodule_ok": "RobustToolbox OK",
        "status_submodule_missing": "RobustToolbox missing",
        "section_config": "Build Configuration",
        "section_config_hint": "1–4",
        "section_options": "Options",
        "section_actions": "Actions",
        "section_actions_hint": "Click — select, Enter — run",
        "section_preview": "Command Preview",
        "group_dev": "Development",
        "group_checks": "Checks",
        "group_maint": "Maintenance",
        "opt_submodules": "Update submodules before build",
        "opt_no_build": "Skip build on run (--no-build)",
        "opt_shard_label": "Integration test shard (CI matrix)",
        "opt_shard_all": "All shards (1–{count} sequentially)",
        "opt_shard_none": "All tests (shards unavailable)",
        "run_button": "▶  Run Action  [Enter]",
        "cfg_desc_Tools": "Optimized build with mapping and debug tools enabled.",
        "cfg_desc_DebugOpt": "Optimized debug build — fast default for development and tests.",
        "cfg_desc_Debug": "Unoptimized full debug build for step-by-step IDE debugging.",
        "cfg_desc_Release": "Fully optimized production-like build.",
        "act_build_and_run": "Build & Run All (Server + Client)",
        "act_build": "Build Solution",
        "act_run_all": "Run Server + Client",
        "act_run_server": "Run Server only",
        "act_run_client": "Run Client only",
        "act_yaml_linter": "YAML Linter",
        "act_unit_tests": "Unit Tests (Content.Tests)",
        "act_integration_tests": "Integration Tests (Content.IntegrationTests)",
        "act_update_engine": "Update Engine (Submodules)",
        "act_clean": "Clean Solution (dotnet clean)",
        "last_badge": "★ last",
        "bind_run": "Run",
        "bind_repeat": "Repeat",
        "bind_lang": "RU/EN",
        "bind_quit": "Quit",
        "running_title": "Running",
        "done_ok": "Done in {sec:.1f}s",
        "done_fail": "Failed (exit code {code}) in {sec:.1f}s",
        "shards_summary_ok": "All shards ({total}/{total}) passed.",
        "shards_summary_fail": "Failed shards ({failed_count}/{total}): {failed}",
        "press_enter": "Press Enter to return to launcher...",
        "launched_windows": "Launched in separate console windows ({what}).",
        "launched_window": "Launched in a separate console window ({what}).",
        "build_failed_abort_run": "Build failed — skipping launch.",
        "no_terminal_fallback": "No terminal emulator found — running in current console (Ctrl+C to stop).",
        "last_cli_header": "Repeating last action (--last)",
    },
}


@dataclass
class LauncherState:
    last_action: str = "build_and_run"
    configuration: str = "DebugOpt"
    update_submodules: bool = False
    no_build_on_run: bool = True
    integration_shard: str = "all"
    language: str = "ru"

    def normalized(self) -> LauncherState:
        shard = str(self.integration_shard or "all")
        if shard != "all" and not shard.startswith("shard-"):
            shard = "all"
        return LauncherState(
            last_action=self.last_action if self.last_action in ACTION_IDS else "build_and_run",
            configuration=self.configuration if self.configuration in CONFIGS else "DebugOpt",
            update_submodules=bool(self.update_submodules),
            no_build_on_run=bool(self.no_build_on_run),
            integration_shard=shard,
            language=self.language if self.language in STRINGS else "ru",
        )


def load_state(path: Path = STATE_FILE) -> LauncherState:
    if not path.is_file():
        return LauncherState()
    try:
        raw: dict[str, Any] = json.loads(path.read_text(encoding="utf-8"))
        if not isinstance(raw, dict):
            return LauncherState()
        return LauncherState(
            last_action=raw.get("last_action", "build_and_run"),
            configuration=raw.get("configuration", "DebugOpt"),
            update_submodules=raw.get("update_submodules", False),
            no_build_on_run=raw.get("no_build_on_run", True),
            integration_shard=raw.get("integration_shard", "all"),
            language=raw.get("language", "ru"),
        ).normalized()
    except (OSError, ValueError, TypeError):
        return LauncherState()


def save_state(state: LauncherState, path: Path = STATE_FILE) -> None:
    clean = state.normalized()
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(asdict(clean), indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def tr(lang: str, key: str, **kwargs: Any) -> str:
    table = STRINGS.get(lang, STRINGS["ru"])
    template = table.get(key, STRINGS["en"].get(key, key))
    return template.format(**kwargs) if kwargs else template


def build_solution_cmd(config: str) -> list[str]:
    return ["dotnet", "build", SOLUTION_FILE, "-c", config]


def clean_solution_cmd(config: str) -> list[str]:
    return ["dotnet", "clean", SOLUTION_FILE, "-c", config]


def run_project_cmd(project: str, config: str, no_build: bool) -> list[str]:
    cmd = ["dotnet", "run", "--project", project, "-c", config]
    if no_build:
        cmd.append("--no-build")
    return cmd


def yaml_linter_cmd(config: str) -> list[str]:
    return ["dotnet", "run", "--project", YAML_LINTER_PROJECT, "-c", config]


def test_cmd(project: str, config: str) -> list[str]:
    return ["dotnet", "test", project, "-c", config]


def build_integration_tests_cmd(config: str) -> list[str]:
    return ["dotnet", "build", INTEGRATION_TESTS_PROJECT, "-c", config]


def integration_shard_cmd(config: str, shard_filter: str, no_build: bool = False) -> list[str]:
    cmd = ["dotnet", "test", INTEGRATION_TESTS_PROJECT]
    if no_build:
        cmd.append("--no-build")
    cmd.extend(
        [
            "--configuration",
            config,
            "--filter",
            shard_filter,
            "--logger",
            "console;verbosity=normal",
            "--",
            "NUnit.ConsoleOut=1",
            "NUnit.MapWarningTo=Failed",
            "NUnit.AssemblySelectLimit=100000",
        ]
    )
    return cmd


def load_integration_shards(
    repo_root: Path = REPO_ROOT,
    shard_count: int = DEFAULT_SHARD_COUNT,
) -> list[dict[str, Any]]:
    tests_root = repo_root / "Content.IntegrationTests" / "Tests"
    if not SHARD_SCRIPT.is_file() or not tests_root.is_dir():
        return []
    try:
        spec = importlib.util.spec_from_file_location("_erida_integration_shards", SHARD_SCRIPT)
        if spec is None or spec.loader is None:
            return []
        module = importlib.util.module_from_spec(spec)
        sys.modules[spec.name] = module
        spec.loader.exec_module(module)

        source = module.discover_source_classes(tests_root)
        estimates = module.estimate_classes(source, module.load_timings(module.TIMINGS_PATH))
        units = module.build_units(estimates, shard_count)
        if not units:
            return []
        shards = module.balance_units(units, shard_count)
        min(shards, key=lambda shard: shard.weight).add(module.build_remainder_unit(list(estimates)))
        return [shard.to_matrix_entry() for shard in shards if shard.units]
    except Exception:
        return []


def update_submodules_cmd() -> list[str]:
    return ["git", "submodule", "update", "--init", "--recursive"]


def preview_commands(
    state: LauncherState,
    action_id: str,
    shards: list[dict[str, Any]] | None = None,
) -> list[list[str]]:
    cfg = state.configuration
    if action_id == "update_engine":
        return [update_submodules_cmd()]
    if action_id == "clean":
        return [clean_solution_cmd(cfg)]
    if action_id == "yaml_linter":
        return [yaml_linter_cmd(cfg)]
    if action_id == "unit_tests":
        return [test_cmd(UNIT_TESTS_PROJECT, cfg)]
    if action_id == "integration_tests":
        shard_list = shards or []
        if not shard_list:
            return [test_cmd(INTEGRATION_TESTS_PROJECT, cfg)]
        if state.integration_shard == "all":
            return [
                build_integration_tests_cmd(cfg),
                integration_shard_cmd(
                    cfg,
                    f"<shards 1..{len(shard_list)} sequentially>",
                    no_build=True,
                ),
            ]
        selected = next((s for s in shard_list if s["id"] == state.integration_shard), None)
        if selected is not None:
            label = f"<{selected['id']}: ~{selected['seconds']}s, {selected['cases']} cases>"
            return [integration_shard_cmd(cfg, label, no_build=False)]
        return [test_cmd(INTEGRATION_TESTS_PROJECT, cfg)]
    if action_id == "build":
        cmds: list[list[str]] = []
        if state.update_submodules:
            cmds.append(update_submodules_cmd())
        cmds.append(build_solution_cmd(cfg))
        return cmds
    if action_id == "build_and_run":
        cmds = []
        if state.update_submodules:
            cmds.append(update_submodules_cmd())
        cmds.append(build_solution_cmd(cfg))
        cmds.append(run_project_cmd(SERVER_PROJECT, cfg, no_build=True))
        cmds.append(run_project_cmd(CLIENT_PROJECT, cfg, no_build=True))
        return cmds
    if action_id == "run_all":
        return [
            run_project_cmd(SERVER_PROJECT, cfg, state.no_build_on_run),
            run_project_cmd(CLIENT_PROJECT, cfg, state.no_build_on_run),
        ]
    if action_id == "run_server":
        return [run_project_cmd(SERVER_PROJECT, cfg, state.no_build_on_run)]
    if action_id == "run_client":
        return [run_project_cmd(CLIENT_PROJECT, cfg, state.no_build_on_run)]
    return []


def format_cmd(cmd: list[str]) -> str:
    if os.name == "nt":
        return subprocess.list2cmdline(cmd)
    return shlex.join(cmd)


def detect_linux_terminal() -> tuple[str, list[str]] | None:
    candidates: list[tuple[str, list[str]]] = [
        ("kitty", ["kitty", "--title", "{title}", "--", "bash", "-c", "{script}"]),
        ("alacritty", ["alacritty", "--title", "{title}", "-e", "bash", "-c", "{script}"]),
        ("foot", ["foot", "--title", "{title}", "bash", "-c", "{script}"]),
        ("wezterm", ["wezterm", "start", "--", "bash", "-c", "{script}"]),
        ("ghostty", ["ghostty", "--title={title}", "-e", "bash", "-c", "{script}"]),
        ("konsole", ["konsole", "--new-tab", "-p", "tabtitle={title}", "-e", "bash", "-c", "{script}"]),
        ("gnome-terminal", ["gnome-terminal", "--title", "{title}", "--", "bash", "-c", "{script}"]),
        ("xfce4-terminal", ["xfce4-terminal", "--title", "{title}", "-e", "bash -c {script_quoted}"]),
        ("xterm", ["xterm", "-T", "{title}", "-e", "bash", "-c", "{script}"]),
    ]
    for binary, template in candidates:
        if shutil.which(binary):
            return binary, template
    return None


def spawn_detached_terminal(title: str, cmd: list[str], repo_root: Path = REPO_ROOT) -> bool:
    if os.name == "nt":
        cmd_str = subprocess.list2cmdline(cmd)
        creationflags = getattr(subprocess, "CREATE_NEW_CONSOLE", 0)
        subprocess.Popen(
            ["cmd", "/k", f"title {title} && {cmd_str}"],
            cwd=repo_root,
            creationflags=creationflags,
        )
        return True

    if not os.environ.get("DISPLAY") and not os.environ.get("WAYLAND_DISPLAY"):
        return False

    term = detect_linux_terminal()
    if term is None:
        return False

    _, template = term
    cmd_str = shlex.join(cmd)
    script = f"cd {shlex.quote(str(repo_root))} && {cmd_str}; echo; read -r -p 'Press Enter to close...'"
    args = [
        part.format(title=title, script=script, script_quoted=shlex.quote(script))
        for part in template
    ]
    subprocess.Popen(
        args,
        cwd=repo_root,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        start_new_session=True,
    )
    return True


def collect_env_status(repo_root: Path = REPO_ROOT) -> dict[str, Any]:
    branch = "?"
    dirty = False
    try:
        res = subprocess.run(
            ["git", "rev-parse", "--abbrev-ref", "HEAD"],
            cwd=repo_root,
            capture_output=True,
            text=True,
            timeout=5,
        )
        if res.returncode == 0:
            branch = res.stdout.strip() or "?"
        st = subprocess.run(
            ["git", "status", "--porcelain"],
            cwd=repo_root,
            capture_output=True,
            text=True,
            timeout=5,
        )
        if st.returncode == 0:
            dirty = bool(st.stdout.strip())
    except (OSError, subprocess.SubprocessError):
        pass

    dotnet_ver: str | None = None
    dotnet_mismatch = False
    try:
        res = subprocess.run(
            ["dotnet", "--version"],
            cwd=repo_root,
            capture_output=True,
            text=True,
            timeout=5,
        )
        if res.returncode == 0:
            dotnet_ver = res.stdout.strip()
        else:
            sdks = subprocess.run(
                ["dotnet", "--list-sdks"],
                cwd=repo_root,
                capture_output=True,
                text=True,
                timeout=5,
            )
            if sdks.returncode == 0:
                lines = [ln.strip() for ln in sdks.stdout.splitlines() if ln.strip()]
                if lines:
                    dotnet_ver = lines[-1].split()[0]
                    dotnet_mismatch = True
    except (OSError, subprocess.SubprocessError):
        pass

    submodule_ok = (repo_root / "RobustToolbox" / "Robust.Client" / "Robust.Client.csproj").is_file()
    return {
        "branch": branch,
        "dirty": dirty,
        "dotnet": dotnet_ver,
        "dotnet_mismatch": dotnet_mismatch,
        "submodule_ok": submodule_ok,
    }


def run_command_interactive(
    console: Console,
    title: str,
    cmd: list[str],
    lang: str,
    repo_root: Path = REPO_ROOT,
    extra_env: dict[str, str] | None = None,
    display_cmd: str | None = None,
) -> int:
    console.print()
    console.print(
        Panel(
            f"[bold #e6edf3]{title}[/]\n[#8b949e]{display_cmd or format_cmd(cmd)}[/]",
            border_style="#6d5cae",
            title=f"[bold #a78bfa]▶ {tr(lang, 'running_title')}[/]",
            title_align="left",
        )
    )
    started = time.monotonic()
    run_env = {**os.environ, **extra_env} if extra_env else None
    try:
        completed = subprocess.run(cmd, cwd=repo_root, env=run_env)
        code = completed.returncode
    except KeyboardInterrupt:
        code = 130
    except FileNotFoundError as exc:
        console.print(f"[bold #f87171]Command not found: {exc}[/]")
        code = 127

    elapsed = time.monotonic() - started
    if code == 0:
        console.print(f"\n[bold #4ade80]✓ {tr(lang, 'done_ok', sec=elapsed)}[/]")
    else:
        console.print(f"\n[bold #f87171]✗ {tr(lang, 'done_fail', code=code, sec=elapsed)}[/]")
    return code


def run_inline_fallback(
    console: Console,
    targets: list[tuple[str, list[str]]],
    lang: str,
    repo_root: Path = REPO_ROOT,
) -> int:
    console.print(f"\n[bold #fbbf24]{tr(lang, 'no_terminal_fallback')}[/]")
    if len(targets) == 1:
        title, cmd = targets[0]
        return run_command_interactive(console, title, cmd, lang, repo_root)

    procs: list[subprocess.Popen[Any]] = []
    try:
        for title, cmd in targets[:-1]:
            console.print(f"[#a78bfa]▶ {title}:[/] [#8b949e]{format_cmd(cmd)}[/]")
            procs.append(subprocess.Popen(cmd, cwd=repo_root))
        last_title, last_cmd = targets[-1]
        return run_command_interactive(console, last_title, last_cmd, lang, repo_root)
    finally:
        for proc in procs:
            if proc.poll() is None:
                proc.terminate()
        for proc in procs:
            try:
                proc.wait(timeout=5)
            except subprocess.TimeoutExpired:
                proc.kill()


def execute_action_direct(
    state: LauncherState,
    console: Console,
    wait_after: bool,
    repo_root: Path = REPO_ROOT,
    shards: list[dict[str, Any]] | None = None,
) -> tuple[int, str | None]:
    """Execute the action from state. Returns (exit_code, optional_notification)."""
    lang = state.language
    cfg = state.configuration
    action = state.last_action

    def maybe_pause() -> None:
        if wait_after:
            try:
                console.input(f"\n[#8b949e]{tr(lang, 'press_enter')}[/]")
            except (EOFError, KeyboardInterrupt):
                pass

    if action == "update_engine":
        code = run_command_interactive(console, tr(lang, "act_update_engine"), update_submodules_cmd(), lang, repo_root)
        maybe_pause()
        return code, None

    if action == "clean":
        code = run_command_interactive(console, f"{tr(lang, 'act_clean')} [{cfg}]", clean_solution_cmd(cfg), lang, repo_root)
        maybe_pause()
        return code, None

    if action == "yaml_linter":
        code = run_command_interactive(console, f"{tr(lang, 'act_yaml_linter')} [{cfg}]", yaml_linter_cmd(cfg), lang, repo_root)
        maybe_pause()
        return code, None

    if action == "unit_tests":
        code = run_command_interactive(
            console,
            f"{tr(lang, 'act_unit_tests')} [{cfg}]",
            test_cmd(UNIT_TESTS_PROJECT, cfg),
            lang,
            repo_root,
        )
        maybe_pause()
        return code, None

    if action == "integration_tests":
        shard_list = shards if shards is not None else load_integration_shards(repo_root)
        if not shard_list:
            code = run_command_interactive(
                console,
                f"{tr(lang, 'act_integration_tests')} [{cfg}]",
                test_cmd(INTEGRATION_TESTS_PROJECT, cfg),
                lang,
                repo_root,
                extra_env={"DOTNET_gcServer": "1"},
            )
            maybe_pause()
            return code, None

        if state.integration_shard != "all":
            selected = next((s for s in shard_list if s["id"] == state.integration_shard), None)
            if selected is not None:
                console.print(
                    f"\n[#a78bfa]{selected['id']}[/] [#8b949e](~{selected['seconds']}s, {selected['cases']} cases)[/]\n"
                    f"[#8b949e]{selected['units']}[/]"
                )
                cmd = integration_shard_cmd(cfg, str(selected["filter"]), no_build=False)
                display = format_cmd(
                    integration_shard_cmd(
                        cfg,
                        f"<{selected['id']}: ~{selected['seconds']}s, {selected['cases']} cases>",
                        no_build=False,
                    )
                )
                code = run_command_interactive(
                    console,
                    f"{tr(lang, 'act_integration_tests')} [{cfg}] — {selected['id']}",
                    cmd,
                    lang,
                    repo_root,
                    extra_env={"DOTNET_gcServer": "1"},
                    display_cmd=f"DOTNET_gcServer=1 {display}",
                )
                maybe_pause()
                return code, None

        build_code = run_command_interactive(
            console,
            f"Build Content.IntegrationTests [{cfg}]",
            build_integration_tests_cmd(cfg),
            lang,
            repo_root,
        )
        if build_code != 0:
            maybe_pause()
            return build_code, None

        failed: list[str] = []
        last_code = 0
        total = len(shard_list)
        for idx, shard in enumerate(shard_list, start=1):
            console.print(
                f"\n[#a78bfa][{idx}/{total}] {shard['id']}[/] "
                f"[#8b949e](~{shard['seconds']}s, {shard['cases']} cases) — {shard['name']}[/]"
            )
            cmd = integration_shard_cmd(cfg, str(shard["filter"]), no_build=True)
            display = format_cmd(
                integration_shard_cmd(
                    cfg,
                    f"<{shard['id']}: ~{shard['seconds']}s, {shard['cases']} cases>",
                    no_build=True,
                )
            )
            code = run_command_interactive(
                console,
                f"{tr(lang, 'act_integration_tests')} [{cfg}] — {shard['id']} ({idx}/{total})",
                cmd,
                lang,
                repo_root,
                extra_env={"DOTNET_gcServer": "1"},
                display_cmd=f"DOTNET_gcServer=1 {display}",
            )
            if code == 130:
                last_code = 130
                break
            if code != 0:
                failed.append(str(shard["id"]))
                last_code = code

        if last_code != 130:
            if failed:
                console.print(
                    f"\n[bold #f87171]✗ {tr(lang, 'shards_summary_fail', failed_count=len(failed), total=total, failed=', '.join(failed))}[/]"
                )
            else:
                console.print(f"\n[bold #4ade80]✓ {tr(lang, 'shards_summary_ok', total=total)}[/]")
        maybe_pause()
        return last_code, None

    if action in ("build", "build_and_run"):
        if state.update_submodules:
            sub_code = run_command_interactive(
                console, tr(lang, "act_update_engine"), update_submodules_cmd(), lang, repo_root
            )
            if sub_code != 0:
                maybe_pause()
                return sub_code, None

        build_code = run_command_interactive(
            console, f"{tr(lang, 'act_build')} [{cfg}]", build_solution_cmd(cfg), lang, repo_root
        )
        if action == "build":
            maybe_pause()
            return build_code, None

        if build_code != 0:
            console.print(f"[bold #f87171]{tr(lang, 'build_failed_abort_run')}[/]")
            maybe_pause()
            return build_code, None

        # After successful build, launch Server + Client with --no-build
        targets = [
            (f"Erida Server [{cfg}]", run_project_cmd(SERVER_PROJECT, cfg, no_build=True)),
            (f"Erida Client [{cfg}]", run_project_cmd(CLIENT_PROJECT, cfg, no_build=True)),
        ]
        launched_all = all(spawn_detached_terminal(t, c, repo_root) for t, c in targets)
        if launched_all:
            return 0, tr(lang, "launched_windows", what=f"Server + Client [{cfg}]")
        code = run_inline_fallback(console, targets, lang, repo_root)
        maybe_pause()
        return code, None

    if action == "run_all":
        targets = [
            (f"Erida Server [{cfg}]", run_project_cmd(SERVER_PROJECT, cfg, state.no_build_on_run)),
            (f"Erida Client [{cfg}]", run_project_cmd(CLIENT_PROJECT, cfg, state.no_build_on_run)),
        ]
        launched_all = all(spawn_detached_terminal(t, c, repo_root) for t, c in targets)
        if launched_all:
            return 0, tr(lang, "launched_windows", what=f"Server + Client [{cfg}]")
        code = run_inline_fallback(console, targets, lang, repo_root)
        maybe_pause()
        return code, None

    if action == "run_server":
        target = (f"Erida Server [{cfg}]", run_project_cmd(SERVER_PROJECT, cfg, state.no_build_on_run))
        if spawn_detached_terminal(target[0], target[1], repo_root):
            return 0, tr(lang, "launched_window", what=target[0])
        code = run_inline_fallback(console, [target], lang, repo_root)
        maybe_pause()
        return code, None

    if action == "run_client":
        target = (f"Erida Client [{cfg}]", run_project_cmd(CLIENT_PROJECT, cfg, state.no_build_on_run))
        if spawn_detached_terminal(target[0], target[1], repo_root):
            return 0, tr(lang, "launched_window", what=target[0])
        code = run_inline_fallback(console, [target], lang, repo_root)
        maybe_pause()
        return code, None

    return 1, None


class ActionOptionList(OptionList):
    """OptionList where left-click selects/highlights an action without immediately running it."""

    def on_click(self, event: events.Click) -> None:
        event.prevent_default()
        clicked_option: int | None = event.style.meta.get("option")
        if clicked_option is not None and not self._options[clicked_option].disabled:
            self.highlighted = clicked_option


class EridaLauncherApp(App[None]):
    TITLE = "Erida Launcher"
    ENABLE_COMMAND_PALETTE = False

    CSS = """
    Screen {
        background: #111318;
        color: #e6edf3;
    }

    #topbar {
        height: auto;
        background: #151820;
        border-bottom: solid #262c38;
        padding: 1 2;
        align-vertical: middle;
    }

    #banner-title {
        width: 1fr;
        color: #e6edf3;
        text-style: bold;
    }

    #status-bar {
        width: auto;
        color: #8b949e;
        text-align: right;
        content-align: right middle;
    }

    #lang-switch {
        width: auto;
        height: 1;
        margin-left: 2;
    }

    .lang-btn {
        width: auto;
        min-width: 4;
        height: 1;
        border: none;
        padding: 0 1;
        background: #1f2430;
        color: #6e7681;
    }

    .lang-btn:hover {
        background: #262c3a;
        color: #e6edf3;
    }

    .lang-btn:focus {
        text-style: none;
    }

    .lang-btn.-selected {
        background: #2b2342;
        color: #e9d5ff;
        text-style: bold;
    }

    #body {
        height: 1fr;
        padding: 1 2;
        layout: horizontal;
    }

    #body.-compact {
        layout: vertical;
    }

    #left-col {
        width: 1.15fr;
        height: 1fr;
        margin-right: 2;
    }

    #body.-compact #left-col {
        width: 1fr;
        height: 1.1fr;
        margin-right: 0;
        margin-bottom: 1;
    }

    #right-col {
        width: 1fr;
        height: 1fr;
    }

    #body.-compact #right-col {
        width: 1fr;
        height: 1fr;
    }

    .card {
        background: #171a21;
        border: round #2a303c;
        padding: 1 2;
        margin-bottom: 1;
        height: auto;
    }

    .card:focus-within {
        border: round #6d5cae;
    }

    #actions-card {
        height: 1fr;
        margin-bottom: 0;
    }

    #preview-card {
        height: 1fr;
        margin-bottom: 0;
        min-height: 8;
    }

    .card-header {
        height: auto;
        margin-bottom: 1;
    }

    .card-title {
        width: 1fr;
        color: #9aa4b2;
        text-style: bold;
    }

    .card-hint {
        width: auto;
        color: #5c6578;
    }

    #action-list {
        height: 1fr;
        background: #171a21;
        border: none;
        padding: 0;
        color: #d0d7de;
    }

    #action-list:focus {
        border: none;
    }

    #action-list > .option-list--option-highlighted {
        background: #27223a;
        color: #f0f6fc;
        text-style: bold;
    }

    #action-list > .option-list--option-hover {
        background: #1f232d;
    }

    #action-list > .option-list--option-disabled {
        color: #6e7681;
        text-style: bold;
    }

    #config-row {
        height: auto;
    }

    .cfg-btn {
        width: 1fr;
        min-width: 10;
        height: 3;
        margin-right: 1;
        background: #1f2430;
        color: #9aa4b2;
        border: solid #2d3340;
    }

    .cfg-btn:last-of-type {
        margin-right: 0;
    }

    .cfg-btn:hover {
        background: #262c3a;
        color: #e6edf3;
        border: solid #454e63;
    }

    .cfg-btn:focus {
        border: solid #8b74d6;
        text-style: none;
    }

    .cfg-btn.-selected {
        background: #2b2342;
        color: #e9d5ff;
        text-style: bold;
        border: solid #9b72f2;
    }

    #config-desc {
        color: #8b949e;
        margin-top: 1;
    }

    .toggle-row {
        height: auto;
        align-vertical: middle;
        margin-bottom: 1;
    }

    .toggle-row.-dim .toggle-label {
        color: #4d5566;
    }

    .toggle-row.-dim Switch {
        opacity: 0.45;
    }

    Switch {
        width: auto;
        height: 1;
        border: none;
        padding: 0;
        margin-right: 1;
        background: #262c38;
    }

    Switch:focus {
        border: none;
        background: #32394a;
    }

    Switch > .switch--slider {
        color: #6e7681;
        background: #262c38;
    }

    Switch.-on > .switch--slider {
        color: #a78bfa;
        background: #2b2342;
    }

    .toggle-label {
        width: 1fr;
        color: #d0d7de;
        padding-top: 0;
    }

    .toggle-label:hover {
        color: #f0f6fc;
    }

    #shard-block {
        height: auto;
        margin-top: 0;
    }

    #shard-block.-dim #shard-label {
        color: #4d5566;
    }

    #shard-block.-dim Select {
        opacity: 0.5;
    }

    #shard-label {
        width: 1fr;
        color: #9aa4b2;
        margin-bottom: 0;
    }

    #shard-select {
        width: 1fr;
    }

    #shard-select > SelectCurrent {
        background: #111318;
        color: #e6edf3;
        border: solid #2a303c;
    }

    #shard-select:focus > SelectCurrent {
        border: solid #9b72f2;
        background-tint: #9b72f2 5%;
    }

    #shard-select > SelectOverlay {
        background: #171a21;
        color: #d0d7de;
        border: solid #6d5cae;
        max-height: 12;
    }

    #shard-select > SelectOverlay > .option-list--option-highlighted {
        background: #27223a;
        color: #f0f6fc;
        text-style: bold;
    }

    #shard-select > SelectOverlay > .option-list--option-hover {
        background: #1f232d;
    }

    #preview-scroll {
        height: 1fr;
        background: #111318;
        border: solid #232833;
        padding: 1;
    }

    #cmd-preview {
        color: #c9d1d9;
    }

    #run-btn {
        width: 1fr;
        height: 3;
        margin-top: 1;
        background: #2b2342;
        color: #e9d5ff;
        border: solid #8b74d6;
        text-style: bold;
    }

    #run-btn:hover {
        background: #382d57;
        border: solid #a78bfa;
        color: #ffffff;
    }

    #run-btn:focus {
        border: solid #c4b5fd;
    }

    Footer {
        background: #151820;
        color: #8b949e;
        border-top: solid #262c38;
    }

    Footer > .footer--key {
        background: #232834;
        color: #a78bfa;
        text-style: bold;
    }

    Footer > .footer--description {
        color: #8b949e;
    }
    """

    BINDINGS = [
        Binding("1", "set_config('Tools')", "Tools", show=False),
        Binding("2", "set_config('DebugOpt')", "DebugOpt", show=False),
        Binding("3", "set_config('Debug')", "Debug", show=False),
        Binding("4", "set_config('Release')", "Release", show=False),
        Binding("r", "repeat_last", "Repeat", show=True),
        Binding("l", "toggle_language", "RU/EN", show=True),
        Binding("q", "quit", "Quit", show=True),
        Binding("escape", "blur_to_list", "Back", show=False),
    ]

    def __init__(
        self,
        state: LauncherState,
        state_path: Path = STATE_FILE,
        repo_root: Path = REPO_ROOT,
        load_env: bool = True,
        shards: list[dict[str, Any]] | None = None,
    ) -> None:
        super().__init__()
        self.state = state.normalized()
        self.state_path = state_path
        self.repo_root = repo_root
        self._load_env = load_env
        self._env_info: dict[str, Any] | None = None
        self._shards: list[dict[str, Any]] = (
            shards if shards is not None else load_integration_shards(repo_root)
        )
        valid_shard_ids = {"all", *(str(s["id"]) for s in self._shards)}
        if self.state.integration_shard not in valid_shard_ids:
            self.state.integration_shard = "all"
        self._selected_action: str = self.state.last_action
        self._console = Console()

    def _build_shard_select_options(self) -> list[tuple[str, str]]:
        lang = self.state.language
        if not self._shards:
            return [(tr(lang, "opt_shard_none"), "all")]
        opts: list[tuple[str, str]] = [
            (tr(lang, "opt_shard_all", count=len(self._shards)), "all")
        ]
        for shard in self._shards:
            shard_id = str(shard["id"])
            name = str(shard["name"])
            if len(name) > 54:
                name = name[:51] + "..."
            opts.append((f"{shard_id} — {name}", shard_id))
        return opts

    def compose(self) -> ComposeResult:
        lang = self.state.language
        with Horizontal(id="topbar"):
            yield Static("ERIDA LAUNCHER", id="banner-title")
            yield Static(tr(lang, "status_loading"), id="status-bar")
            with Horizontal(id="lang-switch"):
                yield Button("RU", id="lang-ru", classes="lang-btn -selected" if lang == "ru" else "lang-btn")
                yield Button("ENG", id="lang-en", classes="lang-btn -selected" if lang == "en" else "lang-btn")

        with Container(id="body"):
            with Vertical(id="left-col"):
                with Vertical(classes="card", id="actions-card"):
                    with Horizontal(classes="card-header"):
                        yield Static(tr(lang, "section_actions"), classes="card-title", id="actions-title")
                        yield Static(tr(lang, "section_actions_hint"), classes="card-hint", id="actions-hint")
                    yield ActionOptionList(*self._build_action_options(), id="action-list")

            with Vertical(id="right-col"):
                with Vertical(classes="card", id="config-card"):
                    with Horizontal(classes="card-header"):
                        yield Static(tr(lang, "section_config"), classes="card-title", id="config-title")
                        yield Static(tr(lang, "section_config_hint"), classes="card-hint", id="config-hint")
                    with Horizontal(id="config-row"):
                        for idx, cfg in enumerate(CONFIGS, start=1):
                            classes = "cfg-btn -selected" if cfg == self.state.configuration else "cfg-btn"
                            yield Button(f"{idx} {cfg}", id=f"cfg-{cfg}", classes=classes)
                    yield Static(tr(lang, f"cfg_desc_{self.state.configuration}"), id="config-desc")

                with Vertical(classes="card", id="options-card"):
                    with Horizontal(classes="card-header"):
                        yield Static(tr(lang, "section_options"), classes="card-title", id="options-title")
                    with Horizontal(classes="toggle-row", id="row-submodules"):
                        yield Switch(value=self.state.update_submodules, id="sw-submodules")
                        yield Static(tr(lang, "opt_submodules"), classes="toggle-label", id="lbl-submodules")
                    with Horizontal(classes="toggle-row", id="row-no-build"):
                        yield Switch(value=self.state.no_build_on_run, id="sw-no-build")
                        yield Static(tr(lang, "opt_no_build"), classes="toggle-label", id="lbl-no-build")
                    with Vertical(id="shard-block"):
                        yield Static(tr(lang, "opt_shard_label"), id="shard-label")
                        yield Select(
                            self._build_shard_select_options(),
                            value=self.state.integration_shard,
                            allow_blank=False,
                            id="shard-select",
                        )

                with Vertical(classes="card", id="preview-card"):
                    with Horizontal(classes="card-header"):
                        yield Static(tr(lang, "section_preview"), classes="card-title", id="preview-title")
                        yield Static(f"[{self.state.configuration}]", classes="card-hint", id="preview-cfg")
                    with VerticalScroll(id="preview-scroll"):
                        yield Static("", id="cmd-preview")
                    yield Button(tr(lang, "run_button"), id="run-btn")

        yield Footer()

    def on_mount(self) -> None:
        self._apply_layout_mode(self.size.width)
        self._highlight_action(self.state.last_action)
        self._update_context_ui()
        self.query_one("#action-list", OptionList).focus()
        if self._load_env:
            self._refresh_env_status()

    def on_resize(self, event: events.Resize) -> None:
        self._apply_layout_mode(event.size.width)

    def _apply_layout_mode(self, width: int) -> None:
        body = self.query_one("#body", Container)
        if width < 96:
            body.add_class("-compact")
        else:
            body.remove_class("-compact")

    @work(thread=True)
    def _refresh_env_status(self) -> None:
        info = collect_env_status(self.repo_root)
        self.call_from_thread(self._apply_env_status, info)

    def _apply_env_status(self, info: dict[str, Any]) -> None:
        self._env_info = info
        self._render_status_bar()

    def _render_status_bar(self) -> None:
        bar = self.query_one("#status-bar", Static)
        lang = self.state.language
        if self._env_info is None:
            bar.update(tr(lang, "status_loading"))
            return

        branch = self._env_info["branch"]
        dirty_mark = " [#fbbf24]*[/]" if self._env_info["dirty"] else ""
        dotnet = self._env_info["dotnet"]
        if dotnet:
            if self._env_info.get("dotnet_mismatch"):
                dotnet_part = f"[bold #fbbf24]{dotnet} (!global.json)[/]"
            else:
                dotnet_color = "#4ade80" if dotnet.startswith("10.") else "#fbbf24"
                dotnet_part = f"[{dotnet_color}]{dotnet}[/]"
        else:
            dotnet_part = f"[bold #f87171]{tr(lang, 'status_missing')}[/]"

        if self._env_info["submodule_ok"]:
            sub_part = f"[#4ade80]{tr(lang, 'status_submodule_ok')}[/]"
        else:
            sub_part = f"[bold #fbbf24]{tr(lang, 'status_submodule_missing')}[/]"

        bar.update(
            f"[#8b949e]⎇[/] [bold #e6edf3]{branch}[/]{dirty_mark}"
            f"  [#3d4454]·[/]  "
            f"[#8b949e]{tr(lang, 'status_dotnet')}[/] {dotnet_part}"
            f"  [#3d4454]·[/]  "
            f"{sub_part}"
        )

    def _build_action_options(self) -> list[Option]:
        lang = self.state.language
        badge = tr(lang, "last_badge")
        options: list[Option] = []
        for group_idx, (group_key, items) in enumerate(ACTION_GROUPS):
            prefix = "\n" if group_idx > 0 else ""
            header = f"{prefix}[#6e7681]── {tr(lang, group_key)}[/]"
            options.append(Option(header, id=f"hdr-{group_key}", disabled=True))
            for act_id in items:
                icon = ACTION_ICONS[act_id]
                icon_color = "#f87171" if act_id == "clean" else "#a78bfa"
                label = tr(lang, f"act_{act_id}")
                if act_id == self.state.last_action:
                    prompt = f" [{icon_color}]{icon}[/]  {label}   [#a78bfa]{badge}[/]"
                else:
                    prompt = f" [{icon_color}]{icon}[/]  {label}"
                options.append(Option(prompt, id=act_id))
        return options

    def _highlight_action(self, act_id: str) -> None:
        action_list = self.query_one("#action-list", OptionList)
        if act_id in ACTION_IDS:
            action_list.highlighted = action_list.get_option_index(act_id)
            self._selected_action = act_id

    def _rebuild_action_list(self, highlight_id: str | None = None) -> None:
        action_list = self.query_one("#action-list", OptionList)
        target_id = highlight_id if highlight_id in ACTION_IDS else self.state.last_action
        action_list.clear_options()
        action_list.add_options(self._build_action_options())
        self._highlight_action(target_id)

    def _update_context_ui(self) -> None:
        act_id = self._selected_action
        row_sub = self.query_one("#row-submodules", Horizontal)
        row_nobuild = self.query_one("#row-no-build", Horizontal)
        shard_block = self.query_one("#shard-block", Vertical)

        row_sub.set_class(act_id not in SUBMODULE_ACTIONS, "-dim")
        row_nobuild.set_class(act_id not in NO_BUILD_ACTIONS, "-dim")
        shard_block.set_class(act_id not in SHARD_ACTIONS, "-dim")

        self.query_one("#preview-cfg", Static).update(f"[{self.state.configuration}]")
        cmds = preview_commands(self.state, act_id, shards=self._shards)
        lines: list[str] = []
        for cmd in cmds:
            prefix = "DOTNET_gcServer=1 " if act_id == "integration_tests" and cmd[:2] == ["dotnet", "test"] else ""
            lines.append(f"[#a78bfa]$[/] {prefix}{format_cmd(cmd)}")
        self.query_one("#cmd-preview", Static).update("\n".join(lines))

    def _persist(self) -> None:
        save_state(self.state, self.state_path)

    def action_set_config(self, config: str) -> None:
        if config not in CONFIGS:
            return
        self.state.configuration = config
        for cfg in CONFIGS:
            btn = self.query_one(f"#cfg-{cfg}", Button)
            btn.set_class(cfg == config, "-selected")
        self.query_one("#config-desc", Static).update(tr(self.state.language, f"cfg_desc_{config}"))
        self._update_context_ui()
        self._persist()

    def action_blur_to_list(self) -> None:
        action_list = self.query_one("#action-list", OptionList)
        if self.focused is not action_list:
            action_list.focus()

    def action_set_language(self, lang: str) -> None:
        if lang not in STRINGS or lang == self.state.language:
            return
        self.state.language = lang
        self.query_one("#lang-ru", Button).set_class(lang == "ru", "-selected")
        self.query_one("#lang-en", Button).set_class(lang == "en", "-selected")
        self.query_one("#actions-title", Static).update(tr(lang, "section_actions"))
        self.query_one("#actions-hint", Static).update(tr(lang, "section_actions_hint"))
        self.query_one("#config-title", Static).update(tr(lang, "section_config"))
        self.query_one("#config-hint", Static).update(tr(lang, "section_config_hint"))
        self.query_one("#config-desc", Static).update(tr(lang, f"cfg_desc_{self.state.configuration}"))
        self.query_one("#options-title", Static).update(tr(lang, "section_options"))
        self.query_one("#lbl-submodules", Static).update(tr(lang, "opt_submodules"))
        self.query_one("#lbl-no-build", Static).update(tr(lang, "opt_no_build"))
        self.query_one("#shard-label", Static).update(tr(lang, "opt_shard_label"))
        shard_select = self.query_one("#shard-select", Select)
        current_shard = self.state.integration_shard
        shard_select.set_options(self._build_shard_select_options())
        shard_select.value = current_shard
        self.query_one("#preview-title", Static).update(tr(lang, "section_preview"))
        self.query_one("#run-btn", Button).label = tr(lang, "run_button")
        self._rebuild_action_list(highlight_id=self._selected_action)
        self._render_status_bar()
        self._update_context_ui()
        self._persist()

    def action_toggle_language(self) -> None:
        self.action_set_language("en" if self.state.language == "ru" else "ru")

    def action_repeat_last(self) -> None:
        self._run_action(self.state.last_action)

    def on_click(self, event: events.Click) -> None:
        widget = event.widget
        if widget is None:
            return
        if widget.id == "lbl-submodules":
            self.query_one("#sw-submodules", Switch).toggle()
        elif widget.id == "lbl-no-build":
            self.query_one("#sw-no-build", Switch).toggle()

    def on_button_pressed(self, event: Button.Pressed) -> None:
        btn_id = event.button.id or ""
        if btn_id.startswith("cfg-"):
            self.action_set_config(btn_id.removeprefix("cfg-"))
            self.query_one("#action-list", OptionList).focus()
        elif btn_id in ("lang-ru", "lang-en"):
            self.action_set_language(btn_id.removeprefix("lang-"))
            self.query_one("#action-list", OptionList).focus()
        elif btn_id == "run-btn":
            self._run_action(self._selected_action)

    def on_switch_changed(self, event: Switch.Changed) -> None:
        if event.switch.id == "sw-submodules":
            self.state.update_submodules = event.value
            self._update_context_ui()
            self._persist()
        elif event.switch.id == "sw-no-build":
            self.state.no_build_on_run = event.value
            self._update_context_ui()
            self._persist()

    def on_select_changed(self, event: Select.Changed) -> None:
        if event.select.id == "shard-select" and isinstance(event.value, str):
            self.state.integration_shard = event.value
            self._update_context_ui()
            self._persist()

    def on_option_list_option_highlighted(self, event: OptionList.OptionHighlighted) -> None:
        act_id = event.option.id
        if act_id in ACTION_IDS:
            self._selected_action = act_id
            self._update_context_ui()

    def on_option_list_option_selected(self, event: OptionList.OptionSelected) -> None:
        act_id = event.option.id
        if act_id in ACTION_IDS:
            self._run_action(act_id)

    def _run_action(self, act_id: str) -> None:
        self.state.last_action = act_id
        self._persist()
        self._rebuild_action_list(highlight_id=act_id)

        # Pure detached run actions don't need suspending if a terminal emulator / Windows console is available.
        is_pure_run = act_id in ("run_all", "run_server", "run_client")
        can_detach = os.name == "nt" or (
            bool(os.environ.get("DISPLAY") or os.environ.get("WAYLAND_DISPLAY"))
            and detect_linux_terminal() is not None
        )

        if is_pure_run and can_detach:
            _, notice = execute_action_direct(
                self.state, self._console, wait_after=False, repo_root=self.repo_root, shards=self._shards
            )
            if notice:
                self.notify(notice, title="Erida Launcher")
            return

        with self.suspend():
            _, notice = execute_action_direct(
                self.state, self._console, wait_after=True, repo_root=self.repo_root, shards=self._shards
            )

        if notice:
            self.notify(notice, title="Erida Launcher")


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        prog="launcher.py",
        description="EridaGoob TUI build & run launcher.",
    )
    parser.add_argument(
        "--last",
        action="store_true",
        help="Immediately repeat the last saved action without opening the TUI.",
    )
    parser.add_argument(
        "--config",
        choices=CONFIGS,
        help="Override build configuration (Tools, DebugOpt, Debug, Release).",
    )
    parser.add_argument(
        "--lang",
        choices=("ru", "en"),
        help="Override interface language (ru or en).",
    )
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    state = load_state(STATE_FILE)

    if args.config:
        state.configuration = args.config
    if args.lang:
        state.language = args.lang
    if args.config or args.lang:
        save_state(state, STATE_FILE)

    if args.last:
        console = Console()
        lang = state.language
        console.print(
            Panel(
                f"[bold #e6edf3]{tr(lang, f'act_{state.last_action}')}[/]  "
                f"[#a78bfa][{state.configuration}][/]",
                border_style="#6d5cae",
                title=f"[bold #a78bfa]★ {tr(lang, 'last_cli_header')}[/]",
                title_align="left",
            )
        )
        code, notice = execute_action_direct(state, console, wait_after=False, repo_root=REPO_ROOT)
        if notice:
            console.print(f"[bold #4ade80]✓ {notice}[/]")
        return code

    app = EridaLauncherApp(state=state, state_path=STATE_FILE, repo_root=REPO_ROOT)
    app.run()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
