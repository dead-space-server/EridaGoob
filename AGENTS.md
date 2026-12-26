# EridaGoob — Agent & Contributor Guide

EridaGoob is a Space Station 14 (RobustToolbox) fork based on Goobstation (.NET 10, solution `SpaceStation14.slnx`). Follow the upstream [SS14 codebase conventions](https://docs.spacestation14.com/en/general-development/codebase-info/codebase-organization.html) together with the fork-specific rules below.

## Directory Layout & Fork Isolation

- Place original Erida code and content under `_Erida`:
  - C#: `Content.Shared/_Erida/`, `Content.Server/_Erida/`, `Content.Client/_Erida/`
  - Prototypes / Textures / Audio / Fonts: `Resources/{Prototypes,Textures,Audio,Fonts}/_Erida/`
  - Maps: `Resources/Maps/_Erida/` (referenced in prototypes as `/Maps/_Erida/...`)
  - Localization: `Resources/Locale/ru-RU/_Erida/` (and `en-US/_Erida/` when applicable)
  - Integration tests: `Content.IntegrationTests/Tests/_Erida/`
- **Goobstation projects:** much of the upstream codebase lives in `Content.Goobstation.{Common,Shared,Server,Client,UIKit}` alongside `Content.*`. Search both when looking for existing systems, treat `Content.Goobstation.*` files as upstream, and keep new Erida code in `Content.*/_Erida/`. Note the dependency direction: `Content.Goobstation.Shared` references `Content.Shared`, not vice versa (`Content.Shared` only sees `Content.Goobstation.Common`).
- Place ports from other forks under their source fork folder (`Content.*/_<Fork>/`, `Resources/.../_<Fork>/`) and preserve upstream license/attribution.
- Keep edits to upstream files minimal (entry point, raising an event, making a class `partial`, or a one-line tweak). Put new logic, fields, and handlers in `_Erida`, or split extensions to an upstream class into `Content.*/_Erida/.../<ClassName>.Erida.cs` keeping the original class `namespace`.

## Upstream Edit Markers

Mark all Erida changes outside `_Erida` — including local Erida tweaks inside ported `_<Fork>` files:

- **C#:** `// Erida start` … `// Erida end` for blocks; `// Erida edit` at the end of a single modified line.
- **YAML:** `# Erida start` … `# Erida end` for blocks; `# Erida edit` for single-line changes or commented-out upstream lines (`# - id: X # Erida edit`).
- Do not add Erida edit markers in GitHub Actions workflow files (`.github/workflows/`).
- Keep block markers paired and merge adjacent blocks into one.
- Add new `using` directives alongside existing top-level `using` lines (never inside another fork's marker block like `// Goobstation start`), without markers on `using` lines.

## Localization (Fluent `.ftl`)

- Do not add comments or edit markers in `.ftl` files; delete empty `.ftl` files and keep a trailing newline.
- `RuLocalizationTest` (`Content.IntegrationTests/Tests/_Erida/Localization/LocalizationTest.cs`) is enforced in CI:
  - Every `en-US` key must have a matching `ru-RU` translation (`AllEnKeysHaveRuTranslation`).
  - Every non-abstract entity prototype must have a Russian name (`AllEntitiesHaveRuNames`).
  - Remove unused/orphaned `ru-RU` keys (`NoExtraRuKeys`).

## C# & SS14 Conventions

- **Event subscriptions:** this engine supports `[SubscribeLocalEvent]` and `[SubscribeNetworkEvent]` attributes on `partial` `EntitySystem` classes. Prefer attributes over calling `SubscribeLocalEvent<...>()` in `Initialize()`.
- **Directed event collisions:** two systems cannot subscribe to the same directed event on the same component. Subscribe on your own component instead and order execution via `[SubscribeLocalEvent(after: [typeof(OtherSystem)])]`.
- **Imports & warnings:** use `using` directives instead of fully-qualified `Content.*` type names in method bodies. Do not suppress warnings with `#pragma warning disable` or `[SuppressMessage]` — fix the root cause.
- **Round cleanup:** reset all mutable `EntitySystem` state (collections, timers, caches, entity/map IDs) in `RoundRestartCleanupEvent`.
- **Prototypes & networking:**
  - Use bare `[Prototype]` without an explicit string ID (avoids `RA0042`).
  - Use `ProtoId<T>` / `EntProtoId` instead of raw strings for prototype references.
  - Call `Dirty(uid, comp)` whenever mutating `[AutoNetworkedField]` state.
- **ECS & prediction pitfalls:**
  - Do not use `IRobustRandom` in `Shared` code (breaks prediction; use deterministic/predicted randomness or run on the server).
  - Do not put `TransformComponent` first in `EntityQueryEnumerator` / `AllEntityQuery` (lead with the rarest component).
  - Use `QueueDel()` / `PredictedQueueDel()` instead of `Del()` inside `EntitySystem`.
- **`[DataField]`:** never combine `readOnly: true` with `required: true` (`readOnly` fields are not serialized on save and break `SaveLoadSave` tests).
- **Collection expressions (IDE0028):** prefer `[]` over `new List<T>()` / `new Dictionary<K, V>()`, **except** where restricted by Client Sandbox (ILVerify) below.

## Client Sandbox (ILVerify) Traps

Local Debug builds succeed, but Release clients fail to load (`res.typecheck`) if `Client` or `Shared` code contains:

- `stackalloc` or methods returning `Span<T>` / `ReadOnlySpan<T>`.
- Calls to `params ReadOnlySpan<T>` overloads with multiple arguments (e.g., `string.Join(' ', a, b, c)`).
- Non-empty collection expressions targeting `List<T>` (`[a, b]`, `[.. other]`) — use `new() { ... }`, an array/`HashSet`, or `.ToList()` instead (empty `[]` is safe).
- XAML with an abstract base class as the root tag.

## Licensing & Assets

- Include SPDX headers (`SPDX-FileCopyrightText` / `SPDX-License-Identifier`) in `.cs` files — use `AGPL-3.0-or-later` for original Erida code; for ported files, preserve upstream SPDX headers and add `// Ported from <url>`. Do not add SPDX headers to `.xaml`, `.yml`, `.ftl`, `.svg`, or `meta.json`.
- **RSI `meta.json`:** verify that any state referenced in a prototype exists in `meta.json` to avoid `SpawnAndDeleteEntityCountTest` client errors.
- **Audio:** register new audio files in the nearby `attributions.yml` (`files`, `license`, `copyright`, `source`), validated by the RGA schema in CI.

## Build & Validation

- **Do not modify the `RobustToolbox` submodule:** CI (`no-submodule-update.yml`) fails PRs that change the submodule pointer outside `upstream/*` branches.
- **Common checks:**
  - Unit tests: `dotnet test Content.Tests/Content.Tests.csproj --configuration DebugOpt`
  - Targeted integration test: `dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --configuration DebugOpt --filter "FullyQualifiedName~<TestName>"`
  - YAML linter: `dotnet run --project Content.YAMLLinter/Content.YAMLLinter.csproj`
  - Line endings (LF only): `python3 Tools/Wizards/check_crlf.py`
  - RSI validation (when editing `.rsi`): `python3 RobustToolbox/Schemas/validate_rsis.py Resources/`

## Commits & PRs

- Use concise single-line commit messages: `[Add|Fix|Tweak|Port|Remove] Short description` (3–5 words).
- For player-facing PR changes, include a `:cl:` changelog block in the PR description using Russian labels (`- Добавлено:`, `- Изменено:`, `- Исправлено:`, `- Удалено:`).
