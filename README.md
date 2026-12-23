<div align="center">
    <h1>【 Erida 】</h1>
    <h3></h3>
</div>

<div align="center">

![](https://img.shields.io/github/last-commit/dead-space-server/space-erida-14?&style=for-the-badge&color=8ad7eb&logo=git&logoColor=D9E0EE&labelColor=1E202B)
![](https://img.shields.io/github/languages/top/dead-space-server/space-erida-14?&style=for-the-badge&color=8ad7eb&logo=git&logoColor=D9E0EE&labelColor=1E202B)
![](https://img.shields.io/github/repo-size/dead-space-server/space-erida-14?color=86dbce&label=SIZE&logo=protondrive&style=for-the-badge&logoColor=D9E0EE&labelColor=1E202B)
<a href="https://discord.gg/nA4h29Ffts">
  <img alt="Discord" src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fdiscordapp.com%2Fapi%2Finvites%2FFC9EGuS7zm%3Fwith_counts%3Dtrue&query=approximate_member_count&style=for-the-badge&logo=discord&logoColor=D9E0EE&label=discord&labelColor=%231E202B&color=86dbc0">
</a>

</div>

<div align="center">
    <h2>• overview •</h2>
    <h3></h3>
</div>

<details>
<summary>About project</summary>

This is a [Space Station 14](https://spacestation14.com/) server, forked from [Goobstation](https://github.com/Goob-Station/Goob-Station). We are a roleplay-focused server, tailored for an 18+ audience.

</details>

<details>
<summary>Contributing</summary>

- We are happy to accept contributions from anybody.
- Get in [Discord](https://discord.gg/nA4h29Ffts) if you want to help.

</details>

<details>
<summary>Links</summary>

- [Discord server](https://discord.gg/nA4h29Ffts)
- [Wiki](https://wiki.deadspace14.net/%D0%AD%D1%80%D0%B8%D0%B4%D0%B0:%D0%97%D0%B0%D0%B3%D0%BB%D0%B0%D0%B2%D0%BD%D0%B0%D1%8F_%D1%81%D1%82%D1%80%D0%B0%D0%BD%D0%B8%D1%86%D0%B0)

</details>

<details>
<summary>How to connect (SS14)</summary>

- To connect to the server, use the following address: ```ss14s://erida.deadspace14.net```
- Open Space Station 14 and paste this link into the server browser or use direct connect.

</details>

<div align="center">
    <h2>• building •</h2>
    <h3></h3>
</div>

<div align="center">
  Refer to <a href="https://docs.spacestation14.com/en/general-development/setup/setting-up-a-development-environment.html">
  the Space Wizards' guide</a> on setting up a development environment for general information.
  <br><br>
  We provide some scripts shown below to make the job easier.
</div>

<details>
<summary>Build dependencies</summary>

- Git
- .NET SDK 10.0
- Python 3.10+

</details>
<details>
<summary>Windows</summary>

1. Clone this repository
2. Double-click `run.bat` (or run it in a terminal) — on first launch it automatically sets up a local Python `.venv` and opens the Erida TUI launcher
3. On first setup, run **Update Engine (Submodules)** to download `RobustToolbox`
4. Choose a build configuration (`Tools`, `DebugOpt`, `Debug`, or `Release`) and run **Build & Run All**
5. Next time just press `Enter` (or run `run.bat --last`) to repeat your last action, then connect to `localhost` in the client

</details>

<details>
<summary>Linux</summary>

1. Clone this repository
2. Run `./run.sh` in a terminal — on first launch it automatically sets up a local Python `.venv` and opens the Erida TUI launcher
3. On first setup, run **Update Engine (Submodules)** to download `RobustToolbox`
4. Choose a build configuration (`Tools`, `DebugOpt`, `Debug`, or `Release`) and run **Build & Run All**
5. Next time just press `Enter` (or run `./run.sh --last`) to repeat your last action, then connect to `localhost` in the client

</details>

<div align="center">
    <h2>• license •</h2>
    <h3></h3>
</div>

<details>
<summary>License</summary>

### Code
This project as a whole is distributed under **AGPL-3.0-or-later**.

Some individual files may be available under more permissive or **dual licensing** options through
REUSE-compatible SPDX headers or adjacent `.license` files. The nearest file-level license notice is
the source of truth for that file; keep existing license, copyright, and provenance notices intact.

New original Erida files should be licensed under **MIT** and should carry REUSE/SPDX metadata near
the top of the file:

```text
SPDX-FileCopyrightText: 2026 <copyright holder>
SPDX-License-Identifier: MIT
```

`MIT OR AGPL-3.0-or-later` is also acceptable when an explicit dual-license is useful. Use MIT or
dual MIT/AGPL licensing only for code that is original to Erida or based on sources that permit this.
Do not mark copied or adapted AGPL/GPL/fork code as MIT-only; preserve the original license and
attribution. Existing AGPL files and files ported from AGPL projects are expected to remain AGPL.
When MIT or dual-licensed files are built into Erida, the combined project distribution still follows
**AGPL-3.0-or-later**.

Pull requests are checked for this metadata on new text files. Existing files without SPDX metadata
are left alone. Existing files that already contain SPDX metadata may produce non-blocking review
warnings if copyright metadata looks incomplete.

Full license texts can be found in `LICENSE-AGPLv3.TXT`, `LICENSE-GPLv3.TXT`, and `LICENSE-MIT.TXT`.

---

### Assets
Most media assets are licensed under **CC-BY-SA 3.0**, unless stated otherwise.

- Assets include their own license and copyright information in metadata files
- Example: [asset metadata](https://github.com/space-wizards/space-station-14/blob/master/Resources/Textures/Objects/Tools/crowbar.rsi/meta.json)

---

### Commercial use
Some assets are licensed under **CC-BY-NC-SA 3.0** or similar non-commercial licenses.

> These assets **must be removed** if you intend to use this project commercially.

</details>

<details>
<summary> Attribution</summary>

We organize borrowed content from other forks into dedicated subdirectories.

This helps preserve proper attribution and reduces merge conflicts.

Content inside these subdirectories originates from their respective forks and may include modifications.
Changes are marked with comments around the edited lines.

---

### Fork sources

| Subdirectory | Fork Name | Repository | License |
|--------------|----------|------------|---------|
| `_Erida` | Erida | https://github.com/dead-space-server/space-erida-14 | AGPL 3.0 |
| `_Goobstation` | Goob Station | https://github.com/Goob-Station/Goob-Station | AGPL-3.0 |

---


### Additional sources

The following repositories were used without creating dedicated subdirectories:

| Fork Name | Repository | License |
|-----------|------------|---------|
| Space Station 14 | https://github.com/space-wizards/space-station-14 | MIT |

</details>

![License](https://img.shields.io/badge/license-AGPL--3.0-blue?style=for-the-badge)
