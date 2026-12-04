// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Erida.DeployableGrid;

/// <summary>
/// Anchored decor that does not block grid deployment and is removed under the deployed grid.
/// </summary>
[RegisterComponent]
public sealed partial class DeployableGridClearableComponent : Component;
