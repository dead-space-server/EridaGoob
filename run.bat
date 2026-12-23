@echo off
REM SPDX-FileCopyrightText: 2026 Lytheriia <289052288+Lytheriia@users.noreply.github.com>
REM SPDX-License-Identifier: MIT

setlocal enabledelayedexpansion
cd /d "%~dp0"

chcp 65001 >nul 2>nul
set "PYTHONUTF8=1"
set "PYTHONIOENCODING=utf-8"

set "VENV_DIR=Tools\_Erida\.venv"
set "VENV_PY=%VENV_DIR%\Scripts\python.exe"
set "DEPS_MARKER=%VENV_DIR%\.deps_installed"

if not exist "%VENV_PY%" (
    call :find_python
    if errorlevel 1 exit /b 1

    echo [Erida] Creating Python virtual environment in %VENV_DIR%...
    !PY_CMD! -m venv "%VENV_DIR%"
    if errorlevel 1 (
        echo [Erida] Failed to create virtual environment.
        pause
        exit /b 1
    )
)

if not exist "%DEPS_MARKER%" (
    echo [Erida] Installing TUI dependencies ^(textual^)...
    "%VENV_PY%" -m pip install --quiet --disable-pip-version-check textual
    if errorlevel 1 (
        echo [Erida] Failed to install dependencies. Check your internet connection.
        pause
        exit /b 1
    )
    type nul > "%DEPS_MARKER%"
)

"%VENV_PY%" "Tools\_Erida\launcher.py" %*
set "EXIT_CODE=%ERRORLEVEL%"

if not "%EXIT_CODE%"=="0" (
    echo.
    echo [Erida] Launcher exited with code %EXIT_CODE%.
    pause
)

exit /b %EXIT_CODE%

:find_python
set "PY_CMD="
where py >nul 2>nul
if not errorlevel 1 (
    py -3 --version >nul 2>nul
    if not errorlevel 1 (
        set "PY_CMD=py -3"
        exit /b 0
    )
)
where python >nul 2>nul
if not errorlevel 1 (
    python --version >nul 2>nul
    if not errorlevel 1 (
        set "PY_CMD=python"
        exit /b 0
    )
)
echo [Erida] Python 3.10+ was not found in PATH.
echo [Erida] Please install Python from https://www.python.org/downloads/
pause
exit /b 1
